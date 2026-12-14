Imports System.Diagnostics
Imports System.IO
Imports System.Reflection
Imports System.Threading
Imports System.Windows.Forms
Imports TantraBot
Imports Launcher = TantraBot.LauncherWindowNumbering.NumberedLauncher

Friend Module ReopenChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Private Const Closed As Long = 76031, Crashed As Long = 76032, Survivor As Long = 76033

    Friend Sub Run(check As Action(Of Boolean, String))
        ' These copies all use FreezeChecks.RunProbe, including replacements
        ' launched without command-line arguments by the production scanner.
        Dim prefix = "NeoFreezeTest-" & Guid.NewGuid().ToString("N")
        Dim host = Path.Combine(AppContext.BaseDirectory, "KeyPresser.Tests.exe")
        Dim folder = Directory.CreateTempSubdirectory("NeoBot-reopen-")
        Dim images As New Dictionary(Of Long, String)
        Dim source As String = Nothing
        Try
            source = ProcessRenameService.PrepareExecutable(host, prefix & "-source", ExecutableRenameMode.CreateCopy)
            Dim settings As New KeyPresserSettings With {.LoginLauncherPath = source, .NumberLauncherWindows = False,
                .ReopenMissingAccounts = True, .ReopenDisconnectedAccounts = False, .ReopenFrozenAccounts = False,
                .AcceptPartyInvitations = False, .DismissGameNotices = False}
            For Each slot In {Closed, Crashed, Survivor}
                Dim name = $"{prefix}-{slot}"
                images(slot) = ProcessRenameService.LauncherPath(source, slot, name)
                settings.LauncherProcessNames(slot) = name
                settings.LauncherAccounts(slot) = New LauncherAccount With {.Username = $"demo{slot}", .Password = "demo"}.Protect()
                Using child = ProcessRenameService.StartLauncher(source, images(slot))
                    If child Is Nothing Then Throw New IOException($"Could not start isolated probe {slot}.")
                End Using
            Next
            Using root As New SimpleKeyPresserForm()
                Dim t = root.GetType()
                t.GetField("_settingsPath", Members).SetValue(root, Path.Combine(folder.FullName, "settings.json"))
                t.GetField("_settings", Members).SetValue(root, settings)
                t.GetMethod("InitializeGameTabs", Members).Invoke(root, Nothing)
                DirectCast(t.GetField("_numberLaunchers", Members).GetValue(root), CheckBox).Checked = False
                DirectCast(t.GetField("_launcherLogin", Members).GetValue(root), LauncherLoginControl).LoadAccounts(settings)
                ' Suppress login in the dummy clients. Leave every recovery deadline alone.
                t.GetField("_watchStarted", Members).SetValue(root, Date.MaxValue.Ticks)
                t.GetField("_launcherWatch", Members).SetValue(root, New CancellationTokenSource())
                Dim initial = AwaitBindings(root, images)
                check(initial.Count = 3, "Three saved probes with identical initial captions bind to their own slots by executable")

                ' Both processes exit between the same two scans.
                Dim cleanExit = ExitProbe(initial(Closed), crash:=False)
                Dim crashExit = ExitProbe(initial(Crashed), crash:=True)
                Dim replacements = AwaitBindings(root, images, initial(Survivor))
                CheckReplacement(check, initial(Closed), replacements(Closed), cleanExit, "normal close")
                CheckReplacement(check, initial(Crashed), replacements(Crashed), crashExit, "abnormal exit")

                Dim repeatedExit = ExitProbe(replacements(Closed), crash:=False)
                Dim final = AwaitBindings(root, images, initial(Survivor), replacements(Crashed))
                CheckReplacement(check, replacements(Closed), final(Closed), repeatedExit, "second normal close")
                check(final(Survivor).Pid = initial(Survivor).Pid AndAlso final(Crashed).Pid = replacements(Crashed).Pid,
                      "Repeated recovery keeps the other two clients running once in their original slots")
            End Using
        Finally
            For Each image In images.Values
                RemoveProbe(image)
            Next
            If source IsNot Nothing Then File.Delete(source)
            folder.Delete(recursive:=True)
        End Try
    End Sub

    Private Function ExitProbe(window As Launcher, crash As Boolean) As Long
        Using child = Process.GetProcessById(window.Pid)
            If Not BoundTo(window, child, window.LaunchedPath) Then Throw New IOException("Test probe identity changed before closing.")
            ' Keep the original process handle alive so the exit code/time survive a fast window close.
            Dim originalHandle = child.Handle
            If crash Then
                child.Kill()
            ElseIf Not child.CloseMainWindow() Then
                Throw New IOException("Test probe refused its normal close.")
            End If
            If Not child.WaitForExit(6000) Then Throw New TimeoutException("Test probe did not exit.")
            If (child.ExitCode <> 0) <> crash Then Throw New IOException($"Unexpected probe exit code {child.ExitCode}.")
            Return child.ExitTime.ToUniversalTime().Ticks
        End Using
    End Function

    Private Sub CheckReplacement(check As Action(Of Boolean, String), prior As Launcher, current As Launcher, exited As Long, reason As String)
        ' Measure process creation independently of the time to build and paint new tabs.
        Dim delay = TimeSpan.FromTicks(current.Started - exited)
        check(current.Pid <> prior.Pid AndAlso current.Number = prior.Number AndAlso
              delay >= TimeSpan.Zero AndAlso delay <= TimeSpan.FromSeconds(20),
              $"Slot {prior.Number} reopens exactly once within 20 seconds after {reason} ({delay.TotalSeconds:F1}s)")
    End Sub

    Private Function BoundTo(window As Launcher, child As Process, image As String) As Boolean
        child.Refresh()
        Return Not child.HasExited AndAlso child.Id = window.Pid AndAlso child.StartTime.ToUniversalTime().Ticks = window.Started AndAlso
            window.Handle = child.MainWindowHandle AndAlso KeyPresserInput.IsValidTarget(window.Handle, window.Pid) AndAlso
            String.Equals(window.LaunchedPath, image, StringComparison.OrdinalIgnoreCase) AndAlso
            String.Equals(child.MainModule?.FileName, image, StringComparison.OrdinalIgnoreCase)
    End Function

    Private Function AwaitBindings(root As SimpleKeyPresserForm, images As Dictionary(Of Long, String),
                                   ParamArray unchanged As Launcher()) As Dictionary(Of Long, Launcher)
        Dim t = root.GetType(), scan = t.GetMethod("ScanLaunchersAsync", Members)
        Dim sessions = DirectCast(t.GetField("_sessions", Members).GetValue(root), SortedDictionary(Of Long, SimpleKeyPresserForm))
        Dim binding = t.GetField("_boundLauncher", Members)
        Dim elapsed = Stopwatch.StartNew(), stable As Integer = 0
        Dim observed As New Dictionary(Of Long, Launcher)
        Do
            Dim work = DirectCast(scan.Invoke(root, Nothing), Task)
            While Not work.IsCompleted
                Application.DoEvents()
                If elapsed.ElapsedMilliseconds > 35000 Then Throw New TimeoutException("Reopen scanner did not finish.")
                Thread.Sleep(10)
            End While
            work.GetAwaiter().GetResult()
            observed.Clear()
            For Each entry In images
                Dim slot = entry.Key, ids = ProcessRenameService.FindRunningProcessIds(entry.Value)
                If ids.Count > 1 Then Throw New IOException($"Duplicate processes for slot {slot}.")
                If ids.Count = 0 OrElse Not sessions.ContainsKey(slot) Then Continue For
                Dim window = DirectCast(binding.GetValue(sessions(slot)), Launcher)
                Using child = Process.GetProcessById(ids.Single())
                    If window.Number = slot AndAlso BoundTo(window, child, entry.Value) Then observed.Add(slot, window)
                End Using
            Next
            For Each prior In unchanged
                Dim current = observed.GetValueOrDefault(prior.Number)
                If current Is Nothing OrElse current.Pid <> prior.Pid OrElse current.Started <> prior.Started OrElse
                    current.Handle <> prior.Handle Then Throw New IOException($"Recovery disturbed healthy slot {prior.Number}.")
            Next
            stable = If(observed.Count = images.Count AndAlso sessions.Count = images.Count, stable + 1, 0)
            If stable >= 3 Then Return observed
            Thread.Sleep(250)
        Loop While elapsed.ElapsedMilliseconds < 35000
        Throw New TimeoutException("Timed out binding replacement windows for slots " & String.Join(", ", images.Keys.Except(observed.Keys)))
    End Function

    Private Sub RemoveProbe(image As String)
        If Not File.Exists(image) Then Return
        For Each pid In ProcessRenameService.FindRunningProcessIds(image)
            Using child = Process.GetProcessById(pid)
                If Not String.Equals(child.MainModule?.FileName, image, StringComparison.OrdinalIgnoreCase) Then Continue For
                If Not child.CloseMainWindow() OrElse Not child.WaitForExit(3000) Then
                    If Not child.HasExited Then child.Kill()
                    If Not child.WaitForExit(5000) Then Throw New TimeoutException("Could not stop the isolated test probe.")
                End If
            End Using
        Next
        File.Delete(image)
    End Sub
End Module
