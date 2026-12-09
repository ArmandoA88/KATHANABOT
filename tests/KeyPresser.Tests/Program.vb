Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Runtime.InteropServices
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports TantraBot

Friend Module Program
    Private _failures As Integer

    <STAThread>
    Public Sub Main(args As String())
        If args.Contains("--process-name-probe") Then
            Console.WriteLine(System.Diagnostics.Process.GetCurrentProcess().ProcessName)
            Console.Out.Flush()
            Console.ReadLine()
            Return
        End If
        Application.SetHighDpiMode(HighDpiMode.SystemAware)
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        If args.Contains("--freeze-probe") OrElse (Environment.ProcessPath IsNot Nothing AndAlso
            Path.GetFileName(Environment.ProcessPath).StartsWith("NeoFreezeTest-", StringComparison.Ordinal)) Then
            FreezeChecks.RunProbe(args.Contains("--ignore-close"))
            If args.Contains("--slow-exit") Then Threading.Thread.Sleep(5000)
            Return
        End If
        If args.Contains("--freeze-monitor") Then
            FreezeChecks.Run(AddressOf Check, args.Contains("--freeze-relaunch"))
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--respawn-monitor") Then
            RespawnMonitorChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--native-expiry") Then
            DisconnectChecks.CheckExpiredDialog(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If Environment.ProcessPath IsNot Nothing AndAlso Path.GetFileName(Environment.ProcessPath).StartsWith("NeoDisconnectTest-", StringComparison.Ordinal) Then
            DisconnectChecks.RunProbe(args.Contains("--original"))
            Return
        End If
        If args.Contains("--reconnect") Then
            DisconnectChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--character-selection") Then
            CharacterSelectionChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--death-dialog") Then
            DeathDialogChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--named-game-probe") Then
            LauncherNumberChecks.RunNamedProbe()
            Return
        End If
        If args.Contains("--launcher-window-probe") Then
            If args.Contains("--defer-window") Then
                Console.WriteLine("waiting")
                Console.Out.Flush()
                If Console.ReadLine() <> "open" Then Return
            End If
            LauncherNumberChecks.RunProbe()
            Return
        End If

        Check(Marshal.SizeOf(Of NativeMethods.INPUT)() = If(IntPtr.Size = 8, 40, 28),
              "INPUT layout matches the Windows native ABI")
        RunScheduleChecks()
        AccountMonitoringChecks.Run(AddressOf Check)
        CharacterSelectionChecks.Run(AddressOf Check)
        DeathDialogChecks.Run(AddressOf Check)
        RunCtrlShiftChecks()
        RunSettingsChecks()
        PixelTriggerChecks.Run(AddressOf Check)
        PixelCoordinateChecks.Run(AddressOf Check)
        CaptureRegressionChecks.Run(AddressOf Check)
        MovingHudChecks.Run(AddressOf Check)
        RespawnChecks.Run(AddressOf Check)
        GameTabChecks.CheckCharacterStart(AddressOf Check)
        FloatingToggleChecks.Run(AddressOf Check)
        GameOverlayChecks.Run(AddressOf Check)
        LiveEditingChecks.Run(AddressOf Check)
        ProcessRenameChecks.Run(AddressOf Check)
        If args.Contains("--launcher-windows") Then LauncherNumberChecks.Run(AddressOf Check)
        If args.Contains("--game-tabs") Then GameTabChecks.Run(AddressOf Check, args.Contains("--layout"))
        ModernUiChecks.Run(AddressOf Check)
        If args.Contains("--capture") OrElse args.Contains("--background") Then PixelCaptureChecks.Run(AddressOf Check)
        If args.Contains("--background") Then BackgroundChecks.Run(AddressOf Check)
        If args.Contains("--covered-game") Then CoveredGameChecks.Run(AddressOf Check)
        If args.Contains("--layout") Then UiLayoutChecks.Run(AddressOf Check)

        If args.Contains("--receiver-only") Then
            Using receiver As New KeyReceiver("Key Presser isolated test receiver")
                Application.Run(receiver)
            End Using
        End If

        If args.Contains("--native") OrElse args.Contains("--native-manual") Then
            Using receiver As New KeyReceiver("Key Presser isolated test receiver")
                If args.Contains("--native-manual") Then
                    Dim run As New Button With {.Text = "Run isolated input checks", .Dock = DockStyle.Top, .Height = 36}
                    receiver.Controls.Add(run)
                    run.BringToFront()
                    AddHandler run.Click, Async Sub()
                                              run.Enabled = False
                                              Await RunChecksAndClose(receiver)
                                          End Sub
                Else
                    AddHandler receiver.Shown, Async Sub() Await RunChecksAndClose(receiver)
                End If
                Application.Run(receiver)
            End Using
        End If

        Console.WriteLine(If(_failures = 0, "All checks passed.", $"{_failures} check(s) failed."))
        Environment.ExitCode = If(_failures = 0, 0, 1)
    End Sub

    Private Async Function RunChecksAndClose(receiver As KeyReceiver) As Task
        Try
            Await RunNativeChecks(receiver)
        Catch ex As Exception
            Check(False, ex.ToString())
        Finally
            receiver.Close()
        End Try
    End Function

    Private Sub RunCtrlShiftChecks()
        Dim shortcut As New CtrlShiftShortcut
        Using receiver As New Form()
            Check(shortcut.SetTarget(receiver.Handle), "Windows registers the background Ctrl+Shift receiver")
            Check(shortcut.SetTarget(IntPtr.Zero), "Windows unregisters the Ctrl+Shift receiver")
        End Using
        For Each pair In {New Keys() {Keys.LControlKey, Keys.RShiftKey}, New Keys() {Keys.LShiftKey, Keys.RControlKey}}
            Dim first = pair(0), second = pair(1)
            Check(Not shortcut.HandleKey(first, True), "First modifier waits for a chord")
            Check(Not shortcut.HandleKey(second, True), "Ctrl+Shift waits for release")
            Check(Not shortcut.HandleKey(second, True), "Held Ctrl+Shift ignores repeat")
            Check(Not shortcut.HandleKey(first, False), "Partial release waits for the second modifier")
            Check(shortcut.HandleKey(second, False), "Releasing Ctrl+Shift toggles once in either order")
            Check(Not shortcut.HandleKey(second, False), "Extra release cannot repeat the toggle")
        Next
        shortcut.HandleKey(Keys.LControlKey, True)
        shortcut.HandleKey(Keys.LShiftKey, True)
        shortcut.HandleKey(Keys.Escape, True)
        shortcut.HandleKey(Keys.Escape, False)
        shortcut.HandleKey(Keys.LShiftKey, False)
        Check(Not shortcut.HandleKey(Keys.LControlKey, False), "Ctrl+Shift+Esc leaves the bot state alone")
        shortcut.HandleKey(Keys.LControlKey, True)
        Check(Not shortcut.HandleKey(Keys.LControlKey, False), "Ctrl alone does not toggle")
    End Sub

    Private Sub RunScheduleChecks()
        Dim rules = {
            New KeyPresserRule With {.Key = "1", .Enabled = True, .IntervalSeconds = 1D},
            New KeyPresserRule With {.Key = "E", .Enabled = True, .IntervalSeconds = 2D},
            New KeyPresserRule With {.Key = "F", .Enabled = False, .IntervalSeconds = 0.1D}
        }
        Dim schedule As New KeyPressSchedule(rules, 100)
        Check(schedule.NextDueKey(1099) Is Nothing, "Initial interval elapses before first press")
        Check(schedule.NextDueKey(1100) = "1", "First key is due at its selected interval")
        schedule.RecordPress("1", 1100)
        Check(schedule.NextDueKey(2099) Is Nothing, "Disabled key never becomes due")
        Check(schedule.NextDueKey(2100) = "1", "Equal due times retain configured key order")
        schedule.RecordPress("1", 2100)
        Check(schedule.NextDueKey(2100) = "E", "Each key has an independent interval")
        schedule.RecordPress("E", 2100)
        Check(schedule.NextDueKey(2100) Is Nothing, "Recording a key press clears its current due occurrence")

        Check(schedule.NextDueKey(100000) = "1", "Late scheduling returns the oldest due key")
        schedule.RecordPress("1", 100000)
        Check(schedule.NextDueKey(100000) = "E", "Late scheduling does not replay missed presses for the same key")
        schedule.RecordPress("E", 100000)
        Check(schedule.NextDueKey(100999) Is Nothing, "A delayed press schedules its next interval from actual delivery")
        Check(schedule.NextDueKey(101000) = "1", "Cadence resumes after a delayed press")

        schedule.Reset(200000)
        Check(schedule.NextDueKey(200999) Is Nothing, "Focus regain resets timers without a catch-up burst")
        Check(schedule.NextDueKey(201000) = "1", "Focus regain waits one full interval")
        Dim minimum As New KeyPressSchedule({New KeyPresserRule With {.Key = "R", .Enabled = True, .IntervalSeconds = 0.1D}}, 0)
        Check(minimum.NextDueKey(99) Is Nothing AndAlso minimum.NextDueKey(100) = "R", "Fractional seconds convert to milliseconds")
        CheckThrows(Of ArgumentException)(Sub() NewSchedule("A", 1D), "Unsupported scheduled keys are rejected")
        CheckThrows(Of ArgumentException)(Sub() NewSchedule("1", 0D), "Zero intervals are rejected")
        CheckThrows(Of ArgumentException)(Sub() NewSchedule("1", 86401D), "Excessive intervals are rejected")
    End Sub

    Private Sub NewSchedule(key As String, interval As Decimal)
        Dim unused As New KeyPressSchedule({New KeyPresserRule With {.Key = key, .Enabled = True, .IntervalSeconds = interval}}, 0)
    End Sub

    Private Sub RunSettingsChecks()
        Dim defaults As New KeyPresserSettings
        Check(defaults.Rules.Select(Function(rule) rule.Key).SequenceEqual({"1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "E", "R", "F"}),
              "Defaults contain all thirteen requested keys in order")
        Check(defaults.Rules.All(Function(rule) Not rule.Enabled), "New settings never enable input automatically")
        Check(defaults.BackgroundMode, "Background delivery is the default for new settings")
        Check(defaults.NumberLauncherWindows, "Launcher numbering defaults on for new settings")

        Dim settings As New KeyPresserSettings With {
            .TargetProcessName = "isolated-test",
            .TargetWindowTitle = "Receiver",
            .BackgroundMode = False,
            .NumberLauncherWindows = False,
            .Rules = New List(Of KeyPresserRule) From {
                Nothing,
                New KeyPresserRule With {.Key = "E", .Enabled = True, .IntervalSeconds = 2.5D},
                New KeyPresserRule With {.Key = "1", .Enabled = True, .IntervalSeconds = 0D},
                New KeyPresserRule With {.Key = "A", .Enabled = True, .IntervalSeconds = 1D}
            }
        }
        settings.Normalize()
        Check(settings.Rules.Count = 13 AndAlso settings.Rules.Select(Function(rule) rule.Key).Distinct().Count() = 13,
              "Malformed saved collections normalize to exactly the supported keys")
        Check(settings.Rules.Single(Function(rule) rule.Key = "E").IntervalSeconds = 2.5D,
              "Normalization preserves valid selected intervals")
        Check(settings.Rules.Single(Function(rule) rule.Key = "1").IntervalSeconds = 3D,
              "Invalid saved intervals return to a valid default")

        Dim testDirectory = Path.Combine(Path.GetTempPath(), "KeyPresser.Tests-" & Guid.NewGuid().ToString("N"))
        Dim filePath = Path.Combine(testDirectory, "settings.json")
        Try
            Check(KeyPresserSettings.Load(filePath).Rules.Count = 13, "Missing settings load defaults")
            settings.Save(filePath)
            Dim loaded = KeyPresserSettings.Load(filePath)
            Check(loaded.TargetProcessName = settings.TargetProcessName AndAlso loaded.TargetWindowTitle = settings.TargetWindowTitle,
                  "Settings round-trip the selected target")
            Check(Not loaded.BackgroundMode, "Settings preserve an explicitly selected foreground mode")
            Check(Not loaded.NumberLauncherWindows, "Turning launcher numbering off survives a restart")
            loaded.BackgroundMode = True
            loaded.Save(filePath)
            Check(KeyPresserSettings.Load(filePath).BackgroundMode, "Settings preserve an explicitly selected background mode")
            Dim selectedRule = loaded.Rules.Single(Function(rule) rule.Key = "E")
            Check(selectedRule.Enabled AndAlso selectedRule.IntervalSeconds = 2.5D, "Settings round-trip enabled keys and decimal seconds")
            Check(Not File.Exists(filePath & ".tmp"), "Saving replaces the settings file and leaves no temporary file")
            File.WriteAllText(filePath, "null")
            Check(KeyPresserSettings.Load(filePath).Rules.Count = 13, "Null JSON loads defaults")
            File.WriteAllText(filePath, "{""TargetProcessName"":""old-version"",""Rules"":[]}")
            Check(KeyPresserSettings.Load(filePath).BackgroundMode, "Older settings without delivery mode default to background")
            Check(KeyPresserSettings.Load(filePath).NumberLauncherWindows, "Existing settings begin with launcher numbering enabled")
            File.WriteAllText(filePath, "{")
            CheckThrows(Of System.Text.Json.JsonException)(Sub() KeyPresserSettings.Load(filePath), "Malformed JSON is reported for the UI to recover")
        Finally
            If File.Exists(filePath) Then File.Delete(filePath)
            If File.Exists(filePath & ".tmp") Then File.Delete(filePath & ".tmp")
            If Directory.Exists(testDirectory) Then Directory.Delete(testDirectory)
        End Try
    End Sub

    Private Sub CheckThrows(Of T As Exception)(action As Action, label As String)
        Try
            action()
            Check(False, label)
        Catch ex As T
            Check(True, label)
        End Try
    End Sub

    Private Async Function RunNativeChecks(receiver As KeyReceiver) As Task
        receiver.Activate()
        receiver.InputBox.Focus()
        NativeMethods.SetForegroundWindow(receiver.Handle)
        Await Task.Delay(200)

        Dim pid As Integer = Environment.ProcessId
        Check(KeyPresserInput.IsTargetForeground(receiver.Handle, pid), "Receiver is the selected foreground window")
        If Not KeyPresserInput.IsTargetForeground(receiver.Handle, pid) Then
            Throw New InvalidOperationException("Could not focus the isolated receiver; no input was sent.")
        End If
        If KeyPresserInput.IsModifierPressed() Then
            Throw New InvalidOperationException("Release physical modifiers before running native input checks; no input was sent.")
        End If

        Dim configuredKeys As String() = {"1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "E", "R", "F"}
        For Each key As String In configuredKeys
            Dim message As String = Nothing
            Check(KeyPresserInput.TryPress(receiver.Handle, pid, key, message), $"SendInput accepts {key}: {message}")
            Await Task.Delay(40)
        Next

        Dim expected As Keys() = {Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7,
                                 Keys.D8, Keys.D9, Keys.D0, Keys.E, Keys.R, Keys.F}
        Check(receiver.DownEvents.SequenceEqual(expected), "Receiver gets exactly one key-down for each configured key in order")
        Check(receiver.UpEvents.SequenceEqual(expected), "Receiver gets exactly one key-up for each configured key in order")
        Check(receiver.InputBox.Text.ToLowerInvariant() = "1234567890erf", "Receiver text confirms number-row and letter input")

        Dim errorMessage As String = Nothing
        Try
            Check(SendTestKey(receiver, Keys.ShiftKey, False), "Test modifier key-down succeeds")
            Await Task.Delay(50)
            Check(KeyPresserInput.IsModifierPressed(), "Held Shift is detected")
            Check(Not KeyPresserInput.TryPress(receiver.Handle, pid, "1", errorMessage), "Scheduled input waits while Shift is held")
        Finally
            Check(SendTestKey(receiver, Keys.ShiftKey, True), "Test modifier key-up succeeds")
        End Try
        Await Task.Delay(50)
        Check(Not KeyPresserInput.IsModifierPressed(), "Test modifier is released")

        Try
            Check(SendTestKey(receiver, Keys.E, False), "Test held-key key-down succeeds")
            Await Task.Delay(50)
            Check(Not KeyPresserInput.TryPress(receiver.Handle, pid, "E", errorMessage), "Scheduled input waits while the same key is held")
        Finally
            Check(SendTestKey(receiver, Keys.E, True), "Test held-key key-up succeeds")
        End Try
        Await Task.Delay(50)

        Dim countBefore As Integer = receiver.DownEvents.Count
        Check(Not KeyPresserInput.TryPress(receiver.Handle, pid + 1, "1", errorMessage), "Mismatched process ID is rejected")
        Check(Not KeyPresserInput.TryPress(receiver.Handle, pid, "A", errorMessage), "Unsupported key is rejected")
        Check(Not KeyPresserInput.TryPress(IntPtr.Zero, pid, "1", errorMessage), "Missing target is rejected")
        Await Task.Delay(50)
        Check(receiver.DownEvents.Count = countBefore, "Rejected requests inject no input")

        Using other As New KeyReceiver("Key Presser foreground guard receiver")
            other.Show()
            other.Activate()
            other.InputBox.Focus()
            NativeMethods.SetForegroundWindow(other.Handle)
            Await Task.Delay(150)
            Check(KeyPresserInput.IsTargetForeground(other.Handle, pid), "Second receiver has foreground focus")
            Check(Not KeyPresserInput.IsTargetForeground(receiver.Handle, pid), "Background target is detected")
            Check(Not KeyPresserInput.TryPress(receiver.Handle, pid, "1", errorMessage), "Background target receives no SendInput")
            Await Task.Delay(50)
            Check(other.DownEvents.Count = 0 AndAlso receiver.DownEvents.Count = countBefore,
                  "Foreground guard prevents keys reaching either receiver")
            Dim closedHandle As IntPtr = other.Handle
            other.Close()
            Check(Not KeyPresserInput.TryPress(closedHandle, pid, "1", errorMessage), "Closed target is rejected")
        End Using
        receiver.WindowState = FormWindowState.Minimized
        Await Task.Delay(50)
        Check(Not KeyPresserInput.IsTargetForeground(receiver.Handle, pid), "Minimized target is never ready")
        Check(Not KeyPresserInput.TryPress(receiver.Handle, pid, "1", errorMessage), "Minimized target receives no SendInput")
    End Function

    Private Function SendTestKey(receiver As KeyReceiver, key As Keys, release As Boolean) As Boolean
        If Not release AndAlso Not KeyPresserInput.IsTargetForeground(receiver.Handle, Environment.ProcessId) Then
            Return False
        End If
        Dim input As New NativeMethods.INPUT With {
            .type = NativeMethods.INPUT_KEYBOARD,
            .ki = New NativeMethods.KEYBDINPUT With {
                .wVk = CUShort(key),
                .dwFlags = If(release, NativeMethods.KEYEVENTF_KEYUP, 0UI)
            }
        }
        Return NativeMethods.SendInput(1UI, input, Marshal.SizeOf(Of NativeMethods.INPUT)()) = 1UI
    End Function

    Private Sub Check(condition As Boolean, label As String)
        Console.WriteLine($"{If(condition, "PASS", "FAIL")}: {label}")
        If Not condition Then _failures += 1
    End Sub

    Private NotInheritable Class KeyReceiver
        Inherits Form

        Public ReadOnly InputBox As New TextBox With {.Dock = DockStyle.Fill, .Multiline = True}
        Public ReadOnly DownEvents As New List(Of Keys)
        Public ReadOnly UpEvents As New List(Of Keys)

        Public Sub New(caption As String)
            Text = caption
            Width = 600
            Height = 200
            KeyPreview = True
            Controls.Add(InputBox)
            AddHandler KeyDown, Sub(sender, e) DownEvents.Add(e.KeyCode)
            AddHandler KeyUp, Sub(sender, e) UpEvents.Add(e.KeyCode)
        End Sub
    End Class
End Module
