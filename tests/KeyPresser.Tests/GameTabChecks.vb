Imports System.Diagnostics
Imports System.IO
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module GameTabChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic

    Private Class Receiver
        Inherits Form
        Public ReadOnly Received As New List(Of Integer)
        Protected Overrides Sub WndProc(ByRef message As Message)
            If message.Msg = NativeMethods.WM_KEYUP Then Received.Add(message.WParam.ToInt32())
            MyBase.WndProc(message)
        End Sub
    End Class

    Friend Sub CheckForceClose(check As Action(Of Boolean, String), render As Boolean)
        Dim directory = IO.Directory.CreateTempSubdirectory("MancoClose-")
        Try
            Using one As New FreezeChecks.Fixture(ignoreClose:=True), two As New FreezeChecks.Fixture(),
                  spare As New FreezeChecks.Fixture(), root As New SimpleKeyPresserForm()
                Dim t = root.GetType()
                t.GetField("_settingsPath", Members).SetValue(root, Path.Combine(directory.FullName, "settings.json"))
                t.GetMethod("InitializeGameTabs", Members).Invoke(root, Nothing)
                Dim tabs = DirectCast(t.GetField("_gameTabs", Members).GetValue(root), TabControl)
                Dim settings = DirectCast(t.GetField("_settings", Members).GetValue(root), KeyPresserSettings)
                Dim status = DirectCast(t.GetField("_status", Members).GetValue(root), Label)
                Dim paused = t.GetField("_reconnectPaused", Members)
                Dim expected = DirectCast(t.GetField("_expectedGames", Members).GetValue(root), HashSet(Of Long))
                Dim button As Func(Of SimpleKeyPresserForm, Button) =
                    Function(form) DirectCast(t.GetField("_forceCloseAll", Members).GetValue(form), Button)
                Dim general = button(root)
                check(Not general.Enabled, "Force close is disabled without numbered games")
                one.Window.Number = 1
                two.Window.Number = 7
                spare.Window.Number = 7
                Sync(root, one.Window, two.Window)
                Dim first = DirectCast(tabs.TabPages(1).Tag, SimpleKeyPresserForm)
                Dim click As Action(Of Button) = Sub(b) GetType(Button).GetMethod("OnClick", Members).Invoke(b, {EventArgs.Empty})
                check(general.Enabled AndAlso button(first).Enabled, "Stopped games can be closed from General or a game tab")
                expected.UnionWith({1L, 7L})
                settings.LoginLauncherPath = Path.Combine(directory.FullName, "HTLauncher.exe")
                click(general)
                check(status.Text.Contains("game folder") AndAlso Not CBool(paused.GetValue(root)),
                      "A different launcher folder prevents force close before any bot state changes")
                settings.LoginLauncherPath = Path.Combine(AppContext.BaseDirectory, "HTLauncher.exe")
                Dim respond As Action(Of Button, DialogResult, Boolean) = Sub(trigger, answer, replace)
                    first.BeginInvoke(New Action(Sub()
                        Dim dialog = Application.OpenForms.Cast(Of Form)().Single(Function(f) f.Modal)
                        Try
                            Dim controls = ModernUiChecks.Descendants(dialog).ToArray()
                            Dim keep = controls.OfType(Of Button)().Single(Function(b) b.DialogResult = DialogResult.No)
                            Dim yes = controls.OfType(Of Button)().Single(Function(b) b.DialogResult = DialogResult.Yes)
                            Dim words = String.Join(" ", controls.OfType(Of Label)().Select(Function(label) label.Text))
                            check(dialog.Text = general.Text AndAlso words.Contains("Are you sure") AndAlso words.Contains("all 2 games") AndAlso
                                  words.Contains("1, 7") AndAlso words.Contains("Unsaved") AndAlso dialog.AcceptButton Is keep AndAlso
                                  dialog.CancelButton Is keep AndAlso dialog.ActiveControl Is keep,
                                  "Confirmation names both games, warns about loss and defaults to keeping them open")
                            If render Then
                                Dim folder = IO.Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "layout"))
                                Using image As New Drawing.Bitmap(dialog.Width, dialog.Height)
                                    dialog.DrawToBitmap(image, New Drawing.Rectangle(Drawing.Point.Empty, dialog.Size))
                                    image.Save(Path.Combine(folder.FullName, "force-close.png"), Drawing.Imaging.ImageFormat.Png)
                                End Using
                            End If
                            If replace Then Sync(root, one.Window, spare.Window)
                            Select Case answer
                                Case DialogResult.Yes
                                    yes.PerformClick()
                                Case DialogResult.No
                                    keep.PerformClick()
                                Case Else
                                    dialog.Close()
                            End Select
                        Finally
                            If dialog.DialogResult = DialogResult.None Then dialog.DialogResult = DialogResult.Cancel
                        End Try
                    End Sub))
                    click(trigger)
                End Sub
                tabs.SelectedIndex = 1
                respond(button(first), DialogResult.No, False)
                respond(general, DialogResult.Cancel, False)
                check(Not one.Child.HasExited AndAlso Not two.Child.HasExited AndAlso Not CBool(paused.GetValue(root)) AndAlso
                      expected.Count = 2 AndAlso tabs.SelectedIndex = 1, "No and dismissing the prompt leave the clients, tab and recovery untouched")
                respond(general, DialogResult.Yes, True)
                check(status.Text.Contains("changed") AndAlso Not CBool(paused.GetValue(root)) AndAlso expected.Count = 2 AndAlso
                      Not one.Child.HasExited AndAlso Not two.Child.HasExited AndAlso Not spare.Child.HasExited,
                      "A replacement in the same numbered tab invalidates the confirmation")
                Sync(root, one.Window, two.Window)
                respond(button(first), DialogResult.Yes, False)
                check(WaitFor(Function() status.Text.Contains("All games closed")) AndAlso one.Child.HasExited AndAlso two.Child.HasExited AndAlso
                      Not spare.Child.HasExited AndAlso CBool(paused.GetValue(root)) AndAlso expected.Count = 0,
                      "Yes from one tab suspends recovery and closes both confirmed clients while leaving the unrelated process running")
                Sync(root)
                check(Not general.Enabled, "The footer disables force close after the last game exits")
            End Using
        Finally
            directory.Delete(recursive:=True)
        End Try
    End Sub

    Public Sub CheckOverview(check As Action(Of Boolean, String))
        Dim directory = IO.Directory.CreateTempSubdirectory("NeoOverview-")
        Try
            Using one As New Receiver, two As New Receiver, root As New SimpleKeyPresserForm
                Dim t = root.GetType(), pathName = Path.Combine(directory.FullName, "settings.json")
                t.GetField("_settingsPath", Members).SetValue(root, pathName)
                t.GetMethod("InitializeGameTabs", Members).Invoke(root, Nothing)
                t.GetMethod("LoadGameFps", Members).Invoke(root, Nothing)
                t.GetField("_loadingUi", Members).SetValue(root, False)
                Dim tabs = DirectCast(t.GetField("_gameTabs", Members).GetValue(root), TabControl)
                Dim live = DirectCast(t.GetField("_livePage", Members).GetValue(root), LivePreviewPage)
                Dim session = DirectCast(t.GetField("_sessionPage", Members).GetValue(root), SessionPage)
                Dim tracker = DirectCast(t.GetField("_statistics", Members).GetValue(root), SessionStatistics)
                Dim features = DirectCast(live.Parent, TabControl)
                Dim featureHandle = features.Handle
                check(features Is session.Parent AndAlso features.TabPages(0).Text = "Dashboard",
                      "The General tab keeps Dashboard first and exposes live preview and session pages")
                live.LoadPreferences(12, 2000)
                Dim settings = DirectCast(t.GetField("_settings", Members).GetValue(root), KeyPresserSettings)
                settings.MiniPanelBounds = New Drawing.Rectangle(-5000, 8000, 410, 420)
                t.GetMethod("SaveSettings", Members).Invoke(root, Nothing)
                Dim saved = KeyPresserSettings.Load(pathName)
                Dim area As New Drawing.Rectangle(-1920, 0, 1920, 1080)
                check(saved.PreviewGrid = 12 AndAlso saved.PreviewRefreshMs = 2000 AndAlso Not saved.ShowMiniPanel AndAlso
                      saved.MiniPanelBounds = settings.MiniPanelBounds AndAlso
                      area.Contains(SimpleKeyPresserForm.FitPanel(saved.MiniPanelBounds, New Drawing.Size(340, 198), area)),
                      "Grid and refresh preferences persist and an off-screen mini panel returns to the available monitor")
                CheckGameFps(root, features.TabPages(0), settings, pathName, check)
                Sync(root, Launcher(1, one.Handle), Launcher(2, two.Handle))
                Dim first = DirectCast(tabs.TabPages(1).Tag, SimpleKeyPresserForm)
                Dim second = DirectCast(tabs.TabPages(2).Tag, SimpleKeyPresserForm)
                Configure(first, "1")
                Configure(second, "2")
                Dim confirm = t.GetMethod("ConfirmWindowName", Members)
                confirm.Invoke(first, {"Alpha"})
                confirm.Invoke(second, {"Beta"})
                Dim refresh As Action = Sub() t.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
                Dim pause As Action = Sub() t.GetMethod("ToggleGroupPause", Members).Invoke(root, Nothing)
                Dim start As Action = Sub() t.GetMethod("StartOpenGames", Members).Invoke(root, Nothing)
                Dim running = t.GetField("_running", Members)
                start()
                check(WaitFor(Function() one.Received.Contains(49) AndAlso two.Received.Contains(50)),
                      "Mini panel Start all reaches both isolated receivers with their own keys")
                ValuableLootChecks.CheckRunningGame(check, root, first)
                pause()
                Application.DoEvents()
                one.Received.Clear()
                two.Received.Clear()
                Dim until = Environment.TickCount64 + 320
                WaitFor(Function() Environment.TickCount64 >= until)
                check(one.Received.Count = 0 AndAlso two.Received.Count = 0 AndAlso CBool(running.GetValue(first)) AndAlso
                      CBool(running.GetValue(second)) AndAlso tracker.Characters.All(Function(row) Not row.Farming),
                      "Pause all suspends both schedules without stopping either game or crediting farming time")
                Dim profile = DirectCast(t.GetField("_settings", Members).GetValue(first), KeyPresserSettings)
                Dim send = t.GetMethod("SendRecovery", Members)
                send.Invoke(first, New Object() {profile.HealthPixel, True})
                send.Invoke(first, New Object() {profile.CriticalPixel, True})
                Dim alpha = tracker.Characters.Single(Function(row) row.Name = "Alpha")
                check(WaitFor(Function() one.Received.Count >= 2) AndAlso alpha.Potions = 1,
                      "Healing remains available while paused and only successful critical key sends count as potions")
                t.GetMethod("StopPressing", Members).Invoke(second, {"Stopped independently."})
                one.Received.Clear()
                pause()
                check(WaitFor(Function() one.Received.Contains(49)) AndAlso two.Received.Count = 0 AndAlso Not CBool(running.GetValue(second)),
                      "Resume all leaves a game stopped during pause alone")
                Dim nav = DirectCast(t.GetField("_map", Members).GetValue(first), MapNavigator)
                nav.RememberMap("Alpha", "Jina")
                nav.RememberMap("Alpha", "")
                check(nav.LastSeenMap("Alpha") = "Jina" AndAlso nav.LastSeenMap("Beta") = "",
                      "A hidden map keeps the last map for its owner only")
                first.ReportCharacterDeath()
                first.ReportReturnCompleted()
                check(alpha.Deaths = 1 AndAlso alpha.ReturnsCompleted = 0,
                      "Clearing a death alert is separate from actually reaching the farm")
                CheckReturnCounters(nav, alpha, check)
                Dim disconnect = t.GetMethod("RecordDisconnect", Members)
                disconnect.Invoke(first, Nothing)
                disconnect.Invoke(first, Nothing)
                refresh()
                check(alpha.Disconnects = 1, "Matching disconnect indicators count one incident")
                pause()
                t.GetMethod("StopAllGames", Members).Invoke(root, {"Stopped from panel."})
                check(Not CBool(running.GetValue(first)) AndAlso Not CBool(t.GetField("_groupPaused", Members).GetValue(root)) AndAlso
                      CBool(t.GetField("_reconnectPaused", Members).GetValue(root)), "Stop all clears pause and engages the F10 recovery hold")
                Sync(root)
                refresh()
                check(tracker.Characters.Contains(alpha) AndAlso Not alpha.Farming AndAlso Not alpha.Recovering,
                      "The hidden dashboard retains session totals and stops timers after clients close")
            End Using
        Finally
            directory.Delete(True)
        End Try
    End Sub

    Private Sub CheckGameFps(root As SimpleKeyPresserForm, dashboard As TabPage, settings As KeyPresserSettings,
                             pathName As String, check As Action(Of Boolean, String))
        Dim controls = ModernUiChecks.Descendants(dashboard).ToList()
        Dim toggle = controls.OfType(Of CheckBox)().Single(Function(c) c.Text = "Game FPS cap")
        Dim fps = controls.OfType(Of NumericUpDown)().Single(Function(c) c.AccessibleName = "Game FPS limit")
        Dim status = controls.OfType(Of Label)().Single(Function(c) c.AccessibleName = "Game FPS status")
        Dim t = root.GetType(), save = t.GetMethod("SaveSettings", Members)
        t.GetMethod("LoadGameFps", Members).Invoke(root, Nothing)
        check(toggle.Checked AndAlso fps.Enabled AndAlso fps.Value = 60 AndAlso fps.Minimum = 30 AndAlso fps.Maximum = 60 AndAlso
              KeyPresserSettings.Load(pathName).GameFpsLimit = 60 AndAlso status.Text.Contains("launch"),
              "Dashboard defaults to a 60 FPS game cap and offers the full 30 to 60 range")
        fps.Value = 43
        Dim wheel As New HandledMouseEventArgs(MouseButtons.None, 0, 0, 0, -120)
        fps.GetType().GetMethod("OnMouseWheel", Members).Invoke(fps, {wheel})
        check(wheel.Handled AndAlso fps.Value = 43 AndAlso settings.GameFpsLimit = 43,
              "The game cap accepts intermediate values immediately and ignores accidental wheel changes")
        fps.Value = 30
        save.Invoke(root, Nothing)
        Dim saved = KeyPresserSettings.Load(pathName)
        check(saved.GameFpsLimit = 30 AndAlso saved.PreviewRefreshMs = 2000,
              "The 30 FPS game limit persists independently of the live preview refresh interval")
        toggle.Checked = False
        save.Invoke(root, Nothing)
        check(Not fps.Enabled AndAlso settings.GameFpsLimit = 0 AndAlso KeyPresserSettings.Load(pathName).GameFpsLimit = 0,
              "Clearing the cap disables the editor and stores Off")
        toggle.Checked = True
        check(fps.Enabled AndAlso settings.GameFpsLimit = 30, "Re-enabling the game cap keeps the selected limit")
        For Each invalid In {-1, 29, 61}
            saved.GameFpsLimit = invalid
            saved.Normalize()
            check(saved.GameFpsLimit = 60, $"Invalid game limit {invalid} falls back to 60 FPS")
        Next
        fps.Value = 60
        save.Invoke(root, Nothing)
    End Sub

    Private Sub CheckReturnCounters(nav As MapNavigator, totals As SessionStatistics.Totals, check As Action(Of Boolean, String))
        Dim t = nav.GetType()
        Dim plan = DirectCast(t.GetField("_returnPlan", Members).GetValue(nav), RespawnPlan)
        Dim spawn As New Drawing.Point(100, 200), farm As New Drawing.Point(112, 206)
        plan.Route = New List(Of Drawing.Point) From {spawn, New Drawing.Point(106, 202), farm}
        Dim state = New RespawnState()
        t.GetField("_returnState", Members).SetValue(nav, state)
        Dim frame = t.GetNestedType("NavigationReading", BindingFlags.NonPublic)
        Dim observe As Action(Of Long, Drawing.Point, String) = Sub(stamp, position, character)
            Dim sample = Activator.CreateInstance(frame, True)
            frame.GetField("Character").SetValue(sample, character)
            frame.GetField("MapName").SetValue(sample, RespawnPlan.BuiltInMap)
            frame.GetField("Position").SetValue(sample, position)
            frame.GetField("Hp").SetValue(sample, 95)
            frame.GetField("Prompt").SetValue(sample, False)
            frame.GetField("CapturedAt").SetValue(sample, stamp)
            DirectCast(t.GetMethod("HandleReturn", Members).Invoke(nav, New Object() {sample, stamp}), Task).GetAwaiter().GetResult()
        End Sub
        state.AwaitOrdinaryRespawn("Alpha", 1000)
        observe(1400, spawn, "Alpha")
        observe(1800, spawn, "Alpha")
        state.Arrived(2200)
        observe(2600, farm, "Alpha")
        observe(3000, farm, "Alpha")
        check(totals.ReturnsStarted = 1 AndAlso totals.ReturnsCompleted = 1 AndAlso totals.ReturnsFailed = 0,
              "Session counts an automatic walk and its two confirmed arrival readings once")
        state.AwaitOrdinaryRespawn("Alpha", 3400)
        observe(3800, spawn, "Beta")
        observe(4200, spawn, "Beta")
        check(totals.ReturnsFailed = 1 AndAlso totals.ReturnsCompleted = 1,
              "A return interrupted at spawn counts as one failure even if the hold persists")
    End Sub

    Public Sub CheckCharacterStart(check As Action(Of Boolean, String))
        Dim directory = IO.Directory.CreateTempSubdirectory("NeoBotEntry-")
        Try
            Using root As New SimpleKeyPresserForm, first As New Receiver, second As New Receiver, replacement As New Receiver
                Dim t = root.GetType()
                t.GetField("_settingsPath", Members).SetValue(root, Path.Combine(directory.FullName, "settings.json"))
                t.GetMethod("InitializeGameTabs", Members).Invoke(root, Nothing)
                t.GetField("_watchStarted", Members).SetValue(root, Long.MaxValue)
                Dim general = DirectCast(t.GetField("_settings", Members).GetValue(root), KeyPresserSettings)
                general.LauncherAccounts(1) = "unused for an existing window"
                general.LauncherAccounts(2) = "unused for an existing window"
                Dim windows As New LauncherWindowNumbering.ScanResult
                windows.OpenWindows.AddRange({Launcher(1, first.Handle), Launcher(2, second.Handle)})
                windows.NewLaunchers.AddRange(windows.OpenWindows)
                Sync(root, windows.OpenWindows.ToArray())
                Dim tabs = DirectCast(t.GetField("_gameTabs", Members).GetValue(root), TabControl)
                Dim one = DirectCast(tabs.TabPages(1).Tag, SimpleKeyPresserForm)
                Dim two = DirectCast(tabs.TabPages(2).Tag, SimpleKeyPresserForm)
                Configure(one, "1")
                Configure(two, "2")
                DirectCast(t.GetField("_settings", Members).GetValue(one), KeyPresserSettings).ExpectedCharacterName = "First"
                DirectCast(t.GetField("_settings", Members).GetValue(two), KeyPresserSettings).ExpectedCharacterName = "Second"
                Dim names As New List(Of String)
                Dim pending As New TaskCompletionSource(Of String)
                Dim entryToken As Threading.CancellationToken
                Dim verify As Func(Of LauncherWindowNumbering.NumberedLauncher, String, Threading.CancellationToken, Task(Of String)) =
                    Function(window, name, token)
                        names.Add(name)
                        If window.Handle = first.Handle Then Return Task.FromResult("")
                        entryToken = token
                        Return pending.Task
                    End Function
                Dim scan As Action(Of Long()) =
                    Sub(requested) t.GetMethod("CheckLoginWindows", Members).Invoke(root, New Object() {windows, requested, Threading.CancellationToken.None, verify})
                Dim running = t.GetField("_running", Members)
                Dim stopButton = DirectCast(t.GetField("_stop", Members).GetValue(two), Button)
                scan(Nothing)
                scan(Nothing)
                check(names.SequenceEqual({"First", "Second"}) AndAlso CBool(running.GetValue(one)) AndAlso Not CBool(running.GetValue(two)) AndAlso stopButton.Enabled,
                      "Existing accounts check each expected name once and only a verified HUD starts that profile")
                Dim title = t.GetField("_confirmedWindowName", Members)
                check(CStr(title.GetValue(one)) = "First" AndAlso CStr(title.GetValue(two)) = "",
                      "A verified login supplies the window name while an unconfirmed profile keeps its initial title")
                t.GetMethod("StartPressing", Members).Invoke(two, Nothing)
                check(Not CBool(running.GetValue(two)), "A manual Start during character selection leaves combat gated")
                t.GetMethod("StopPressing", Members).Invoke(two, {"Stopped."})
                pending.SetResult("")
                check(entryToken.IsCancellationRequested AndAlso WaitFor(Function() Not stopButton.Enabled) AndAlso Not CBool(running.GetValue(two)),
                      "Stop cancels pending character entry even if a delayed verification returns success")

                pending = New TaskCompletionSource(Of String)
                scan({2L})
                pending.SetResult("Different character")
                check(WaitFor(Function() Not stopButton.Enabled) AndAlso Not CBool(running.GetValue(two)),
                      "An explicitly retried window stays stopped when the character check reports a mismatch")
                pending = New TaskCompletionSource(Of String)
                scan({2L})
                Dim stopAll = Message.Create(root.Handle, NativeMethods.WM_HOTKEY, New IntPtr(4102), IntPtr.Zero)
                t.GetMethod("WndProc", Members).Invoke(root, New Object() {stopAll})
                pending.SetResult("")
                check(entryToken.IsCancellationRequested AndAlso WaitFor(Function() Not stopButton.Enabled) AndAlso
                      Not CBool(running.GetValue(one)) AndAlso Not CBool(running.GetValue(two)),
                      "F10 cancels pending character entry and stops accounts already running")
                CheckIdleCharacterTitle(two, check)

                t.GetField("_reconnectPaused", Members).SetValue(root, False)
                pending = New TaskCompletionSource(Of String)
                scan({2L})
                Sync(root, windows.OpenWindows(0), Launcher(2, replacement.Handle))
                pending.SetResult("")
                Application.DoEvents()
                check(entryToken.IsCancellationRequested AndAlso two.IsDisposed AndAlso Not CBool(running.GetValue(tabs.TabPages(2).Tag)),
                      "Replacing a game cancels its character check and a late result cannot start the replacement")
                check(CStr(title.GetValue(tabs.TabPages(2).Tag)) = "", "A replacement window starts without the prior window's character name")
                windows.OpenWindows(1) = Launcher(2, replacement.Handle)
                windows.NewLaunchers.Clear()
                Dim checksBeforeDiscovery = names.Count
                scan(Nothing)
                check(names.Count = checksBeforeDiscovery, "F10 before discovery keeps an existing window stopped even when another monitor resumes")

                Dim login = DirectCast(t.GetField("_launcherLogin", Members).GetValue(root), LauncherLoginControl)
                login.SetNotice("Stopped")
                t.GetField("_launcherWatch", Members).SetValue(root, New Threading.CancellationTokenSource())
                root.LaunchSavedAccounts()
                check(DirectCast(login.GetType().GetField("_notice", Members).GetValue(login), Label).Text = "Stopped",
                      "F10 also cancels a deferred startup launch that has not run yet")
                Dim reopened = DirectCast(tabs.TabPages(2).Tag, SimpleKeyPresserForm)
                Dim bound = DirectCast(t.GetField("_boundLauncher", Members).GetValue(reopened), LauncherWindowNumbering.NumberedLauncher)
                general.LoginLauncherPath = Environment.ProcessPath
                bound.LaunchedPath = Path.Combine(Path.GetDirectoryName(general.LoginLauncherPath), "UnrelatedSlot.exe")
                t.GetMethod("RunLauncherLogin", Members).Invoke(root, New Object() {reopened, "unused", Threading.CancellationToken.None, verify, False})
                check(ModernUiChecks.Descendants(login).OfType(Of Label)().Any(Function(label) label.Text = "Launcher name belongs to a different slot"),
                      "An externally numbered named copy cannot receive credentials assigned to a different executable")
                Sync(root)
            End Using
        Finally
            directory.Delete(recursive:=True)
        End Try
    End Sub

    Private Sub CheckIdleCharacterTitle(game As SimpleKeyPresserForm, check As Action(Of Boolean, String))
        Dim formType = game.GetType()
        Dim title = formType.GetField("_confirmedWindowName", Members)
        Dim read = formType.GetField("_characterRead", Members)
        Dim poll = formType.GetMethod("PollCharacterHud", Members)
        Dim size As New Drawing.Size(CharacterNameReader.FrameWidth, HudBarProposal.PanelHeight)
        Dim frame As New GameTextReading With {.ClientSize = size, .CapturedArea = New Drawing.Rectangle(Drawing.Point.Empty, size),
            .Pixels = New Integer(size.Width * size.Height - 1) {}}
        For Each marker In HudBarProposal.Markers
            frame.Pixels(marker.Y * size.Width + marker.X) = marker.Rgb
        Next
        Dim hud = HudBarProposal.Find(frame)
        Dim observedAt = Environment.TickCount64 - 1000
        Dim sample As Action(Of String, Boolean) = Sub(name, hasHud)
            observedAt += 1
            read.SetValue(game, Task.FromResult(New CharacterNameReader.HudReading With {
                .ObservedAt = observedAt, .CharacterName = name, .Panel = If(hasHud, hud, Nothing)}))
            poll.Invoke(game, Nothing)
        End Sub
        sample("PlayingNow", False)
        sample("PlayingNow", True)
        check(CStr(title.GetValue(game)) = "", "A name outside the in-game HUD cannot confirm a window title")
        sample("PlayingNow", True)
        check(CStr(title.GetValue(game)) = "PlayingNow", "A stopped game takes its confirmed in-game name even when another character is configured")
        sample("", False)
        sample("NextCharacter", True)
        check(CStr(title.GetValue(game)) = "PlayingNow", "A hidden HUD and a single different reading retain the confirmed title")
        sample("NextCharacter", True)
        check(CStr(title.GetValue(game)) = "NextCharacter", "A second matching HUD reading updates the window title after switching characters")
    End Sub

    Public Sub Run(check As Action(Of Boolean, String), render As Boolean)
        Dim directory = IO.Directory.CreateTempSubdirectory("NeoBotTabs-")
        Try
            CheckBackup(directory.FullName, check)
            CheckDashboardColumns(directory.FullName, check)
            Using one As New Receiver, two As New Receiver, replacement As New Receiver, root As New SimpleKeyPresserForm
                Dim formType = root.GetType()
                formType.GetField("_settingsPath", Members).SetValue(root, Path.Combine(directory.FullName, "settings.json"))
                formType.GetMethod("InitializeGameTabs", Members).Invoke(root, Nothing)
                Dim tabs = DirectCast(formType.GetField("_gameTabs", Members).GetValue(root), TabControl)
                Dim tabHandle = tabs.Handle
                Dim first = Launcher(1, one.Handle)
                Dim second = Launcher(2, two.Handle)
                Configure(root, "E")
                formType.GetMethod("SaveSettings", Members).Invoke(root, Nothing)
                Sync(root, second, first)
                check(tabs.TabPages.Cast(Of TabPage)().Select(Function(p) p.Text).SequenceEqual({"General", "1", "2"}),
                      "Two numbered windows create matching tabs in numeric order")
                Dim game1 = DirectCast(tabs.TabPages(1).Tag, SimpleKeyPresserForm)
                Dim game2 = DirectCast(tabs.TabPages(2).Tag, SimpleKeyPresserForm)
                Dim respawn1 = DirectCast(formType.GetField("_autoRespawn", Members).GetValue(game1), CheckBox)
                Dim respawn2 = DirectCast(formType.GetField("_autoRespawn", Members).GetValue(game2), CheckBox)
                check(respawn1.Checked AndAlso respawn2.Checked AndAlso respawn2.Parent.Parent.Text = "Profile",
                      "Each numbered profile exposes auto-respawn enabled by default")
                respawn2.Checked = False
                check(respawn1.Checked AndAlso Not KeyPresserSettings.Load(Path.Combine(directory.FullName, "games", "2.json")).AutoRespawn,
                      "Disabling auto-respawn immediately saves only the selected slot")
                check(Not DirectCast(formType.GetField("_settings", Members).GetValue(game1), KeyPresserSettings).Rules.Any(Function(r) r.Enabled),
                      "A new game does not copy General repeat keys before an explicit match")
                If render Then
                    Using host As New UserControl With {.Size = New Drawing.Size(960, 840)}
                        host.Controls.Add(tabs)
                        tabs.SelectedIndex = 2
                        host.CreateControl()
                        host.PerformLayout()
                        Using screenshot As New Drawing.Bitmap(host.Width, host.Height)
                            host.DrawToBitmap(screenshot, host.ClientRectangle)
                            Dim layoutFolder = Path.Combine(AppContext.BaseDirectory, "layout")
                            IO.Directory.CreateDirectory(layoutFolder)
                            screenshot.Save(Path.Combine(layoutFolder, "numbered-game-tab.png"), Drawing.Imaging.ImageFormat.Png)
                        End Using
                        Dim hpButton = DirectCast(formType.GetField("_hpRefillButton", Members).GetValue(game2), Button)
                        Dim toolbar = hpButton.Parent
                        Dim recovery = DirectCast(toolbar.Parent, TabPage)
                        Dim features = DirectCast(recovery.Parent, TabControl)
                        Dim originalTab = features.SelectedTab
                        features.SelectedTab = recovery
                        For Each width In {744, 960}
                            host.Width = width
                            host.PerformLayout()
                            recovery.PerformLayout()
                            toolbar.PerformLayout()
                            check(toolbar.Visible AndAlso toolbar.Controls.Count = 5 AndAlso
                                  toolbar.Controls.Cast(Of Control)().All(Function(c) c.Visible AndAlso toolbar.ClientRectangle.Contains(c.Bounds)),
                                  $"Numbered game toolbar fits both potion buttons and the HUD checkbox at width {width}")
                        Next
                        features.SelectedTab = originalTab
                        root.Controls.Add(tabs)
                    End Using
                End If
                Configure(game1, "1")
                Dim generalStart = DirectCast(formType.GetField("_start", Members).GetValue(root), Button)
                Dim generalStop = DirectCast(formType.GetField("_stop", Members).GetValue(root), Button)
                Dim running = formType.GetField("_running", Members)
                Dim clickButton As Action(Of Button) = Sub(button) GetType(Button).GetMethod("OnClick", Members).Invoke(button, {EventArgs.Empty})
                Dim login = DirectCast(formType.GetField("_launcherLogin", Members).GetValue(root), LauncherLoginControl)
                Dim launchSettings As New KeyPresserSettings With {.LoginLauncherPath = "C:\Example\HTLauncher.exe"}
                launchSettings.LauncherAccounts(2) = New LauncherAccount With {.Username = "test", .Password = "test"}.Protect()
                Dim requested As Long() = {}
                AddHandler login.LaunchRequested, Sub(slots) requested = slots
                For Each controller In {root, game1}
                    Dim stopButton = DirectCast(formType.GetField("_stop", Members).GetValue(controller), Button)
                    Dim footer = stopButton.Parent
                    Dim shortcut = DirectCast(footer.Controls(footer.Controls.GetChildIndex(stopButton) + 1), Button)
                    login.LoadAccounts(launchSettings)
                    requested = {}
                    clickButton(shortcut)
                    check(shortcut.Text = "Launch all saved" AndAlso shortcut.Enabled AndAlso requested.SequenceEqual({2L}),
                          "The fixed footer after Stop launches the shared saved accounts from " & controller.Text)
                    login.SetLaunchBusy(True)
                    requested = {}
                    clickButton(shortcut)
                    check(Not shortcut.Enabled AndAlso requested.Length = 0, "The footer blocks another launch while busy")
                    login.SetLaunchBusy(False)
                Next
                login.LoadAccounts(DirectCast(formType.GetField("_settings", Members).GetValue(root), KeyPresserSettings))
                clickButton(generalStart)
                Dim firstSchedule = formType.GetField("_schedule", Members).GetValue(game1)
                check(generalStart.Enabled AndAlso generalStop.Enabled AndAlso CBool(running.GetValue(game1)) AndAlso
                      Not CBool(running.GetValue(game2)) AndAlso Not CBool(running.GetValue(root)) AndAlso
                      DirectCast(formType.GetField("_status", Members).GetValue(root), Label).Text.Contains("Check 2"),
                      "General Start runs the configured account and identifies the unconfigured account")
                Configure(game2, "2")
                clickButton(generalStart)
                check(Not generalStart.Enabled AndAlso generalStop.Enabled AndAlso CBool(running.GetValue(game2)) AndAlso
                      formType.GetField("_schedule", Members).GetValue(game1) Is firstSchedule AndAlso
                      WaitFor(Function() one.Received.Contains(CInt(Keys.D1)) AndAlso two.Received.Contains(CInt(Keys.D2))),
                      "General Start runs the remaining account with its own keys and preserves the first account's timers")
                clickButton(DirectCast(formType.GetField("_stop", Members).GetValue(game2), Button))
                check(generalStart.Enabled AndAlso generalStop.Enabled AndAlso CBool(running.GetValue(game1)) AndAlso Not CBool(running.GetValue(game2)),
                      "A numbered Stop affects only that game and updates the General controls")
                clickButton(generalStart)
                clickButton(generalStop)
                check(generalStart.Enabled AndAlso Not generalStop.Enabled AndAlso Not CBool(running.GetValue(game1)) AndAlso
                      Not CBool(running.GetValue(game2)), "General Stop stops all running accounts")
                Application.DoEvents()
                one.Received.Clear()
                two.Received.Clear()
                Dim nickname = DirectCast(formType.GetField("_nickname", Members).GetValue(game2), TextBox)
                nickname.Text = "Mage"
                check(tabs.TabPages(2).Text = "2 · Mage" AndAlso tabs.TabPages(1).Text = "1",
                    "A nickname updates only the chosen account tab")
                Dim expectedBox = DirectCast(formType.GetField("_expectedCharacter", Members).GetValue(game2), TextBox)
                Dim saveEditedProfile = formType.GetMethod("SaveEditedProfile", Members)
                Dim secondProfile = Path.Combine(directory.FullName, "games", "2.json")
                expectedBox.Text = "Archer"
                saveEditedProfile.Invoke(game2, Nothing)
                check(KeyPresserSettings.Load(secondProfile).ExpectedCharacterName = "Archer" AndAlso tabs.TabPages(2).Text = "2 · Mage",
                      "Saving an exact launch name keeps its separate profile nickname")
                expectedBox.Text = "Invalid Name"
                saveEditedProfile.Invoke(game2, Nothing)
                check(KeyPresserSettings.Load(secondProfile).ExpectedCharacterName = "Archer", "An invalid edit preserves the saved launch name")
                expectedBox.Text = "Archer"
                one.ClientSize = New Drawing.Size(213, 127)
                two.ClientSize = New Drawing.Size(319, 159)
                Dim firstSize = one.Size, secondSize = two.Size
                For Each across In {False, True}
                    Dim start As New Drawing.Point(-20000, -20000)
                    one.Location = start
                    two.Location = start
                    formType.GetMethod("TileGames", Members).Invoke(root, {across})
                    Dim monitors = If(across, Screen.AllScreens.OrderByDescending(Function(s) s.Primary).ThenBy(Function(s) s.Bounds.Left).ToArray(),
                                      {Screen.FromControl(root)})
                    check(monitors(0).WorkingArea.Contains(one.Bounds) AndAlso monitors(1 Mod monitors.Length).WorkingArea.Contains(two.Bounds) AndAlso
                          Not one.Bounds.IntersectsWith(two.Bounds) AndAlso one.Size = firstSize AndAlso two.Size = secondSize AndAlso
                          one.ClientSize = New Drawing.Size(213, 127) AndAlso two.ClientSize = New Drawing.Size(319, 159),
                          $"Tiling moves both windows to their assigned monitor and preserves their outer and client sizes (across={across})")
                Next
                Dim bounds = New Drawing.Rectangle(-1920, 40, 1919, 1033)
                Dim cells = DirectCast(formType.GetMethod("GridBounds", BindingFlags.Static Or BindingFlags.NonPublic).
                    Invoke(Nothing, New Object() {bounds, 5}), Drawing.Rectangle())
                check(cells.Length = 5 AndAlso cells.All(Function(cell) bounds.Contains(cell)) AndAlso
                    cells.All(Function(a) cells.All(Function(b) a = b OrElse Not a.IntersectsWith(b))),
                    "Grid cells fit a second monitor with a negative origin and odd dimensions")
                tabs.SelectedIndex = 1
                formType.GetMethod("StartPressing", Members).Invoke(game1, Nothing)
                tabs.SelectedIndex = 2
                formType.GetMethod("StartPressing", Members).Invoke(game2, Nothing)
                tabs.SelectedIndex = 0
                check(WaitFor(Function() one.Received.Count >= 2 AndAlso two.Received.Count >= 2) AndAlso
                      one.Received.All(Function(key) key = CInt(Keys.D1)) AndAlso two.Received.All(Function(key) key = CInt(Keys.D2)),
                      "Both games receive only their own scheduled keys while a different tab is selected")
                Dim dashboard = DirectCast(formType.GetField("_accountList", Members).GetValue(root), ListView)
                Dim originalPage = dashboard.Parent
                Using preview As New UserControl
                    preview.Controls.Add(dashboard)
                    preview.CreateControl()
                    For Each game In {game1, game2}
                        formType.GetField("_characterRead", Members).SetValue(game, Nothing)
                        formType.GetField("_nextCharacterRead", Members).SetValue(game, Long.MaxValue)
                    Next
                    Dim balance = formType.GetField("_oro", Members)
                    Dim inventoryToggle = DirectCast(formType.GetField("_openInventoryForOro", Members).GetValue(root), CheckBox)
                    Dim checkOro = formType.GetMethod("CheckMissingOro", Members)
                    Dim waitFrom = formType.GetField("_oroWaitFrom", Members)
                    Dim startedAt = Environment.TickCount64
                    checkOro.Invoke(game1, {CObj(startedAt + 180001)})
                    Application.DoEvents()
                    check(Not inventoryToggle.Checked AndAlso Not one.Received.Contains(CInt(Keys.I)), "Missing Oro recovery defaults to off")
                    inventoryToggle.Checked = True
                    startedAt = CLng(waitFrom.GetValue(game1))
                    formType.GetField("_characterRead", Members).SetValue(game2, Task.FromResult(
                        New CharacterNameReader.HudReading With {.Oro = 0L, .ObservedAt = startedAt + 120000}))
                    formType.GetMethod("PollCharacterHud", Members).Invoke(game2, Nothing)
                    checkOro.Invoke(game1, {CObj(startedAt + 180000)})
                    Application.DoEvents()
                    check(Not one.Received.Contains(CInt(Keys.I)), "Three full minutes must pass before the first inventory key")
                    For Each game In {game1, game2}
                        checkOro.Invoke(game, {CObj(startedAt + 180001)})
                        checkOro.Invoke(game, {CObj(startedAt + 180002)})
                    Next
                    Application.DoEvents()
                    check(one.Received.Where(Function(key) key = CInt(Keys.I)).Count() = 1 AndAlso Not two.Received.Contains(CInt(Keys.I)),
                          "Only the account missing Oro receives I once; a zero balance resets the other account's timer")
                    checkOro.Invoke(game1, {CObj(startedAt + 360002)})
                    inventoryToggle.Checked = False
                    checkOro.Invoke(game1, {CObj(startedAt + 540003)})
                    Application.DoEvents()
                    check(one.Received.Where(Function(key) key = CInt(Keys.I)).Count() = 2, "Missing Oro retries after another three minutes and stops when disabled")
                    For Each game In {game1, game2}
                        formType.GetField("_characterRead", Members).SetValue(game, Nothing)
                        formType.GetField("_nextCharacterRead", Members).SetValue(game, Long.MaxValue)
                        formType.GetField("_oroReadAt", Members).SetValue(game, Environment.TickCount64)
                        Dim tracker = DirectCast(formType.GetField("_oroProgress", Members).GetValue(game), OroProgress)
                        For i = 0 To 3
                            tracker.Observe("test", i * If(game Is game1, 10L, 5L), i * 10000L)
                        Next
                    Next
                    balance.SetValue(game1, 27930L)
                    balance.SetValue(game2, 10L)
                    formType.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
                    check(dashboard.Items.Count = 2 AndAlso dashboard.Items("2").Text = "2 · Mage" AndAlso
                        dashboard.Items("1").SubItems(1).Text = "Running", "The account dashboard shows each running game and its nickname")
                    check(dashboard.Columns.Cast(Of ColumnHeader)().Select(Function(c) c.Text).SequenceEqual(
                          {"Account", "Status", "Health", "Mana", "EXP", "EXP / hour", "Level ETA", "Oro", "Oro/hora", "Runtime", "Alerts",
                           "Loot", "Last loot"}) AndAlso
                          dashboard.Items.Cast(Of ListViewItem)().All(Function(row) row.SubItems.Count = 13 AndAlso
                          row.SubItems(9).Text = "00:00" AndAlso row.SubItems(2).Text = "OFF") AndAlso
                          DirectCast(formType.GetField("_accountSummary", Members).GetValue(root), Label).Text.Contains("2 running"),
                          "The dashboard shows both bots with hours and minutes, loot count and last item")
                    Dim footer = DirectCast(formType.GetField("_oroSummary", Members).GetValue(root), Label)
                    Dim savedAccounts = DirectCast(formType.GetField("_settings", Members).GetValue(root), KeyPresserSettings).LauncherAccounts
                    Dim nicknames = DirectCast(formType.GetField("_knownNicknames", Members).GetValue(root), Dictionary(Of Long, String))
                    nicknames(7) = "Former character"
                    savedAccounts.Add(7, launchSettings.LauncherAccounts(2))
                    formType.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
                    check(dashboard.Items("7").Text = "7 · Former character" AndAlso dashboard.Items("7").SubItems(1).Text = "Closed",
                          "A saved Launcher login account stays visible after its window closes")
                    savedAccounts.Remove(7)
                    formType.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
                    check(dashboard.Items.Count = 2 AndAlso Not dashboard.Items.ContainsKey("7"),
                          "Removing the launcher account removes its closed row even with a cached nickname")
                    check(dashboard.Items("1").SubItems(8).Text = "3,600" AndAlso dashboard.Items("2").SubItems(8).Text = "1,800" AndAlso
                          footer.Text.Contains("Oro/hora  5,400"), "Oro/hora shows each rate and their combined hourly rate")
                    check(dashboard.Items("1").SubItems(7).Text = "27,930" AndAlso dashboard.Items("1").SubItems(7).ForeColor = UiTheme.Warning AndAlso
                          footer.Dock = DockStyle.Bottom AndAlso footer.Text.Contains("27,940"), "Gold balances sum in the dashboard footer")
                    formType.GetField("_oroReadAt", Members).SetValue(game1, Environment.TickCount64 - 13000)
                    balance.SetValue(game2, 0L)
                    formType.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
                    check(dashboard.Items("1").SubItems(7).Text = "—" AndAlso dashboard.Items("2").SubItems(7).Text = "0" AndAlso
                          footer.Text.Contains("Total Oro  0") AndAlso footer.Text.Contains("1 of 2"), "Partial Oro total counts a visible zero and excludes a stale balance")
                    Dim duration = formType.GetMethod("DashboardDuration", BindingFlags.Static Or BindingFlags.NonPublic)
                    Dim activity = DirectCast(formType.GetField("_dashboardBars", Members).GetValue(game1), DashboardBarActivity)
                    Dim sampleAt = Environment.TickCount64
                    For t = sampleAt - DashboardBarActivity.AlertAfterMs To sampleAt Step 1000L
                        activity.Observe(t, 80, 60, 20, 7)
                    Next
                    formType.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
                    Dim idleRow = dashboard.Items("1")
                    Dim flashTimer = DirectCast(formType.GetField("_flashTimer", Members).GetValue(root), System.Windows.Forms.Timer)
                    Dim litColor = idleRow.BackColor
                    check(flashTimer.Enabled AndAlso idleRow.SubItems(10).Text.Contains("HP/MP/EXP unchanged") AndAlso
                          litColor <> dashboard.BackColor AndAlso dashboard.Items("2").BackColor = dashboard.BackColor,
                          "Inactivity appears in Alerts and highlights only the inactive account")
                    GetType(System.Windows.Forms.Timer).GetMethod("OnTick", Members).Invoke(flashTimer, {EventArgs.Empty})
                    check(idleRow.BackColor = dashboard.BackColor AndAlso idleRow.SubItems(10).Text.Contains("unchanged"),
                          "The row flashes while its alert text stays visible")
                    Dim applyText = formType.GetMethod("ApplyTextActions", Members)
                    Dim pauseRule As New List(Of GameTextRule) From {
                        New GameTextRule With {.Action = GameTextRule.PauseRepeats, .Phrase = "test event"}}
                    applyText.Invoke(game1, {pauseRule})
                    formType.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
                    check(idleRow.SubItems(10).Text.Contains("unchanged") AndAlso idleRow.SubItems(10).Text.Contains("test event"),
                          "The same row can show an inactivity warning and a text-rule warning together")
                    ClickDashboardRow(dashboard, idleRow)
                    formType.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
                    check(idleRow.SubItems(10).Text = "" AndAlso Not flashTimer.Enabled AndAlso
                          CBool(formType.GetField("_pauseRepeats", Members).GetValue(game1)),
                          "One row click clears both warnings and their flash while the text rule keeps repeat keys paused")
                    applyText.Invoke(game1, {pauseRule})
                    formType.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
                    check(idleRow.SubItems(10).Text.Contains("test event") AndAlso Not idleRow.SubItems(10).Text.Contains("unchanged"),
                          "A new match with identical text appears while an acknowledged inactivity episode stays quiet")
                    formType.GetMethod("ResetTextActions", Members).Invoke(game1, Nothing)
                    activity.Observe(Environment.TickCount64, 79, 60, 20, 7)
                    formType.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
                    check(Not flashTimer.Enabled AndAlso Not idleRow.SubItems(10).Text.Contains("unchanged"),
                          "HP movement stops the row flash and clears the inactivity message")
                    Dim disconnect = formType.GetMethod("SetDisconnectAlert", Members)
                    disconnect.Invoke(game1, {True})
                    formType.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
                    check(root.Text.Contains("Reconnect"), "A new disconnect shows the reconnect warning")
                    ClickDashboardRow(dashboard, idleRow)
                    formType.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
                    check(Not root.Text.Contains("Reconnect") AndAlso CBool(formType.GetField("_disconnectActive", Members).GetValue(game1)) AndAlso
                          DirectCast(formType.GetField("_accountSummary", Members).GetValue(root), Label).Text.Contains("0 reconnect alerts"),
                          "Clicking a disconnected account dismisses the warning while the disconnect guard remains active")
                    disconnect.Invoke(game1, {False})
                    disconnect.Invoke(game1, {True})
                    check(root.Text.Contains("Reconnect"), "A new disconnect episode can raise the same warning again")
                    disconnect.Invoke(game1, {False})
                    check(CStr(duration.Invoke(Nothing, {CObj(TimeSpan.FromSeconds(3599)), True})) = "01:00" AndAlso
                          CStr(duration.Invoke(Nothing, {CObj(TimeSpan.FromMinutes(1515)), False})) = "25:15",
                          "Level estimates round up across the hour and total runtime extends past a day")
                    dashboard.Items("2").Selected = True
                    Dim jump = DirectCast(formType.GetField("_jumpToGame", Members).GetValue(root), Button)
                    two.Show()
                    two.WindowState = FormWindowState.Minimized
                    clickButton(jump)
                    check(WaitFor(Function() NativeMethods.GetForegroundWindow() = two.Handle AndAlso Not NativeMethods.IsIconic(two.Handle)) AndAlso
                          tabs.SelectedIndex = 0, "Go to game restores and activates the selected game from General")
                    two.WindowState = FormWindowState.Minimized
                    GetType(ListView).GetMethod("OnItemActivate", Members).Invoke(dashboard, {EventArgs.Empty})
                    check(WaitFor(Function() NativeMethods.GetForegroundWindow() = two.Handle AndAlso Not NativeMethods.IsIconic(two.Handle)) AndAlso
                          tabs.SelectedIndex = 0, "Double-clicking the dashboard account restores its game and keeps General selected")
                    originalPage.Controls.Add(dashboard)
                    dashboard.BringToFront()
                    preview.Size = New Drawing.Size(960, 840)
                    preview.Controls.Add(tabs)
                    CheckSessionActivation(root, tabs, two, check)
                    root.Controls.Add(tabs)
                    two.Hide()
                End Using
                CheckOverviewTotals(root, tabs, game1, game2, check, render)
                tabs.SelectedIndex = 1
                check(formType.GetMethod("HotkeyController", Members).Invoke(root, Nothing) Is game1, "Toggle hotkey resolves to the selected numbered tab")
                formType.GetMethod("StopPressing", Members).Invoke(game1, {"Stopped."})
                Dim count2 = two.Received.Count
                Application.DoEvents()
                Dim count1 = one.Received.Count
                check(WaitFor(Function() two.Received.Count > count2) AndAlso one.Received.Count = count1, "Stopping tab 1 leaves tab 2 running")
                tabs.SelectedIndex = 2
                two.Dispose()
                Sync(root, first, Launcher(2, replacement.Handle))
                Dim reopened = DirectCast(tabs.TabPages(2).Tag, SimpleKeyPresserForm)
                check(game2.IsDisposed AndAlso reopened IsNot game2 AndAlso Not CBool(formType.GetField("_running", Members).GetValue(reopened)) AndAlso
                      replacement.Received.Count = 0, "A reused tab number gets a fresh, stopped controller")
                Dim slotSettings = DirectCast(formType.GetField("_settings", Members).GetValue(reopened), KeyPresserSettings)
                check(slotSettings.Rules.Where(Function(rule) rule.Enabled).Single().Key = "2", "Reopening window 2 restores its own saved key settings")
                check(tabs.TabPages(2).Text = "2 · Mage" AndAlso slotSettings.Nickname = "Mage",
                    "A replacement game reloads its saved account nickname")
                formType.GetMethod("StartPressing", Members).Invoke(reopened, Nothing)
                check(WaitFor(Function() replacement.Received.Count > 0) AndAlso replacement.Received.All(Function(key) key = CInt(Keys.D2)),
                      "Starting the reused tab sends keys to the replacement HWND")
                formType.GetMethod("StartPressing", Members).Invoke(game1, Nothing)
                Dim stopAll = Message.Create(root.Handle, NativeMethods.WM_HOTKEY, New IntPtr(4102), IntPtr.Zero)
                formType.GetMethod("WndProc", Members).Invoke(root, New Object() {stopAll})
                check(Not CBool(formType.GetField("_running", Members).GetValue(game1)) AndAlso
                      Not CBool(formType.GetField("_running", Members).GetValue(reopened)), "F10 stops both active sessions")
                Dim match = formType.GetMethod("MatchRepeatKeys", Members)
                Dim gamePath = CStr(formType.GetField("_settingsPath", Members).GetValue(game1))
                Dim otherPath = CStr(formType.GetField("_settingsPath", Members).GetValue(reopened))
                formType.GetMethod("StartPressing", Members).Invoke(game1, Nothing)
                match.Invoke(root, New Object() {"E", New SimpleKeyPresserForm() {game1}})
                check(WaitFor(Function() one.Received.Contains(CInt(Keys.E))) AndAlso
                      KeyPresserSettings.Load(gamePath).Rules.Where(Function(r) r.Enabled).Select(Function(r) r.Key).SequenceEqual({"1", "E"}) AndAlso
                      KeyPresserSettings.Load(otherPath).Rules.Where(Function(r) r.Enabled).Single().Key = "2",
                      "Matching one key updates a running game and saves only the selected tab and key")
                match.Invoke(root, New Object() {Nothing, New SimpleKeyPresserForm() {game1, reopened}})
                Dim copied = KeyPresserSettings.Load(otherPath)
                check(copied.Nickname = "Mage" AndAlso copied.Rules.Where(Function(r) r.Enabled).Single().Key = "E" AndAlso
                      copied.Rules.Single(Function(r) r.Key = "E").IntervalSeconds = 0.1D AndAlso
                      KeyPresserSettings.Load(gamePath).Rules.Where(Function(r) r.Enabled).Single().Key = "E",
                      "Matching all keys copies enabled and disabled rules to each selected tab and preserves its profile")
                Configure(root, "F")
                check(Not copied.Rules.Single(Function(r) r.Key = "F").Enabled AndAlso
                      Not DirectCast(formType.GetField("_settings", Members).GetValue(game1), KeyPresserSettings).Rules.Single(Function(r) r.Key = "F").Enabled,
                      "Later General edits do not propagate to matched tabs")
                CheckRecoveryMatch(root, game1, reopened, check)
                Using third As New Receiver
                    Sync(root, first, Launcher(2, replacement.Handle), Launcher(3, third.Handle))
                    Configure(reopened, "F10")
                    Dim editors = DirectCast(formType.GetField("_keyTable", Members).GetValue(reopened), TableLayoutPanel)
                    Dim idleInterval = editors.Controls.OfType(Of NumericUpDown)().Single(Function(c) c.AccessibleName = "Interval for 5 in seconds")
                    idleInterval.Value = 71.5D
                    Dim alert = DirectCast(formType.GetField("_disconnectWatch", Members).GetValue(reopened), PixelWatchControl)
                    alert.LoadRule(New PixelTriggerRule With {.Enabled = True, .HasPoint = True, .UsePixelCoordinates = True,
                        .PixelX = 51, .PixelY = 19, .Red = 198, .Green = 37, .Blue = 165, .Tolerance = 11})
                    Dim buttons = ModernUiChecks.Descendants(reopened).OfType(Of Button)().Where(Function(b) b.Text = "Match to tabs…").ToArray()
                    For pass = 0 To buttons.Length
                        Dim combined = pass = buttons.Length
                        Dim button = buttons(Math.Min(pass, buttons.Length - 1))
                        If combined Then
                            Dim sectionCopy = KeyPresserSettings.Load(gamePath)
                            check(sectionCopy.DisconnectPixel.Enabled AndAlso sectionCopy.DisconnectPixel.PixelX = 51 AndAlso
                                  sectionCopy.Rules.Single(Function(r) r.Key = "5").IntervalSeconds = 71.5D,
                                  "Section defaults include the reconnect sample and the interval of an unchecked repeat key")
                            alert.SetSampledPixel(New Drawing.Point(53, 20), Drawing.Color.FromArgb(205, 35, 163))
                            idleInterval.Value = 72.5D
                        End If
                        Dim isRepeat = button.AccessibleName = "Match repeat keys to tabs"
                        reopened.BeginInvoke(New Action(Sub()
                            Dim dialog = Application.OpenForms.Cast(Of Form)().Single(Function(f) f.Modal)
                            Try
                                Dim controls = ModernUiChecks.Descendants(dialog)
                                Dim targets = controls.OfType(Of CheckedListBox)().Single()
                                check(dialog.Text.EndsWith("2 · Mage") AndAlso targets.Items.Cast(Of String)().SequenceEqual({"1", "3"}),
                                      "Numbered match dialog names its source and lists the other two games")
                                targets.SetItemChecked(1, False)
                                Dim choices = controls.OfType(Of ComboBox)().Single()
                                check(CStr(choices.SelectedItem) = If(isRepeat, $"All {KeyPresserSettings.SupportedKeys.Count} keys", If(dialog.Text.StartsWith("Match text"), "Text triggers", "All recovery and alert settings")),
                                      "Match defaults to every setting in the source section")
                                If isRepeat Then check(choices.Items.Contains("F1") AndAlso choices.Items.Contains("F10"), "Individual function skills are available in the match dialog")
                                If combined Then choices.SelectedItem = "All repeat keys, recovery, alerts and mob targets"
                                controls.OfType(Of Button)().Single(Function(b) b.Text = "Match now").PerformClick()
                            Finally
                                If dialog.DialogResult = DialogResult.None Then dialog.DialogResult = DialogResult.Cancel
                            End Try
                        End Sub))
                        GetType(Button).GetMethod("OnClick", Members).Invoke(button, {EventArgs.Empty})
                    Next
                    Dim peer = KeyPresserSettings.Load(gamePath)
                    Dim other = KeyPresserSettings.Load(Path.Combine(directory.FullName, "games", "3.json"))
                    check(peer.Rules.Single(Function(r) r.Key = "F10").Enabled AndAlso peer.Rules.Single(Function(r) r.Key = "F10").IntervalSeconds = 0.1D AndAlso peer.ManaPixel.Bar IsNot Nothing AndAlso
                          peer.ManaPixel.Bar.ReserveBelow = 30 AndAlso
                          Not other.Rules.Single(Function(r) r.Key = "F10").Enabled AndAlso other.ManaPixel.Bar Is Nothing,
                          "Both match buttons copy from tab 2 to selected tab 1 and leave unchecked tab 3 alone")
                    check(peer.DisconnectPixel.Enabled AndAlso peer.DisconnectPixel.UsePixelCoordinates AndAlso
                          peer.DisconnectPixel.PixelX = 53 AndAlso peer.DisconnectPixel.PixelY = 20 AndAlso
                          peer.DisconnectPixel.ReferenceColor() = Drawing.Color.FromArgb(205, 35, 163) AndAlso peer.DisconnectPixel.Tolerance = 11 AndAlso
                          peer.HealthPixel.Key = "R" AndAlso peer.HealthPixel.CooldownSeconds = 6.5D AndAlso peer.CriticalPixel.Key = "8" AndAlso
                          peer.ExpPixel.Bar.FillArgb = Drawing.Color.Gold.ToArgb() AndAlso Not peer.Rules.Single(Function(r) r.Key = "5").Enabled AndAlso
                          peer.Rules.Single(Function(r) r.Key = "5").IntervalSeconds = 72.5D AndAlso Not other.DisconnectPixel.Enabled,
                          "One combined match copies updated reconnect settings, all bar rules and disabled repeat intervals")
                    Dim previousProfile = File.ReadAllText(gamePath)
                    idleInterval.Value = 99D
                    alert.SetSampledPixel(New Drawing.Point(8191, 20), Drawing.Color.Magenta)
                    formType.GetMethod("MatchAllSettings", Members).Invoke(reopened, New Object() {New SimpleKeyPresserForm() {game1}})
                    check(File.ReadAllText(gamePath) = previousProfile,
                          "An invalid reconnect point skips the entire combined match, including changed repeat timers")
                End Using
                Sync(root, first)
                check(tabs.TabCount = 2 AndAlso tabs.TabPages(1).Tag Is game1 AndAlso reopened.IsDisposed, "Closing one game removes only its tab")
                Sync(root)
            End Using
        Finally
            directory.Delete(recursive:=True)
        End Try
    End Sub

    Private Sub CheckSessionActivation(root As SimpleKeyPresserForm, tabs As TabControl, target As Form, check As Action(Of Boolean, String))
        Dim t = root.GetType()
        Dim session = DirectCast(t.GetField("_sessionPage", Members).GetValue(root), SessionPage)
        Dim features = DirectCast(session.Parent, TabControl)
        Dim tracker = DirectCast(t.GetField("_statistics", Members).GetValue(root), SessionStatistics)
        Dim status = DirectCast(t.GetField("_status", Members).GetValue(root), Label)
        tracker.Record(2, "Archer", SessionEvent.Note)
        tracker.Record(2, "Former", SessionEvent.Note)
        tracker.Record(7, "Closed", SessionEvent.Note)
        features.SelectedTab = session
        session.RefreshStatistics()
        Dim body = session.Controls.OfType(Of TableLayoutPanel)().Single()
        Dim rows = DirectCast(body.GetControlFromPosition(0, 1), SessionPage.SessionGrid(Of SessionStatistics.Totals))
        Dim history = DirectCast(body.GetControlFromPosition(0, 4), DataGridView)
        Dim filter = ModernUiChecks.Descendants(session).OfType(Of ComboBox)().Single()
        Dim doubleClick As Action(Of DataGridView, Integer, Integer) = Sub(grid, row, column)
            Dim mouse As New MouseEventArgs(MouseButtons.Left, 2, 5, 5, 0)
            GetType(DataGridView).GetMethod("OnCellMouseDoubleClick", Members).Invoke(grid,
                {New DataGridViewCellMouseEventArgs(column, row, 5, 5, mouse)})
        End Sub
        rows.SetSort(0, SortOrder.Ascending)
        Dim indexFor As Func(Of String, Integer) = Function(name) rows.Rows.Cast(Of DataGridViewRow)().
            Single(Function(row) DirectCast(row.Tag, SessionStatistics.Totals).Name = name).Index
        target.WindowState = FormWindowState.Minimized
        doubleClick(rows, -1, 0)
        check(NativeMethods.IsIconic(target.Handle), "Double-clicking a Session column header leaves the game minimized")
        doubleClick(rows, indexFor("Former"), 0)
        check(NativeMethods.IsIconic(target.Handle) AndAlso status.Text.Contains("different character"),
              "A previous character in a reused slot cannot bring the current game forward")
        doubleClick(rows, indexFor("Closed"), 0)
        check(status.Text.Contains("no longer open"), "A closed Session row reports its unavailable game")
        doubleClick(rows, indexFor("Archer"), 0)
        Dim restored As Func(Of Boolean) = Function() NativeMethods.GetForegroundWindow() = target.Handle AndAlso Not NativeMethods.IsIconic(target.Handle)
        check(WaitFor(restored) AndAlso tabs.SelectedIndex = 0 AndAlso features.SelectedTab Is session AndAlso status.Text.Contains("Archer"),
              "Double-clicking a sorted Session character restores its game and keeps General and Session selected")
        filter.SelectedItem = rows.Rows(indexFor("Archer")).Tag
        target.WindowState = FormWindowState.Minimized
        doubleClick(history, 0, 1)
        check(WaitFor(restored) AndAlso rows.RowCount = 1 AndAlso features.SelectedTab Is session,
              "Double-clicking filtered Session history brings the matching game forward without resetting the filter")
        filter.SelectedIndex = 0
        features.SelectedIndex = 0
    End Sub

    Private Sub CheckOverviewTotals(root As SimpleKeyPresserForm, tabs As TabControl, first As SimpleKeyPresserForm,
                                    second As SimpleKeyPresserForm, check As Action(Of Boolean, String), render As Boolean)
        Dim t = root.GetType()
        Dim live = DirectCast(t.GetField("_livePage", Members).GetValue(root), LivePreviewPage)
        Dim features = DirectCast(live.Parent, TabControl)
        Dim dashboard = DirectCast(t.GetField("_accountList", Members).GetValue(root), ListView)
        Dim dashboardTotal = DirectCast(t.GetField("_oroSummary", Members).GetValue(root), Label)
        Dim totals = live.Controls.OfType(Of Label)().Where(Function(l) l.AccessibleName = "Total Oro").ToArray()
        check(totals.Length = 1 AndAlso totals(0) IsNot dashboardTotal AndAlso totals(0).Dock = DockStyle.Bottom,
              "Live preview has one bottom-docked Total Oro label of its own")
        If totals.Length <> 1 Then Return
        Dim total = totals(0)
        Dim session = DirectCast(t.GetField("_sessionPage", Members).GetValue(root), SessionPage)
        Dim sessionTotal = session.Controls.OfType(Of Label)().Single(Function(l) l.AccessibleName = "Total Oro")
        Dim loot = DirectCast(t.GetField("_lootPage", Members).GetValue(root), LootPage)
        Dim lootTotal = loot.Controls.OfType(Of Label)().Single(Function(l) l.AccessibleName = "Total Oro")
        Dim lootViews = loot.Controls.OfType(Of TabControl)().Single()
        Dim body = session.Controls.OfType(Of TableLayoutPanel)().Single()
        Dim filter = ModernUiChecks.Descendants(session).OfType(Of ComboBox)().Single()
        Dim board = DirectCast(live.GetType().GetField("_board", Members).GetValue(live), Panel)
        Dim startButton = DirectCast(t.GetField("_start", Members).GetValue(root), Button)
        Dim stopButton = DirectCast(t.GetField("_stop", Members).GetValue(root), Button)
        Dim scope = DirectCast(t.GetField("_accountRunScope", Members).GetValue(root), Label)
        Dim row = startButton.Parent
        Dim launch = row.Controls.OfType(Of Button)().Single(Function(b) b.Text = "Launch all saved")
        Dim close = row.Controls.OfType(Of Button)().Single(Function(b) b.Text = "Force close all games")
        Dim buttons = {startButton, stopButton, launch, close}
        Dim refresh As Action = Sub() t.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
        Dim balance = t.GetField("_oro", Members), readAt = t.GetField("_oroReadAt", Members)
        Dim miniField = t.GetField("_miniPanel", Members), previousMini = miniField.GetValue(root)

        ' Exercise the real General layout without starting the main form or live captures.
        Using host As New UserControl With {.Size = New Drawing.Size(960, 840), .Font = root.Font},
              mini As New MiniControlPanel(Nothing, Nothing, Nothing, Nothing, Nothing)
            host.Controls.Add(tabs)
            Try
                host.CreateControl()
                tabs.SelectedIndex = 0
                features.SelectedIndex = 0
                balance.SetValue(first, 27930L)
                balance.SetValue(second, 10L)
                readAt.SetValue(first, Environment.TickCount64)
                readAt.SetValue(second, Environment.TickCount64)
                refresh()
                Dim expected = dashboardTotal.Text
                features.SelectedTab = live
                miniField.SetValue(root, mini)
                Dim miniLabels = ModernUiChecks.Descendants(mini).OfType(Of Label)()
                Dim miniTotal = miniLabels.Single(Function(l) l.AccessibleName = "Total Oro")
                Dim miniRate = miniLabels.Single(Function(l) l.AccessibleName = "Oro/hour")
                refresh()
                check(live.Visible AndAlso total.Visible AndAlso Not dashboard.Visible AndAlso total.Text = expected AndAlso
                      total.Text.Contains("Total Oro  27,940") AndAlso total.Text.Contains("Oro/hora  5,400"),
                      "Live preview shows the same balance and combined hourly rate as Dashboard")
                check(Not dashboard.Visible AndAlso miniTotal.Text = "27,940" AndAlso miniRate.Text = "5,400",
                      "Mini panel shows both accounts' combined Oro and hourly rate with Dashboard hidden")

                readAt.SetValue(first, Environment.TickCount64 - OroProgress.ReadingLifetimeMs - 1)
                balance.SetValue(second, 0L)
                refresh()
                check(Not dashboard.Visible AndAlso total.Text.Contains("Total Oro  0") AndAlso total.Text.Contains("1 of 2") AndAlso
                      total.Text.Contains("Oro/hora  1,800"), "Live preview counts zero and excludes a stale balance and its hourly rate")
                check(miniTotal.Text = "0" AndAlso miniRate.Text = "1,800",
                      "Mini panel keeps a fresh zero and excludes the stale balance and its rate")
                features.SelectedTab = session
                check(sessionTotal.Visible AndAlso sessionTotal.Text = total.Text,
                      "Session opens with the same partial balance and hourly rate as Live preview")
                features.SelectedTab = loot
                check(lootTotal.Visible AndAlso lootTotal.Text = total.Text,
                      "Valuable Loot opens with the same partial balance and hourly rate as Live preview")
                lootViews.SelectedIndex = 1
                readAt.SetValue(second, Environment.TickCount64 - OroProgress.ReadingLifetimeMs - 1)
                refresh()
                check(lootTotal.Text = dashboardTotal.Text AndAlso lootTotal.Text.Contains("0 of 2") AndAlso
                      lootTotal.Text.Contains("Oro/hora  —"), "Daily history clears stale Oro while Dashboard is hidden")
                features.SelectedTab = session
                filter.SelectedIndex = 1
                readAt.SetValue(second, readAt.GetValue(first))
                refresh()
                check(sessionTotal.Text = total.Text AndAlso sessionTotal.Text.Contains("Oro/hora  —"),
                      "Session clears stale readings while Live preview and Dashboard are hidden")
                check(miniTotal.Text = "—" AndAlso miniRate.Text = "—",
                      "Mini panel clears both numbers when no fresh Oro readings remain")
                balance.SetValue(first, 30123L)
                readAt.SetValue(first, Environment.TickCount64)
                readAt.SetValue(second, Environment.TickCount64)
                refresh()
                check(Not dashboard.Visible AndAlso total.Text.Contains("Total Oro  30,123") AndAlso Not total.Text.Contains("1 of 2") AndAlso
                      total.Text.Contains("Oro/hora  5,400"), "Fresh balances and both hourly rates return without opening Dashboard")
                check(Not dashboard.Visible AndAlso miniTotal.Text = "30,123" AndAlso miniRate.Text = "5,400",
                      "Mini panel restores totals when both readings become fresh again")
                check(filter.SelectedIndex = 1 AndAlso sessionTotal.Text = total.Text,
                      "Filtering Session to one character keeps both accounts in the Oro footer")
                features.SelectedTab = loot
                Dim lootFilter = ModernUiChecks.Descendants(lootViews.SelectedTab).OfType(Of ComboBox)().Single()
                lootFilter.SelectedIndex = lootFilter.Items.Add("2 · Archer")
                refresh()
                check(lootTotal.Text = total.Text AndAlso lootTotal.Text.Contains("30,123") AndAlso lootTotal.Text.Contains("5,400"),
                      "Filtering Daily history to the zero-balance game keeps both games in the Valuable Loot footer")
                lootFilter.SelectedIndex = 0
                filter.SelectedIndex = 0
                features.SelectedTab = live

                For Each size In {New Drawing.Size(744, 601), New Drawing.Size(960, 840)}
                    host.Size = size
                    host.PerformLayout()
                    live.PerformLayout()
                    Dim visible = ModernUiChecks.Descendants(tabs.TabPages(0)).OfType(Of Button)().Where(
                        Function(b) b.Visible AndAlso {"Start", "Stop", "Launch all saved", "Force close all games"}.Contains(b.Text)).ToArray()
                    Dim viewport = host.RectangleToScreen(host.ClientRectangle)
                    Dim controls As Control() = {startButton, stopButton, launch, close, scope}
                    check(visible.SequenceEqual(buttons) AndAlso scope.Text.Contains("2/2 running") AndAlso
                          controls.All(Function(c) c.Visible AndAlso c.Parent Is row AndAlso row.ClientRectangle.Contains(c.Bounds) AndAlso
                              viewport.Contains(c.RectangleToScreen(c.ClientRectangle)) AndAlso
                              Not controls.Any(Function(other) other IsNot c AndAlso other.Bounds.IntersectsWith(c.Bounds))) AndAlso
                          board.Visible AndAlso board.Height > 0 AndAlso board.Bottom <= total.Top AndAlso live.ClientRectangle.Contains(total.Bounds) AndAlso
                          total.Height >= total.Font.Height AndAlso total.Width >= TextRenderer.MeasureText(total.Text, total.Font).Width AndAlso
                          total.RectangleToScreen(total.ClientRectangle).Bottom <= row.RectangleToScreen(row.ClientRectangle).Top,
                          $"Live preview keeps totals clear of the grid and one shared General control row at {size.Width}x{size.Height}")
                    Dim previewBounds = total.Bounds
                    features.SelectedTab = session
                    check(sessionTotal.Visible AndAlso sessionTotal.Dock = DockStyle.Bottom AndAlso body.Bottom <= sessionTotal.Top AndAlso
                          sessionTotal.Bounds = previewBounds AndAlso sessionTotal.Padding = total.Padding AndAlso sessionTotal.ForeColor = UiTheme.Warning,
                          $"Session keeps the gold footer below history at the Live preview position at {size.Width}x{size.Height}")
                    features.SelectedTab = loot
                    For Each view As TabPage In lootViews.TabPages
                        lootViews.SelectedTab = view
                        Dim grid = view.Controls.OfType(Of DataGridView)().Single()
                        check(lootTotal.Visible AndAlso lootTotal.Dock = DockStyle.Bottom AndAlso lootTotal.Bounds = previewBounds AndAlso
                              lootTotal.Padding = total.Padding AndAlso lootTotal.ForeColor = UiTheme.Warning AndAlso
                              lootViews.Bottom <= lootTotal.Top AndAlso grid.Visible AndAlso grid.Height > grid.ColumnHeadersHeight,
                              $"Valuable Loot keeps the gold footer clear of {view.Text} at the Live preview position at {size.Width}x{size.Height}")
                        If render Then
                            Using image As New Drawing.Bitmap(host.Width, host.Height)
                                host.DrawToBitmap(image, host.ClientRectangle)
                                Dim folder = IO.Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "layout"))
                                image.Save(Path.Combine(folder.FullName, $"loot-totals-{size.Width}-{lootViews.SelectedIndex}.png"), Drawing.Imaging.ImageFormat.Png)
                            End Using
                        End If
                    Next
                    features.SelectedTab = live
                Next
                If render Then
                    Using image As New Drawing.Bitmap(host.Width, host.Height)
                        host.DrawToBitmap(image, host.ClientRectangle)
                        Dim folder = IO.Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "layout"))
                        image.Save(Path.Combine(folder.FullName, "live-preview-totals.png"), Drawing.Imaging.ImageFormat.Png)
                        features.SelectedTab = session
                        host.DrawToBitmap(image, host.ClientRectangle)
                        image.Save(Path.Combine(folder.FullName, "session-totals.png"), Drawing.Imaging.ImageFormat.Png)
                    End Using
                End If
            Finally
                miniField.SetValue(root, previousMini)
                features.SelectedIndex = 0
                root.Controls.Add(tabs)
            End Try
        End Using
    End Sub

    Private Sub CheckRecoveryMatch(root As SimpleKeyPresserForm, running As SimpleKeyPresserForm,
                                   stopped As SimpleKeyPresserForm, check As Action(Of Boolean, String))
        Dim t = root.GetType()
        Dim flags = t.GetNestedType("RecoveryRules", BindingFlags.NonPublic)
        Dim match = t.GetMethod("MatchRecoveryRules", Members)
        Dim health = DirectCast(t.GetField("_healthWatch", Members).GetValue(root), PixelWatchControl)
        Dim mana = DirectCast(t.GetField("_manaWatch", Members).GetValue(root), PixelWatchControl)
        Dim critical = DirectCast(t.GetField("_criticalWatch", Members).GetValue(root), PixelWatchControl)
        Dim hp As New PixelTriggerRule With {.Enabled = True, .HasPoint = True, .UsePixelCoordinates = True,
            .PixelX = 12, .PixelY = 18, .Red = 213, .Green = 34, .Blue = 45, .Tolerance = 8, .CooldownSeconds = 6.5D, .Key = "R"}
        health.LoadRule(hp)
        Dim mp As New PixelTriggerRule With {.Enabled = True, .HasPoint = True, .RelativeX = 0.25, .RelativeY = 0.5,
            .Blue = 207, .Tolerance = 14, .CooldownSeconds = 4D, .Key = "E"}
        mana.LoadRule(mp)
        Dim runningPath = CStr(t.GetField("_settingsPath", Members).GetValue(running))
        Dim stoppedPath = CStr(t.GetField("_settingsPath", Members).GetValue(stopped))
        match.Invoke(root, New Object() {[Enum].Parse(flags, "Mana"), "Mana", New SimpleKeyPresserForm() {running}})
        Dim saved = KeyPresserSettings.Load(runningPath)
        check(saved.ManaPixel.Enabled AndAlso saved.ManaPixel.HasPoint AndAlso Not saved.ManaPixel.UsePixelCoordinates AndAlso
              saved.ManaPixel.RelativeX = 0.25 AndAlso saved.ManaPixel.RelativeY = 0.5 AndAlso saved.ManaPixel.Blue = 207 AndAlso
              saved.ManaPixel.Key = "E" AndAlso saved.ManaPixel.CooldownSeconds = 4D AndAlso saved.ManaPixel.Tolerance = 14 AndAlso
              Not saved.HealthPixel.Enabled AndAlso Not KeyPresserSettings.Load(stoppedPath).ManaPixel.Enabled,
              "Matching only mana copies its full relative calibration to only the selected game")
        Dim schedule = DirectCast(t.GetField("_schedule", Members).GetValue(running), KeyPressSchedule)
        check(schedule.NextDueKey(Long.MaxValue) Is Nothing AndAlso CBool(t.GetField("_running", Members).GetValue(running)) AndAlso
              t.GetField("_backgroundCapture", Members).GetValue(running) IsNot Nothing,
              "Live match starts pixel capture and reserves the mana key from the repeat schedule")
        hp.PixelX = 8191
        health.LoadRule(hp)
        match.Invoke(root, New Object() {[Enum].Parse(flags, "Health, Mana"), "Health and mana", New SimpleKeyPresserForm() {stopped}})
        check(Not KeyPresserSettings.Load(stoppedPath).ManaPixel.Enabled, "An out-of-bounds health match skips the entire destination update")
        hp.PixelX = 12
        health.LoadRule(hp)
        critical.LoadRule(New PixelTriggerRule With {.Enabled = True, .HasPoint = True, .Red = 198, .Key = "8", .CooldownSeconds = 7D})
        match.Invoke(root, New Object() {[Enum].Parse(flags, "Health, Mana, Critical"), "All recovery rules", New SimpleKeyPresserForm() {running, stopped}})
        For Each path In {runningPath, stoppedPath}
            saved = KeyPresserSettings.Load(path)
            check(saved.HealthPixel.Enabled AndAlso saved.HealthPixel.UsePixelCoordinates AndAlso saved.HealthPixel.PixelX = 12 AndAlso
                  saved.HealthPixel.PixelY = 18 AndAlso saved.HealthPixel.ReferenceColor() = hp.ReferenceColor() AndAlso
                  saved.HealthPixel.Key = "R" AndAlso saved.HealthPixel.CooldownSeconds = 6.5D AndAlso saved.HealthPixel.Tolerance = 8 AndAlso
                  saved.CriticalPixel.Red = 198 AndAlso saved.CriticalPixel.CooldownSeconds = 7D AndAlso
                  saved.ManaPixel.Enabled AndAlso Not saved.DisconnectPixel.Enabled AndAlso saved.Rules.Single(Function(r) r.Key = "E").Enabled,
                  "Matching all recovery rules persists the absolute sample and preserves unrelated rules")
        Next
        hp.Key = "1"
        health.LoadRule(hp)
        Dim targetWatch = DirectCast(t.GetField("_healthWatch", Members).GetValue(running), PixelWatchControl)
        check(targetWatch.ReadRule().Key = "R", "Later edits in General do not propagate to a matched recovery rule")
        mp.Bar = New BarCalibration With {.StartX = 4, .StartY = 7, .EndX = 35, .EndY = 7,
            .FullColors = Enumerable.Repeat(Drawing.Color.Blue.ToArgb(), 100).ToArray(), .StartBelow = 20, .RecoverTo = 45,
            .ReserveBelow = 30, .OffensiveKeys = {"F", "F8"}}
        mana.LoadRule(mp)
        Dim experience = DirectCast(t.GetField("_expWatch", Members).GetValue(root), PixelWatchControl)
        Dim buffs = DirectCast(t.GetField("_buffWatches", Members).GetValue(root), PixelWatchControl())
        Dim buffWatch = buffs(0)
        experience.AlertMinutes.Value = 7
        Using picture As New Drawing.Bitmap(128, 64)
            picture.SetPixel(6, 12, Drawing.Color.Gold)
            experience.SetBar(New Drawing.Rectangle(3, 10, 100, 5), New Drawing.Point(6, 12), picture)
            buffWatch.SetIcon(New Drawing.Rectangle(3, 8, 9, 9), picture)
            buffs(6).SetIcon(New Drawing.Rectangle(30, 8, 9, 9), picture)
        End Using
        Dim textSettings As New TextWatchSettings With {.Area = New Drawing.Rectangle(2, 3, 60, 15), .GoldText = False, .GreenText = True}
        textSettings.Rules.Add(New GameTextRule With {.Enabled = True, .Phrase = "Gano # oro", .Key = "F9"})
        textSettings.Warnings.Area = New Drawing.Rectangle(3, 4, 41, 15)
        textSettings.Warnings.Rules.Add(New GameTextRule With {.Phrase = "warning", .Enabled = True, .Action = GameTextRule.PauseBuffs})
        textSettings.WatchInventory = True
        textSettings.Inventory.Area = New Drawing.Rectangle(5, 4, 12, 12)
        textSettings.WarnBelow = 17
        t.GetMethod("LoadTextControls", Members).Invoke(root, {textSettings})
        match.Invoke(root, New Object() {[Enum].Parse(flags, "Mana, Experience, Buff, TextTriggers"), "Mana, EXP, buff and text", New SimpleKeyPresserForm() {stopped}})
        Dim matched = KeyPresserSettings.Load(stoppedPath)
        Dim backupPath = IO.Path.Combine(IO.Path.GetDirectoryName(stoppedPath), "bar-backup.json")
        ProfileBackup.Export(backupPath, matched)
        Dim restored As New KeyPresserSettings
        ProfileBackup.Restore(backupPath, restored)
        Dim bar = restored.ManaPixel.Bar
        check(restored.TextWatch.Area = textSettings.Area AndAlso Not restored.TextWatch.GoldText AndAlso restored.TextWatch.GreenText AndAlso
              restored.TextWatch.Rules.Single().Phrase = "Gano # oro" AndAlso restored.TextWatch.Rules.Single().Key = "F9",
              "Text area, filter and phrase-to-key actions survive match, profile save and backup restore")
        check(restored.TextWatch.Warnings.Area = textSettings.Warnings.Area AndAlso restored.TextWatch.Warnings.Rules.Single().Action = GameTextRule.PauseBuffs AndAlso
              restored.TextWatch.WatchInventory AndAlso restored.TextWatch.WarnBelow = 17 AndAlso restored.TextWatch.Inventory.Area = textSettings.Inventory.Area,
              "Per-region actions and inventory thresholds transfer between accounts and through backups")
        check(restored.NoProgressMinutes = 7 AndAlso restored.BuffPixel.Icon IsNot Nothing AndAlso
              restored.BuffPixel.Icon.Colors.SequenceEqual(buffWatch.ReadRule().Icon.Colors) AndAlso restored.AdditionalBuffs(5).Icon.X = 30,
              "EXP alert interval and buff signatures through slot seven transfer between tabs and survive backup and restore")
        check(Not restored.ExpPixel.Enabled AndAlso restored.ExpPixel.Bar IsNot Nothing AndAlso
              restored.ExpPixel.Bar.SampleY.GetValueOrDefault() = 12 AndAlso restored.ExpPixel.Bar.FillArgb = Drawing.Color.Gold.ToArgb() AndAlso
              restored.ExpPixel.Bar.StartX = 3 AndAlso restored.ExpPixel.Bar.EndX = 102,
              "EXP area, row and sampled color transfer between tabs and survive backup and restore")
        check(bar IsNot Nothing AndAlso bar.StartBelow = 20 AndAlso bar.RecoverTo = 45 AndAlso bar.ReserveBelow = 30 AndAlso
              bar.EndX = 35 AndAlso bar.FullColors.SequenceEqual(mp.Bar.FullColors) AndAlso bar.OffensiveKeys.SequenceEqual({"F", "F8"}),
              "Match, export and restore preserve percentage calibration, recovery thresholds and reserve selections")
    End Sub

    Private Sub CheckDashboardColumns(directory As String, check As Action(Of Boolean, String))
        Dim path = IO.Path.Combine(directory, "dashboard-layout.json")
        Dim t = GetType(SimpleKeyPresserForm)
        Using first As New SimpleKeyPresserForm(), second As New SimpleKeyPresserForm()
            t.GetField("_settingsPath", Members).SetValue(first, path)
            Dim list = DirectCast(t.GetField("_accountList", Members).GetValue(first), ListView)
            Dim hwnd = list.Handle
            t.GetField("_loadingUi", Members).SetValue(first, False)
            list.Columns("Account").Width = list.LogicalToDeviceUnits(56)
            list.Columns("Oro").DisplayIndex = 0
            t.GetMethod("SaveSettings", Members).Invoke(first, Nothing)
            Dim saved = KeyPresserSettings.Load(path)
            check(list.AllowColumnReorder AndAlso saved.DashboardColumnOrder.First() = "Oro" AndAlso
                  saved.DashboardColumnWidths.GetValueOrDefault("Account") = 56, "Dashboard saves resized and reordered columns by name")
            t.GetField("_settings", Members).SetValue(second, saved)
            t.GetMethod("RestoreDashboardColumns", Members).Invoke(second, Nothing)
            Dim restored = DirectCast(t.GetField("_accountList", Members).GetValue(second), ListView)
            Dim restoredHandle = restored.Handle
            check(restored.Columns("Oro").DisplayIndex = 0 AndAlso restored.Columns("Account").Width = restored.LogicalToDeviceUnits(56) AndAlso
                  restored.Columns("Health").Index = 2, "A fresh dashboard restores the layout and keeps bar data bound to its original column")
        End Using
    End Sub

    Private Sub CheckBackup(directory As String, check As Action(Of Boolean, String))
        Dim path = IO.Path.Combine(directory, "profile.json")
        Dim source As New KeyPresserSettings With {.Nickname = "Healer", .ExpectedCharacterName = "One", .LoginLauncherPath = "local-path"}
        Dim slotPath = IO.Path.Combine(directory, "character-slot.json")
        File.WriteAllText(slotPath, "{""Nickname"":""Healer""}")
        check(KeyPresserSettings.Load(slotPath).AutoRespawn, "Existing slots without an auto-respawn preference default to enabled")
        check(KeyPresserSettings.Load(slotPath).ExpectedCharacterName = "", "Legacy slot nicknames do not become character names")
        source.Save(slotPath)
        check(KeyPresserSettings.Load(slotPath).ExpectedCharacterName = "One", "Expected character survives a settings reload")
        Dim names As New CharacterNameConfirmation()
        check(Not names.Observe("One", 100, 101) AndAlso Not names.Observe("One", 100, 110) AndAlso
              Not names.Observe("Two", 200, 202) AndAlso Not names.Observe("", 300, 301) AndAlso
              Not names.Observe("Two", 400, 410) AndAlso Not names.Observe("Two", 500, 8000) AndAlso
              Not names.Observe("Two", 9000, 9100) AndAlso names.Observe("Two", 14100, 14200),
              "Learning a slot needs two consecutive matching, fresh in-world readings")
        source.LauncherAccounts(1) = "fake-account-data"
        source.CriticalPixel.Enabled = True
        source.CriticalPixel.HasPoint = True
        source.CriticalPixel.UsePixelCoordinates = True
        source.CriticalPixel.PixelX = 52
        source.Rules(0).IntervalSeconds = 3.5D
        source.AutoRespawn = False
        ProfileBackup.Export(path, source)
        Dim json = File.ReadAllText(path)
        check(Not json.Contains("LauncherAccounts") AndAlso Not json.Contains("local-path") AndAlso Not json.Contains("fake-account-data"),
            "Portable profiles exclude credential storage and machine-specific launcher paths")
        Dim target As New KeyPresserSettings With {.LoginLauncherPath = "destination-path", .ExpectedCharacterName = "Two"}
        target.LauncherAccounts(8) = "keep"
        ProfileBackup.Restore(path, target)
        check(Not target.AutoRespawn, "A profile backup restores an explicit auto-respawn opt-out")
        Dim legacy = System.Text.Json.Nodes.JsonNode.Parse(json).AsObject()
        legacy.Remove("AutoRespawn")
        File.WriteAllText(path, legacy.ToJsonString())
        ProfileBackup.Restore(path, target)
        check(Not target.AutoRespawn, "A legacy profile backup preserves the destination's auto-respawn choice")
        check(target.ExpectedCharacterName = "Two" AndAlso Not json.Contains("ExpectedCharacterName"), "Restoring a portable profile preserves the slot's character")
        check(target.Nickname = "Healer" AndAlso target.CriticalPixel.PixelX = 52 AndAlso target.CriticalPixel.Enabled AndAlso
            target.Rules(0).IntervalSeconds = 3.5D AndAlso target.LauncherAccounts(8) = "keep" AndAlso target.LoginLauncherPath = "destination-path",
            "Profile restore transfers pixel and key settings and preserves destination login data")
        File.WriteAllText(path, "{}")
        Try
            ProfileBackup.Restore(path, target)
            check(False, "Incomplete backup is rejected")
        Catch ex As System.Text.Json.JsonException
            check(target.Nickname = "Healer", "Incomplete backup is rejected before changing profile settings")
        End Try
    End Sub

    Private Function Launcher(slot As Integer, hwnd As IntPtr) As LauncherWindowNumbering.NumberedLauncher
        Return New LauncherWindowNumbering.NumberedLauncher With {.Number = slot, .Pid = Environment.ProcessId, .Handle = hwnd, .Started = 1234}
    End Function

    Private Sub Sync(root As SimpleKeyPresserForm, ParamArray windows As LauncherWindowNumbering.NumberedLauncher())
        root.GetType().GetMethod("SyncGameTabs", Members).Invoke(root, New Object() {windows})
    End Sub

    Friend Sub ClickDashboardRow(dashboard As ListView, row As ListViewItem, Optional button As MouseButtons = MouseButtons.Left,
                                 Optional column As Integer = 0)
        Dim point As New Drawing.Point(5, dashboard.ClientRectangle.Bottom - 3)
        If row IsNot Nothing Then
            Dim bounds = row.SubItems(column).Bounds
            point = New Drawing.Point(bounds.Left + 5, bounds.Top + bounds.Height \ 2)
        End If
        If Not dashboard.ClientRectangle.Contains(point) OrElse dashboard.HitTest(point).Item IsNot row Then
            Throw New InvalidOperationException("The dashboard click fixture does not hit its intended row.")
        End If
        Dim clickArgs As New MouseEventArgs(button, 1, point.X, point.Y, 0)
        GetType(ListView).GetMethod("OnMouseClick", Members).Invoke(dashboard, {clickArgs})
    End Sub

    Private Sub Configure(game As SimpleKeyPresserForm, key As String)
        ' These receivers verify timer delivery and do not render a game target panel.
        DirectCast(game.GetType().GetField("_blockedMobs", Members).GetValue(game), TextBox).Clear()
        Dim table = DirectCast(game.GetType().GetField("_keyTable", Members).GetValue(game), TableLayoutPanel)
        table.Controls.OfType(Of CheckBox)().Single(Function(box) box.AccessibleName = "Enable " & key).Checked = True
        table.Controls.OfType(Of NumericUpDown)().Single(Function(interval) interval.AccessibleName = "Interval for " & key & " in seconds").Value = 0.1D
    End Sub

    Private Function WaitFor(condition As Func(Of Boolean)) As Boolean
        Dim elapsed = Stopwatch.StartNew()
        Do
            Application.DoEvents()
            If condition() Then Return True
            Threading.Thread.Sleep(10)
        Loop While elapsed.ElapsedMilliseconds < 3000
        Return False
    End Function
End Module
