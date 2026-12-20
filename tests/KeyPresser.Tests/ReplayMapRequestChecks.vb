Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Text.Json
Imports System.Windows.Forms
Imports TantraBot

Partial Friend Module RespawnRouteRecordingChecks
    Private Sub CheckReplayMapRequest(check As Action(Of Boolean, String), folder As String, windows As MapWindow(),
                                      target As LauncherWindowNumbering.NumberedLauncher)
        Dim spawn As New Point(310, 400), farm As New Point(325, 400)
        Dim plan As New RespawnPlan With {.Enabled = True, .Route = New List(Of Point) From {spawn, farm}, .ResumeHp = 65}
        File.WriteAllText(Path.Combine(folder, "return-9.json"), JsonSerializer.Serialize(plan))
        ' This account formerly selected keyboard movement. Replay must ignore that legacy flag.
        File.WriteAllText(Path.Combine(folder, "map-9.json"), "{""UseWasd"":true,""Waypoints"":[]}")
        Dim game = windows(0), other = windows(1)
        Dim otherKeys = other.MapKeyMessages.Count, startClicks = game.GroundClickCount
        Dim otherClicks = other.GroundClickCount, startReleases = game.GroundReleases
        Dim otherWalkKeys = other.WalkKeyMessages.Count, startWalkKeys = game.WalkKeyMessages.Count
        Dim startZoom = game.ZoomNotches, otherZoom = other.ZoomNotches
        Dim foregroundWalks = game.ForegroundWalkDowns
        game.MapKeyMessages.Clear()
        Dim keyPair = {NativeMethods.WM_KEYDOWN, NativeMethods.WM_KEYUP}
        Dim waitForSamples As Action = Sub()
            Dim elapsed = Stopwatch.StartNew()
            PumpUntil(windows, Function() elapsed.ElapsedMilliseconds >= 1500)
        End Sub
        Using stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CharacterHud.png"),
              dialogStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DeathDialogSample.png"),
              targetStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MobTargetHudSamples.png"),
              dialog As New Bitmap(dialogStream), characterHud As New Bitmap(stream), targetSamples As New Bitmap(targetStream),
              healthy As New Bitmap(characterHud.Width, 76), lowHp As New Bitmap(healthy.Size.Width, healthy.Size.Height),
              root As New SimpleKeyPresserForm, dialogTimer As New System.Windows.Forms.Timer With {.Interval = 100}
            Dim targetFooter As New Rectangle(0, characterHud.Height, characterHud.Width, healthy.Height - characterHud.Height)
            For Each hud In {healthy, lowHp}
                Using g = Graphics.FromImage(hud)
                    g.DrawImageUnscaled(characterHud, Point.Empty)
                    ' Zaku Gosu is an allowed target before death and after confirmed farm arrival.
                    g.DrawImage(targetSamples, targetFooter, targetFooter, GraphicsUnit.Pixel)
                End Using
            Next
            Using g = Graphics.FromImage(healthy), fill As New SolidBrush(Color.FromArgb(&HFFB40C04))
                g.FillRectangle(fill, 3, 23, 164, 1)
            End Using
            Using g = Graphics.FromImage(lowHp), fill As New SolidBrush(Color.FromArgb(&HFFB40C04))
                g.FillRectangle(Brushes.Black, 3, 23, 164, 1)
                g.FillRectangle(fill, 3, 23, 40, 1)
            End Using
            Dim slot As New LauncherWindowNumbering.NumberedLauncher With {.Number = 9, .Pid = target.Pid, .Started = target.Started, .Handle = target.Handle}
            Dim clients As New List(Of LauncherWindowNumbering.NumberedLauncher) From {slot}
            Dim formType = root.GetType()
            formType.GetField("_settingsPath", Members).SetValue(root, Path.Combine(Directory.GetParent(folder).FullName, "settings.json"))
            formType.GetMethod("InitializeGameTabs", Members).Invoke(root, Nothing)
            formType.GetMethod("SyncGameTabs", Members).Invoke(root, {clients})
            Dim tabs = DirectCast(formType.GetField("_gameTabs", Members).GetValue(root), TabControl)
            Dim session = DirectCast(tabs.TabPages(1).Tag, SimpleKeyPresserForm)
            Dim nav = DirectCast(formType.GetField("_map", Members).GetValue(session), MapNavigator)
            Dim poll = formType.GetMethod("PollGameDialogs", Members)
            Dim args As Object() = {clients, New Dictionary(Of Long, String)()}
            AddHandler dialogTimer.Tick, Sub() poll.Invoke(root, args)
            Dim keys = DirectCast(formType.GetField("_keyTable", Members).GetValue(session), TableLayoutPanel)
            keys.Controls.OfType(Of CheckBox)().Single(Function(box) box.AccessibleName = "Enable 1").Checked = True
            keys.Controls.OfType(Of NumericUpDown)().Single(Function(interval) interval.AccessibleName = "Interval for 1 in seconds").Value = 0.2D
            game.SetPosition(spawn)
            game.UnknownMap = False
            game.CoverCoordinates = False
            game.ShowInventoryCorner = False
            game.View = MapView.Hidden
            game.ToggleMapOnKey = True
            game.Hud = healthy
            Try
                other.Activate()
                formType.GetField("_confirmedWindowName", Members).SetValue(session, "seiya")
                RespawnMonitorChecks.FeedNativeHud(session, "seiya", True, Environment.TickCount64)
                formType.GetMethod("PollCharacterHud", Members).Invoke(session, Nothing)
                formType.GetMethod("StartPressing", Members).Invoke(session, Nothing)
                waitForSamples()
                check(Not nav.Visible AndAlso nav.RecordAfterRespawn AndAlso game.MapKeyMessages.Count = 0 AndAlso
                      game.CombatPresses > 0 AndAlso game.GroundClickCount = startClicks,
                      "A character attacks normally with a saved return, recording enabled, and its map closed")
                game.View = MapView.Expanded
                Dim hiddenDuringFarming = PumpUntil(windows, Function() game.View = MapView.Hidden)
                waitForSamples()
                check(hiddenDuringFarming AndAlso Not nav.Visible AndAlso game.MapKeyMessages.SequenceEqual(keyPair),
                      "Ordinary farming hides an open large map on its own character while the route tab is closed")
                game.MapKeyMessages.Clear()

                Dim state = DirectCast(GetType(MapNavigator).GetField("_returnState", Members).GetValue(nav), RespawnState)
                game.View = MapView.Expanded
                game.Hud = Nothing
                game.DeathDialog = dialog
                dialogTimer.Start()
                Dim accepted = PumpUntil(windows, Function() game.DeathClicks > 0)
                Dim attacksAtDeath = game.CombatPresses
                check(accepted AndAlso game.DeathClicks = 1 AndAlso nav.BlocksCombat AndAlso Not nav.RecordingRespawnRoute,
                      "The ordinary death monitor accepts the native notice once and hands the account to saved return immediately")
                If Not accepted Then Return
                waitForSamples()
                check(game.CombatPresses = attacksAtDeath AndAlso game.DeathClicks = 1 AndAlso game.GroundClickCount = startClicks AndAlso game.MapKeyMessages.Count = 0,
                      "A visible death notice holds map input, attacks and movement after Aceptar")
                other.Activate()
                game.WindowState = FormWindowState.Minimized
                Dim wasMinimized = NativeMethods.IsIconic(game.Handle)
                Dim restored = PumpUntil(windows, Function() Not NativeMethods.IsIconic(game.Handle))
                check(wasMinimized AndAlso restored AndAlso NativeMethods.GetForegroundWindow() <> game.Handle AndAlso
                      game.WalkKeyMessages.Count = startWalkKeys AndAlso game.GroundClickCount = startClicks AndAlso game.MapKeyMessages.Count = 0,
                      "A pending return restores a minimized game to read the spawn without activating or walking it")
                game.View = MapView.Hidden
                game.DeathDialog = Nothing
                game.Hud = lowHp
                Dim opened = PumpUntil(windows, Function() game.View = MapView.Expanded)
                check(opened AndAlso game.MapKeyMessages.SequenceEqual(keyPair.Concat(keyPair)) AndAlso state.Phase = RespawnPhase.AwaitSpawn AndAlso
                      game.GroundClickCount = startClicks, "Saved replay advances hidden to compact to large before verifying spawn")
                If Not opened Then Return
                Dim walking = PumpUntil(windows, Function() nav.ReturningToFarm)
                check(walking AndAlso state.Phase = RespawnPhase.Walking AndAlso state.ActiveMap = RespawnPlan.BuiltInMap AndAlso
                      Not nav.RecordingRespawnRoute AndAlso game.CombatPresses = attacksAtDeath,
                      $"The saved route starts after the large map confirms its spawn (phase {state.Phase}, {nav.RecoveryNotice})")
                If Not walking Then Return
                check(FindTrail(nav).AccessibleDescription.Contains($"Last verified X {spawn.X}, Y {spawn.Y}"),
                      "Automatic respawn playback starts the yellow trail at the character's observed spawn")

                Dim firstStep = PumpUntil(windows, Function() game.GroundReleases > startReleases)
                check(firstStep AndAlso game.ZoomNotches = startZoom + ExpectedFarmZoomEvents AndAlso other.ZoomNotches = otherZoom,
                      "Only the returning character receives the camera zoom before its first step")
                check(firstStep AndAlso game.ForegroundWalkDowns = foregroundWalks AndAlso NativeMethods.GetForegroundWindow() <> game.Handle AndAlso
                      game.WalkKeyMessages.Count = startWalkKeys AndAlso game.GroundClickCount = startClicks + 1 AndAlso other.GroundClickCount = otherClicks AndAlso
                      game.View = MapView.Expanded AndAlso game.MapKeyMessages.Count = 4 AndAlso other.WalkKeyMessages.Count = otherWalkKeys,
                      $"Legacy WASD replay sends one background mouse click to its own game (movement keys {game.WalkKeyMessages.Count - startWalkKeys}, M {game.MapKeyMessages.Count}, other clicks {other.GroundClickCount - otherClicks}, clicks {game.GroundClickCount - startClicks})")
                If Not firstStep Then Return
                ' Move partway along that step while closing the map in the mock game.
                game.SetPosition(New Point(spawn.X + 2, spawn.Y))
                game.View = MapView.Hidden
                game.ToggleMapOnKey = False
                Dim requested = PumpUntil(windows, Function() game.MapKeyMessages.Count >= 6)
                ' The map request proves that the capture loop has observed the
                ' hidden map. A last step may already have been in flight before it.
                Dim walkClicks = game.GroundClickCount
                Dim walkKeys = game.WalkKeyMessages.Count
                other.Activate()
                waitForSamples()
                check(requested AndAlso game.MapKeyMessages.SequenceEqual(Enumerable.Repeat(keyPair, 3).SelectMany(Function(messages) messages)) AndAlso
                      state.Phase = RespawnPhase.Walking AndAlso game.GroundClickCount = walkClicks AndAlso game.WalkKeyMessages.Count = walkKeys AndAlso
                      NativeMethods.GetForegroundWindow() <> game.Handle,
                      $"Missing coordinates request the map once and hold movement without taking focus (phase {state.Phase}, M {game.MapKeyMessages.Count}, focus {NativeMethods.GetForegroundWindow() = game.Handle}, added walk events {game.WalkKeyMessages.Count - walkKeys})")
                If Not requested Then Return
                check(nav.RecoveryNotice.Contains("Sent M") AndAlso nav.RecoveryNotice.Contains("hidden") AndAlso
                      nav.RecoveryNotice.Contains("Waypoint 1/1") AndAlso nav.RecoveryNotice.Contains("325 / 400") AndAlso
                      CStr(formType.GetMethod("FarmReturnReminder", Members).Invoke(session, Nothing)) = nav.RecoveryNotice,
                      "An ignored M press shows its wait and destination in the dashboard reminder and route status")
                game.View = MapView.Expanded
                game.ToggleMapOnKey = True
                Dim releases = game.GroundReleases
                Dim moved = PumpUntil(windows, Function() game.GroundReleases > releases)
                check(moved AndAlso game.ZoomNotches = startZoom + ExpectedFarmZoomEvents AndAlso other.ZoomNotches = otherZoom,
                      "Reopening the map mid-walk leaves both camera zoom levels alone")
                check(moved AndAlso game.WalkKeyMessages.Count = startWalkKeys AndAlso game.ForegroundWalkDowns = foregroundWalks AndAlso
                      other.GroundClickCount = otherClicks AndAlso NativeMethods.GetForegroundWindow() <> game.Handle,
                      "The next verified ground click keeps the character in the background and sends no movement keys")
                If Not moved Then Return
                Dim edge = farm - New Size(7, 0)
                game.SetPosition(edge)
                Dim arrived = PumpUntil(windows, Function() state.Phase = RespawnPhase.AwaitArrival)
                check(arrived AndAlso nav.BlocksCombat AndAlso game.CombatPresses = attacksAtDeath AndAlso
                      game.View = MapView.Expanded AndAlso game.MapKeyMessages.Count = 6,
                      "The large map stays open and attacks stay paused while verifying the farming area")
                If Not arrived Then Return
                ' Keep the respawn HUD at about 24% HP, below the saved 65% threshold.
                Dim otherAttacks = other.CombatPresses
                Dim resumed = PumpUntil(windows, Function() state.Phase = RespawnPhase.Monitoring AndAlso game.CombatPresses > attacksAtDeath AndAlso game.View = MapView.Hidden)
                waitForSamples()
                check(resumed AndAlso Not nav.BlocksCombat AndAlso Not nav.RecordingRespawnRoute AndAlso game.View = MapView.Hidden AndAlso
                      game.MapKeyMessages.Skip(6).SequenceEqual(keyPair) AndAlso other.MapKeyMessages.Count = otherKeys AndAlso other.CombatPresses = otherAttacks,
                      "Confirmed arrival seven units from the farm center closes the map once and resumes attacks at low HP only on the returning character")
                If Not resumed Then Return
                game.Hud = healthy
                check(FindTrail(nav).AccessibleDescription.Contains($"Last verified X {edge.X}, Y {edge.Y}"),
                      "The chart retains the actual stop seven units short of the center after playback hides the map")

                ' A player may click Aceptar while automatic clicking is disabled. The ordinary
                ' monitor still reports the death and the saved route still owns the return.
                Dim autoClick = DirectCast(formType.GetField("_autoRespawn", Members).GetValue(session), CheckBox)
                autoClick.Checked = False
                state = DirectCast(GetType(MapNavigator).GetField("_returnState", Members).GetValue(nav), RespawnState)
                Dim clicksBeforeManual = game.DeathClicks, keysBeforeManual = game.WalkKeyMessages.Count
                Dim groundBeforeManual = game.GroundClickCount
                game.View = MapView.Hidden
                game.ToggleMapOnKey = True
                game.Hud = Nothing
                game.DeathDialog = dialog
                Dim manualNotice = PumpUntil(windows, Function() root.Text.Contains("Death alert") AndAlso nav.BlocksCombat)
                check(manualNotice AndAlso game.DeathClicks = clicksBeforeManual AndAlso Not nav.RecordingRespawnRoute,
                      "A noticed death with automatic Aceptar disabled holds combat for a manual respawn")
                If Not manualNotice Then Return
                Dim manualAttacks = game.CombatPresses
                game.SetPosition(spawn)
                game.DeathDialog = Nothing
                game.Hud = lowHp
                ' As for automatic Aceptar, verify spawn separately from the camera sequence and first step.
                Dim manualSpawn = PumpUntil(windows, Function() state.Phase = RespawnPhase.Walking)
                check(manualSpawn AndAlso nav.BlocksCombat AndAlso game.CombatPresses = manualAttacks AndAlso
                      game.View = MapView.Expanded, $"Manual respawn confirms the map and spawn before resuming movement ({state.Phase}, {nav.RecoveryNotice})")
                If Not manualSpawn Then Return
                Dim manualReturn = PumpUntil(windows, Function() nav.ReturningToFarm AndAlso game.GroundClickCount > groundBeforeManual)
                Dim progress = $"phase {state.Phase}, map {game.View}, zoom {game.ZoomNotches - startZoom}, clicks {game.GroundClickCount - groundBeforeManual}, {nav.RecoveryNotice}"
                check(manualReturn AndAlso game.ZoomNotches = startZoom + 2 * ExpectedFarmZoomEvents AndAlso other.ZoomNotches = otherZoom,
                      $"A new return after manual respawn repeats zoom only in the returning character's window ({progress})")
                check(manualReturn AndAlso game.DeathClicks = clicksBeforeManual AndAlso game.CombatPresses = manualAttacks AndAlso Not nav.RecordingRespawnRoute,
                      "When the player clears the ordinary death notice, the saved route takes the first step before any combat key")
                If manualReturn Then
                    waitForSamples()
                    check((state.Phase = RespawnPhase.Walking OrElse state.Phase = RespawnPhase.AwaitWaypoint) AndAlso
                          nav.BlocksCombat AndAlso game.GroundClickCount > groundBeforeManual AndAlso game.CombatPresses = manualAttacks AndAlso
                          game.WalkKeyMessages.Count = keysBeforeManual AndAlso other.GroundClickCount = otherClicks AndAlso
                          game.View = MapView.Expanded AndAlso other.WalkKeyMessages.Count = otherWalkKeys,
                          $"Stationary background clicks keep the saved return active without combat or movement keys (phase {state.Phase}, {nav.RecoveryNotice})")
                End If
            Finally
                dialogTimer.Stop()
                formType.GetMethod("StopPressing", Members).Invoke(session, {"Test complete."})
                game.DeathDialog = Nothing
                game.ToggleMapOnKey = False
                game.Hud = Nothing
            End Try
        End Using
    End Sub
End Module
