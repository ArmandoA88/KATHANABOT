Imports System.Diagnostics
Imports System.IO
Imports System.Reflection
Imports System.Threading
Imports System.Windows.Forms
Imports TantraBot

Friend Module MissingGameChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    ' Different from the probe's initial caption so the slot must come from its saved executable.
    Private Const Slot As Long = 76013

    Private Sub Scan(root As SimpleKeyPresserForm, Optional due As Boolean = False)
        Dim t = root.GetType()
        If due Then t.GetField("_nextMissingGameCheck", Members).SetValue(root, 0L)
        Dim work = DirectCast(t.GetMethod("ScanLaunchersAsync", Members).Invoke(root, Nothing), Task)
        If Not SpinWait.SpinUntil(Function()
                                     Application.DoEvents()
                                     Return work.IsCompleted
                                 End Function, 12000) Then Throw New TimeoutException("Missing game scan did not finish.")
        work.GetAwaiter().GetResult()
    End Sub

    Private Sub WaitForWindow(child As Process)
        If Not SpinWait.SpinUntil(Function()
                                     child.Refresh()
                                     Return Not child.HasExited AndAlso child.MainWindowHandle <> IntPtr.Zero
                                 End Function, 8000) Then Throw New TimeoutException("The isolated game probe did not open.")
    End Sub

    Private Function BoundTo(root As SimpleKeyPresserForm, child As Process, image As String) As Boolean
        Dim t = root.GetType()
        Dim sessions = DirectCast(t.GetField("_sessions", Members).GetValue(root), SortedDictionary(Of Long, SimpleKeyPresserForm))
        If sessions.Count <> 1 OrElse Not sessions.ContainsKey(Slot) Then Return False
        Dim game = DirectCast(t.GetField("_boundLauncher", Members).GetValue(sessions(Slot)), LauncherWindowNumbering.NumberedLauncher)
        Return game.Number = Slot AndAlso game.Pid = child.Id AndAlso game.Handle = child.MainWindowHandle AndAlso
            String.Equals(game.LaunchedPath, image, StringComparison.OrdinalIgnoreCase)
    End Function

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim host = Path.Combine(AppContext.BaseDirectory, "KeyPresser.Tests.exe")
        Dim name = "NeoFreezeTest-" & Guid.NewGuid().ToString("N")
        Dim source = ProcessRenameService.PrepareExecutable(host, name & "-source", ExecutableRenameMode.CreateCopy)
        Dim image = ProcessRenameService.LauncherPath(source, Slot, name)
        Dim unseen = ProcessRenameService.LauncherPath(source, Slot + 1, name & "-unseen")
        Dim folder = Directory.CreateTempSubdirectory("NeoBot-missing-")
        Try
            Using original = ProcessRenameService.StartLauncher(source, image), root As New SimpleKeyPresserForm()
                WaitForWindow(original)
                Dim t = root.GetType()
                t.GetField("_settingsPath", Members).SetValue(root, Path.Combine(folder.FullName, "settings.json"))
                t.GetMethod("InitializeGameTabs", Members).Invoke(root, Nothing)
                Dim settings As New KeyPresserSettings With {.LoginLauncherPath = source, .NumberLauncherWindows = False,
                    .ReopenDisconnectedAccounts = False, .ReopenFrozenAccounts = False, .AcceptPartyInvitations = False}
                For Each number In {Slot, Slot + 1}
                    settings.LauncherAccounts(number) = New LauncherAccount With {.Username = "demo", .Password = "demo"}.Protect()
                    settings.LauncherProcessNames(number) = If(number = Slot, name, name & "-unseen")
                Next
                t.GetField("_settings", Members).SetValue(root, settings)
                DirectCast(t.GetField("_numberLaunchers", Members).GetValue(root), CheckBox).Checked = False
                Dim login = DirectCast(t.GetField("_launcherLogin", Members).GetValue(root), LauncherLoginControl)
                login.LoadAccounts(settings)
                check(settings.ReopenMissingAccounts AndAlso login.MissingBox.Checked, "Missing game recovery defaults to enabled")
                ' Keep the login sender out of this process discovery test.
                t.GetField("_watchStarted", Members).SetValue(root, Date.MaxValue.Ticks)
                t.GetField("_launcherWatch", Members).SetValue(root, New CancellationTokenSource())
                Scan(root)
                If Not BoundTo(root, original, image) Then Throw New IOException("Unexpected missing game scanner scope.")
                Dim before = Environment.TickCount64
                Scan(root, due:=True)
                Dim nextCheck = CLng(t.GetField("_nextMissingGameCheck", Members).GetValue(root))
                check(nextCheck >= before + 300000L AndAlso nextCheck <= Environment.TickCount64 + 300000L AndAlso
                      ProcessRenameService.FindRunningProcessIds(image).SequenceEqual({original.Id}),
                      "The five-minute check keeps a healthy saved game running exactly once")

                original.Kill()
                If Not original.WaitForExit(5000) Then Throw New TimeoutException("Original probe did not exit.")
                Scan(root)
                check(ProcessRenameService.FindRunningProcessIds(image).Count = 0,
                      "The first exit scan retires the old tab before checking for a replacement")
                t.GetField("_reconnectPaused", Members).SetValue(root, True)
                Scan(root, due:=True)
                check(ProcessRenameService.FindRunningProcessIds(image).Count = 0,
                      "The global recovery pause blocks a due check even with a missing game")
                t.GetField("_reconnectPaused", Members).SetValue(root, False)
                ' Another launcher can have started the saved image without creating its first HWND.
                Using starting = Process.Start(New ProcessStartInfo(image, "--process-name-probe") With {
                        .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardInput = True, .RedirectStandardOutput = True})
                    starting.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult()
                    Scan(root, due:=True)
                    check(ProcessRenameService.FindRunningProcessIds(image).SequenceEqual({starting.Id}),
                          "An externally started game with no window yet prevents a duplicate launch")
                    starting.StandardInput.WriteLine()
                    If Not starting.WaitForExit(5000) Then Throw New TimeoutException("Starting probe did not exit.")
                End Using
                ' Block startup for one scan and then release the image. An ordinary
                ' retry must launch without forcing the five-minute deadline.
                Using held = File.Open(image, FileMode.Open, FileAccess.Read, FileShare.None)
                    Scan(root)
                    Dim status = CStr(t.GetMethod("MissingStatus", Members).Invoke(root, {Slot, Environment.TickCount64}))
                    check(status.Contains("Launch failed") AndAlso status.Contains("Retry in"),
                          "A failed launch reports the reason and retry countdown on the missing slot")
                End Using
                Scan(root, due:=True)
                check(ProcessRenameService.FindRunningProcessIds(image).Count = 0,
                      "Even a due sweep respects the short retry delay after a failed launch")
                Dim wait = Stopwatch.StartNew()
                Do
                    Thread.Sleep(250)
                    Scan(root)
                Loop While ProcessRenameService.FindRunningProcessIds(image).Count = 0 AndAlso wait.ElapsedMilliseconds < 11000
                Dim replacements = ProcessRenameService.FindRunningProcessIds(image)
                check(replacements.Count = 1, "An ordinary scan retries the saved executable after the failure clears")
                If replacements.Count <> 1 Then Return
                Using replacement = Process.GetProcessById(replacements.Single())
                    Scan(root, due:=True)
                    WaitForWindow(replacement)
                    Scan(root, due:=True)
                    check(BoundTo(root, replacement, image) AndAlso ProcessRenameService.FindRunningProcessIds(image).SequenceEqual(replacements),
                          "Repeated checks while starting and open preserve the replacement in its original slot")
                    check(Not File.Exists(unseen), "A saved account never seen open is left closed")
                    Dim sessions = DirectCast(t.GetField("_sessions", Members).GetValue(root), SortedDictionary(Of Long, SimpleKeyPresserForm))
                    Dim expected = DirectCast(t.GetField("_expectedGames", Members).GetValue(root), HashSet(Of Long))
                    Dim pending = DirectCast(t.GetField("_missingCancel", Members).GetValue(root), CancellationTokenSource).Token
                    t.GetMethod("StopFromControls", Members).Invoke(sessions(Slot), {"Stopped."})
                    check(pending.IsCancellationRequested, "A manual stop cancels any in-flight launch request")
                    Scan(root)
                    check(Not expected.Contains(Slot), "A manual stop stays opted out while the game is still visible")
                    replacement.Kill()
                    If Not replacement.WaitForExit(5000) Then Throw New TimeoutException("Replacement probe did not exit.")
                    Scan(root, due:=True)
                    check(ProcessRenameService.FindRunningProcessIds(image).Count = 0,
                          "Closing a game after stopping its bot does not cause a relaunch")
                    expected.Add(Slot)
                    login.MissingBox.Checked = False
                    Scan(root, due:=True)
                    check(ProcessRenameService.FindRunningProcessIds(image).Count = 0,
                          "Disabling missing game recovery prevents the next reopening")
                    Dim filePath = Path.Combine(folder.FullName, "disabled.json")
                    settings.ReopenMissingAccounts = False
                    settings.Save(filePath)
                    check(Not KeyPresserSettings.Load(filePath).ReopenMissingAccounts,
                          "The missing game preference survives a settings reload")
                End Using
            End Using
        Finally
            For Each executable In {image, unseen, source}
                If Not File.Exists(executable) Then Continue For
                For Each pid In ProcessRenameService.FindRunningProcessIds(executable)
                    Using child = Process.GetProcessById(pid)
                        If Not child.HasExited Then child.Kill()
                        child.WaitForExit(5000)
                    End Using
                Next
                File.Delete(executable)
            Next
            folder.Delete(recursive:=True)
        End Try
    End Sub
End Module
