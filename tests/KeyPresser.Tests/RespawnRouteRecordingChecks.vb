Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Text.Json
Imports System.Threading
Imports System.Windows.Forms
Imports TantraBot

Partial Friend Module RespawnRouteRecordingChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic

    Private Enum MapView
        Hidden
        Compact
        Expanded
    End Enum

    ' Draw the game's recognized Mandara landmark and native coordinate glyphs.
    ' Each recorder captures its own real HWND, including when another window covers it.
    Private Class MapWindow
        Inherits Form

        Public Position As Point
        Private ReadOnly _map As New Bitmap(MapNavigator.MapArea.Width, MapNavigator.MapArea.Height)
        Private ReadOnly _compact As New Bitmap(MapNavigator.CompactMapSize.Width, MapNavigator.CompactMapSize.Height)
        Public MapOrigin As Point
        Public View As MapView = MapView.Expanded
        Public UnknownMap As Boolean
        Public CoverCoordinates As Boolean
        Public ShowInventoryCorner As Boolean
        Public ToggleMapOnKey As Boolean
        Public Hud As Bitmap
        Public DeathDialog As Bitmap
        Public DeathClicks As Integer
        Public CombatPresses As Integer
        Public MapKeyMessages As New List(Of Integer)
        Public WalkKeyMessages As New List(Of Integer)
        Public ForegroundWalkDowns As Integer
        Public GroundClickCount As Integer
        Public GroundReleases As Integer
        Private _groundDown As IntPtr?
        Public CameraReleases As Integer
        Public ZoomNotches As Integer

        Public Sub New(initial As Point, mapOrigin As Point)
            Me.MapOrigin = mapOrigin
            Text = "NeoBot route recording test"
            AutoScaleMode = AutoScaleMode.None
            FormBorderStyle = FormBorderStyle.None
            ShowInTaskbar = False
            ClientSize = MapNavigator.GameSize
            StartPosition = FormStartPosition.Manual
            Location = Screen.PrimaryScreen.WorkingArea.Location
            DoubleBuffered = True
            Using stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MapReadoutSamples.png"),
                  samples As New Bitmap(stream), g = Graphics.FromImage(_compact)
                ' Native compact toolbar and X/Y have different offsets and glyphs from the large panel.
                g.DrawImage(samples, New Rectangle(0, 0, 76, 41), New Rectangle(0, 0, 76, 41), GraphicsUnit.Pixel)
                g.DrawImage(samples, New Rectangle(0, 158, 84, 16), New Rectangle(0, 43, 84, 16), GraphicsUnit.Pixel)
            End Using
            SetPosition(initial)
        End Sub

        Public Sub SetPosition(value As Point)
            Position = value
            Using g = Graphics.FromImage(_map)
                g.Clear(Color.FromArgb(52, 46, 36))
            End Using
            _map.SetPixel(36, 0, Color.FromArgb(&HFFD8CDAB))
            _map.SetPixel(42, 2, Color.FromArgb(&HFFE6E6D8))
            _map.SetPixel(112, 6, Color.FromArgb(&HFFD8DBC8))
            _map.SetPixel(0, 287, Color.FromArgb(&HFF8D7E64))
            _map.SetPixel(0, 289, Color.FromArgb(&HFF564D46))
            Dim x = 10
            For Each digit In $"{value.X}/{value.Y}"
                Dim glyph = If(digit = "/"c, "060001E00018",
                    CharacterNameReader.Glyphs.Value.First(Function(entry) entry.Value = digit.ToString()).Key)
                For column = 0 To glyph.Length - 1 Step 4
                    Dim bits = Convert.ToInt32(glyph.Substring(column, 4), 16)
                    For y = 0 To 12
                        If (bits And (1 << y)) <> 0 Then _map.SetPixel(x, 273 + y, Color.White)
                    Next
                    x += 1
                Next
                x += 1
            Next
            Invalidate()
        End Sub

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            e.Graphics.Clear(Color.FromArgb(42, 42, 42))
            If Hud IsNot Nothing Then e.Graphics.DrawImageUnscaled(Hud, Point.Empty)
            If ShowInventoryCorner Then
                Using gold As New SolidBrush(Color.FromArgb(&HFFC08B59)), shadow As New SolidBrush(Color.FromArgb(&HFF855320))
                    e.Graphics.FillRectangle(gold, 245, 82, 1, 1)
                    e.Graphics.FillRectangle(shadow, 247, 83, 1, 1)
                End Using
            End If
            If View = MapView.Compact Then
                e.Graphics.DrawImageUnscaled(_compact, MapOrigin)
            ElseIf View = MapView.Expanded Then
                e.Graphics.DrawImageUnscaled(_map, MapOrigin)
                If UnknownMap Then e.Graphics.FillRectangle(Brushes.Black, MapOrigin.X, MapOrigin.Y, _map.Width, 12)
                If CoverCoordinates Then e.Graphics.FillRectangle(Brushes.Black, MapOrigin.X, MapOrigin.Y + 269, _map.Width, 20)
                ' Native Buscar NPC toolbar remains visible if an inventory panel covers X/Y.
                Dim toolbar As New Point(MapOrigin.X + 6, MapOrigin.Y - MapNavigator.MapArea.Y + 7)
                For Each marker In {(0, 0, &HFFC08B59), (2, 1, &HFF855320), (49, 15, &HFFE5DBBA), (25, 17, &HFFE5DBBA), (190, 13, &HFF563F22)}
                    Using brush As New SolidBrush(Color.FromArgb(marker.Item3))
                        e.Graphics.FillRectangle(brush, toolbar.X + marker.Item1, toolbar.Y + marker.Item2, 1, 1)
                    End Using
                Next
            End If
            If DeathDialog IsNot Nothing Then
                e.Graphics.DrawImageUnscaled(DeathDialog, (ClientSize.Width - DeathDialog.Width) \ 2, (ClientSize.Height - DeathDialog.Height) \ 2)
            End If
            e.Graphics.FillRectangle(If((Environment.TickCount64 \ 45) Mod 2 = 0, Brushes.White, Brushes.Black), 1000, 100, 2, 2)
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = &H205 Then CameraReleases += 1
            If m.Msg = PreviewInput.Wheel Then
                ZoomNotches += 1
                Return
            End If
            If m.Msg = &H201 Then
                If DeathDialog IsNot Nothing Then
                    Dim coords = m.LParam.ToInt32()
                    Dim accept As New Rectangle(ClientSize.Width \ 2 + 52, ClientSize.Height \ 2 + 28, 65, 22)
                    If accept.Contains(coords And &HFFFF, coords >> 16) Then DeathClicks += 1
                Else
                    GroundClickCount += 1
                    _groundDown = m.LParam
                End If
            ElseIf m.Msg = &H202 AndAlso _groundDown.HasValue Then
                If _groundDown.Value = m.LParam Then GroundReleases += 1
                _groundDown = Nothing
            End If
            If m.Msg = NativeMethods.WM_KEYDOWN AndAlso m.WParam.ToInt64() = Keys.D1 Then CombatPresses += 1
            If (m.Msg = NativeMethods.WM_KEYDOWN OrElse m.Msg = NativeMethods.WM_KEYUP) AndAlso
                {Keys.W, Keys.A, Keys.S, Keys.D}.Contains(CType(m.WParam.ToInt32(), Keys)) Then
                WalkKeyMessages.Add(m.Msg)
                If m.Msg = NativeMethods.WM_KEYDOWN AndAlso NativeMethods.GetForegroundWindow() = Handle AndAlso
                    NativeMethods.GetAsyncKeyState(m.WParam.ToInt32()) < 0 Then ForegroundWalkDowns += 1
            End If
            If (m.Msg = NativeMethods.WM_KEYDOWN OrElse m.Msg = NativeMethods.WM_KEYUP) AndAlso m.WParam.ToInt64() = Keys.M Then
                MapKeyMessages.Add(m.Msg)
                If m.Msg = NativeMethods.WM_KEYUP AndAlso ToggleMapOnKey Then
                    Select Case View
                        Case MapView.Hidden
                            View = MapView.Compact
                        Case MapView.Compact
                            View = MapView.Expanded
                        Case MapView.Expanded
                            View = MapView.Hidden
                    End Select
                    Invalidate()
                End If
            End If
            MyBase.WndProc(m)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _compact.Dispose()
                _map.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class

    Public Sub Run(check As Action(Of Boolean, String), Optional replayOnly As Boolean = False, Optional visibilityOnly As Boolean = False)
        Dim directory = IO.Directory.CreateTempSubdirectory("NeoBot-route-recording-")
        Try
            Dim games = directory.CreateSubdirectory("games")
            If Not visibilityOnly Then
                CheckBreadcrumbGaps(check, games.FullName)
                CheckPlaybackTrail(check, games.FullName)
            End If
            Dim sixPlan = Path.Combine(games.FullName, "return-6.json")
            Dim twoPlan = Path.Combine(games.FullName, "return-2.json")
            Dim sixSpawn As New Point(300, 400), oldFarm As New Point(312, 400)
            ' This legacy slot-six file predates the recording preference.
            File.WriteAllText(sixPlan, "{""Route"":[{""X"":300,""Y"":400},{""X"":312,""Y"":400}]}")
            Dim oldSix = File.ReadAllText(sixPlan)
            Dim twoSpawn As New Point(100, 200)
            Using sheetStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MobTargetHudSamples.png"), sheet As New Bitmap(sheetStream),
                  twoHud = sheet.Clone(New Rectangle(0, 0, 170, 76), sheet.PixelFormat),
                  sixHud = sheet.Clone(New Rectangle(0, 5 * 76, 170, 76), sheet.PixelFormat),
                  twoWindow As New MapWindow(twoSpawn, New Point(130, 170)), sixWindow As New MapWindow(sixSpawn, MapNavigator.MapArea.Location),
                  root As New SimpleKeyPresserForm, preview As New UserControl, instance = Process.GetCurrentProcess()
                If Not replayOnly Then
                    twoWindow.Show()
                    sixWindow.Show()
                End If
                Dim windows = {twoWindow, sixWindow}.Select(Function(window, index) New LauncherWindowNumbering.NumberedLauncher With {
                    .Number = If(index = 0, 2, 6), .Pid = instance.Id, .Started = instance.StartTime.ToUniversalTime().Ticks, .Handle = window.Handle}).ToArray()
                If visibilityOnly Then
                    CheckMapLifecycle(check, games.FullName, {twoWindow, sixWindow}, windows(0))
                    Return
                End If
                Dim formType = GetType(SimpleKeyPresserForm)
                formType.GetField("_settingsPath", Members).SetValue(root, Path.Combine(directory.FullName, "settings.json"))
                formType.GetMethod("InitializeGameTabs", Members).Invoke(root, Nothing)
                formType.GetMethod("SyncGameTabs", Members).Invoke(root, New Object() {windows})
                Dim tabs = DirectCast(formType.GetField("_gameTabs", Members).GetValue(root), TabControl)
                Dim two = DirectCast(tabs.TabPages(1).Tag, SimpleKeyPresserForm)
                Dim six = DirectCast(tabs.TabPages(2).Tag, SimpleKeyPresserForm)
                Dim twoMap = DirectCast(formType.GetField("_map", Members).GetValue(two), MapNavigator)
                Dim sixMap = DirectCast(formType.GetField("_map", Members).GetValue(six), MapNavigator)
                check(twoMap IsNot Nothing AndAlso sixMap IsNot Nothing AndAlso twoMap IsNot sixMap,
                      "Slots two and six each expose their own farming-route page")
                If twoMap Is Nothing OrElse sixMap Is Nothing Then Return
                Dim twoTrail = FindTrail(twoMap), sixTrail = FindTrail(sixMap)
                check(twoTrail.BreadcrumbCount = 0 AndAlso sixTrail.BreadcrumbCount = 2 AndAlso
                      sixTrail.TrailMap = RespawnPlan.BuiltInMap AndAlso sixTrail.LastBreadcrumb.GetValueOrDefault() = oldFarm,
                      "A fresh page starts with an empty trail and slot six shows its saved route")
                CheckStartupHandoff(check, root, six, sixMap, windows(1))
                CheckReplayFallback(check, root, six, sixMap, sixPlan)
                If replayOnly Then Return

                Dim dashboard = DirectCast(formType.GetField("_accountList", Members).GetValue(root), ListView)
                Dim originalParent = dashboard.Parent
                preview.Controls.Add(dashboard)
                preview.CreateControl()
                formType.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
                dashboard.Items("2").Selected = True
                Dim open = DirectCast(formType.GetField("_openFarmRoute", Members).GetValue(root), Button)
                GetType(Button).GetMethod("OnClick", Members).Invoke(open, {EventArgs.Empty})
                check(open.Enabled AndAlso tabs.SelectedTab.Tag Is two AndAlso DirectCast(twoMap.Parent, TabControl).SelectedTab Is twoMap,
                      "The dashboard Farm route button opens the selected character's route page")
                tabs.SelectedIndex = 0

                check(twoMap.RecordAfterRespawn AndAlso sixMap.RecordAfterRespawn,
                      "Recording defaults on for new accounts and older slot-six plans")
                check(twoMap.SetRecordAfterRespawn(False) AndAlso Not LoadPlan(twoPlan).RecordAfterRespawn AndAlso
                      File.ReadAllText(sixPlan) = oldSix, "Slot two persists its own preference without rewriting the legacy file")
                twoWindow.Hud = twoHud
                sixWindow.Hud = sixHud
                For Each session In {two, six}
                    formType.GetField("_confirmedWindowName", Members).SetValue(session, If(session Is two, "xBLASTx", "xHOMEROx"))
                    formType.GetField("_nextCharacterRead", Members).SetValue(session, Long.MaxValue)
                    ' Supply running-account state without starting key schedules or a real launcher.
                    formType.GetField("_running", Members).SetValue(session, True)
                Next
                two.ReportCharacterDeath()
                two.ReportMapRespawned("xBLASTx")
                check(Not twoMap.RecordingRespawnRoute, "With automatic recording off, a verified respawn leaves the recorder idle")
                twoMap.SetRecordAfterRespawn(True)
                two.ReportCharacterDeath()
                two.ReportRespawnRequested()
                two.ReportMapRespawned("OtherCharacter")
                check(Not twoMap.RecordingRespawnRoute, "Death, Aceptar, and a different character cannot start recording")
                GameTabChecks.ClickDashboardRow(dashboard, dashboard.Items("2"))
                check(Not root.Text.Contains("Death alert") AndAlso twoMap.AwaitingRecordingRespawn,
                      "Clicking the death reminder preserves this character's pending respawn recording")
                two.ReportDeathPromptCleared()
                Dim evidenceAt = CLng(formType.GetField("_deathEvidenceSince", Members).GetValue(two))
                SpinWait.SpinUntil(Function() Environment.TickCount64 > evidenceAt, 1000)
                RespawnMonitorChecks.FeedNativeHud(two, "xBLASTx", True, Environment.TickCount64)
                formType.GetField("_nextCharacterRead", Members).SetValue(two, Long.MaxValue)
                formType.GetMethod("PollCharacterHud", Members).Invoke(two, Nothing)
                six.ReportCharacterDeath()
                six.ReportMapRespawned("xHOMEROx")
                check(twoMap.RecordingRespawnRoute AndAlso sixMap.RecordingRespawnRoute AndAlso Not twoMap.Visible AndAlso Not sixMap.Visible,
                      "Both hidden recorders arm after their own character's verified respawn")
                formType.GetMethod("RefreshAccountDashboard", Members).Invoke(root, Nothing)
                Dim row = dashboard.Items("2")
                check(row.SubItems(dashboard.Columns("Alerts").Index).Text = "" AndAlso row.SubItems(1).Text = "Recording route" AndAlso
                      dashboard.Items("6").SubItems(dashboard.Columns("Alerts").Index).Text.Contains("xHOMEROx respawned"),
                      "A verified respawn starts recording without restoring the acknowledged alert or clearing the other character's warning")
                originalParent.Controls.Add(dashboard)
                Dim fixtures = {twoWindow, sixWindow}
                Dim confirmed = PumpUntil(fixtures, Function() twoTrail.BreadcrumbCount = 1 AndAlso sixTrail.BreadcrumbCount = 1)
                check(confirmed AndAlso twoTrail.Recording AndAlso sixTrail.Recording AndAlso
                      twoTrail.LastBreadcrumb.GetValueOrDefault() = twoSpawn AndAlso sixTrail.LastBreadcrumb.GetValueOrDefault() = sixSpawn,
                      $"Two hidden recorders automatically locate their own spawn, including a moved map panel. {twoMap.RespawnRecordingNotice} / {sixMap.RespawnRecordingNotice}")
                If Not confirmed Then Return
                check(Not twoMap.FinishRespawnRecording(), "A stationary character cannot save a farming route")
                Dim midpoint As New Point(105, 200), corner As New Point(110, 200), farm As New Point(110, 211)
                Dim walk = {twoSpawn, midpoint, corner, New Point(110, 205), corner, farm}
                sixWindow.SetPosition(New Point(300, 418))
                For index = 1 To walk.Length - 1
                    Dim current = walk(index), count = index + 1
                    If index = 2 Then twoWindow.MapOrigin = New Point(30, 50)
                    twoWindow.SetPosition(current)
                    Dim moved = PumpUntil(fixtures, Function() twoTrail.LastBreadcrumb.GetValueOrDefault() = current)
                    check(moved AndAlso twoTrail.BreadcrumbCount = count, $"Trail shows breadcrumb {count} at {current.X}/{current.Y}")
                    If Not moved Then Return
                Next
                Dim stationary = Stopwatch.StartNew()
                PumpUntil(fixtures, Function() stationary.ElapsedMilliseconds >= 1000)
                check(twoTrail.BreadcrumbCount = walk.Length AndAlso sixTrail.BreadcrumbCount = 2 AndAlso
                      sixTrail.LastBreadcrumb.GetValueOrDefault() = New Point(300, 418),
                      "The trail follows a repositioned map panel mid-walk and standing still adds no duplicates")
                check(twoMap.CanFinishRespawnRoute AndAlso twoMap.FinishRespawnRecording(), "Saving at the farming site completes slot two's recording")
                Dim twoRoute = New FarmRouteStore(twoPlan).RoutePath(RespawnPlan.BuiltInMap)
                Dim savedTwo = File.ReadAllText(twoRoute)
                Dim plan = LoadPlan(twoPlan)
                check(plan.Ready() AndAlso plan.Route.SequenceEqual(walk) AndAlso plan.ForMap(RespawnPlan.BuiltInMap).UseWasd.Equals(False) AndAlso Not twoTrail.Recording AndAlso
                      twoTrail.BreadcrumbCount = walk.Length AndAlso twoTrail.LastBreadcrumb.GetValueOrDefault() = farm AndAlso
                      sixMap.RecordingRespawnRoute AndAlso File.ReadAllText(sixPlan) = oldSix,
                      "Saving a click-only walk keeps all samples, turns and revisits in order and leaves slot six recording")
                sixMap.CancelRespawnRecording()
                check(Not sixMap.RecordingRespawnRoute AndAlso Not sixTrail.Recording AndAlso sixTrail.LastBreadcrumb.GetValueOrDefault() = oldFarm AndAlso
                      LoadPlan(sixPlan).Route.Last() = oldFarm AndAlso File.ReadAllText(sixPlan) = oldSix,
                      "Cancel restores the previous route to the preview and keeps the saved file intact")

                two.ReportCharacterDeath()
                two.ReportMapRespawned("xBLASTx")
                check(twoMap.RecordingRespawnRoute, "The same account automatically arms on its next respawn")
                two.ReportCharacterDeath()
                check(Not twoMap.RecordingRespawnRoute AndAlso File.ReadAllText(twoRoute) = savedTwo,
                      "Dying again discards an unfinished replacement and retains the previous farming route")
                two.ReportMapRespawned("xBLASTx")
                six.ReportCharacterDeath()
                six.ReportMapRespawned("xHOMEROx")
                Dim stopAll = Message.Create(root.Handle, NativeMethods.WM_HOTKEY, New IntPtr(4102), IntPtr.Zero)
                formType.GetMethod("WndProc", Members).Invoke(root, New Object() {stopAll})
                check(Not twoMap.RecordingRespawnRoute AndAlso Not sixMap.RecordingRespawnRoute AndAlso
                      File.ReadAllText(twoRoute) = savedTwo AndAlso File.ReadAllText(sixPlan) = oldSix,
                      "F10 cancels both recordings without changing either saved farming path")
                twoWindow.Hud = Nothing
                sixWindow.Hud = Nothing
                CheckMapLifecycle(check, games.FullName, fixtures, windows(0))
            End Using
        Finally
            directory.Delete(True)
        End Try
    End Sub

    Friend Sub CheckManualResize(check As Action(Of Boolean, String))
        Dim directory = IO.Directory.CreateTempSubdirectory("MANCO-resize-")
        Try
            Using stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CharacterHud.png"),
                  healthy As New Bitmap(stream), game As New MapWindow(New Point(97, 196), New Point(212, 230)),
                  instance = Process.GetCurrentProcess()
                ' Keep a corner on the desktop so Windows supplies background captures.
                Dim screenArea = Screen.PrimaryScreen.WorkingArea
                game.Location = New Point(screenArea.Right - 24, screenArea.Bottom - 24)
                game.Hud = healthy
                game.ToggleMapOnKey = True
                game.Show()
                Dim target As New LauncherWindowNumbering.NumberedLauncher With {
                    .Number = 3, .Pid = instance.Id, .Started = instance.StartTime.ToUniversalTime().Ticks, .Handle = game.Handle}
                Dim legacy = Path.Combine(directory.FullName, "map-3.json")
                File.WriteAllText(legacy, "{""RouteMap"":""Mandara"",""UseWasd"":true,""Waypoints"":[]}")
                Using nav As New MapNavigator(target, legacy, Function() True, Function() False)
                    nav.BindReturn(Function() False, Function() Rectangle.Empty, Function() 0, Function() False, Function() False, Function() "seiya")
                    Dim kind = GetType(MapNavigator), targets = kind.GetField("_targets", Members)
                    Dim destination As New Point(105, 196)
                    kind.GetMethod("StartWalk", Members).Invoke(nav, New Object() {New Point() {destination}})
                    Dim started = PumpUntil({game}, Function() targets.GetValue(nav) IsNot Nothing)
                    game.CoverCoordinates = True
                    Dim moved = started AndAlso PumpUntil({game}, Function() game.GroundReleases > 0)
                    Dim pending = TryCast(targets.GetValue(nav), Queue(Of Point))
                    Dim status = DirectCast(kind.GetField("_notice", Members).GetValue(nav), Label).Text
                    Dim reading = DirectCast(kind.GetField("_reading", Members).GetValue(nav), Label).Text
                    check(moved AndAlso game.WalkKeyMessages.Count = 0 AndAlso game.View = MapView.Compact AndAlso game.CameraReleases = 1 AndAlso
                          game.MapKeyMessages.SequenceEqual({&H100, &H101, &H100, &H101}) AndAlso
                          pending IsNot Nothing AndAlso pending.Peek() = destination,
                          $"Manual walking with legacy WASD enabled recovers covered X/Y with two M presses and a camera drag, then clicks to move ({game.View}, {game.MapKeyMessages.Count} M events, {status}, {reading})")
                    nav.Halt("Navigation stopped.")
                    PumpUntil({game}, Function() Not CBool(kind.GetField("_busy", Members).GetValue(nav)))
                End Using
            End Using
        Finally
            directory.Delete(recursive:=True)
        End Try
    End Sub

    Private Sub CheckMapLifecycle(check As Action(Of Boolean, String), folder As String, windows As MapWindow(),
                                  target As LauncherWindowNumbering.NumberedLauncher)
        CheckMapRequest(check, folder, windows, target)
        CheckVisibleMapRequest(check, folder, windows, target)
        CheckManualResize(check)
        CheckCompactMapRequest(check, folder, windows, target)
        CheckReplayMapRequest(check, folder, windows, target)
    End Sub

    Private Sub CheckStartupHandoff(check As Action(Of Boolean, String), root As SimpleKeyPresserForm, game As SimpleKeyPresserForm,
                                    nav As MapNavigator, slot As LauncherWindowNumbering.NumberedLauncher)
        Dim formType = GetType(SimpleKeyPresserForm)
        Dim start = formType.GetMethod("StartPressing", Members), stopBot = formType.GetMethod("StopPressing", Members)
        Dim alert = formType.GetField("_deathAlertName", Members), stage = formType.GetField("_deathStage", Members)
        Dim plan = DirectCast(GetType(MapNavigator).GetField("_returnPlan", Members).GetValue(nav), RespawnPlan)
        Dim enabled = plan.Enabled
        Dim identity = formType.GetField("_confirmedWindowName", Members)
        Dim previousName = identity.GetValue(game)
        Dim stopArgs As Object() = {"Restart handoff check"}
        Try
            plan.Enabled = True
            identity.SetValue(game, "RouteSix")
            root.ReadReturnHandoff({
                $"--resume-return={slot.Number + 1}:{slot.Pid}:{slot.Started}:RouteSix",
                $"--resume-return={slot.Number}:{slot.Pid + 1}:{slot.Started}:RouteSix",
                $"--resume-return={slot.Number}:{slot.Pid}:{slot.Started + 1}:RouteSix",
                $"--resume-return={slot.Number}:{slot.Pid}:{slot.Started}:OtherName"})
            start.Invoke(game, Nothing)
            Dim running = formType.GetField("_running", Members)
            check(CBool(running.GetValue(game)) AndAlso Not nav.BlocksCombat AndAlso alert.GetValue(game) Is Nothing,
                  "Startup ignores return handoffs for another slot, process, launch time or character")
            stopBot.Invoke(game, stopArgs)
            root.ReadReturnHandoff({$"--resume-return={slot.Number}:{slot.Pid}:{slot.Started}:RouteSix"})
            start.Invoke(game, Nothing)
            check(CBool(running.GetValue(game)) AndAlso nav.CheckingSpawn AndAlso nav.BlocksCombat AndAlso Not nav.RecordingRespawnRoute AndAlso
                  CStr(alert.GetValue(game)) = "RouteSix" AndAlso stage.GetValue(game).ToString() = "Respawned",
                  "The exact verified startup handoff restores the respawn warning and blocks combat before the first timer tick")
            stopBot.Invoke(game, stopArgs)
            game.ReportReturnCompleted()
            start.Invoke(game, Nothing)
            check(CBool(running.GetValue(game)) AndAlso Not nav.BlocksCombat AndAlso alert.GetValue(game) Is Nothing,
                  "Restarting that account again cannot consume its one-shot return handoff twice")
            WaypointRecoveryChecks.CheckStartup(check, root, game, nav, slot)
        Finally
            stopBot.Invoke(game, stopArgs)
            game.ReportReturnCompleted()
            plan.Enabled = enabled
            identity.SetValue(game, previousName)
        End Try
    End Sub

    Private Sub CheckReplayFallback(check As Action(Of Boolean, String), root As SimpleKeyPresserForm,
                                    game As SimpleKeyPresserForm, nav As MapNavigator, planPath As String)
        Dim formType = GetType(SimpleKeyPresserForm)
        Dim navType = GetType(MapNavigator)
        Dim plan = LoadPlan(planPath), original = File.ReadAllText(planPath)
        Dim running = formType.GetField("_running", Members)
        Dim nextRead = formType.GetField("_nextCharacterRead", Members)
        formType.GetField("_confirmedWindowName", Members).SetValue(game, "RouteSix")
        nextRead.SetValue(game, Long.MaxValue)
        Dim beginEpisode As Action = Sub()
            running.SetValue(game, True)
            Dim state As New RespawnState
            navType.GetField("_returnState", Members).SetValue(nav, state)
            Dim start = Environment.TickCount64 - 2000
            state.Observe(plan, start, "RouteSix", 82, False, plan.Route.Last())
            state.Observe(plan, start + 400, "RouteSix", 0, True, Nothing)
            state.Observe(plan, start + 800, "RouteSix", 0, True, Nothing)
            game.ReportCharacterDeath()
            game.ReportRespawnRequested()
        End Sub
        Dim confirmHud As Action = Sub()
            game.ReportDeathPromptCleared()
            Dim clearedAt = CLng(formType.GetField("_deathEvidenceSince", Members).GetValue(game))
            SpinWait.SpinUntil(Function() Environment.TickCount64 > clearedAt, 1000)
            RespawnMonitorChecks.FeedNativeHud(game, "RouteSix", True, Environment.TickCount64)
            nextRead.SetValue(game, Long.MaxValue)
            formType.GetMethod("PollCharacterHud", Members).Invoke(game, Nothing)
        End Sub
        Dim mapName = RespawnPlan.BuiltInMap
        Dim readSpawn As Action = Sub()
            Dim sampleType = navType.GetNestedType("NavigationReading", BindingFlags.NonPublic)
            Dim sample = Activator.CreateInstance(sampleType, nonPublic:=True)
            Dim now = Environment.TickCount64
            sampleType.GetField("Character").SetValue(sample, "RouteSix")
            sampleType.GetField("Hp").SetValue(sample, 82)
            sampleType.GetField("Prompt").SetValue(sample, False)
            sampleType.GetField("MapName").SetValue(sample, mapName)
            sampleType.GetField("Position").SetValue(sample, New Point(300, 420))
            sampleType.GetField("CapturedAt").SetValue(sample, now)
            DirectCast(navType.GetMethod("HandleReturn", Members).Invoke(nav, {sample, now}), Task).GetAwaiter().GetResult()
        End Sub
        For Each hudFirst In {True, False}
            beginEpisode()
            If hudFirst Then confirmHud()
            readSpawn()
            check(nav.CheckingSpawn AndAlso Not nav.RecordingRespawnRoute,
                  "A single out-of-zone reading cannot dismiss replay or start a replacement route")
            readSpawn()
            If Not hudFirst Then
                check(nav.WaitingForSavedSpawn, "Two stable living samples can identify an outside respawn before the ordinary HUD monitor")
                confirmHud()
            End If
            Dim order = If(hudFirst, "HUD confirmed first", "route confirmed respawn first")
            Dim target = plan.Route.First()
            check(nav.WaitingForSavedSpawn AndAlso Not nav.RecordingRespawnRoute AndAlso nav.BlocksCombat AndAlso
                  Not nav.OwnsRespawnClick AndAlso nav.DashboardRecoveryAlert.Contains($"{target.X} / {target.Y}"),
                  $"A character outside the saved spawn holds combat, releases Aceptar and displays its target coordinates ({order})")
            nav.AcknowledgeDashboardNotice()
            readSpawn()
            check(nav.DashboardRecoveryAlert = "" AndAlso nav.WaitingForSavedSpawn, "Acknowledging the spawn warning once keeps it dismissed while waiting")
            nav.RecordFarmFromHere()
            check(nav.RecordingRespawnRoute AndAlso Not nav.CanFinishRespawnRoute, "Record from here explicitly starts a replacement trail while waiting")
            nav.CancelRespawnRecording()
            check(File.ReadAllText(planPath) = original AndAlso nav.BlocksCombat AndAlso nav.WaitingForSavedSpawn,
                  $"Canceling a replacement recording restores the original spawn watch and keeps combat held ({order})")
            Dim returnPlan = DirectCast(navType.GetField("_returnPlan", Members).GetValue(nav), RespawnPlan)
            Dim previouslyEnabled = returnPlan.Enabled
            Try
                returnPlan.Enabled = True
                game.ReportCharacterDeath()
                check(nav.CheckingSpawn AndAlso Not nav.WaitingForSavedSpawn AndAlso nav.AwaitingRecordingRespawn AndAlso Not nav.OwnsRespawnClick,
                      "A new ordinary death while waiting rearms Aceptar and starts a fresh recovery episode")
            Finally
                returnPlan.Enabled = previouslyEnabled
            End Try
        Next
        mapName = "Map without a saved route"
        beginEpisode()
        confirmHud()
        readSpawn()
        readSpawn()
        check(nav.RecordingRespawnRoute AndAlso nav.RespawnRecordingNotice.Contains("Record from here"),
              "A different respawn map still offers manual fallback recording")
        nav.CancelRespawnRecording()
        For Each hudFirst In {True, False}
            beginEpisode()
            If hudFirst Then confirmHud()
            readSpawn()
            If Not hudFirst Then readSpawn()
            Dim stopAll = Message.Create(root.Handle, NativeMethods.WM_HOTKEY, New IntPtr(4102), IntPtr.Zero)
            formType.GetMethod("WndProc", Members).Invoke(root, New Object() {stopAll})
            If hudFirst Then
                nav.OfferRecordingAfterSpawnCheck()
            Else
                confirmHud()
            End If
            check(Not nav.RecordingRespawnRoute AndAlso Not nav.AwaitingRecordingRespawn AndAlso File.ReadAllText(planPath) = original,
                  If(hudFirst, "F10 discards a pending HUD confirmation before a delayed replay rejection",
                               "F10 cancels a rejected replay's fallback before a delayed healthy HUD"))
            formType.GetField("_reconnectPaused", Members).SetValue(root, False)
        Next
        game.ReportReturnCompleted()
    End Sub

    Private Sub CheckBreadcrumbGaps(check As Action(Of Boolean, String), folder As String)
        Dim file = Path.Combine(folder, "return-4.json")
        Dim spawn As New Point(125, 175), previousFarm As New Point(125, 195), walked As New Point(135, 175)
        Dim original = JsonSerializer.Serialize(New RespawnPlan With {.FarmRadius = 2, .Route = New List(Of Point) From {spawn, previousFarm}})
        IO.File.WriteAllText(file, original)
        Dim window As New LauncherWindowNumbering.NumberedLauncher With {.Number = 4}
        Using nav As New MapNavigator(window, Path.Combine(folder, "map-4.json"), Function() True)
            nav.BindReturn(Function() False, Function() Rectangle.Empty, Function() 0, Function() False, Function() False, Function() "seiya")
            Dim trail = FindTrail(nav)
            nav.RecordFarmFromHere()
            check(nav.RecordingRespawnRoute, "One Record from here click arms a recording before any coordinates are visible")
            If Not nav.RecordingRespawnRoute Then Return
            Dim started = Environment.TickCount64 - 4000
            GetType(MapNavigator).GetField("_farmStartedAt", Members).SetValue(nav, started)
            ObserveMap(nav, started, Nothing)
            ObserveMap(nav, started + 2100, spawn)
            check(nav.RespawnRecordingNotice.Contains("1/2"), "The recorder explains why the character must stand still at spawn")
            ObserveMap(nav, started + 2400, spawn)
            check(trail.Recording AndAlso trail.BreadcrumbCount = 1 AndAlso trail.LastBreadcrumb.GetValueOrDefault() = spawn,
                  "The armed recorder automatically starts when its native coordinates become readable")
            ObserveMap(nav, started + 3200, walked)
            check(nav.CanFinishRespawnRoute, "A continuous walk far enough from spawn can be saved")
            ObserveMap(nav, started + 3400, Nothing)
            check(nav.RecordingRespawnRoute AndAlso Not nav.CanFinishRespawnRoute AndAlso trail.BreadcrumbCount = 2,
                  "One unreadable frame holds the trail and disables saving a stale endpoint")
            ObserveMap(nav, started + 3600, walked)
            check(nav.CanFinishRespawnRoute AndAlso trail.BreadcrumbCount = 2, "A brief read gap at the same position resumes without a duplicate")
            ObserveMap(nav, started + 3800, Nothing)
            Dim nearby As New Point(136, 175)
            ObserveMap(nav, started + 4000, nearby)
            check(nav.CanFinishRespawnRoute AndAlso trail.BreadcrumbCount = 3 AndAlso trail.LastBreadcrumb.GetValueOrDefault() = nearby AndAlso
                  IO.File.ReadAllText(file) = original, "A brief missing reading while walking preserves the trail and adds the next nearby coordinate")
            ObserveMap(nav, started + 4200, Nothing)
            ObserveMap(nav, started + 4600, New Point(nearby.X + 22, nearby.Y))
            Dim recovery As New Point(nearby.X + 7, nearby.Y), nextStep As New Point(nearby.X + 8, nearby.Y)
            ObserveMap(nav, started + 5000, recovery)
            check(trail.BreadcrumbCount = 3, "A 22-unit OCR spike followed by a return toward the actual path stays out of the trail")
            ObserveMap(nav, started + 5400, nextStep)
            check(trail.BreadcrumbCount = 5 AndAlso trail.LastBreadcrumb.GetValueOrDefault() = nextStep,
                  "Two nearby moving readings corroborate the actual path after an isolated spike")
            ObserveMap(nav, started + 5600, Nothing)
            Dim fastStart As New Point(200, 175), fastMiddle As New Point(209, 175), fastEnd As New Point(218, 175)
            ObserveMap(nav, started + 6000, fastStart)
            ObserveMap(nav, started + 6400, fastMiddle)
            check(trail.BreadcrumbCount = 5 AndAlso Not nav.CanFinishRespawnRoute,
                  "A single brisk displacement after a missing reading waits for another sample")
            ObserveMap(nav, started + 6800, fastEnd)
            check(trail.BreadcrumbCount = 7 AndAlso trail.LastBreadcrumb.GetValueOrDefault() = fastEnd,
                  "Three readings nine units apart at 400 ms intervals resume a brisk walk without stopping")
            ObserveMap(nav, started + 7200, fastMiddle)
            check(trail.BreadcrumbCount = 8 AndAlso trail.LastBreadcrumb.GetValueOrDefault() = fastMiddle,
                  "Recording preserves a genuine observed step back along the recovered trail")
            nav.CancelRespawnRecording()
            check(Not nav.RecordingRespawnRoute AndAlso trail.LastBreadcrumb.GetValueOrDefault() = previousFarm AndAlso IO.File.ReadAllText(file) = original,
                  "Cancel after a recovered gap restores the previously saved route")

            nav.RecordFarmFromHere()
            started = Environment.TickCount64 - 15000
            GetType(MapNavigator).GetField("_farmStartedAt", Members).SetValue(nav, started)
            ObserveMap(nav, started, spawn)
            ObserveMap(nav, started + 400, spawn)
            ObserveMap(nav, started + 800, walked)
            ObserveMap(nav, started + 1200, Nothing)
            ObserveMap(nav, started + 10000, Nothing)
            check(nav.RecordingRespawnRoute AndAlso nav.BlocksCombat AndAlso Not nav.CanFinishRespawnRoute AndAlso
                  trail.BreadcrumbCount = 2 AndAlso trail.LastBreadcrumb.GetValueOrDefault() = walked AndAlso IO.File.ReadAllText(file) = original,
                  "A long loss of map evidence keeps the active recording and its verified breadcrumbs")
            Dim resumed As New Point(220, 175), farther As New Point(223, 175)
            ObserveMap(nav, started + 10400, resumed, mapName:="Jina")
            ObserveMap(nav, started + 10800, resumed, mapName:="Jina")
            check(nav.RespawnRecordingNotice.Contains("Found Jina") AndAlso nav.RespawnRecordingNotice.Contains("Mandara"),
                  "A recording hold identifies the unexpected and required maps")
            ObserveMap(nav, started + 11200, resumed, character:="OtherCharacter")
            ObserveMap(nav, started + 11600, resumed, character:="OtherCharacter")
            check(trail.BreadcrumbCount = 2 AndAlso nav.RecordingRespawnRoute AndAlso Not nav.CanFinishRespawnRoute,
                  "Readable positions from another map or character leave the draft untouched")
            ObserveMap(nav, started + 12000, resumed)
            ObserveMap(nav, started + 12000, resumed)
            check(trail.BreadcrumbCount = 2 AndAlso Not nav.CanFinishRespawnRoute, "A repeated capture cannot confirm a new section of the walk")
            ObserveMap(nav, started + 12400, farther)
            check(nav.RecordingRespawnRoute AndAlso trail.BreadcrumbCount = 4 AndAlso trail.LastBreadcrumb.GetValueOrDefault() = farther,
                  "Two reliable moving samples resume a long-interrupted recording where the character is now")
            ObserveMap(nav, started + 12800, New Point(900, 900))
            check(trail.BreadcrumbCount = 4 AndAlso Not nav.CanFinishRespawnRoute, "An isolated coordinate spike cannot become a breadcrumb or enable Save")
            Dim farm As New Point(226, 175)
            ObserveMap(nav, started + 13200, farther)
            ObserveMap(nav, started + 13600, farm)
            ObserveMap(nav, started + 14500, farm)
            Dim finished = nav.CanFinishRespawnRoute AndAlso nav.FinishRespawnRecording()
            Dim saved = LoadPlan(file)
            check(finished AndAlso saved.HasManualGaps AndAlso saved.Route.SequenceEqual({spawn, walked, resumed, farther, farm}),
                  "Saving after a long interruption includes only observed breadcrumbs and excludes the outlier")
        End Using
    End Sub

    Private Sub ObserveMap(nav As MapNavigator, now As Long, position As Point?, Optional mapName As String = Nothing, Optional character As String = "seiya")
        Dim sample = RouteReading(now, position, mapName, character)
        GetType(MapNavigator).GetMethod("ObserveFarmRecording", Members).Invoke(nav, {sample, now})
    End Sub

    Private Function RouteReading(now As Long, position As Point?, mapName As String, character As String) As Object
        Dim sampleType = GetType(MapNavigator).GetNestedType("NavigationReading", BindingFlags.NonPublic)
        Dim sample = Activator.CreateInstance(sampleType, nonPublic:=True)
        sampleType.GetField("Character").SetValue(sample, character)
        sampleType.GetField("CanRequestMap").SetValue(sample, True)
        sampleType.GetField("Hp").SetValue(sample, 100)
        sampleType.GetField("Prompt").SetValue(sample, False)
        sampleType.GetField("MapPanelVisible").SetValue(sample, True)
        sampleType.GetField("ReadoutArea").SetValue(sample, MapNavigator.MapArea)
        sampleType.GetField("CapturedAt").SetValue(sample, now)
        sampleType.GetField("MapName").SetValue(sample, If(mapName, If(position.HasValue, RespawnPlan.BuiltInMap, "")))
        sampleType.GetField("DisplayPosition").SetValue(sample, position)
        sampleType.GetField("Position").SetValue(sample, position)
        Return sample
    End Function

    Private Sub CheckMapRequest(check As Action(Of Boolean, String), folder As String, windows As MapWindow(),
                                target As LauncherWindowNumbering.NumberedLauncher)
        Dim game = windows(0), other = windows(1)
        Dim identity = "seiya"
        Dim pair = {NativeMethods.WM_KEYDOWN, NativeMethods.WM_KEYUP}
        Dim received As Func(Of Integer, Boolean) = Function(count)
            Return game.MapKeyMessages.SequenceEqual(Enumerable.Repeat(pair, count).SelectMany(Function(messages) messages)) AndAlso other.MapKeyMessages.Count = 0
        End Function
        Dim waitForSamples As Action = Sub()
            Dim elapsed = Stopwatch.StartNew()
            PumpUntil(windows, Function() elapsed.ElapsedMilliseconds >= 1800)
        End Sub
        Using stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CharacterHud.png"),
              healthy As New Bitmap(stream), dead As New Bitmap(healthy),
              nav As New MapNavigator(target, Path.Combine(folder, "map-5.json"), Function() True)
            nav.BindReturn(Function() False, Function() Rectangle.Empty, Function() 0, Function() False, Function() False, Function() identity)
            Using g = Graphics.FromImage(dead)
                g.FillRectangle(Brushes.Black, 3, 23, 164, 1)
            End Using
            game.MapOrigin = MapNavigator.MapArea.Location
            game.View = MapView.Hidden
            nav.RecordFarmFromHere()
            waitForSamples()
            check(game.MapKeyMessages.Count = 0, "Missing character HUD prevents the recorder from requesting the map")
            game.Hud = dead
            waitForSamples()
            check(game.MapKeyMessages.Count = 0, "An empty health bar prevents a map request")
            game.Hud = healthy
            identity = "SomeoneElse"
            waitForSamples()
            check(game.MapKeyMessages.Count = 0, "A healthy HUD from a different character cannot receive M")
            game.UnknownMap = True
            game.View = MapView.Expanded
            identity = "seiya"
            waitForSamples()
            check(game.MapKeyMessages.Count = 0, "A visible unknown map is never toggled closed")
            game.CoverCoordinates = True
            waitForSamples()
            check(nav.MapPanelVisible AndAlso received(0), "An open map with covered coordinates and a visible Buscar NPC toolbar stays open")
            game.CoverCoordinates = False

            game.View = MapView.Hidden
            game.ShowInventoryCorner = True
            Dim requested = PumpUntil(windows, Function() game.MapKeyMessages.Count >= pair.Length)
            waitForSamples()
            check(requested AndAlso received(1),
                  "A living character with inventory open and the map closed gets exactly one M pair, even if the game ignores it")
            nav.CancelRespawnRecording()
            game.UnknownMap = False
            game.ToggleMapOnKey = True
            nav.RecordFarmFromHere()
            Dim trail = FindTrail(nav)
            Dim started = PumpUntil(windows, Function() trail.BreadcrumbCount = 1 AndAlso game.View = MapView.Expanded)
            check(started AndAlso received(3), "A new recording advances hidden to compact to large and reads spawn without another click")
            If Not started Then
                game.Hud = Nothing
                Return
            End If
            ' Leave a clear gap between the four-unit spawn and seven-unit farm.
            Dim walked As New Point(game.Position.X + 12, game.Position.Y)
            game.SetPosition(walked)
            Dim atFarm = PumpUntil(windows, Function() nav.CanFinishRespawnRoute AndAlso trail.LastBreadcrumb.GetValueOrDefault() = walked)
            check(atFarm AndAlso trail.BreadcrumbCount = 2 AndAlso received(3) AndAlso game.View = MapView.Expanded,
                  "Recording the walk leaves the large map open without sending more M keys")
            game.CoverCoordinates = True
            Dim paused = PumpUntil(windows, Function() Not nav.CanFinishRespawnRoute)
            walked.Offset(2, 0)
            game.SetPosition(walked)
            waitForSamples()
            check(paused AndAlso nav.RecordingRespawnRoute AndAlso received(3) AndAlso game.View = MapView.Expanded AndAlso
                  trail.BreadcrumbCount = 2, "Moving while the coordinates are covered preserves the breadcrumbs and expanded map")
            game.CoverCoordinates = False
            Dim readingAgain = PumpUntil(windows, Function() nav.CanFinishRespawnRoute AndAlso trail.LastBreadcrumb.GetValueOrDefault() = walked)
            check(readingAgain AndAlso trail.BreadcrumbCount = 3 AndAlso received(3) AndAlso game.View = MapView.Expanded,
                  "Exposing the coordinates resumes the same recording at the new position without cycling the map")
            game.ToggleMapOnKey = False
            game.View = MapView.Hidden
            waitForSamples()
            check(received(3) AndAlso nav.RecordingRespawnRoute AndAlso Not nav.CanFinishRespawnRoute,
                  "Losing all map evidence behind an unidentified panel holds M and the last breadcrumb")
            game.ShowInventoryCorner = False
            requested = PumpUntil(windows, Function() game.MapKeyMessages.Count >= 4 * pair.Length)
            waitForSamples()
            Dim status As Func(Of String) = Function() $" (M pairs {game.MapKeyMessages.Count \ 2}, {game.View}, {nav.RespawnRecordingNotice})"
            check(requested AndAlso received(4) AndAlso nav.RecordingRespawnRoute AndAlso Not nav.CanFinishRespawnRoute,
                  "A closed map mid-walk gets one M and preserves the trail while the game takes time to reopen it" & status())
            game.View = MapView.Expanded
            Dim resumed = PumpUntil(windows, Function() nav.CanFinishRespawnRoute)
            check(resumed AndAlso trail.BreadcrumbCount = 3 AndAlso trail.LastBreadcrumb.GetValueOrDefault() = walked AndAlso received(4),
                  "Reopening at the same coordinates resumes recording without adding a duplicate" & status())

            game.ToggleMapOnKey = True
            game.View = MapView.Hidden
            resumed = PumpUntil(windows, Function() game.MapKeyMessages.Count >= 6 * pair.Length AndAlso game.View = MapView.Expanded AndAlso nav.CanFinishRespawnRoute)
            check(resumed AndAlso received(6) AndAlso trail.BreadcrumbCount = 3,
                  "Manually closing the map during recording restores the large panel in two presses" & status())

            game.ToggleMapOnKey = False
            game.View = MapView.Hidden
            requested = PumpUntil(windows, Function() game.MapKeyMessages.Count >= 7 * pair.Length)
            Dim nextPoint As New Point(walked.X + 45, walked.Y + 3)
            game.SetPosition(nextPoint)
            game.View = MapView.Expanded
            game.ToggleMapOnKey = True
            resumed = PumpUntil(windows, Function() nav.CanFinishRespawnRoute AndAlso trail.LastBreadcrumb.GetValueOrDefault() = nextPoint)
            check(requested AndAlso resumed AndAlso received(7) AndAlso trail.BreadcrumbCount = 4 AndAlso game.View = MapView.Expanded,
                  "A distant reliable position after the map reopens continues the same trail and keeps the full map visible" & status())
            nav.CancelRespawnRecording()
            Dim stopped = PumpUntil(windows, Function() game.View = MapView.Hidden)
            check(stopped AndAlso received(8) AndAlso Not nav.RecordingRespawnRoute, "Canceling a recovered recording closes its map once")
            game.Hud = Nothing
        End Using
    End Sub

    Private Sub CheckVisibleMapRequest(check As Action(Of Boolean, String), folder As String, windows As MapWindow(),
                                       target As LauncherWindowNumbering.NumberedLauncher)
        Dim game = windows(0), host = windows(1)
        Dim initialKeys = game.MapKeyMessages.Count, otherKeys = host.MapKeyMessages.Count
        Dim waitForSamples As Action = Sub()
            Dim elapsed = Stopwatch.StartNew()
            PumpUntil(windows, Function() elapsed.ElapsedMilliseconds >= 1800)
        End Sub
        Using stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CharacterHud.png"),
              healthy As New Bitmap(stream), pages As New TabControl With {.Dock = DockStyle.Fill},
              idle As New TabPage("Dashboard"), nav As New MapNavigator(target, Path.Combine(folder, "map-7.json"), Function() True)
            nav.BindReturn(Function() False, Function() Rectangle.Empty, Function() 0, Function() False, Function() False, Function() "seiya")
            game.Hud = healthy
            game.ShowInventoryCorner = False
            game.View = MapView.Hidden
            game.ToggleMapOnKey = True
            pages.TabPages.AddRange({idle, nav})
            host.Controls.Add(pages)
            pages.SelectedTab = idle
            waitForSamples()
            check(Not nav.Visible AndAlso game.View = MapView.Hidden AndAlso game.MapKeyMessages.Count = initialKeys,
                  "A hidden idle Farm route page does not open the game map")

            pages.SelectedTab = nav
            Dim expected = {NativeMethods.WM_KEYDOWN, NativeMethods.WM_KEYUP}
            waitForSamples()
            check(nav.Visible AndAlso Not nav.RecordingRespawnRoute AndAlso game.View = MapView.Hidden AndAlso game.MapKeyMessages.Count = initialKeys,
                  "Opening the idle Farm route page leaves the game map hidden")
            game.View = MapView.Compact
            waitForSamples()
            check(game.View = MapView.Compact AndAlso game.MapKeyMessages.Count = initialKeys,
                  "The farm editor leaves a manually opened compact map alone")
            game.View = MapView.Expanded
            waitForSamples()
            check(nav.MapPanelVisible AndAlso game.View = MapView.Expanded AndAlso game.MapKeyMessages.Count = initialKeys AndAlso
                  host.MapKeyMessages.Count = otherKeys, "The editor reads an expanded map without closing it")
            game.View = MapView.Hidden
            waitForSamples()
            CheckManualRecording(check, windows, nav, pages, idle)
            CheckManualWalking(check, windows, nav)
            CheckMovingRouteMap(check, windows, nav)
            game.ToggleMapOnKey = True
            Dim beforeStop = game.MapKeyMessages.Count
            nav.RecordFarmFromHere()
            Dim started = PumpUntil(windows, Function() game.View = MapView.Expanded AndAlso FindTrail(nav).BreadcrumbCount = 1)
            Dim stopButton = ModernUiChecks.Descendants(nav).OfType(Of Button)().Single(Function(button) button.Text = "Stop navigation")
            stopButton.PerformClick()
            pages.SelectedTab = idle
            Dim hidden = PumpUntil(windows, Function() game.View = MapView.Hidden)
            waitForSamples()
            check(started AndAlso hidden AndAlso game.MapKeyMessages.Skip(beforeStop).SequenceEqual(Enumerable.Repeat(expected, 3).SelectMany(Function(keys) keys)) AndAlso
                  host.MapKeyMessages.Count = otherKeys,
                  "Stop while recording hides the large map once even after the user leaves Farm route")
            game.Hud = Nothing
        End Using
    End Sub

    Private Sub CheckMovingRouteMap(check As Action(Of Boolean, String), windows As MapWindow(), nav As MapNavigator)
        Dim game = windows(0), start = game.Position, origin = game.MapOrigin, keys = game.MapKeyMessages.Count
        Dim trail = FindTrail(nav)
        Dim readout = GetType(MapNavigator).GetField("_readoutArea", Members)
        Try
            game.SetPosition(New Point(102, 196))
            game.MapOrigin = New Point(235, 290)
            game.View = MapView.Expanded
            nav.RecordFarmFromHere()
            If Not PumpUntil(windows, Function() trail.BreadcrumbCount = 1 AndAlso trail.LastBreadcrumb.Equals(game.Position)) Then
                check(False, "The moving-map recording starts with a verified landmark")
                Return
            End If
            game.View = MapView.Compact
            game.MapOrigin = New Point(848, 594)
            Dim small = PumpUntil(windows, Function() trail.LastBreadcrumb.Equals(New Point(97, 196)))
            game.MapOrigin = New Point(0, 594)
            Dim moved = PumpUntil(windows, Function() New Rectangle(game.MapOrigin, MapNavigator.CompactMapSize).Equals(readout.GetValue(nav)))
            Dim elapsed = Stopwatch.StartNew()
            PumpUntil(windows, Function() elapsed.ElapsedMilliseconds > 1200)
            check(small AndAlso moved AndAlso trail.BreadcrumbCount = 2 AndAlso game.View = MapView.Compact AndAlso
                  game.MapKeyMessages.Count = keys, "Recording follows a compact map across the bottom edge without pressing M or adding false steps")
            game.MapOrigin = New Point(0, 478)
            game.SetPosition(New Point(94, 196))
            game.View = MapView.Expanded
            check(PumpUntil(windows, Function() trail.LastBreadcrumb.Equals(game.Position)) AndAlso trail.BreadcrumbCount = 3 AndAlso
                  game.MapKeyMessages.Count = keys, "Switching back to a moved large map keeps the recording on the same route")
        Finally
            nav.CancelRespawnRecording()
            game.MapOrigin = origin
            game.SetPosition(start)
            game.View = MapView.Hidden
        End Try
    End Sub

    Private Sub CheckManualRecording(check As Action(Of Boolean, String), windows As MapWindow(), nav As MapNavigator,
                                     pages As TabControl, idle As TabPage)
        Dim game = windows(0), start = game.Position
        Dim record = ModernUiChecks.Descendants(nav).OfType(Of Button)().Single(Function(b) b.Text = "Record navigation path")
        Dim draftField = GetType(MapNavigator).GetField("_draft", Members)
        Dim draft = Function() DirectCast(draftField.GetValue(nav), List(Of Point))
        Dim first As New Point(start.X + 5, start.Y), afterGap As New Point(start.X + 55, start.Y)
        Dim last As New Point(afterGap.X + 5, start.Y)
        Try
            record.PerformClick()
            pages.SelectedTab = idle
            Dim started = PumpUntil(windows, Function() draft() IsNot Nothing AndAlso game.View = MapView.Expanded)
            check(started, "Record navigation path opens the full map and remains armed when switching tabs")
            If Not started Then Return
            Dim openKeys = game.MapKeyMessages.Count
            game.SetPosition(first)
            If Not PumpUntil(windows, Function() draft().Contains(first)) Then
                check(False, "Manual path receives the first verified step")
                Return
            End If
            game.CoverCoordinates = True
            Dim skipped = PumpUntil(windows, Function() Not record.Enabled)
            game.SetPosition(afterGap)
            game.CoverCoordinates = False
            Dim resumed = PumpUntil(windows, Function() record.Enabled AndAlso draft().Contains(afterGap))
            check(skipped AndAlso resumed AndAlso game.View = MapView.Expanded AndAlso game.MapKeyMessages.Count = openKeys,
                  "Manual recording skips hidden X/Y and resumes beyond the gap without closing the map")
            If Not resumed Then Return
            game.SetPosition(last)
            If Not PumpUntil(windows, Function() draft().Contains(last)) Then
                check(False, "Manual path keeps recording after the gap")
                Return
            End If
            pages.SelectedTab = nav
            record.PerformClick()
            Dim store = DirectCast(GetType(MapNavigator).GetField("_routeFiles", Members).GetValue(nav), FarmRouteStore)
            Dim file = store.ManualPath(RespawnPlan.BuiltInMap)
            Dim saved = JsonSerializer.Deserialize(Of MapNavigator.SavedRoute)(IO.File.ReadAllText(file))
            check(Not saved.UseWasd AndAlso saved.Waypoints.SequenceEqual({start, first, afterGap, last}) AndAlso
                  PumpUntil(windows, Function() game.View = MapView.Hidden),
                  "Finish and save writes a click-only path with only observed manual waypoints on both sides and then hides the map")
        Finally
            pages.SelectedTab = nav
            game.CoverCoordinates = False
            game.SetPosition(start)
            nav.Halt("Navigation stopped.")
        End Try
    End Sub

    Private Sub CheckManualWalking(check As Action(Of Boolean, String), windows As MapWindow(), nav As MapNavigator)
        Dim game = windows(0), spawn = game.Position
        game.View = MapView.Hidden
        game.ToggleMapOnKey = True
        Dim controls = ModernUiChecks.Descendants(nav).ToList()
        Dim startWalkKeys = game.WalkKeyMessages.Count
        controls.OfType(Of NumericUpDown)().Single(Function(field) field.AccessibleName = "Destination X").Value = spawn.X + 8
        controls.OfType(Of NumericUpDown)().Single(Function(field) field.AccessibleName = "Destination Y").Value = spawn.Y
        Dim startClicks = game.GroundClickCount, startKeys = game.MapKeyMessages.Count, startDrags = game.CameraReleases
        controls.OfType(Of Button)().Single(Function(button) button.Text = "Go to X/Y").PerformClick()
        Dim walking = PumpUntil(windows, Function() game.GroundClickCount > startClicks)
        Dim notice = DirectCast(GetType(MapNavigator).GetField("_notice", Members).GetValue(nav), Label)
        check(walking AndAlso game.View = MapView.Expanded AndAlso game.MapKeyMessages.Count = startKeys + 4 AndAlso
              game.CameraReleases = startDrags + 1 AndAlso game.WalkKeyMessages.Count = startWalkKeys,
              $"Go to X/Y opens the large map and adjusts the camera before walking (view {game.View}, M events {game.MapKeyMessages.Count - startKeys}, drags {game.CameraReleases - startDrags}, clicks {game.GroundClickCount - startClicks}, {notice.Text})")
        If Not walking Then Return

        Dim openKeys = game.MapKeyMessages.Count, walkClicks = game.GroundClickCount
        Dim targets = GetType(MapNavigator).GetField("_targets", Members)
        game.CoverCoordinates = True
        Dim waiting = PumpUntil(windows, Function() CBool(GetType(MapNavigator).GetField("_waitingForWalkReading", Members).GetValue(nav)))
        Dim elapsed = Stopwatch.StartNew()
        PumpUntil(windows, Function() elapsed.ElapsedMilliseconds >= 4500)
        PumpUntil(windows, Function() elapsed.ElapsedMilliseconds >= 8500)
        check(waiting AndAlso targets.GetValue(nav) IsNot Nothing AndAlso game.View = MapView.Expanded AndAlso
              game.MapKeyMessages.Count = openKeys AndAlso game.GroundClickCount = walkClicks,
              "More than eight seconds without X/Y keeps the manual route and large map open without another M or movement")
        check(notice.Text.Contains("X/Y") AndAlso notice.Text.Contains("Waypoint 1/1") AndAlso notice.Text.Contains($"{spawn.X + 8} / {spawn.Y}"),
              "A manual route with covered coordinates shows the X/Y hold and its pending destination")
        Dim reading = DirectCast(GetType(MapNavigator).GetField("_reading", Members).GetValue(nav), Label)
        check(reading.Text.Contains("Waiting for Mandara") AndAlso reading.Text.Contains($"Destination {spawn.X + 8} / {spawn.Y}"),
              "The missing-coordinate display keeps the expected map and real destination visible")
        game.CoverCoordinates = False
        game.View = MapView.Hidden
        game.ToggleMapOnKey = False
        Dim requested = PumpUntil(windows, Function() game.MapKeyMessages.Count >= openKeys + 2)
        check(requested AndAlso game.GroundClickCount = walkClicks, "An active manual path requests M and holds movement while coordinates are missing")
        If Not requested Then Return
        game.View = MapView.Expanded
        Dim resumed = PumpUntil(windows, Function() game.GroundClickCount > walkClicks)
        check(resumed, "Reopening the manual path at its last verified point resumes movement")
        If Not resumed Then Return

        openKeys = game.MapKeyMessages.Count
        walkClicks = game.GroundClickCount
        game.View = MapView.Hidden
        requested = PumpUntil(windows, Function() game.MapKeyMessages.Count >= openKeys + 2)
        game.SetPosition(New Point(spawn.X + 2, spawn.Y))
        game.View = MapView.Expanded
        game.ToggleMapOnKey = True
        resumed = PumpUntil(windows, Function() game.GroundClickCount > walkClicks)
        check(requested AndAlso resumed AndAlso targets.GetValue(nav) IsNot Nothing AndAlso game.View = MapView.Expanded AndAlso game.MapKeyMessages.Count = openKeys + 2,
              "Reopening after the character takes two more steps resumes the same waypoint without hiding the map")
        walkClicks = game.GroundClickCount
        game.SetPosition(New Point(spawn.X + 7, spawn.Y))
        Dim closeIn = PumpUntil(windows, Function() game.GroundClickCount > walkClicks)
        check(closeIn AndAlso targets.GetValue(nav) IsNot Nothing, "One tile from the final coordinate navigation still requests a step")
        game.SetPosition(New Point(spawn.X + 8, spawn.Y))
        Dim arrived = PumpUntil(windows, Function() targets.GetValue(nav) Is Nothing AndAlso game.View = MapView.Hidden)
        check(arrived AndAlso game.WalkKeyMessages.Count = startWalkKeys AndAlso notice.Text.Contains($"Arrived at {spawn.X + 8} / {spawn.Y}"),
              "Manual navigation reaches the exact last coordinate and closes the map without a movement key")
        game.SetPosition(spawn)
    End Sub

    Private Sub CheckCompactMapRequest(check As Action(Of Boolean, String), folder As String, windows As MapWindow(),
                                       target As LauncherWindowNumbering.NumberedLauncher)
        Dim game = windows(0), other = windows(1)
        Dim initialKeys = game.MapKeyMessages.Count, otherKeys = other.MapKeyMessages.Count
        Dim pair = {NativeMethods.WM_KEYDOWN, NativeMethods.WM_KEYUP}
        Dim received As Func(Of Integer, Boolean) = Function(count)
            Return game.MapKeyMessages.Skip(initialKeys).SequenceEqual(Enumerable.Repeat(pair, count).SelectMany(Function(keys) keys)) AndAlso
                other.MapKeyMessages.Count = otherKeys
        End Function
        Using nav As New MapNavigator(target, Path.Combine(folder, "map-8.json"), Function() True)
            nav.BindReturn(Function() False, Function() Rectangle.Empty, Function() 0, Function() False, Function() False, Function() "seiya")
            nav.RecordFarmFromHere()
            Dim timer = DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(nav), System.Windows.Forms.Timer)
            timer.Stop()
            game.ToggleMapOnKey = False
            Dim sampleType = GetType(MapNavigator).GetNestedType("NavigationReading", BindingFlags.NonPublic)
            Dim sample = Activator.CreateInstance(sampleType, nonPublic:=True)
            sampleType.GetField("Character").SetValue(sample, "seiya")
            sampleType.GetField("CanRequestMap").SetValue(sample, True)
            Dim request = GetType(MapNavigator).GetMethod("RequestMapIfNeeded", Members)
            Dim capturedAt = Environment.TickCount64
            Dim observe As Action(Of Integer) = Sub(frames)
                For n = 1 To frames
                    capturedAt += 400
                    sampleType.GetField("CapturedAt").SetValue(sample, capturedAt)
                    request.Invoke(nav, {sample, capturedAt})
                    Application.DoEvents()
                Next
            End Sub
            observe(7)
            check(received(1), "A closed map awaiting its compact view receives one M despite repeated frames")
            sampleType.GetField("MapPanelVisible").SetValue(sample, True)
            sampleType.GetField("CompactMapVisible").SetValue(sample, True)
            observe(7)
            check(received(2), "A compact map with unreadable X/Y receives a second M once while it expands")
            sampleType.GetField("CompactMapVisible").SetValue(sample, False)
            sampleType.GetField("CanRequestMap").SetValue(sample, False)
            observe(4)
            check(received(2), "An expanded map with covered X/Y stays open while the recorder waits")
            sampleType.GetField("DisplayPosition").SetValue(sample, New Point(310, 400))
            sampleType.GetField("MapName").SetValue(sample, RespawnPlan.BuiltInMap)
            observe(4)
            sampleType.GetField("MapName").SetValue(sample, "")
            sampleType.GetField("MapPanelVisible").SetValue(sample, False)
            sampleType.GetField("DisplayPosition").SetValue(sample, Nothing)
            sampleType.GetField("CanRequestMap").SetValue(sample, True)
            observe(5)
            check(received(3), "Closing an expanded map arms a new map-opening cycle")
            sampleType.GetField("MapPanelVisible").SetValue(sample, True)
            sampleType.GetField("CompactMapVisible").SetValue(sample, True)
            sampleType.GetField("DisplayPosition").SetValue(sample, New Point(310, 400))
            observe(7)
            check(received(4), "A recorder with compact X/Y asks once for the expanded map to identify the route")
            sampleType.GetField("CompactMapVisible").SetValue(sample, False)
            sampleType.GetField("MapName").SetValue(sample, RespawnPlan.BuiltInMap)
            sampleType.GetField("ReadoutArea").SetValue(sample, MapNavigator.MapArea)
            observe(6)
            check(received(4), "Repeated full-map frames during the route never trigger another M")
            nav.CancelRespawnRecording()
            Using pages As New TabControl With {.Dock = DockStyle.Fill}, idle As New TabPage("Dashboard")
                pages.TabPages.AddRange({idle, nav})
                other.Controls.Add(pages)
                pages.SelectedTab = nav
                timer.Stop()
                sampleType.GetField("CanRequestMap").SetValue(sample, False)
                observe(6)
                check(nav.Visible AndAlso received(4), "Cleanup waits while the character identity or living HUD cannot be verified")
                sampleType.GetField("CanRequestMap").SetValue(sample, True)
                observe(6)
                check(received(5), "The verified large map receives one close command after cancel")
                sampleType.GetField("MapPanelVisible").SetValue(sample, False)
                sampleType.GetField("ReadoutArea").SetValue(sample, Rectangle.Empty)
                sampleType.GetField("DisplayPosition").SetValue(sample, Nothing)
                sampleType.GetField("MapName").SetValue(sample, "")
                observe(6)
                check(received(5), "Once hidden, later samples never reopen the map")
                Dim state = DirectCast(GetType(MapNavigator).GetField("_returnState", Members).GetValue(nav), RespawnState)
                state.Pause("Return paused at spawn")
                pages.SelectedTab = idle
                GetType(MapNavigator).GetField("_mapCleanupPending", Members).SetValue(nav, True)
                sampleType.GetField("MapPanelVisible").SetValue(sample, True)
                sampleType.GetField("DisplayPosition").SetValue(sample, New Point(335, 819))
                sampleType.GetField("MapName").SetValue(sample, RespawnPlan.JinaMap)
                observe(12)
                check(received(5), "Pausing a return at the Jina spawn leaves the map open even after switching tabs")
                sampleType.GetField("MapPanelVisible").SetValue(sample, False)
                sampleType.GetField("DisplayPosition").SetValue(sample, Nothing)
                sampleType.GetField("MapName").SetValue(sample, "")
                nav.RecordFarmFromHere()
                timer.Stop()
                sampleType.GetField("MapLayoutAmbiguous").SetValue(sample, True)
                observe(22)
                check(received(5), "Conflicting panel markers cannot advance the three-state map cycle")
                sampleType.GetField("MapLayoutAmbiguous").SetValue(sample, False)
                observe(45)
                check(received(7), "An ignored M may retry once after a delay and cannot repeat indefinitely")
            End Using
        End Using
    End Sub

    Private Function LoadPlan(path As String) As RespawnPlan
        Return New FarmRouteStore(path).Load()
    End Function

    Friend Function FindTrail(nav As MapNavigator) As FarmBreadcrumbTrail
        Return DirectCast(nav.Controls.Find(NameOf(FarmBreadcrumbTrail), True).Single(), FarmBreadcrumbTrail)
    End Function

    Private Function PumpUntil(windows As MapWindow(), ready As Func(Of Boolean)) As Boolean
        Dim elapsed = Stopwatch.StartNew()
        Do
            For Each window In windows
                window.Refresh()
            Next
            Application.DoEvents()
            If ready() Then Return True
            Thread.Sleep(45)
        Loop While elapsed.ElapsedMilliseconds < 8000
        Return False
    End Function
End Module
