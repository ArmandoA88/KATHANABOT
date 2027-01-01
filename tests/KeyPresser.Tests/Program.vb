Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Runtime.InteropServices
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports TantraBot

Friend Module Program
    Private _failures As Integer

    ' Keep one WinForms message loop alive across consecutive scanner awaits.
    ' Standalone DoEvents calls can uninstall the UI synchronization context.
    Private Sub RunWithMessageLoop(run As Action)
        Using context As New ApplicationContext()
            Dim failure As Exception = Nothing
            Dim start As EventHandler = Nothing
            start = Sub()
                        RemoveHandler Application.Idle, start
                        Try
                            run()
                        Catch ex As Exception
                            failure = ex
                        Finally
                            context.ExitThread()
                        End Try
                    End Sub
            AddHandler Application.Idle, start
            Application.Run(context)
            If failure IsNot Nothing Then System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw()
        End Using
    End Sub

    <STAThread>
    Public Sub Main(args As String())
        ' Keep a failed probe in the test log instead of blocking the run on
        ' a Windows application error dialog.
        Try
            RunSuite(args)
        Catch ex As Exception
            Console.Error.WriteLine("FAIL: " & ex.ToString())
            Environment.ExitCode = 1
        End Try
    End Sub

    Private Sub RunSuite(args As String())
        If args.Contains("--process-name-probe") Then
            Console.WriteLine(System.Diagnostics.Process.GetCurrentProcess().ProcessName)
            Console.Out.Flush()
            Console.ReadLine()
            Return
        End If
        Application.SetHighDpiMode(HighDpiMode.SystemAware)
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        If args.Contains("--auto-text") Then
            RunWithMessageLoop(Sub() AutoTextChecks.Run(AddressOf Check))
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--bag-drop-window") Then
            RunWithMessageLoop(Sub() SecondBagChecks.WindowTest(AddressOf Check))
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--valuable-loot") Then
            RunWithMessageLoop(Sub() ValuableLootChecks.Run(AddressOf Check))
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--game-tabs-only") Then
            GameTabChecks.Run(AddressOf Check, args.Contains("--layout"))
            If args.Contains("--layout") Then ModernUiChecks.Render(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--preview-receiver") Then
            PreviewProcessChecks.RunReceiver()
            Return
        End If
        If args.Contains("--preview-input") Then
            RunWithMessageLoop(Sub()
                                   PreviewInputChecks.Run(AddressOf Check)
                                   PreviewProcessChecks.Run(AddressOf Check)
                                   PreviewLayoutChecks.Run(AddressOf Check)
                                   LivePreviewChecks.Run(AddressOf Check)
                                   If args.Contains("--capture") Then LivePreviewChecks.CheckCapture(AddressOf Check)
                               End Sub)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--multi-character") Then
            LivePreviewChecks.Run(AddressOf Check)
            If args.Contains("--capture") Then LivePreviewChecks.CheckCapture(AddressOf Check)
            SessionStatisticsChecks.Run(AddressOf Check)
            MiniPanelChecks.Run(AddressOf Check)
            GameFrameLimitChecks.Run(AddressOf Check)
            GameTabChecks.CheckOverview(AddressOf Check)
            If args.Contains("--layout") Then ModernUiChecks.Render(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--mana-refill") Then
            RunWithMessageLoop(Sub()
                                   ManaRefillSettingsChecks.Run(AddressOf Check)
                                   ManaRefillRuntimeChecks.Run(AddressOf Check)
                                   ManaSlotDragChecks.Run(AddressOf Check)
                                   ManaRefillChecks.Run(AddressOf Check)
                               End Sub)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--farm-obstacles") OrElse args.Contains("--farm-diagnostics") OrElse args.Contains("--farm-alternatives") OrElse
            args.Contains("--farm-control") Then
            If args.Contains("--farm-control") Then FarmControlChecks.Run(AddressOf Check)
            If args.Contains("--farm-obstacles") Then FarmObstacleChecks.Run(AddressOf Check)
            If args.Contains("--farm-diagnostics") Then FarmDiagnosticChecks.Run(AddressOf Check)
            If args.Contains("--farm-alternatives") Then FarmAlternativeChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--rotating-farm") Then
            RotatingFarmChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--farm-ground") Then
            ShortStepChecks.Run(AddressOf Check)
            GroundSteeringChecks.Run(AddressOf Check)
            RoadRecoveryChecks.Run(AddressOf Check)
            JinaRoadChecks.Run(AddressOf Check)
            JinaCameraChecks.Run(AddressOf Check)
            MandaraRoadChecks.Run(AddressOf Check)
            ShambalaSteeringChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--route-camera") Then
            RunWithMessageLoop(Sub() RouteCameraChecks.Run(AddressOf Check))
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--background-movement") OrElse args.Contains("--foreground-movement") Then
            BackgroundMovementChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--moving-hud") Then
            MovingHudChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--health-recovery") Then
            CoveredGameChecks.Run(AddressOf Check, recoveryOnly:=True)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--skill-input") Then
            BackgroundChecks.Run(AddressOf Check)
            Using receiver As New KeyReceiver("Key Presser isolated test receiver")
                AddHandler receiver.Shown, Async Sub() Await RunChecksAndClose(receiver)
                Application.Run(receiver)
            End Using
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--freeze-probe") OrElse (Environment.ProcessPath IsNot Nothing AndAlso
            Path.GetFileName(Environment.ProcessPath).StartsWith("NeoFreezeTest-", StringComparison.Ordinal)) Then
            FreezeChecks.RunProbe(args.Contains("--ignore-close"), args.Contains("--taskbar-probe"))
            If args.Contains("--slow-exit") Then Threading.Thread.Sleep(5000)
            Return
        End If
        If args.Contains("--taskbar-alerts") Then
            FreezeChecks.CheckTaskbar(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--reopen") Then
            LauncherRefreshChecks.Run(AddressOf Check)
            RunWithMessageLoop(Sub() ReopenChecks.Run(AddressOf Check))
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--missing-games") Then
            If args.Contains("--launcher-windows") Then LauncherNumberChecks.Run(AddressOf Check)
            RunWithMessageLoop(Sub() MissingGameChecks.Run(AddressOf Check))
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--force-close") Then
            RunWithMessageLoop(Sub()
                                   FreezeChecks.CheckForceClose(AddressOf Check)
                                   GameTabChecks.CheckForceClose(AddressOf Check, args.Contains("--layout"))
                               End Sub)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--freeze-monitor") Then
            RunWithMessageLoop(Sub() FreezeChecks.Run(AddressOf Check, args.Contains("--freeze-relaunch")))
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--mob-filter") Then
            MobTargetReaderChecks.Run(AddressOf Check)
            MobFilterSettingsChecks.Run(AddressOf Check)
            MobFilterCombatChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--respawn-monitor") Then
            RespawnMonitorChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--map-resize") Then
            MapResizeChecks.Run(AddressOf Check)
            RespawnRouteRecordingChecks.CheckManualResize(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--map-learning") Then
            RespawnRouteRecordingChecks.CheckMapLearning(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--map-readouts") Then
            MapRequestFrameChecks.Run(AddressOf Check)
            MapResizeChecks.Run(AddressOf Check)
            JinaLandmarkChecks.Run(AddressOf Check)
            ShambalaPortalReaderChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--map-visibility") Then
            MapRequestFrameChecks.Run(AddressOf Check)
            RespawnRouteRecordingChecks.Run(AddressOf Check, visibilityOnly:=True)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--inventory-recovery") Then
            ReturnInventoryChecks.Run(AddressOf Check)
            ReturnInventoryRecoveryChecks.Run(AddressOf Check)
            CoveredGroundStepChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--breadcrumb-join") Then
            BreadcrumbRoadChecks.Run(AddressOf Check)
            BreadcrumbJoinChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--spawn-approach") Then
            SpawnApproachChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--route-recovery") Then
            FarmProgressChecks.Run(AddressOf Check)
            ReturnInventoryRecoveryChecks.Run(AddressOf Check)
            ReturnSurvivalChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--farm-arrival") Then
            WaypointRecoveryChecks.CheckFarmArrival(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--route-files") Then
            FarmRouteStoreChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--shambala") Then
            ShambalaPortalReaderChecks.Run(AddressOf Check)
            ShambalaSteeringChecks.Run(AddressOf Check)
            WaypointRecoveryChecks.CheckShambalaRoad(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--mandara-road") Then
            MandaraRoadChecks.Run(AddressOf Check)
            WaypointRecoveryChecks.CheckMandaraRoad(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--jina-road") Then
            JinaRoadChecks.Run(AddressOf Check)
            JinaCameraChecks.Run(AddressOf Check)
            WaypointRecoveryChecks.CheckJinaRoad(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--respawn-routes") OrElse args.Contains("--respawn-replay") Then
            FarmProgressChecks.Run(AddressOf Check)
            DeathDialogChecks.Run(AddressOf Check)
            RespawnChecks.Run(AddressOf Check)
            RespawnRouteRecordingChecks.Run(AddressOf Check, replayOnly:=args.Contains("--respawn-replay"))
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
        If args.Contains("--gm-notices") Then
            GMNoticeChecks.Run(AddressOf Check)
            GMNoticeDismissChecks.Run(AddressOf Check)
            Environment.ExitCode = If(_failures = 0, 0, 1)
            Return
        End If
        If args.Contains("--reconnect") Then
            RunWithMessageLoop(Sub() DisconnectChecks.Run(AddressOf Check))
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
        ValuableLootChecks.Run(AddressOf Check)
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
        Dim skills As New KeyPressSchedule({
            New KeyPresserRule With {.Key = "F", .Enabled = True, .IntervalSeconds = 2D},
            New KeyPresserRule With {.Key = "F1", .Enabled = True, .IntervalSeconds = 1D},
            New KeyPresserRule With {.Key = "F10", .Enabled = True, .IntervalSeconds = 1.5D}}, 0)
        Check(skills.NextDueKey(1000) = "F1", "F1 has its own skill timer")
        skills.RecordPress("F1", 1000)
        Check(skills.NextDueKey(1500) = "F10", "F10 schedules independently of F1")
        skills.RecordPress("F10", 1500)
        Check(skills.NextDueKey(2000) = "F", "Function skills leave the letter F's timer intact")
        CheckThrows(Of ArgumentException)(Sub() NewSchedule("F0", 1D), "F0 is not a separate keyboard key")
        CheckThrows(Of ArgumentException)(Sub() NewSchedule("A", 1D), "Unsupported scheduled keys are rejected")
        CheckThrows(Of ArgumentException)(Sub() NewSchedule("1", 0D), "Zero intervals are rejected")
        CheckThrows(Of ArgumentException)(Sub() NewSchedule("1", 86401D), "Excessive intervals are rejected")
    End Sub

    Private Sub NewSchedule(key As String, interval As Decimal)
        Dim unused As New KeyPressSchedule({New KeyPresserRule With {.Key = key, .Enabled = True, .IntervalSeconds = interval}}, 0)
    End Sub

    Private Sub RunSettingsChecks()
        Dim defaults As New KeyPresserSettings
        Dim originalKeys = {"1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "E", "R", "F"}
        Dim expectedKeys = originalKeys.Concat(Enumerable.Range(1, 10).Select(Function(i) "F" & i)).ToArray()
        Check(defaults.Rules.Select(Function(rule) rule.Key).SequenceEqual(expectedKeys),
              "Defaults include the original keys followed by F1 through F10")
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
        Check(settings.Rules.Select(Function(rule) rule.Key).SequenceEqual(expectedKeys),
              "Malformed saved collections normalize to exactly the supported keys")
        Check(settings.Rules.Single(Function(rule) rule.Key = "E").IntervalSeconds = 2.5D,
              "Normalization preserves valid selected intervals")
        Check(settings.Rules.Single(Function(rule) rule.Key = "1").IntervalSeconds = 3D,
              "Invalid saved intervals return to a valid default")

        Dim testDirectory = Path.Combine(Path.GetTempPath(), "KeyPresser.Tests-" & Guid.NewGuid().ToString("N"))
        Dim filePath = Path.Combine(testDirectory, "settings.json")
        Try
            Check(KeyPresserSettings.Load(filePath).Rules.Count = expectedKeys.Length, "Missing settings load defaults")
            Dim skill = settings.Rules.Single(Function(rule) rule.Key = "F10")
            skill.Enabled = True
            skill.IntervalSeconds = 1.25D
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
            skill = loaded.Rules.Single(Function(rule) rule.Key = "F10")
            Check(skill.Enabled AndAlso skill.IntervalSeconds = 1.25D, "A selected F10 skill and its interval survive restart")
            Check(Not File.Exists(filePath & ".tmp"), "Saving replaces the settings file and leaves no temporary file")
            File.WriteAllText(filePath, "null")
            Check(KeyPresserSettings.Load(filePath).Rules.Count = expectedKeys.Length, "Null JSON loads defaults")
            Dim legacyRules = originalKeys.Select(Function(key, index) New KeyPresserRule With {
                .Key = key, .Enabled = (index Mod 2 = 0), .IntervalSeconds = 1.5D + index}).ToArray()
            File.WriteAllText(filePath, System.Text.Json.JsonSerializer.Serialize(New With {.TargetProcessName = "old-version", .Rules = legacyRules}))
            Dim migrated = KeyPresserSettings.Load(filePath)
            Check(migrated.Rules.Take(legacyRules.Length).Zip(legacyRules).All(Function(pair) pair.First.Key = pair.Second.Key AndAlso
                      pair.First.Enabled = pair.Second.Enabled AndAlso pair.First.IntervalSeconds = pair.Second.IntervalSeconds) AndAlso
                  migrated.Rules.Skip(legacyRules.Length).Select(Function(rule) rule.Key).SequenceEqual(expectedKeys.Skip(legacyRules.Length)) AndAlso
                  migrated.Rules.Skip(legacyRules.Length).All(Function(rule) Not rule.Enabled),
                  "Thirteen-key profiles keep every interval and enabled flag and gain ten disabled skill keys")
            Check(migrated.BackgroundMode, "Older settings without delivery mode default to background")
            Check(migrated.NumberLauncherWindows, "Existing settings begin with launcher numbering enabled")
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
        If Not KeyPresserInput.IsTargetForeground(receiver.Handle, pid) Then
            Dim otherProcess As UInteger
            Dim foreground = NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), otherProcess)
            Dim target = NativeMethods.GetWindowThreadProcessId(receiver.Handle, otherProcess)
            If foreground <> 0 AndAlso target <> foreground AndAlso AttachThreadInput(target, foreground, True) Then
                Try
                    NativeMethods.SetForegroundWindow(receiver.Handle)
                    receiver.InputBox.Focus()
                Finally
                    AttachThreadInput(target, foreground, False)
                End Try
            End If
        End If
        Check(KeyPresserInput.IsTargetForeground(receiver.Handle, pid), "Receiver is the selected foreground window")
        If Not KeyPresserInput.IsTargetForeground(receiver.Handle, pid) Then
            Throw New InvalidOperationException("Could not focus the isolated receiver; no input was sent.")
        End If
        If KeyPresserInput.IsModifierPressed() Then
            Throw New InvalidOperationException("Release physical modifiers before running native input checks; no input was sent.")
        End If

        Dim configuredKeys = KeyPresserSettings.SupportedKeys
        Dim registered As New List(Of Integer)
        For Each shortcut In {Keys.F8, Keys.F10}
            ' A running NeoBot may already own this hotkey. Otherwise the receiver stands in for it.
            If NativeMethods.RegisterHotKey(receiver.Handle, CInt(shortcut), 0UI, CUInt(shortcut)) Then registered.Add(CInt(shortcut))
        Next
        Try
            For Each key As String In configuredKeys
                Dim message As String = Nothing
                Check(KeyPresserInput.TryPress(receiver.Handle, pid, key, message), $"Foreground delivery accepts {key}: {message}")
                Await Task.Delay(40)
            Next
            Check(receiver.ShortcutEvents = 0, "Sending F8 and F10 skills does not invoke a registered global shortcut")
        Finally
            For Each id In registered
                NativeMethods.UnregisterHotKey(receiver.Handle, id)
            Next
        End Try

        Dim expected = configuredKeys.Select(AddressOf ExpectedVirtualKey).ToArray()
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
            Check(Not KeyPresserInput.TryPress(receiver.Handle, pid, "F8", errorMessage) AndAlso
                  Not KeyPresserInput.TryPress(receiver.Handle, pid, "F10", errorMessage), "Foreground skill shortcuts also require the intended game to have focus")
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

    Friend Function ExpectedVirtualKey(key As String) As Keys
        Return [Enum].Parse(Of Keys)(If(key.Length = 1 AndAlso Char.IsDigit(key(0)), "D" & key, key))
    End Function

    <DllImport("user32.dll")>
    Private Function AttachThreadInput(source As UInteger, target As UInteger, attach As Boolean) As Boolean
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
        Public ShortcutEvents As Integer

        Protected Overrides Sub WndProc(ByRef message As Message)
            If message.Msg = NativeMethods.WM_HOTKEY Then ShortcutEvents += 1
            MyBase.WndProc(message)
        End Sub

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
