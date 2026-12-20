Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Threading
Imports System.Windows.Forms
Imports TantraBot
Imports Signal = TantraBot.FreezeMonitor.ProbeResult

Friend Module FreezeChecks
    Private Const FreezeMessage As Integer = &H800A
    Private Const TestSlot As Long = 76003

    Private Class FixtureWindow
        Inherits Form
        Public IgnoreClose As Boolean
        Public TaskbarButton As Boolean

        Protected Overrides ReadOnly Property CreateParams As CreateParams
            Get
                Dim style = MyBase.CreateParams
                If TaskbarButton Then Return style
                ' An unowned top-level tool window remains discoverable as the process main HWND.
                style.ExStyle = (style.ExStyle And Not &H40000) Or &H80 Or &H8000000
                Return style
            End Get
        End Property

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = FreezeMessage Then
                Console.WriteLine("frozen")
                Console.Out.Flush()
                Console.ReadLine()
                Return
            End If
            If m.Msg = &H10 AndAlso IgnoreClose Then Return
            MyBase.WndProc(m)
        End Sub
    End Class

    Friend Sub RunProbe(ignoreClose As Boolean, Optional taskbar As Boolean = False)
        Using window As New FixtureWindow With {.TaskbarButton = taskbar, .Text = TestSlot.ToString(), .IgnoreClose = ignoreClose,
            .StartPosition = FormStartPosition.Manual, .Location = New Point(-22000, -22000)}
            AddHandler window.Shown, Sub()
                                         Console.WriteLine(window.Handle.ToInt64())
                                         Console.Out.Flush()
                                     End Sub
            Application.Run(window)
        End Using
    End Sub

    Friend Class Fixture
        Implements IDisposable
        Public ReadOnly Child As Process
        Public ReadOnly Window As LauncherWindowNumbering.NumberedLauncher

        Public Sub New(Optional ignoreClose As Boolean = False, Optional executable As String = Nothing, Optional slowExit As Boolean = False,
                       Optional taskbar As Boolean = False)
            Dim file = If(executable, Path.Combine(AppContext.BaseDirectory, "KeyPresser.Tests.exe"))
            Dim arguments = "--freeze-probe" & If(ignoreClose, " --ignore-close", "") & If(slowExit, " --slow-exit", "")
            If taskbar Then arguments &= " --taskbar-probe"
            Dim info As New ProcessStartInfo(file, arguments) With {
                .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardInput = True, .RedirectStandardOutput = True}
            Child = Process.Start(info)
            Try
                Dim hwnd As New IntPtr(Long.Parse(ReadMarker()))
                Window = New LauncherWindowNumbering.NumberedLauncher With {.Number = TestSlot, .Pid = Child.Id, .Handle = hwnd,
                    .Started = Child.StartTime.ToUniversalTime().Ticks, .ProcessName = Child.ProcessName, .LaunchedPath = file}
                If Not KeyPresserInput.IsValidTarget(hwnd, Child.Id) Then Throw New IOException("Invalid test window")
            Catch
                Dispose()
                Throw
            End Try
        End Sub

        Private Function ReadMarker() As String
            Return Child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult()
        End Function

        Public Sub Freeze()
            If Not NativeMethods.PostMessage(Window.Handle, FreezeMessage, IntPtr.Zero, IntPtr.Zero) OrElse ReadMarker() <> "frozen" Then
                Throw New IOException("Test window did not pause its message loop.")
            End If
        End Sub

        Public Sub ResumePump()
            Child.StandardInput.WriteLine("resume")
            Child.StandardInput.Flush()
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Try
                If Not Child.HasExited Then
                    Child.Kill()
                    Child.WaitForExit(5000)
                End If
            Finally
                Child.Dispose()
            End Try
        End Sub
    End Class

    Friend Sub CheckForceClose(check As Action(Of Boolean, String))
        Using target As New Fixture(ignoreClose:=True), other As New Fixture()
            Dim window = target.Window
            Dim executable = window.LaunchedPath
            Dim differentFolder = Path.Combine(AppContext.BaseDirectory, "other", Path.GetFileName(executable))
            check(Not DisconnectRecovery.ForceCloseGame(window, differentFolder) AndAlso Not target.Child.HasExited,
                  "Force close rejects an executable with the same filename in a different folder")

            Dim stale As New LauncherWindowNumbering.NumberedLauncher With {
                .Number = window.Number, .ProcessName = window.ProcessName, .LaunchedPath = executable,
                .Pid = window.Pid, .Handle = window.Handle, .Started = window.Started + 1L}
            check(Not DisconnectRecovery.ForceCloseGame(stale, executable) AndAlso Not target.Child.HasExited,
                  "Force close rejects a reused PID with a different creation time")
            stale.Started = window.Started
            stale.Handle = other.Window.Handle
            check(Not DisconnectRecovery.ForceCloseGame(stale, executable) AndAlso
                  Not target.Child.HasExited AndAlso Not other.Child.HasExited,
                  "Force close rejects an HWND owned by another instance of the same executable")

            check(DisconnectRecovery.ForceCloseGame(window, executable) AndAlso target.Child.WaitForExit(5000) AndAlso
                  Not other.Child.HasExited, "Force close ends only the confirmed game even when it ignores WM_CLOSE")
            check(Not DisconnectRecovery.ForceCloseGame(window, executable) AndAlso Not other.Child.HasExited,
                  "A stale request for an exited game cannot close another instance")
        End Using
    End Sub

    Friend Sub CheckTaskbar(check As Action(Of Boolean, String))
        Dim dir = Directory.CreateTempSubdirectory("NeoBot-alert-")
        Try
            Using target As New Fixture(taskbar:=True), other As New Fixture(taskbar:=True), root As New SimpleKeyPresserForm()
                other.Window.Number += 1
                Const members = BindingFlags.Instance Or BindingFlags.NonPublic
                Dim t = root.GetType()
                t.GetField("_settingsPath", members).SetValue(root, Path.Combine(dir.FullName, "settings.json"))
                t.GetMethod("InitializeGameTabs", members).Invoke(root, Nothing)
                Dim windows As New List(Of LauncherWindowNumbering.NumberedLauncher) From {target.Window, other.Window}
                t.GetMethod("SyncGameTabs", members).Invoke(root, {windows})
                Dim tabs = DirectCast(t.GetField("_gameTabs", members).GetValue(root), TabControl)
                Dim game = DirectCast(tabs.TabPages(1).Tag, SimpleKeyPresserForm)
                Dim neighbor = DirectCast(tabs.TabPages(2).Tag, SimpleKeyPresserForm)
                tabs.SelectedIndex = 2
                Dim flashing As Func(Of SimpleKeyPresserForm, IntPtr) =
                    Function(tab) DirectCast(t.GetField("_flashTarget", members).GetValue(tab), ValueTuple(Of IntPtr, Integer)).Item1
                Dim before = NativeMethods.GetForegroundWindow()
                game.ReportCharacterDeath()
                check(flashing(game) = target.Window.Handle AndAlso flashing(root) = IntPtr.Zero AndAlso flashing(neighbor) = IntPtr.Zero AndAlso
                      NativeMethods.GetForegroundWindow() = before, "Death flashes only the bound external game while another tab is selected")
                Dim disconnect = t.GetMethod("SetDisconnectAlert", members)
                disconnect.Invoke(game, {True})
                game.ReportReturnCompleted()
                check(flashing(game) = target.Window.Handle, "Clearing a death preserves an overlapping disconnect flash")
                disconnect.Invoke(game, {False})
                check(flashing(game) = IntPtr.Zero, "Resolving the last alert stops the game's flash")
                game.ReportCharacterDeath()
                game.ReportReturnCompleted()
                check(flashing(game) = IntPtr.Zero, "Farm arrival stops a new death flash")
                Dim hung = t.GetMethod("SetGameUnresponsive", members)
                hung.Invoke(neighbor, {True})
                check(flashing(neighbor) = other.Window.Handle AndAlso flashing(game) = IntPtr.Zero, "A frozen client targets its own taskbar button")
                hung.Invoke(neighbor, {False})
                check(flashing(neighbor) = IntPtr.Zero, "A responsive client clears its freeze alert")
                Using crashed As New DisconnectRecovery(target.Window), normal As New DisconnectRecovery(other.Window)
                    target.Child.Kill()
                    target.Child.WaitForExit(5000)
                    other.Child.CloseMainWindow()
                    other.Child.WaitForExit(5000)
                    check(crashed.ExitedUnexpectedly() AndAlso other.Child.HasExited AndAlso Not normal.ExitedUnexpectedly(),
                          "A nonzero exit triggers the fallback while a normal close stays quiet")
                    game.ReportCharacterDeath()
                    check(flashing(game) = IntPtr.Zero, "A closed game cannot redirect flashing to NeoBot or a replacement")
                End Using
            End Using
        Finally
            dir.Delete(True)
        End Try
    End Sub

    Private Sub CheckDuration(window As LauncherWindowNumbering.NumberedLauncher, check As Action(Of Boolean, String))
        Dim monitor As New FreezeMonitor(window)
        Dim premature As Boolean
        For elapsed = 0 To 60000 Step 2000
            If monitor.Observe(FreezeMonitor.ProbeResult.TimedOut, 100000L + elapsed) Then premature = True
        Next
        check(Not premature AndAlso monitor.Observe(FreezeMonitor.ProbeResult.TimedOut, 162000),
              "Continuous timeouts trigger only after more than one minute")
        check(Not monitor.Observe(FreezeMonitor.ProbeResult.TimedOut, 164000), "Repeated timeouts trigger a single close per freeze")

        For Each interruption In {FreezeMonitor.ProbeResult.Responsive, FreezeMonitor.ProbeResult.Unknown}
            monitor.Reset()
            For elapsed = 0 To 58000 Step 2000
                monitor.Observe(FreezeMonitor.ProbeResult.TimedOut, 200000L + elapsed)
            Next
            monitor.Observe(interruption, 260000)
            check(Not monitor.Observe(FreezeMonitor.ProbeResult.TimedOut, 262000), interruption.ToString() & " clears the previous freeze interval")
        Next
        monitor.Reset()
        monitor.Observe(FreezeMonitor.ProbeResult.TimedOut, 300000)
        check(Not monitor.Observe(FreezeMonitor.ProbeResult.TimedOut, 400000), "A long break in sampling cannot prove a continuous hang")
    End Sub

    Private Sub CheckWindowsHang(window As LauncherWindowNumbering.NumberedLauncher, check As Action(Of Boolean, String))
        Dim monitor As New FreezeMonitor(window)
        Dim responsiveHang = FreezeMonitor.Classify(True, 0, True)
        Dim unreportedHang = FreezeMonitor.Classify(False, 0, True)
        Dim both = FreezeMonitor.Classify(False, 1460, True)
        Dim denied = FreezeMonitor.Classify(False, 5, True)
        check(denied = Signal.Unknown AndAlso FreezeMonitor.Classify(False, 0, False) = Signal.Unknown AndAlso
              FreezeMonitor.Classify(False, 1400, True) = Signal.Unknown,
              "Access errors, invalid handles and failed sends without positive hang evidence are inconclusive")

        Dim premature As Boolean
        For elapsed = 0 To 60000 Step 2000
            If monitor.Observe(If(elapsed Mod 4000 = 0, responsiveHang, unreportedHang), elapsed) Then premature = True
        Next
        check(Not premature AndAlso monitor.Observe(both, 62000) AndAlso monitor.Trigger = Signal.WindowsHung AndAlso
              Not monitor.Observe(responsiveHang, 64000),
              "A continuous Windows hang qualifies once after a minute even if WM_NULL succeeds or gives no status")
        check(FreezeMonitor.Confirms(both, monitor.Trigger) AndAlso Not FreezeMonitor.Confirms(Signal.TimedOut, monitor.Trigger) AndAlso
              Not FreezeMonitor.Confirms(responsiveHang, Signal.TimedOut) AndAlso Not FreezeMonitor.Confirms(denied, monitor.Trigger) AndAlso
              Not FreezeMonitor.Confirms(both, Signal.Unknown),
              "A different or unknown signal cannot authorize close or escalation")

        monitor.Reset()
        Dim mixed As Boolean
        For elapsed = 0 To 96000 Step 2000
            If monitor.Observe(If(elapsed < 48000, Signal.TimedOut, responsiveHang), elapsed) Then mixed = True
        Next
        check(Not mixed, "Windows hangs cannot borrow time from an earlier WM_NULL timeout streak")
        For Each interruption In {Signal.Responsive, denied, Signal.TimedOut}
            monitor.Reset()
            For elapsed = 0 To 58000 Step 2000
                monitor.Observe(unreportedHang, elapsed)
            Next
            monitor.Observe(interruption, 60000)
            check(Not monitor.Observe(responsiveHang, 62000), interruption.ToString() & " breaks Windows hang continuity")
        Next
        monitor.Reset()
        monitor.Observe(responsiveHang, 0)
        check(Not monitor.Observe(responsiveHang, 62000), "A sampling gap cannot prove a continuous Windows hang")
    End Sub

    Private Sub CheckDisconnectExit(check As Action(Of Boolean, String))
        Using target As New Fixture(), recovery As New DisconnectRecovery(target.Window)
            Const members = BindingFlags.Instance Or BindingFlags.NonPublic
            Dim monitor = DirectCast(GetType(DisconnectRecovery).GetField("_freeze", members).GetValue(recovery), FreezeMonitor)
            For elapsed = 0 To 60000 Step 2000
                monitor.Observe(Signal.WindowsHung, elapsed)
            Next
            GetType(DisconnectRecovery).GetField("_clickedAt", members).SetValue(recovery, Environment.TickCount64 - 31000L)
            Dim file = target.Window.LaunchedPath
            check(recovery.PollFreeze(file, CancellationToken.None) = DisconnectRecovery.FreezeState.Monitoring AndAlso
                  Not monitor.Observe(Signal.WindowsHung, 62000),
                  "A disconnect click starts a fresh interval for an exit hang")
            recovery.BeginFrozenClose(file, CancellationToken.None, Signal.WindowsHung)
            check(SpinWait.SpinUntil(Function() recovery.PollFreeze(file, CancellationToken.None) = DisconnectRecovery.FreezeState.Recovered, 4000) AndAlso
                  Not target.Child.HasExited AndAlso Not recovery.ReadyToLaunch,
                  "A living post-disconnect client is rechecked and a responsive exit is spared")
            target.Child.CloseMainWindow()
            check(target.Child.WaitForExit(5000) AndAlso recovery.ReadyToLaunch AndAlso
                  recovery.PollFreeze(file, CancellationToken.None) = DisconnectRecovery.FreezeState.Monitoring AndAlso Not recovery.FreezePending,
                  "An ordinary post-disconnect exit belongs to reconnect alone")
        End Using
    End Sub

    Private Sub CheckCloseGrace(check As Action(Of Boolean, String))
        Using target As New Fixture(ignoreClose:=True), monitor As New DisconnectRecovery(target.Window), cancel As New CancellationTokenSource()
            target.Freeze()
            Dim wrongImage = Path.Combine(AppContext.BaseDirectory, "different-test-image.exe")
            monitor.BeginFrozenClose(wrongImage, CancellationToken.None)
            check(Not monitor.FreezePending AndAlso Not target.Child.HasExited, "A contradictory executable identity rejects the close request")
            monitor.BeginFrozenClose(target.Window.LaunchedPath, cancel.Token)
            check(Not monitor.ReadyToLaunch, "A frozen but still running process cannot release its replacement")
            Thread.Sleep(900)
            cancel.Cancel()
            monitor.ResetFreeze()
            Thread.Sleep(3700)
            check(Not target.Child.HasExited AndAlso Not monitor.ReadyToLaunch, "Cancel during the grace period preserves the original process")

            monitor.BeginFrozenClose(target.Window.LaunchedPath, CancellationToken.None)
            Thread.Sleep(900)
            target.ResumePump()
            Dim status As DisconnectRecovery.FreezeState
            Dim recovered = SpinWait.SpinUntil(Function()
                status = monitor.PollFreeze(target.Window.LaunchedPath, CancellationToken.None)
                Return status = DisconnectRecovery.FreezeState.Recovered OrElse target.Child.HasExited
            End Function, 7000)
            check(recovered AndAlso Not target.Child.HasExited AndAlso Not monitor.ReadyToLaunch,
                  "A recovering process that declines WM_CLOSE is spared by the final probe")
        End Using
        Using target As New Fixture(slowExit:=True), monitor As New DisconnectRecovery(target.Window)
            target.Freeze()
            monitor.BeginFrozenClose(target.Window.LaunchedPath, CancellationToken.None)
            Thread.Sleep(1100)
            target.ResumePump()
            Thread.Sleep(3200)
            check(Not KeyPresserInput.IsValidTarget(target.Window.Handle, target.Child.Id) AndAlso Not target.Child.HasExited AndAlso
                  monitor.FreezePending AndAlso Not monitor.ReadyToLaunch, "A closing process keeps its slot after its HWND is destroyed")
            check(target.Child.WaitForExit(8000) AndAlso target.Child.ExitCode = 0,
                  "A slow normal exit completes without forced termination")
            check(SpinWait.SpinUntil(Function() monitor.ReadyToLaunch, 4500),
                  "A normal close releases the slot after the original process finishes exiting")
        End Using
    End Sub

    ' Exercise the production form's normal scan, close, reserve, and reopen sequence.
    ' Only this run's uniquely named source and account copy are in its process filter.
    Private Sub CheckRelaunch(check As Action(Of Boolean, String))
        Dim host = Path.Combine(AppContext.BaseDirectory, "KeyPresser.Tests.exe")
        Dim name = "NeoFreezeTest-" & Guid.NewGuid().ToString("N")
        Dim source = ProcessRenameService.PrepareExecutable(host, name & "-source", ExecutableRenameMode.CreateCopy)
        Dim file = ProcessRenameService.PrepareExecutable(source, name, ExecutableRenameMode.CreateCopy)
        Dim dir = Directory.CreateTempSubdirectory("NeoBot-freeze-")
        Try
            Using target As New Fixture(executable:=file), other As New Fixture(), root As New SimpleKeyPresserForm()
                Const members = BindingFlags.Instance Or BindingFlags.NonPublic
                Dim t = root.GetType()
                t.GetField("_settingsPath", members).SetValue(root, Path.Combine(dir.FullName, "settings.json"))
                t.GetMethod("InitializeGameTabs", members).Invoke(root, Nothing)
                Dim settings As New KeyPresserSettings With {.LoginLauncherPath = source, .NumberLauncherWindows = False,
                    .ReopenDisconnectedAccounts = False, .AcceptPartyInvitations = False, .ReopenFrozenAccounts = True}
                settings.LauncherAccounts(TestSlot) = New LauncherAccount With {.Username = "demo", .Password = "demo"}.Protect()
                settings.LauncherProcessNames(TestSlot) = name
                t.GetField("_settings", members).SetValue(root, settings)
                DirectCast(t.GetField("_numberLaunchers", members).GetValue(root), CheckBox).Checked = False
                DirectCast(t.GetField("_launcherLogin", members).GetValue(root), LauncherLoginControl).LoadAccounts(settings)
                t.GetField("_watchStarted", members).SetValue(root, Date.UtcNow.Ticks)
                t.GetField("_launcherWatch", members).SetValue(root, New CancellationTokenSource())
                Dim scan = t.GetMethod("ScanLaunchersAsync", members)
                Dim recoveries = DirectCast(t.GetField("_recoveries", members).GetValue(root), Dictionary(Of Long, DisconnectRecovery))
                RunScan(root, scan)
                If recoveries.Count <> 1 OrElse Not recoveries.ContainsKey(TestSlot) Then Throw New IOException("Unexpected freeze test scanner scope.")
                target.Freeze()
                Dim elapsed = Stopwatch.StartNew()
                Dim premature As Boolean, pending As Boolean, replaced As Boolean
                Do
                    RunScan(root, scan)
                    Dim monitor = recoveries.GetValueOrDefault(TestSlot)
                    pending = pending OrElse If(monitor?.FreezePending, False)
                    If elapsed.ElapsedMilliseconds <= 60000 AndAlso (pending OrElse target.Child.HasExited) Then premature = True
                    For Each candidate In Process.GetProcessesByName(name)
                        Using candidate
                            If candidate.Id = target.Child.Id Then Continue For
                            If Not target.Child.HasExited OrElse target.Child.ExitTime > candidate.StartTime Then premature = True
                            If candidate.MainWindowTitle = TestSlot.ToString() Then replaced = True
                        End Using
                    Next
                    If replaced Then Exit Do
                    Thread.Sleep(250)
                Loop While elapsed.ElapsedMilliseconds < 90000
                check(Not premature AndAlso pending AndAlso target.Child.HasExited, "A sustained real freeze closes its game only after the full minute")
                check(replaced AndAlso Not premature, "The workspace waits for exit, then reopens the saved account in its original numbered slot")
                check(FreezeMonitor.Probe(other.Window) = FreezeMonitor.ProbeResult.Responsive, "The unrelated test process remains responsive")
            End Using
        Finally
            For Each instance In Process.GetProcessesByName(name)
                Using instance
                    instance.Kill()
                    instance.WaitForExit(5000)
                End Using
            Next
            IO.File.Delete(file)
            IO.File.Delete(source)
            dir.Delete(True)
        End Try
    End Sub

    Private Sub RunScan(root As SimpleKeyPresserForm, scan As MethodInfo)
        Dim work = DirectCast(scan.Invoke(root, Nothing), Task)
        Dim finished = SpinWait.SpinUntil(Function()
            Application.DoEvents()
            Return work.IsCompleted
        End Function, 12000)
        If Not finished Then Throw New TimeoutException("Numbered-window scan did not finish.")
        work.GetAwaiter().GetResult()
    End Sub

    Friend Sub Run(check As Action(Of Boolean, String), includeRelaunch As Boolean)
        Using target As New Fixture(), other As New Fixture()
            CheckDuration(target.Window, check)
            CheckWindowsHang(target.Window, check)
            check(FreezeMonitor.Probe(target.Window) = FreezeMonitor.ProbeResult.Responsive,
                  "A static game window with a responsive message loop is healthy")
            target.Freeze()
            check(FreezeMonitor.Probe(target.Window).HasFlag(Signal.TimedOut) AndAlso
                  FreezeMonitor.Probe(other.Window) = FreezeMonitor.ProbeResult.Responsive,
                  "A stalled test window times out independently of the other instance")
            check(LauncherWindowNumbering.ResolveGameHandle(IntPtr.Zero, target.Window.Handle, target.Window.Pid) = target.Window.Handle AndAlso
                  LauncherWindowNumbering.ResolveGameHandle(IntPtr.Zero, target.Window.Handle, other.Window.Pid) = IntPtr.Zero,
                  "A missing main-window report retains only the known HWND belonging to that process")
            Dim stale As New LauncherWindowNumbering.NumberedLauncher With {.Pid = target.Window.Pid,
                .Handle = target.Window.Handle, .Started = target.Window.Started - 1}
            check(FreezeMonitor.Probe(stale) = FreezeMonitor.ProbeResult.Unknown, "A stale process identity cannot accumulate freeze timeouts")
            target.ResumePump()
            check(SpinWait.SpinUntil(Function() FreezeMonitor.Probe(target.Window) = FreezeMonitor.ProbeResult.Responsive, 3000),
                  "The same HWND is responsive again after its message loop resumes")
        End Using
        CheckDisconnectExit(check)
        CheckCloseGrace(check)
        If includeRelaunch Then CheckRelaunch(check)
    End Sub
End Module
