Imports System.Drawing
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module WaypointRecoveryChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Private Const CharacterName As String = "RouteTest"
    Private Const ShambalaCharacter As String = "xCOSMICGAROUx"
    Private Const ShambalaSlot As Integer = 2
    Private Const MapName As String = RespawnPlan.BuiltInMap
    Private ReadOnly Spawn As New Point(100, 100)
    Private ReadOnly Turn As New Point(110, 100)
    Private ReadOnly Checkpoint As New Point(110, 112)
    Private ReadOnly Farm As New Point(122, 112)

    Friend Class Game
        Inherits Form
        Friend ReadOnly Nav As MapNavigator
        Friend ReadOnly Plan As RespawnPlan
        Friend ActiveCharacter As String
        Friend Clock As Long = Environment.TickCount64
        Friend Clicks As Integer
        Friend MapPanel As New Rectangle(510, 0, 514, 520)
        Friend HudPanel As Rectangle
        Friend MapDrags As Integer
        Friend CameraDrags, CameraReleases As Integer
        Friend ZoomInCount, ZoomOutCount As Integer
        Friend MapKeys As Integer
        Friend MapReleases As Integer
        Friend MovementKeyEvents As Integer
        Friend NpcFrame As GameTextReading
        Friend EscapeKeys, EscapeReleases As Integer
        Friend PollMap As Boolean
        Friend TrackCoordinates As Boolean
        Friend ManualContinuity As Boolean?
        Friend IgnoreMapDrag As Boolean
        Private _dragging As Boolean
        Friend ReadOnly GroundClicks As New List(Of Point)
        Private ReadOnly _reading As Type = GetType(MapNavigator).GetNestedType("NavigationReading", BindingFlags.NonPublic)

        Friend Sub New(Optional owner As String = CharacterName, Optional slotNumber As Integer = 3,
                       Optional sharedFolder As String = Nothing)
            ActiveCharacter = owner
            ClientSize = MapNavigator.GameSize
            Dim slot As New LauncherWindowNumbering.NumberedLauncher With {.Number = slotNumber, .Handle = Handle, .Pid = Environment.ProcessId}
            Using self = Diagnostics.Process.GetCurrentProcess()
                slot.Started = self.StartTime.ToUniversalTime().Ticks
            End Using
            Dim directory = If(sharedFolder, IO.Path.Combine(IO.Path.GetTempPath(), "NeoBot-waypoint-" & Guid.NewGuid().ToString("N")))
            Dim library = If(sharedFolder Is Nothing, Nothing, New FarmRouteStore.SharedRoutes(directory))
            Nav = New MapNavigator(slot, IO.Path.Combine(directory, $"map-{slotNumber}.json"), Function() False, Function() False, library)
            Nav.BindReturn(Function() True, Function() Rectangle.Empty, Function() 0, Function() False, Function() True, Function() ActiveCharacter)
            Plan = DirectCast(GetType(MapNavigator).GetField("_returnPlan", Members).GetValue(Nav), RespawnPlan)
            If library Is Nothing Then
                Plan.Route = {Spawn, Turn, Checkpoint, Farm}.ToList()
                Plan.FarmRadius = 4
            End If
            Plan.Enabled = True
            Plan.ResumeHp = 65
        End Sub

        Friend ReadOnly Property State As RespawnState
            Get
                Return DirectCast(GetType(MapNavigator).GetField("_returnState", Members).GetValue(Nav), RespawnState)
            End Get
        End Property

        Friend ReadOnly Property Remaining As Point()
            Get
                Dim pending = DirectCast(GetType(MapNavigator).GetField("_targets", Members).GetValue(Nav), Queue(Of Point))
                Return If(pending?.ToArray(), Array.Empty(Of Point)())
            End Get
        End Property

        Friend Function Restore(waypoint As Point, Optional character As String = CharacterName, Optional map As String = MapName,
                                Optional origin As Point? = Nothing) As Boolean
            Dim restored = Nav.RestoreInterruptedWaypoint(character, map, waypoint, origin)
            ' The real restart uses TickCount64 for the handoff. Start the simulated captures after that timestamp.
            Clock = Environment.TickCount64
            Return restored
        End Function

        Friend Sub ObserveShambala(position As Point, Optional portal As PortalView = PortalView.None, Optional hp As Integer = 85,
                                   Optional capturedAt As Long? = Nothing)
            Observe(position, hp, ActiveCharacter, ShambalaRoute.MapName, portal:=portal, capturedAt:=capturedAt)
        End Sub

        Friend Sub Observe(position As Point?, Optional hp As Integer = 85, Optional character As String = CharacterName,
                           Optional map As String = MapName, Optional age As Long = 0, Optional prompt As Boolean = False,
                           Optional portal As PortalView = PortalView.None, Optional capturedAt As Long? = Nothing)
            Dim releases = CameraReleases
            ObserveFrame(position, hp, character, map, age, prompt, portal, capturedAt)
            If CameraReleases = releases Then Return
            ' Keep the character stationary over fresh polls during farm zoom.
            ' Only the caller's next observation may authorize a movement step.
            For frame = 1 To 8
                If ZoomOutCount = CameraReleases * ExpectedFarmZoomOut Then Exit For
                Dim before = ZoomInCount + ZoomOutCount
                ObserveFrame(position, hp, character, map, 0, prompt, portal, Nothing)
                If ZoomInCount + ZoomOutCount = before Then Exit For
            Next
        End Sub

        ' Once movement has ended, advance both the frame and poll timestamps
        ' together so a long gap can be tested without sleeping or aging the frame.
        Friend Sub ObserveArrival(position As Point, hp As Integer?, map As String, Optional elapsedMs As Long = 100)
            GetType(MapNavigator).GetField("_position", Members).SetValue(Nav, position)
            GetType(MapNavigator).GetField("_displayPosition", Members).SetValue(Nav, position)
            GetType(MapNavigator).GetField("_currentMap", Members).SetValue(Nav, map)
            ObserveFrame(position, hp, ActiveCharacter, map, 0, False, PortalView.None, Nothing, elapsedMs)
        End Sub

        Private Sub ObserveFrame(position As Point?, hp As Integer?, character As String, map As String, age As Long,
                                 prompt As Boolean, portal As PortalView, capturedAt As Long?, Optional elapsedMs As Long? = Nothing)
            Dim road = map = ShambalaRoute.MapName OrElse FarmRoadSteering.IsRoad(map, Plan.ForMap(map))
            Dim fullFrame = TrackCoordinates OrElse road
            If elapsedMs.HasValue Then
                Clock += elapsedMs.Value
            ElseIf fullFrame Then
                ' Road clicks recheck the real time after dispatch. A mock frame
                ' must be newer than the handoff without being in the future.
                If Not Threading.SpinWait.SpinUntil(Function() Environment.TickCount64 > Clock, 1000) Then Throw New TimeoutException()
                Clock = Environment.TickCount64
            Else
                Clock += 100
            End If
            Dim sample = Activator.CreateInstance(_reading, True)
            _reading.GetField("Portal").SetValue(sample, portal)
            _reading.GetField("Position").SetValue(sample, position)
            _reading.GetField("Character").SetValue(sample, character)
            _reading.GetField("MapName").SetValue(sample, If(MapPanel.IsEmpty, "", map))
            _reading.GetField("Hp").SetValue(sample, hp)
            _reading.GetField("Prompt").SetValue(sample, prompt)
            _reading.GetField("CapturedAt").SetValue(sample, capturedAt.GetValueOrDefault(Clock - age))
            If fullFrame Then
                _reading.GetField("DisplayPosition").SetValue(sample, position)
                Dim area = MapNavigator.MapArea
                area.X = MapPanel.X
                _reading.GetField("ReadoutArea").SetValue(sample, If(position.HasValue, area, Rectangle.Empty))
                _reading.GetField("MapPanel").SetValue(sample, MapPanel)
                _reading.GetField("HudPanel").SetValue(sample, HudPanel)
                _reading.GetField("MapPanelVisible").SetValue(sample, Not MapPanel.IsEmpty)
                _reading.GetField("CompactMapVisible").SetValue(sample, MapPanel.Size = MapNavigator.CompactMapSize)
                _reading.GetField("CanRequestMap").SetValue(sample, True)
                _reading.GetField("InventoryInspected").SetValue(sample, True)
                If NpcFrame IsNot Nothing Then
                    GetType(MapNavigator).GetMethod("InspectGroundPanels", BindingFlags.NonPublic Or BindingFlags.Static).Invoke(Nothing, {NpcFrame, sample})
                End If
                If TrackCoordinates Then
                    If MapPanel.Size = New Size(514, 520) Then
                        _reading.GetField("CoordinateStrip").SetValue(sample, New Rectangle(MapPanel.X + 6, MapPanel.Y + 503, 80, 13))
                    End If
                    If MapPanel.Size = MapNavigator.CompactMapSize Then
                        ' The small panel supplies only raw X/Y. Only the tracker can bind them to the road.
                        _reading.GetField("MapName").SetValue(sample, "")
                        _reading.GetField("Position").SetValue(sample, Nothing)
                        _reading.GetField("ReadoutArea").SetValue(sample, MapPanel)
                        _reading.GetField("CoordinateStrip").SetValue(sample, New Rectangle(MapPanel.X + 6, MapPanel.Y + 164, 68, 8))
                    End If
                    GetType(MapNavigator).GetMethod("TrackRoutePosition", Members).Invoke(Nav, {sample, Clock})
                End If
                GetType(MapNavigator).GetField("_latestReading", Members).SetValue(Nav, sample)
                If CBool(GetType(MapNavigator).GetMethod("HoldForNpcChat", Members).Invoke(Nav, {sample, Clock})) Then
                    Application.DoEvents()
                    Return
                End If
                If road Then GetType(MapNavigator).GetField("_stepAt", Members).SetValue(Nav, Clock - 2100)
                If PollMap Then
                    GetType(MapNavigator).GetMethod("RequestMapIfNeeded", Members).Invoke(Nav, {sample, Clock})
                    ' As in MapNavigator, a frame used to resize the map cannot also send a step.
                    If CBool(_reading.GetField("HoldForResize").GetValue(sample)) Then
                        Application.DoEvents()
                        Return
                    End If
                End If
            End If
            If ManualContinuity.HasValue Then
                ManualContinuity = CBool(GetType(MapNavigator).GetMethod("CheckManualMapContinuity", Members).Invoke(Nav, {sample, Clock}))
                Return
            End If
            Dim tick = DirectCast(GetType(MapNavigator).GetMethod("HandleReturn", Members).Invoke(Nav, {sample, Clock}), Task)
            While Not tick.IsCompleted
                Application.DoEvents()
                Threading.Thread.Sleep(2)
            End While
            tick.GetAwaiter().GetResult()
            Application.DoEvents()
        End Sub

        Friend Sub BlockAfterFirstTurn()
            State.AwaitOrdinaryRespawn(CharacterName, Clock)
            Observe(Spawn)
            Observe(Spawn)
            ' The first turn has just been reached; the character is still settling on this frame.
            GetType(MapNavigator).GetField("_stillSince", Members).SetValue(Nav, Clock)
            Observe(Turn)
            Nav.HoldBlockedWaypoint("Click did not move the character.", Clock)
        End Sub

        Protected Overrides Sub WndProc(ByRef message As Message)
            If (message.Msg = NativeMethods.WM_KEYDOWN OrElse message.Msg = NativeMethods.WM_KEYUP) AndAlso
                {Keys.W, Keys.A, Keys.S, Keys.D}.Contains(CType(message.WParam.ToInt32(), Keys)) Then
                MovementKeyEvents += 1
            ElseIf message.Msg = &H100 AndAlso message.WParam.ToInt32() = CInt(Keys.Escape) Then
                EscapeKeys += 1
            ElseIf message.Msg = &H101 AndAlso message.WParam.ToInt32() = CInt(Keys.Escape) Then
                EscapeReleases += 1
            ElseIf message.Msg = &H100 AndAlso message.WParam.ToInt32() = CInt(Keys.M) Then
                MapKeys += 1
            ElseIf message.Msg = &H101 AndAlso message.WParam.ToInt32() = CInt(Keys.M) Then
                MapReleases += 1
            ElseIf message.Msg = &H204 Then
                CameraDrags += 1
            ElseIf message.Msg = &H205 Then
                CameraReleases += 1
                ' Simulated captures after the drag must be newer than the release.
                Clock = Environment.TickCount64
            ElseIf message.Msg = PreviewInput.Wheel Then
                Dim delta = (message.WParam.ToInt64() >> 16) And &HFFFFL
                If delta = 120 Then ZoomInCount += 1
                If delta = (-120 And &HFFFF) Then ZoomOutCount += 1
                Clock = Environment.TickCount64
                Return
            ElseIf message.Msg = &H201 Then
                Dim p As New Point(message.LParam.ToInt32())
                _dragging = p = MapPanel.Location + New Size(92, 7)
                If _dragging Then
                    MapDrags += 1
                Else
                    Clicks += 1
                    GroundClicks.Add(p)
                End If
            ElseIf message.Msg = &H202 AndAlso _dragging Then
                If Not IgnoreMapDrag Then MapPanel.Location = New Point(message.LParam.ToInt32()) - New Size(92, 7)
                _dragging = False
            End If
            MyBase.WndProc(message)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing AndAlso Nav IsNot Nothing Then
                Nav.Dispose()
                ' The temporary profile may be deleted immediately after this
                ' fake window closes. Wait for its asynchronous report writes.
                Nav.FarmReportsSaved.GetAwaiter().GetResult()
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class

    Friend Sub Run(check As Action(Of Boolean, String))
        CheckRouteStatus(check)
        CheckJinaRoad(check)
        CheckMandaraRoad(check)
        CheckShambalaRoad(check)
        CheckRestartOrigin(check)
        CheckSavedGap(check)
        Using game As New Game()
            game.BlockAfterFirstTurn()
            Dim nav = game.Nav
            Dim blockedNotice = nav.DashboardRecoveryAlert
            check(nav.WaitingForWaypoint AndAlso nav.BlocksCombat AndAlso blockedNotice.StartsWith("Click did not move the character.") AndAlso
                  blockedNotice.Contains("110 / 112"), "A blocked return shows the actual movement failure before the saved waypoint coordinates")
            Dim outside = Checkpoint + New Size(2, 0)
            game.Observe(outside)
            check(nav.DashboardRecoveryAlert = blockedNotice AndAlso nav.RecoveryNotice = blockedNotice,
                  "A fresh map read preserves the movement failure and waypoint on both the route page and dashboard")
            nav.AcknowledgeDashboardNotice()
            game.Observe(outside, age:=100)
            check(nav.WaitingForWaypoint AndAlso nav.DashboardRecoveryAlert = "" AndAlso game.Clicks = 0,
                  "Acknowledging the warning and repeating one capture cannot release the held walk")
            game.Observe(Checkpoint, age:=2000)
            game.Observe(Checkpoint)
            game.Observe(Checkpoint, age:=100)
            check(nav.WaitingForWaypoint AndAlso game.Clicks = 0, "Stale or repeated capture timestamps cannot verify the held waypoint")
            Dim adjacent = Checkpoint + New Size(1, 1)
            game.Observe(adjacent)
            check(nav.WaitingForWaypoint AndAlso game.Clicks = 0, "A coordinate change inside the intermediate radius starts a fresh confirmation")
            game.Observe(adjacent)
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Remaining.SequenceEqual({Farm}) AndAlso nav.BlocksCombat AndAlso game.Clicks = 0,
                  "Two matching fresh reads within 1.5 units release exactly the remaining route without clicking on the confirming frame")
        End Using
        CheckRestarts(check)
        CheckFarmArrival(check)
        CheckInterruptions(check)
    End Sub

    Private Sub CheckRouteStatus(check As Action(Of Boolean, String))
        Using game As New Game With {.TrackCoordinates = True}
            Dim nav = game.Nav
            Dim label = DirectCast(GetType(MapNavigator).GetField("_notice", Members).GetValue(nav), Label)
            game.State.AwaitOrdinaryRespawn(CharacterName, game.Clock)
            game.Observe(Spawn)
            check(label.Text.Contains("spawn") AndAlso label.Text.Contains("1/2") AndAlso label.Text = nav.RecoveryNotice,
                  "The route and account show the first spawn confirmation while movement is held")
            game.Observe(Spawn)
            check(label.Text.Contains("Waypoint 1/3") AndAlso label.Text.Contains("110 / 100") AndAlso label.Text.Contains("camera"),
                  "Automatic playback identifies the first pending turn and camera setup")
            game.Observe(Nothing)
            check(label.Text.Contains("Cannot read X/Y") AndAlso label.Text.Contains("Waypoint 1/3") AndAlso label.Text = nav.RecoveryNotice,
                  "Covered X/Y identifies the unreadable map area without losing the current waypoint")
            GetType(MapNavigator).GetField("_statusSince", Members).SetValue(nav, Environment.TickCount64 - 7000)
            game.Observe(Nothing)
            check(label.Text.Contains("7s") AndAlso label.Text = nav.RecoveryNotice AndAlso nav.BlocksCombat AndAlso game.Clicks = 0,
                  "An ongoing coordinate hold reports elapsed time without renewing motion or combat")
            game.Observe(Spawn)
            check(label.Text.Contains("Rechecking") AndAlso label.Text.Contains("1/2") AndAlso Not label.Text.Contains("7s"),
                  "Fresh X/Y replaces the outage timer with the new confirmation count")
            game.Observe(Spawn, age:=2000)
            check(label.Text.Contains("stale") AndAlso label.Text.Contains("Waypoint 1/3") AndAlso nav.BlocksCombat,
                  "A stale capture is distinguished from a covered readout")
            game.Observe(Spawn, character:="AnotherPlayer")
            check(label.Text.Contains("AnotherPlayer") AndAlso label.Text = nav.RecoveryNotice AndAlso game.State.Phase = RespawnPhase.Paused,
                  "A changed character leaves its stop reason on the route page and account")
        End Using
    End Sub

    Friend Sub CheckFarmArrival(check As Action(Of Boolean, String))
        CheckLowHpArrival(check)
        For Each path In {MandaraRoute.Create(), JinaRoute.Create(), ShambalaRoute.Create()}
            Dim center = path.Route.Last()
            check(path.AtFarm(center + New Size(0, 7)) AndAlso path.AtFarm(center - New Size(7, 0)) AndAlso
                  path.AtFarm(center + New Size(4, 5)) AndAlso Not path.AtFarm(center + New Size(5, 5)) AndAlso
                  Not path.AtFarm(center + New Size(8, 0)), $"Farm {center} includes the seven-unit circle and excludes its outer corners")
        Next
        Using game As New Game With {.TrackCoordinates = True, .PollMap = True}
            game.Plan.FarmRadius = 7
            Dim origin = Farm - New Size(10, 0), edge = Farm - New Size(7, 0)
            check(game.Restore(Farm, origin:=origin), "The final farm leg can be restored a short distance outside the circle")
            DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
            game.Observe(origin)
            game.Observe(origin)
            game.MapPanel = New Rectangle(New Point(848, 0), MapNavigator.CompactMapSize)
            game.Observe(edge)
            game.Observe(edge)
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Remaining.SequenceEqual({Farm}) AndAlso
                  game.MapKeys = 1 AndAlso game.Clicks = 0 AndAlso game.CameraDrags = 0,
                  "The compact map requests a fresh landmark at the farm edge before movement or arrival")
            game.MapPanel = New Rectangle(510, 0, 514, 520)
            game.Observe(edge)
            game.Observe(edge)
            check(game.State.Phase = RespawnPhase.AwaitArrival AndAlso game.Remaining.Length = 0 AndAlso game.Clicks = 0 AndAlso
                  game.CameraDrags = 0, "The confirmed farm edge ends a restored walk without another step or camera drag")
            game.Observe(edge, hp:=90)
            game.Observe(Farm - New Size(8, 0), hp:=90)
            check(game.State.Phase = RespawnPhase.Paused AndAlso game.Nav.BlocksCombat,
                  "Walking back outside the farm during arrival confirmation cannot resume combat")
        End Using
        Using game As New Game()
            Dim path = JinaRoute.Create(), legs = path.WalkingWaypoints()
            game.Plan.OtherMaps(RespawnPlan.JinaMap) = path
            Dim turn = legs(legs.Count - 2), center = path.Route.Last()
            check(game.Restore(turn, map:=RespawnPlan.JinaMap), "Jina can restore its final bend")
            DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
            Dim outside = center + New Size(8, 0)
            game.Observe(outside, map:=RespawnPlan.JinaMap)
            game.Observe(outside, map:=RespawnPlan.JinaMap)
            check(game.State.Phase <> RespawnPhase.AwaitArrival AndAlso game.Nav.BlocksCombat,
                  "The Jina farm circle is centered on the saved endpoint, not the last bend")
            Dim edge = center + New Size(0, 7)
            game.Observe(edge, map:=RespawnPlan.JinaMap)
            game.Observe(edge, map:=RespawnPlan.JinaMap)
            check(game.State.Phase = RespawnPhase.AwaitArrival AndAlso game.Clicks = 0 AndAlso game.Remaining.Length = 0,
                  "Rejoining Jina inside the farm at its last bend completes the walk without an extra click")
        End Using
    End Sub

    Private Sub CheckLowHpArrival(check As Action(Of Boolean, String))
        Const jina As String = RespawnPlan.JinaMap
        Dim inside As New Point(196, 819), center As New Point(193, 819)
        For Each scenario In {"low HP", "zero HP", "unreadable HP", "outside the farm"}
            Using game As New Game(slotNumber:=7)
                Dim path = JinaRoute.Create()
                path.FarmRadius = 7
                path.ResumeHp = 50
                game.Plan.OtherMaps(jina) = path
                Dim successes As New List(Of String), reached = 0, failures = 0
                AddHandler game.Nav.ReturnSucceeded, Sub(name) successes.Add(name)
                AddHandler game.Nav.FarmingAreaReached, Sub() reached += 1
                AddHandler game.Nav.ReturnFailed, Sub(reason) failures += 1
                game.Restore(center, map:=jina)
                DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
                game.Observe(inside, hp:=4, map:=jina)
                game.Observe(inside, hp:=4, map:=jina)
                check(game.State.Phase = RespawnPhase.AwaitArrival AndAlso game.Nav.BlocksCombat AndAlso
                      game.Remaining.Length = 0 AndAlso game.Clicks = 0,
                      $"Game 7 stops at 196/819 inside the Jina farm ({scenario})")
                game.ObserveArrival(inside, 4, jina, elapsedMs:=61000)
                check(game.State.Phase = RespawnPhase.AwaitArrival AndAlso game.Nav.BlocksCombat AndAlso
                      game.Nav.RecoveryNotice.Contains("1/2") AndAlso Not game.Nav.RecoveryNotice.Contains("50%") AndAlso failures = 0,
                      $"A fresh 4% HP frame after a minute counts toward arrival ({scenario})")
                Select Case scenario
                    Case "low HP"
                        game.ObserveArrival(inside, 4, jina, elapsedMs:=0)
                        check(game.Nav.BlocksCombat AndAlso successes.Count = 0 AndAlso reached = 0,
                              "A duplicate low-HP frame cannot release combat or signal arrival")
                        game.ObserveArrival(inside, 1, jina)
                        check(game.State.Phase = RespawnPhase.Monitoring AndAlso Not game.Nav.BlocksCombat AndAlso
                              successes.SequenceEqual({jina}) AndAlso reached = 1 AndAlso failures = 0,
                              "Two fresh positive HP readings release combat at 196/819 despite the old 50% setting")
                        game.ObserveArrival(inside, 1, jina)
                        check(successes.Count = 1 AndAlso reached = 1 AndAlso failures = 0 AndAlso
                              game.Clicks = 0 AndAlso game.CameraDrags = 0 AndAlso game.MapDrags = 0,
                              "Game 7 reports Jina arrival once without further movement or camera input")
                        Dim refresh = GetType(MapNavigator).GetMethod("UpdateReading", Members)
                        Dim reading = DirectCast(GetType(MapNavigator).GetField("_reading", Members).GetValue(game.Nav), Label)
                        refresh.Invoke(game.Nav, Nothing)
                        check(reading.Text.Contains("Current 196 / 819") AndAlso reading.Text.Contains("Destination 193 / 819") AndAlso
                              reading.Text.Contains($"Distance {3.0:0.0}"), $"The completed Jina return still displays the farm and actual distance ({reading.Text})")
                        For Each field In {"_displayPosition", "_position", "_currentMap"}
                            GetType(MapNavigator).GetField(field, Members).SetValue(game.Nav, If(field = "_currentMap", "", Nothing))
                        Next
                        refresh.Invoke(game.Nav, Nothing)
                        Dim notice = DirectCast(GetType(MapNavigator).GetField("_notice", Members).GetValue(game.Nav), Label).Text
                        check(reading.Text.Contains("Destination 193 / 819") AndAlso Not reading.Text.Contains("Waiting") AndAlso
                              notice.Contains("196 / 819") AndAlso notice.Contains("Combat resumed"), "Closing the farm map keeps the arrival result visible without a false wait")
                        GetType(MapNavigator).GetMethod("SetDestination", Members).Invoke(game.Nav, {New Point(15, 20)})
                        check(reading.Text.Contains("Destination 15 / 20"), "Editing X/Y after arrival shows the new manual target")
                    Case Else
                        Dim position = If(scenario = "outside the farm", center + New Size(8, 0), inside)
                        Dim hp As Integer? = If(scenario = "outside the farm", 4, 0)
                        If scenario = "unreadable HP" Then hp = Nothing
                        game.ObserveArrival(position, hp, jina)
                        game.ObserveArrival(position, hp, jina)
                        game.ObserveArrival(inside, 4, jina)
                        check(game.Nav.BlocksCombat AndAlso successes.Count = 0 AndAlso reached = 0 AndAlso game.Clicks = 0,
                              $"A reading with {scenario} breaks arrival confirmation and cannot release combat")
                End Select
            End Using
        Next
    End Sub

    Private Sub CheckShambalaReturn(check As Action(Of Boolean, String), character As String, slotNumber As Integer)
        Dim route = ShambalaRoute.Waypoints()
        Dim gate = ShambalaRoute.Entry, landing = ShambalaRoute.Landing
        Dim secondWalk = route.Skip(route.IndexOf(landing) + 1).ToArray()
        Using game As New Game(character, slotNumber)
            game.Plan.OtherMaps(ShambalaRoute.MapName) = ShambalaRoute.Create()
            game.State.AwaitOrdinaryRespawn(character, game.Clock)
            game.ObserveShambala(ShambalaRoute.Spawn)
            game.ObserveShambala(ShambalaRoute.Spawn)
            check(game.Nav.ReturningToFarm AndAlso game.Remaining.SequenceEqual(route.Skip(1)) AndAlso game.Clicks = 0,
                  "Two verified Shambala spawn readings queue both walks and the portal in order")
            game.ObserveShambala(ShambalaRoute.Spawn)
            check(game.CameraDrags = 1 AndAlso game.CameraReleases = 1 AndAlso game.Clicks = 0,
                  "Shambala adjusts the camera before the first town step")
            For Each p In route.TakeWhile(Function(point) point <> gate)
                game.ObserveShambala(p)
                If game.MapDrags > 0 AndAlso p = New Point(92, 510) Then
                    game.ObserveShambala(p)
                    game.ObserveShambala(p)
                End If
            Next
            check(game.MapDrags = 1 AndAlso game.MapPanel.Location = Point.Empty,
                  "The final town approach moves the map left before the portal opens and keeps it there")
            Dim before = game.Clicks
            check(before > 0 AndAlso game.Remaining.FirstOrDefault() = gate AndAlso game.Nav.BlocksCombat,
                  "Town movement uses background clicks and keeps the exact 78/513 portal pending")

            game.ObserveShambala(gate)
            check(game.Nav.RecoveryNotice.Contains("Ciudad Anu to open") AndAlso game.Nav.RecoveryNotice.Contains("retry in"),
                  "The portal pad explains the missing menu and counts down to a new approach")
            game.ObserveShambala(New Point(79, 513))
            check(game.Clicks = before AndAlso game.Remaining.SequenceEqual(route.Skip(route.IndexOf(gate))),
                  "Drifting off the pad before selection requeues the portal approach and preserves the river route")

            ' The cursor passes over a paid row before the free destination in the recording.
            game.ObserveShambala(gate, PortalView.Blocked)
            check(game.Nav.RecoveryNotice.Contains("Cannot verify the free Entrada a Shambala row"),
                  "A blocked menu explains why the portal was not clicked")
            game.ObserveShambala(gate, PortalView.Destination)
            game.ObserveShambala(gate, PortalView.Blocked)
            game.ObserveShambala(gate, PortalView.Destination)
            game.ObserveShambala(gate, PortalView.Destination, capturedAt:=game.Clock)
            check(game.Clicks = before AndAlso game.Nav.BlocksCombat,
                  "An obscured portal resets selection and a duplicate frame cannot confirm the free row")
            check(game.Nav.RecoveryNotice.Contains("0 oro") AndAlso game.Nav.RecoveryNotice.Contains("1/2"),
                  "A duplicate frame still shows the first of two required portal readings")
            game.ObserveShambala(gate, PortalView.Destination)
            check(game.Clicks = before + 1 AndAlso game.GroundClicks.LastOrDefault() = ShambalaPortalReader.Target,
                  "Two fresh matching destination readings select only the first row")
            check(game.Nav.RecoveryNotice.Contains("Clicked Entrada a Shambala") AndAlso game.Nav.RecoveryNotice.Contains("171 / 369"),
                  "The portal click reports the destination and expected landing")
            game.ObserveShambala(gate, PortalView.Destination)
            game.ObserveShambala(gate, PortalView.Destination)
            check(game.Nav.RecoveryNotice.Contains("Ciudad Anu to close") AndAlso game.Nav.RecoveryNotice.Contains("No further portal clicks"),
                  "An open menu after selection explains why the bot is not clicking again")
            game.ObserveShambala(gate)
            game.ObserveShambala(New Point(79, 513))
            check(game.GroundClicks.Skip(before).SequenceEqual({ShambalaPortalReader.Target}) AndAlso game.Nav.BlocksCombat AndAlso
                  game.Remaining.FirstOrDefault() = landing,
                  "A lingering portal and a delayed jump receive exactly one Entrada a Shambala click")
            game.ObserveShambala(landing)
            game.ObserveShambala(landing, capturedAt:=game.Clock)
            check(game.Clicks = before + 1 AndAlso game.Nav.BlocksCombat AndAlso game.Remaining.Contains(landing),
                  "A repeated 171/369 capture cannot clear the landing or start movement")
            check(game.Nav.RecoveryNotice.Contains("landing at 171 / 369") AndAlso game.Nav.RecoveryNotice.Contains("1/2"),
                  "A duplicate landing indicates that the second fresh X/Y is still missing")
            game.ObserveShambala(landing)
            check(game.Clicks = before + 1 AndAlso game.Remaining.SequenceEqual(secondWalk) AndAlso
                  game.State.Phase = RespawnPhase.Walking AndAlso game.Nav.BlocksCombat,
                  "Two fresh landing readings discard town movement and preserve the entire river bend")
            game.ObserveShambala(landing)
            check(game.Clicks = before + 2 AndAlso game.GroundClicks.LastOrDefault() <> ShambalaPortalReader.Target,
                  "The next frame sends a fresh background step from the landing")
            check(game.CameraDrags = 1 AndAlso game.ZoomInCount = 32 AndAlso game.ZoomOutCount = ExpectedFarmZoomOut,
                  "Crossing the portal continues the same walk without repeating the camera tilt or zoom")
            For Each p In secondWalk.SkipLast(2)
                game.ObserveShambala(p)
            Next
            Dim arrived = game.Clicks
            Dim inside = ShambalaRoute.Farm + New Size(6, 0)
            game.ObserveShambala(inside)
            game.ObserveShambala(inside, hp:=40)
            check(game.Remaining.Length = 0 AndAlso game.Clicks = arrived AndAlso game.State.Phase = RespawnPhase.AwaitArrival AndAlso game.Nav.BlocksCombat,
                  "Shambala stops at 138/325 before the last bend and waits for a second living character reading")
            game.ObserveShambala(inside, hp:=12)
            check(Not game.Nav.BlocksCombat AndAlso game.Clicks = arrived AndAlso
                  game.GroundClicks.Where(Function(p) p = ShambalaPortalReader.Target).Count() = 1,
                  $"{character} in Game {slotNumber} resumes combat at the farm after exactly one portal click")
        End Using
    End Sub

    Friend Sub CheckShambalaRoad(check As Action(Of Boolean, String))
        CheckShambalaSpawn(check)
        CheckShiftedLanding(check)
        CheckShambalaReturn(check, ShambalaCharacter, ShambalaSlot)
        CheckShambalaReturn(check, CharacterName, 6)
        CheckCoveredPortal(check)
        CheckMapOverPortal(check)

        Dim gate = ShambalaRoute.Entry
        For Each interruption In {"Stop", "character change", "ordinary gap"}
            Using game As New Game(ShambalaCharacter, ShambalaSlot)
                game.MapPanel.Location = Point.Empty
                Dim path = ShambalaRoute.Create()
                If interruption = "ordinary gap" Then
                    path.RoadOwner = Nothing
                    path.SpawnRadius = 15
                End If
                game.Plan.OtherMaps(ShambalaRoute.MapName) = path
                Dim restored = game.Restore(gate, ShambalaCharacter, ShambalaRoute.MapName)
                DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
                game.ObserveShambala(gate)
                game.ObserveShambala(gate)
                game.ObserveShambala(gate, PortalView.Destination)
                Select Case interruption
                    Case "Stop"
                        game.Nav.Halt("Stopped.")
                    Case "character change"
                        game.ActiveCharacter = "OtherPlayer"
                        game.ObserveShambala(gate, PortalView.Destination)
                        game.ActiveCharacter = ShambalaCharacter
                End Select
                game.ObserveShambala(gate, PortalView.Destination)
                game.ObserveShambala(gate, PortalView.Destination)
                check(restored AndAlso game.Clicks = 0 AndAlso game.Nav.BlocksCombat AndAlso
                      If(interruption = "ordinary gap", game.Nav.WaitingForWaypoint, Not game.Nav.ReturningToFarm),
                      $"Shambala {interruption} cannot authorize a portal click after a restart")
            End Using
        Next
    End Sub

    Private Sub CheckShambalaSpawn(check As Action(Of Boolean, String))
        Dim actual As New Point(129, 512), first As New Point(115, 512)
        Using game As New Game(ShambalaCharacter, ShambalaSlot)
            game.Plan.OtherMaps(ShambalaRoute.MapName) = ShambalaRoute.Create()
            game.State.AwaitOrdinaryRespawn(ShambalaCharacter, game.Clock)
            game.ObserveShambala(actual)
            game.ObserveShambala(actual, capturedAt:=game.Clock)
            check(game.State.Phase = RespawnPhase.AwaitSpawn AndAlso game.Clicks = 0,
                  "A duplicate 129/512 frame cannot start the Shambala return")
            game.ObserveShambala(actual)
            check(game.Nav.ReturningToFarm AndAlso game.Remaining.FirstOrDefault() = first AndAlso game.Clicks = 0,
                  "Two live 129/512 readings start the recorded Shambala approach without a manual move")
            game.ObserveShambala(actual)
            game.ObserveShambala(actual)
            game.ObserveShambala(actual)
            check(game.GroundClicks.Distinct().Count() = 2 AndAlso game.Nav.BlocksCombat AndAlso game.Remaining.FirstOrDefault() = first,
                  "A blocked first click at 129/512 tries another direction while holding combat")
        End Using
        Using game As New Game(ShambalaCharacter, ShambalaSlot)
            game.Plan.OtherMaps(ShambalaRoute.MapName) = ShambalaRoute.Create()
            game.State.AwaitOrdinaryRespawn(ShambalaCharacter, game.Clock)
            game.ObserveShambala(New Point(183, 512))
            game.ObserveShambala(New Point(183, 512))
            check(game.State.Phase = RespawnPhase.AwaitSavedSpawn AndAlso game.Clicks = 0,
                  "The extra room for a moving character does not expand the confirmed spawn area")
            game.ObserveShambala(New Point(182, 512))
            game.ObserveShambala(New Point(182, 512))
            check(game.Nav.ReturningToFarm AndAlso game.Remaining.FirstOrDefault() = first,
                  "The Shambala spawn at 60 units starts after two fresh readings while 61 units is rejected")
        End Using
        Using game As New Game(ShambalaCharacter, ShambalaSlot)
            game.Plan.OtherMaps(ShambalaRoute.MapName) = ShambalaRoute.Create()
            Dim restored = game.Restore(first, ShambalaCharacter, ShambalaRoute.MapName, actual)
            DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
            game.ObserveShambala(actual)
            game.ObserveShambala(actual)
            game.ObserveShambala(actual)
            game.ObserveShambala(actual)
            check(restored AndAlso game.Nav.ReturningToFarm AndAlso game.Clicks = 1 AndAlso game.Remaining.FirstOrDefault() = first,
                  "A restart at 129/512 resumes the saved first Shambala checkpoint")
        End Using
    End Sub

    Private Sub CheckShiftedLanding(check As Action(Of Boolean, String))
        Dim landing = ShambalaRoute.Landing, first As New Point(165, 364)
        Dim edge = landing + New Size(12, 16), outside = landing + New Size(13, 16)
        Using game As New Game(ShambalaCharacter, ShambalaSlot)
            game.Plan.OtherMaps(ShambalaRoute.MapName) = ShambalaRoute.Create()
            game.Restore(landing, ShambalaCharacter, ShambalaRoute.MapName)
            DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
            GetType(MapNavigator).GetField("_manualMap", Members).SetValue(game.Nav, ShambalaRoute.MapName)
            GetType(MapNavigator).GetField("_manualWalkOwner", Members).SetValue(game.Nav, ShambalaCharacter)
            GetType(MapNavigator).GetField("_lastManualWalkPoint", Members).SetValue(game.Nav, ShambalaRoute.Entry)
            game.ManualContinuity = False
            game.Observe(Nothing, character:=ShambalaCharacter, map:=ShambalaRoute.MapName)
            game.ObserveShambala(outside)
            game.ObserveShambala(outside)
            check(Not game.ManualContinuity.Value, "A manual walk after a hidden map rejects an out-of-range teleport")
            game.ObserveShambala(edge)
            game.ObserveShambala(edge)
            check(game.ManualContinuity.Value, "A manual walk recognizes the 20-unit landing after a hidden map")
        End Using
        For Each pending In {landing, first}
            Using game As New Game(ShambalaCharacter, ShambalaSlot)
                game.Plan.OtherMaps(ShambalaRoute.MapName) = ShambalaRoute.Create()
                Dim restored = game.Restore(pending, ShambalaCharacter, ShambalaRoute.MapName, edge)
                DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
                If pending = landing Then
                    game.ObserveShambala(outside)
                    game.ObserveShambala(outside)
                    game.ObserveShambala(edge, PortalView.Destination)
                    game.ObserveShambala(edge, PortalView.Destination)
                    check(game.Nav.WaitingForWaypoint AndAlso game.Clicks = 0, "A restart cannot accept a distant or menu-covered landing")
                End If
                game.ObserveShambala(edge)
                game.ObserveShambala(edge, capturedAt:=game.Clock)
                check(game.Nav.WaitingForWaypoint AndAlso game.Clicks = 0, "A repeated landing image cannot restore the river walk")
                game.ObserveShambala(edge)
                check(restored AndAlso game.Nav.ReturningToFarm AndAlso game.Remaining.FirstOrDefault() = first AndAlso game.Clicks = 0,
                      $"A 20-unit diagonal landing resumes after a restart with {pending} pending")
                game.ObserveShambala(edge)
                game.ObserveShambala(edge)
                check(game.Clicks = 1 AndAlso game.GroundClicks.Last() <> ShambalaPortalReader.Target,
                      "The first river movement uses the actual landing without selecting the portal again")
            End Using
        Next
    End Sub

    Private Sub CheckCoveredPortal(check As Action(Of Boolean, String))
        Dim pad As New Point(82, 511)
        For Each ignore In {False, True}
            Using game As New Game(ShambalaCharacter, ShambalaSlot)
                game.Plan.OtherMaps(ShambalaRoute.MapName) = ShambalaRoute.Create()
                game.MapPanel.Location = Point.Empty
                game.State.AwaitOrdinaryRespawn(ShambalaCharacter, game.Clock)
                game.ObserveShambala(ShambalaRoute.Spawn)
                game.ObserveShambala(ShambalaRoute.Spawn)
                game.ObserveShambala(ShambalaRoute.Spawn)
                For Each p In ShambalaRoute.Waypoints().TakeWhile(Function(pt) pt <> ShambalaRoute.Entry)
                    game.ObserveShambala(p)
                Next
                Dim before = game.Clicks
                game.MapPanel.X = 510
                game.IgnoreMapDrag = ignore
                Dim hidden As Action = Sub() game.Observe(Nothing, character:=ShambalaCharacter,
                    map:=ShambalaRoute.MapName, portal:=PortalView.Destination)
                hidden()
                check(game.MapDrags = 1 AndAlso game.Clicks = before AndAlso game.Nav.BlocksCombat AndAlso
                      game.Remaining.FirstOrDefault() = ShambalaRoute.Entry, "Hidden portal digits authorize just the map header drag")
                If ignore Then
                    hidden()
                    hidden()
                    check(game.MapDrags = 1 AndAlso game.Clicks = before AndAlso game.MapPanel.X = 510,
                          "Ignored drag does not spam input, assume coordinates or select a destination")
                    check(game.Nav.RecoveryNotice.Contains("Retrying the drag in"),
                          "A missed map drag reports the retry delay while X/Y remains hidden")
                    game.IgnoreMapDrag = False
                    Threading.Thread.Sleep(1600)
                    hidden()
                    check(game.MapDrags = 2 AndAlso game.MapPanel.Location = Point.Empty AndAlso game.Clicks = before,
                          "A missed Shambala drag retries only the header after the cooldown")
                    Continue For
                End If
                game.ObserveShambala(pad, PortalView.Destination, capturedAt:=game.Clock)
                check(game.Remaining.FirstOrDefault() = ShambalaRoute.Entry AndAlso game.Clicks = before,
                      "A left-side reading from before the drag completed cannot consume the portal approach")
                game.ObserveShambala(pad, PortalView.Destination)
                game.ObserveShambala(pad, PortalView.Destination, capturedAt:=game.Clock)
                check(game.MapPanel.Location = Point.Empty AndAlso game.Clicks = before,
                      "A repeated left-docked 82/511 frame cannot authorize the free row")
                game.ObserveShambala(New Point(84, 511), PortalView.Destination)
                game.ObserveShambala(New Point(84, 511), PortalView.Destination)
                check(game.Clicks = before, "A menu beyond the portal trigger area cannot authorize a click")
                game.ObserveShambala(pad, PortalView.Destination)
                game.ObserveShambala(pad, PortalView.Destination)
                game.ObserveShambala(pad, PortalView.Destination)
                check(game.GroundClicks.Skip(before).SequenceEqual({ShambalaPortalReader.Target}) AndAlso
                      Not game.MapPanel.Contains(ShambalaPortalReader.Target) AndAlso game.Remaining.FirstOrDefault() = ShambalaRoute.Landing,
                      "The early menu at 82/511 receives just one free-row click outside the parked map")
                Dim outside = ShambalaRoute.Landing + New Size(21, 0)
                Dim edge = ShambalaRoute.Landing + New Size(20, 0)
                game.ObserveShambala(outside)
                game.ObserveShambala(outside)
                check(game.Nav.RecoveryNotice.Contains("Outside the Shambala landing area") AndAlso
                      game.Nav.RecoveryNotice.Contains($"{ShambalaRoute.LandingRadius} units"),
                      "An out-of-range jump explains the required landing radius")
                game.ObserveShambala(edge)
                game.ObserveShambala(edge, capturedAt:=game.Clock)
                check(game.Remaining.FirstOrDefault() = ShambalaRoute.Landing AndAlso game.Clicks = before + 1,
                      "A 21-unit landing and duplicate boundary frame cannot advance or reclick the portal")
                game.ObserveShambala(edge)
                check(game.Clicks = before + 1 AndAlso game.Remaining.FirstOrDefault() = New Point(165, 364),
                      "After the 82/511 jump, a landing 20 units away resumes at the first river waypoint")
                game.ObserveShambala(edge)
                check(game.Clicks = before + 2 AndAlso game.GroundClicks.Last() <> ShambalaPortalReader.Target,
                      "A 191/369 landing produces a fresh river step")
            End Using
        Next
    End Sub

    Private Sub CheckMapOverPortal(check As Action(Of Boolean, String))
        Dim pad As New Point(82, 512)
        For Each scenario In {"clear", "readable", "disappeared", "obscured", "changed character", "stop", "stale"}
            Using game As New Game(ShambalaCharacter, ShambalaSlot)
                game.Plan.OtherMaps(ShambalaRoute.MapName) = ShambalaRoute.Create()
                game.MapPanel.Location = Point.Empty
                game.State.AwaitOrdinaryRespawn(ShambalaCharacter, game.Clock)
                game.ObserveShambala(ShambalaRoute.Spawn)
                game.ObserveShambala(ShambalaRoute.Spawn)
                game.ObserveShambala(ShambalaRoute.Spawn)
                For Each p In ShambalaRoute.Waypoints().TakeWhile(Function(pt) pt <> New Point(92, 510))
                    game.ObserveShambala(p)
                Next
                Dim before = game.Clicks, remaining = game.Remaining
                If scenario = "clear" Then game.MapPanel.Location = New Point(2, 1)
                If scenario = "readable" Then
                    game.ObserveShambala(pad, PortalView.Destination)
                    game.ObserveShambala(pad, PortalView.Destination)
                    check(game.MapKeys = 0 AndAlso game.GroundClicks.Skip(before).SequenceEqual({ShambalaPortalReader.Target}),
                          "A fully visible portal at 82/512 can finish the last town bend without hiding the map")
                    Continue For
                End If
                game.PollMap = scenario = "clear"
                game.ObserveShambala(pad, PortalView.MapOverlap)
                game.ObserveShambala(pad, PortalView.MapOverlap, capturedAt:=game.Clock)
                If scenario = "clear" Then
                    check(game.MapKeys = 0 AndAlso game.Clicks = before AndAlso remaining.First() = New Point(92, 510),
                          "A duplicate 82/512 read cannot hide the map or skip the pending town bend")
                End If
                game.ObserveShambala(pad, PortalView.MapOverlap)
                game.ObserveShambala(pad, PortalView.MapOverlap)
                If scenario = "clear" Then
                    check(game.MapKeys = 1 AndAlso game.MapReleases = 1 AndAlso game.Clicks = before AndAlso
                          game.Remaining.SequenceEqual(remaining) AndAlso game.Nav.BlocksCombat,
                          "Two covered 82/512 readings request one background M and no portal or ground click")
                End If
                game.MapPanel = Rectangle.Empty
                Dim hidden As Action(Of PortalView, String, Long?) =
                    Sub(menu, owner, stamp) game.Observe(Nothing, character:=owner, map:=ShambalaRoute.MapName, portal:=menu, capturedAt:=stamp)
                hidden(PortalView.Destination, ShambalaCharacter, Nothing)
                hidden(PortalView.Destination, ShambalaCharacter, game.Clock)
                If scenario = "clear" Then
                    check(game.Clicks = before AndAlso game.Remaining.SequenceEqual(remaining),
                          "A single unobstructed menu frame cannot authorize a click while X/Y is hidden")
                    check(game.Nav.RecoveryNotice.Contains("Map hidden") AndAlso game.Nav.RecoveryNotice.Contains("1/2"),
                          "With X/Y hidden the portal reports the second menu reading it needs")
                End If
                Select Case scenario
                    Case "disappeared"
                        hidden(PortalView.None, ShambalaCharacter, Nothing)
                    Case "obscured"
                        hidden(PortalView.Blocked, ShambalaCharacter, Nothing)
                    Case "changed character"
                        ' Even matching HUD and window identities cannot inherit another walk's pending selection.
                        game.ActiveCharacter = "OtherPlayer"
                        hidden(PortalView.Destination, game.ActiveCharacter, Nothing)
                        game.ActiveCharacter = ShambalaCharacter
                    Case "stop"
                        game.Nav.Halt("Stopped.")
                    Case "stale"
                        hidden(PortalView.Destination, ShambalaCharacter, game.Clock - 2000)
                End Select
                hidden(PortalView.Destination, ShambalaCharacter, Nothing)
                hidden(PortalView.Destination, ShambalaCharacter, Nothing)
                If scenario <> "clear" Then
                    check(game.MapKeys = 1 AndAlso game.Clicks = before, $"Portal overlap cannot authorize a delayed click after {scenario}")
                    Continue For
                End If
                check(game.MapKeys = 1 AndAlso game.GroundClicks.Skip(before).SequenceEqual({ShambalaPortalReader.Target}) AndAlso
                      game.Remaining.FirstOrDefault() = ShambalaRoute.Landing AndAlso game.Nav.BlocksCombat,
                      "Two unobstructed menu frames select the free row once and preserve the landing")
                hidden(PortalView.None, ShambalaCharacter, Nothing)
                game.MapPanel = New Rectangle(New Point(848, 0), MapNavigator.CompactMapSize)
                hidden(PortalView.None, ShambalaCharacter, Nothing)
                hidden(PortalView.None, ShambalaCharacter, Nothing)
                check(game.MapKeys = 3 AndAlso game.MapReleases = 3 AndAlso game.Clicks = before + 1,
                      "After the portal click M reopens the map through compact to expanded without another selection")
                game.MapPanel = New Rectangle(0, 0, 514, 520)
                For i = 1 To 5
                    game.ObserveShambala(ShambalaRoute.Landing)
                    If game.Remaining.FirstOrDefault() <> ShambalaRoute.Landing Then Exit For
                Next
                check(game.Remaining.FirstOrDefault() = New Point(165, 364) AndAlso game.Clicks = before + 1,
                      "The restored map confirms the landing before the river walk")
            End Using
        Next
    End Sub

    Friend Sub CheckMandaraRoad(check As Action(Of Boolean, String))
        CheckSharedSpawn(check, CharacterName, 6, MapName, New Point(494, 190), New Point(331, 166), 60)
        Using game As New Game()
            Dim origin As New Point(494, 190), first As New Point(496, 174), farm As New Point(331, 166)
            game.Plan.Route = MandaraRoadChecks.RecordedRoute()
            game.Plan.MandaraRoadOwner = CharacterName
            check(game.Restore(first, origin:=origin), "A Mandara restart recognizes the first saved turn")
            DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
            game.Observe(origin)
            game.Observe(origin)
            check(game.Nav.ReturningToFarm AndAlso game.Clicks = 0 AndAlso game.Remaining.FirstOrDefault() = first,
                  "Two matching Mandara readings at 494/190 restore the next turn without clicking early")
            game.Observe(origin)
            check(game.CameraDrags = 1 AndAlso game.CameraReleases = 1 AndAlso game.ZoomInCount = 32 AndAlso
                  game.ZoomOutCount = ExpectedFarmZoomOut AndAlso game.Clicks = 0, "Restoring Mandara sets the angle and zoom before moving")
            For i = 1 To 3
                game.Observe(origin)
            Next
            check(game.Nav.BlocksCombat AndAlso game.GroundClicks.Distinct().Count() = 3 AndAlso game.Remaining.FirstOrDefault() = first,
                  "Blocked clicks beside the Maiden retry and keep the Mandara turn pending")
            Dim position = origin
            For i = 1 To 55
                If game.Clicks = 0 Then Exit For
                Dim before = game.Clicks
                position = JinaCameraChecks.Landing(position, game.GroundClicks.Last(), Math.PI / 3)
                game.Observe(position)
                If position = farm OrElse game.Clicks = before Then Exit For
            Next
            check(RespawnPlan.Distance(position, farm) <= game.Plan.FarmRadius AndAlso game.Remaining.Length = 0 AndAlso game.State.Phase = RespawnPhase.AwaitArrival,
                  $"Mandara stops inside its configured farm area and waits for two positive HP readings (last {position})")
            game.Observe(position, hp:=1)
            game.Observe(position, hp:=1)
            check(game.State.Phase = RespawnPhase.Monitoring AndAlso Not game.Nav.BlocksCombat,
                  "Mandara releases combat after two fresh 1% HP readings")
        End Using
    End Sub

    Friend Sub CheckJinaRoad(check As Action(Of Boolean, String))
        RoadRecoveryChecks.Run(check)
        CheckCustomJinaClicks(check)
        CheckCloseJinaSpawn(check)
        CheckNpcChatRecovery(check)
        CheckJinaStepLimit(check)
        CheckCompactJinaRoad(check)
        CheckJinaOffRoadRecovery(check)
        CheckSharedSpawn(check, ShambalaCharacter, ShambalaSlot, RespawnPlan.JinaMap, New Point(335, 819), New Point(193, 819), 55)
        CheckSharedSpawn(check, ShambalaCharacter, ShambalaSlot, RespawnPlan.JinaMap, New Point(334, 820), New Point(193, 819), 0, closerView:=True)
        Using game As New Game()
            Const jina As String = RespawnPlan.JinaMap
            Dim start As New Point(334, 820), goal As New Point(193, 819)
            game.Plan.OtherMaps(jina) = New ReturnMap With {.RoadOwner = CharacterName, .Route = New List(Of Point) From {
                New Point(335, 821), New Point(311, 820), New Point(288, 818), New Point(264, 818),
                New Point(240, 818), New Point(216, 817), New Point(199, 817), goal}}
            game.Clock -= 200
            game.State.AwaitOrdinaryRespawn(CharacterName, game.Clock)
            For i = 1 To 6
                game.Observe(start, map:=jina)
            Next
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.GroundClicks.Distinct().Count() = 3 AndAlso game.MovementKeyEvents = 0,
                  "Jina tries fresh ground after two blocked clicks without pressing movement keys")
            check(game.Nav.RecoveryNotice.Contains("No movement (retry 2)") AndAlso game.Nav.RecoveryNotice.Contains("311 / 820"),
                  "A stuck Jina return reports the actual retry count and the waypoint it is trying to reach")
            ' Feed back the actual displacement of each click in the rotated
            ' camera. A fixed trace would report west even for a sideways click.
            Dim position = start
            For stepNumber = 1 To 35
                Dim clicksBefore = game.Clicks
                Dim landing = JinaCameraChecks.Landing(position, game.GroundClicks.LastOrDefault(), 55 * Math.PI / 180)
                If RespawnPlan.Distance(landing, goal) <= 7 Then
                    check(game.Remaining.LastOrDefault() = goal AndAlso game.State.Phase = RespawnPhase.Walking,
                          "The final stride leaves the Jina farm pending until a position inside the area is observed")
                End If
                position = landing
                game.Observe(position, map:=jina)
                If position = goal OrElse game.Clicks = clicksBefore Then Exit For
            Next
            check(RespawnPlan.Distance(position, goal) <= 7 AndAlso game.Remaining.Length = 0 AndAlso game.State.Phase = RespawnPhase.AwaitArrival,
                  $"The rotated Jina road crosses the bridge and reaches the farm area (last {position})")
            If game.State.Phase <> RespawnPhase.AwaitArrival Then Return
            Dim count = game.Clicks
            game.Observe(position, hp:=40, map:=jina)
            check(game.State.Phase = RespawnPhase.AwaitArrival AndAlso game.Nav.BlocksCombat, "Arrival still needs a second living character reading")
            game.Observe(position, hp:=1, map:=jina)
            check(game.State.Phase = RespawnPhase.Monitoring AndAlso Not game.Nav.BlocksCombat AndAlso count = game.Clicks,
                  "Two positive HP readings inside the Jina farm release combat without another click")

            Dim offRoad As New Point(325, 828), nextPoint As New Point(311, 820)
            check(game.Restore(nextPoint, map:=jina, origin:=offRoad), "The original xBLASTx town stall has a recoverable waypoint")
            DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
            game.Observe(offRoad, map:=jina)
            game.Observe(offRoad, map:=jina)
            check(game.Nav.ReturningToFarm AndAlso game.Clicks = count AndAlso game.Remaining.FirstOrDefault() = nextPoint,
                  "Two readings at 325/828 rejoin the first leg without skipping its waypoint")
            game.Observe(offRoad, map:=jina)
            check(game.CameraDrags = 2 AndAlso game.CameraReleases = 2 AndAlso game.ZoomInCount = 64 AndAlso
                  game.ZoomOutCount = 2 * ExpectedFarmZoomOut AndAlso game.Clicks = count,
                  "A second Jina walk in the same window resets the camera angle and zoom before the recovery click")
            game.Observe(offRoad, map:=jina)
            check(game.GroundClicks.LastOrDefault() = New Point(328, 333) AndAlso game.Clicks = count + 1,
                  "The first recovery click at 325/828 goes toward the road")

            ' The first click slides along the obstacle, then the character stays pinned.
            Dim stuck As New Point(327, 829), beforeBlock = game.Clicks
            For attempt = 1 To 24
                game.Observe(stuck, map:=jina)
                If game.State.Phase <> RespawnPhase.Walking OrElse game.Clicks >= beforeBlock + 19 Then Exit For
            Next
            Dim retries = game.GroundClicks.Skip(beforeBlock).ToArray()
            Dim client As New Rectangle(Point.Empty, MapNavigator.GameSize), panel As New Rectangle(510, 0, 514, 520)
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Nav.BlocksCombat AndAlso
                  game.Remaining.FirstOrDefault() = nextPoint AndAlso retries.Skip(16).Distinct().Count() >= 2 AndAlso
                  retries.All(Function(p) client.Contains(p) AndAlso Not panel.Contains(p)),
                  "After 16 blocked moves at 327/829 Jina still tries different exposed ground toward 311/820")

            count = game.Clicks
            For Each reading In {New Point(323, 825), New Point(317, 822), nextPoint}
                game.Observe(reading, map:=jina)
            Next
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Clicks > count AndAlso
                  game.Remaining.FirstOrDefault() = New Point(288, 818),
                  "Clearing the town obstacle continues to the next Jina leg without a manual restart")
            count = game.Clicks
            game.Observe(nextPoint, character:="AnotherPlayer", map:=jina)
            game.Observe(nextPoint, map:=jina)
            check(game.State.Phase = RespawnPhase.Paused AndAlso game.Clicks = count AndAlso game.Nav.BlocksCombat,
                  "A character change cancels Jina retries even if the previous name reappears")
        End Using
    End Sub

    Private Sub StartJinaDetour(game As Game)
        Const jina As String = RespawnPlan.JinaMap
        game.Plan.OtherMaps(jina) = JinaRoute.Create()
        game.State.AwaitOrdinaryRespawn(CharacterName, game.Clock)
        ' Confirm spawn and set the camera before a series of slides away
        ' from the first leg. No single step is a teleport from the spawn.
        For frame = 1 To 4
            game.Observe(New Point(335, 821), map:=jina)
        Next
        game.Observe(New Point(338, 831), map:=jina)
        game.Observe(New Point(340, 840), map:=jina)
    End Sub

    Private Sub CheckNpcChatRecovery(check As Action(Of Boolean, String))
        ' Only the NPC Chatting lettering and frame edges from the Memory Maiden window.
        Dim ink = {
            "#....#.####....###.......###..#...........#..#..#............",
            "##...#.#...#..#...#.....#...#.#...........#..#...............",
            "#.#..#.#...#.#.........#......#.##...###..##.##.#.####...##.#",
            "#.#..#.#...#.#.........#......##..#.#...#.#..#..#.#...#.#..##",
            "#..#.#.####..#.........#......#...#..####.#..#..#.#...#.#...#",
            "#..#.#.#.....#.........#......#...#.#...#.#..#..#.#...#.#...#",
            "#...##.#......#...#.....#...#.#...#.#..##.#..#..#.#...#.#..##",
            "#....#.#.......###.......###..#...#..##.#.##.##.#.#...#..##.#",
            "............................................................#",
            "........................................................####."}
        Dim header As New GameTextReading With {.ClientSize = MapNavigator.GameSize, .CapturedArea = New Rectangle(50, 151, 330, 16),
            .Pixels = Enumerable.Repeat(&H333333, 330 * 16).ToArray()}
        For Each mark In {(6,7,&HC08B59), (8,8,&H855320), (327,0,&H8F7C75), (329,0,&HA0938D), (329,4,&H816F65)}
            header.Pixels(mark.Item2 * 330 + mark.Item1) = mark.Item3
        Next
        For y = 0 To ink.Length - 1
            For x = 0 To ink(y).Length - 1
                If ink(y)(x) = "#"c Then header.Pixels((y + 6) * 330 + x + 45) = 0
            Next
        Next
        Const jina As String = RespawnPlan.JinaMap
        Dim start As New Point(334, 819)
        Using game As New Game()
            game.Plan.OtherMaps(jina) = JinaRoute.Create()
            game.State.AwaitOrdinaryRespawn(CharacterName, game.Clock)
            game.Observe(start, map:=jina)
            game.Observe(start, map:=jina)
            game.NpcFrame = header
            header.Pixels(6 * 330 + 45) = &H333333
            game.Observe(start, map:=jina)
            game.Observe(start, map:=jina)
            check(game.EscapeKeys = 0 AndAlso game.Clicks = 0, "An unidentified panel cannot trigger Escape or a ground click")
            ' Reproduce the reported wait with a ground click already blocked by this panel.
            Dim last = GetType(MapNavigator).GetField("_latestReading", Members).GetValue(game.Nav)
            Dim held = GetType(MapNavigator).GetMethod("HoldForGroundPanel", Members).Invoke(game.Nav, {last, New Point(420, 405), start, game.Clock})
            check(CBool(held), "The pending Jina ground click is held before NPC recognition")
            header.Pixels(6 * 330 + 45) = 0
            game.Observe(start, map:=jina, age:=2000)
            game.Observe(start, map:=jina)
            game.Observe(start, map:=jina, capturedAt:=game.Clock)
            check(game.EscapeKeys = 0 AndAlso game.Nav.RecoveryNotice.Contains("NPC chat"), "Escape requires two fresh NPC chat images")
            For frame = 1 To 4
                game.Observe(start, map:=jina)
            Next
            check(game.EscapeKeys = 1 AndAlso game.EscapeReleases = 1 AndAlso game.Clicks = 0 AndAlso
                  game.Remaining.FirstOrDefault() = New Point(311,820) AndAlso game.Nav.RecoveryNotice.Contains("Sent Escape"),
                  $"NPC chat receives one Escape and holds the first Jina waypoint ({game.EscapeKeys} down, {game.EscapeReleases} up, {game.Nav.RecoveryNotice})")
            header.Pixels(6 * 330 + 45) = &H333333
            game.Observe(start, map:=jina)
            game.Observe(start, map:=jina)
            header.Pixels(6 * 330 + 45) = 0
            game.Observe(start, map:=jina)
            game.Observe(start, map:=jina)
            check(game.EscapeKeys = 1 AndAlso game.Clicks = 0, "Obscured lettering cannot rearm Escape or release the covered click")
            game.NpcFrame = Nothing
            game.Observe(start, map:=jina)
            check(game.Clicks = 0 AndAlso game.Nav.RecoveryNotice.Contains("1/2"), "One clear frame cannot restart movement")
            For frame = 1 To 5
                game.Observe(start, map:=jina)
                If game.Clicks > 0 Then Exit For
            Next
            check(game.Clicks = 1 AndAlso game.EscapeKeys = 1 AndAlso game.Remaining.FirstOrDefault() = New Point(311,820),
                  $"Jina resumes from 334/819 after NPC chat clears ({game.Nav.RecoveryNotice})")
            game.NpcFrame = header
            game.Observe(start, map:=jina, portal:=PortalView.Destination)
            game.Observe(start, map:=jina, portal:=PortalView.Destination)
            check(game.EscapeKeys = 1, "Escape leaves a portal menu alone")
            game.Observe(start, map:=jina)
            game.Observe(start, map:=jina)
            check(game.EscapeKeys = 2 AndAlso game.EscapeReleases = 2, "A newly opened NPC chat can receive its own Escape")
        End Using
    End Sub

    Private Sub CheckJinaStepLimit(check As Action(Of Boolean, String))
        Const jina As String = RespawnPlan.JinaMap
        Dim origin As New Point(227, 818)
        ' Replay the reported step, exactly 25 units, and just over 25 units.
        For Each landing As Point In {New Point(207, 814), New Point(202, 818), New Point(202, 817)}
            Using game As New Game()
                game.Plan.OtherMaps(jina) = JinaRoute.Create()
                game.Restore(New Point(216, 817), map:=jina, origin:=origin)
                DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
                For frame = 1 To 5
                    game.Observe(origin, map:=jina)
                    If game.Clicks > 0 Then Exit For
                Next
                game.Observe(landing, map:=jina)
                If landing = New Point(202, 817) Then
                    check(game.State.Phase = RespawnPhase.Paused AndAlso game.Nav.RecoveryNotice.Contains("limit 25"),
                          $"Jina stops and explains a 25.02-unit jump ({game.Nav.RecoveryNotice})")
                Else
                    check(game.State.Phase = RespawnPhase.Walking AndAlso game.Clicks > 1,
                          $"Jina continues clicking after 227/818 to {landing.X}/{landing.Y} ({game.Nav.RecoveryNotice})")
                End If
            End Using
        Next
    End Sub

    Private Sub CheckJinaOffRoadRecovery(check As Action(Of Boolean, String))
        Const jina As String = RespawnPlan.JinaMap
        Dim stuck As New Point(340, 843), turn As New Point(311, 820)
        Using game As New Game()
            game.Plan.OtherMaps(jina) = JinaRoute.Create()
            check(game.Restore(turn, map:=jina, origin:=stuck), "Jina accepts a verified interrupted walk near its first leg")
            DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
            game.Observe(stuck, map:=jina)
            game.Observe(stuck, map:=jina, capturedAt:=game.Clock)
            check(game.Nav.WaitingForWaypoint AndAlso game.Clicks = 0, "An off-road restart requires two distinct readings at the saved position")
            For frame = 1 To 3
                game.Observe(stuck, map:=jina)
            Next
            check(game.Nav.ReturningToFarm AndAlso game.Remaining.FirstOrDefault() = turn AndAlso game.Clicks = 1 AndAlso
                  game.Nav.RecoveryNotice.Contains("335 / 821"), $"An interrupted return at 340/843 heads back to the saved road without skipping 311/820 ({game.Clicks} clicks, {game.Nav.RecoveryNotice})")
        End Using
        Using game As New Game()
            Dim far As New Point(313, 850)
            game.Plan.OtherMaps(jina) = JinaRoute.Create()
            game.Restore(turn, map:=jina, origin:=far)
            DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
            For frame = 1 To 4
                game.Observe(far, map:=jina)
            Next
            check(game.Nav.WaitingForWaypoint AndAlso game.Clicks = 0, "Distant restart coordinates cannot authorize road recovery")
        End Using
        Using game As New Game With {.TrackCoordinates = True}
            StartJinaDetour(game)
            Dim pending = game.Remaining, before = game.Clicks
            game.Observe(stuck, map:=jina)
            Dim status = game.Nav.RecoveryNotice
            check(before > 0 AndAlso game.Clicks = before + 1 AndAlso game.Nav.BlocksCombat AndAlso
                  pending.FirstOrDefault() = turn AndAlso game.Remaining.SequenceEqual(pending) AndAlso
                  status.Contains("Off road", StringComparison.OrdinalIgnoreCase) AndAlso status.Contains("returning", StringComparison.OrdinalIgnoreCase) AndAlso
                  status.Contains("340 / 843") AndAlso status.Contains("311 / 820"),
                  $"Jina at 340/843 reports its recovery and keeps 311/820 pending while steering back ({before} to {game.Clicks} clicks, {status})")

            Dim held = game.Clicks
            game.Observe(stuck, map:=jina, age:=2000)
            game.Observe(stuck, map:=jina)
            game.Observe(stuck, map:=jina, capturedAt:=game.Clock)
            check(game.Clicks = held AndAlso game.Nav.BlocksCombat AndAlso game.Remaining.SequenceEqual(pending),
                  "Stale and duplicate off-road frames cannot authorize another recovery click")

            ' Block more than a full sweep. Use the simulated camera to test
            ' actual headings and then let a correction toward the road through.
            Dim landing = stuck, backedUp = False, reportedRetry = False
            For attempt = 1 To 24
                Dim count = game.Clicks
                game.Observe(stuck, map:=jina)
                If game.Clicks = count Then Continue For
                landing = JinaCameraChecks.Landing(stuck, game.GroundClicks.Last(), 0)
                If landing.X > stuck.X Then backedUp = True
                If game.Nav.RecoveryNotice.Contains("retry", StringComparison.OrdinalIgnoreCase) Then reportedRetry = True
                If game.Clicks - before >= 14 AndAlso landing.Y < stuck.Y Then Exit For
            Next
            Dim retries = game.GroundClicks.Skip(before).ToArray()
            Dim client As New Rectangle(Point.Empty, MapNavigator.GameSize)
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Nav.BlocksCombat AndAlso game.Remaining.SequenceEqual(pending) AndAlso
                  backedUp AndAlso reportedRetry AndAlso retries.Length >= 14 AndAlso
                  retries.Distinct().Count() >= 4 AndAlso retries.Skip(10).Distinct().Count() >= 2 AndAlso
                  retries.All(Function(p) client.Contains(p) AndAlso Not game.MapPanel.Contains(p)),
                  "Repeated blocks at 340/843 try exposed angles and a backstep without surrendering the first waypoint")
            If landing.Y < stuck.Y Then
                For stepNumber = 1 To 30
                    Dim count = game.Clicks
                    game.Observe(landing, map:=jina)
                    If game.Remaining.FirstOrDefault() <> turn OrElse game.Clicks = count Then Exit For
                    landing = JinaCameraChecks.Landing(landing, game.GroundClicks.Last(), 0)
                Next
            End If
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Nav.BlocksCombat AndAlso game.CameraDrags = 1 AndAlso
                  game.Remaining.SequenceEqual(pending.Skip(1)) AndAlso game.Clicks > before + retries.Length,
                  $"Jina rejoins the road and continues past 311/820 without restarting the walk (last {landing})")
        End Using

        For Each interruption In {"character change", "map change", "distant jump"}
            Using game As New Game With {.TrackCoordinates = True}
                StartJinaDetour(game)
                game.Observe(stuck, map:=jina)
                Dim count = game.Clicks
                Select Case interruption
                    Case "character change"
                        game.Observe(stuck, character:="AnotherPlayer", map:=jina)
                    Case "map change"
                        game.Observe(stuck, map:=MapName)
                    Case "distant jump"
                        game.Observe(New Point(455, 950), map:=jina)
                End Select
                game.Observe(stuck, map:=jina)
                check(game.Clicks = count AndAlso game.State.Phase = RespawnPhase.Paused AndAlso game.Nav.BlocksCombat,
                      $"Jina off-road recovery cannot continue after a {interruption}")
            End Using
        Next
    End Sub

    Private Sub CheckCompactJinaRoad(check As Action(Of Boolean, String))
        Const jina As String = RespawnPlan.JinaMap
        Dim start As New Point(335, 819), nearby As New Point(332, 819)
        For Each changeOwner In {False, True}
            Using game As New Game With {.PollMap = True, .TrackCoordinates = True}
                game.Plan.OtherMaps(jina) = JinaRoute.Create()
                game.State.AwaitOrdinaryRespawn(CharacterName, game.Clock)
                game.Observe(start, map:=jina)
                game.Observe(start, map:=jina)
                game.MapPanel = Rectangle.Empty
                game.Observe(Nothing, map:=jina)
                ' Cover the usual first two town clicks while keeping the road near the last full-map fix.
                game.MapPanel = New Rectangle(New Point(356, 382), MapNavigator.CompactMapSize)
                game.Observe(nearby, map:=jina)
                Dim held = game.Clicks = 0 AndAlso game.Nav.BlocksCombat
                game.Observe(nearby, map:=jina)
                check(game.CameraReleases = 1 AndAlso game.Clicks = 0, "The camera can be adjusted beside a confirmed compact map")
                game.Observe(nearby, map:=jina)
                check(held AndAlso game.State.Phase = RespawnPhase.Walking AndAlso game.Clicks = 1 AndAlso
                      Not game.MapPanel.Contains(game.GroundClicks.Single()) AndAlso game.MapKeys = 0 AndAlso game.MapDrags = 0,
                      "Two nearby compact readings continue confirmed Jina travel on exposed ground without expanding or dragging")
                If changeOwner Then
                    game.Observe(nearby, character:="AnotherPlayer", map:=jina)
                    check(game.Clicks = 1 AndAlso game.Nav.BlocksCombat AndAlso game.State.Phase = RespawnPhase.Paused,
                          "A different character cannot inherit compact Jina coordinates")
                Else
                    Dim pending = game.Remaining
                    game.Observe(New Point(245, 818), map:=jina)
                    check(game.Clicks = 1 AndAlso game.Nav.BlocksCombat AndAlso game.Remaining.SequenceEqual(pending) AndAlso
                          game.MapKeys = 1 AndAlso game.MapReleases = 1,
                          "A compact jump along the same road holds the waypoint and requests a fresh landmark")
                End If
            End Using
        Next
    End Sub

    Private Sub CheckSharedSpawn(check As Action(Of Boolean, String), character As String, slotNumber As Integer,
                                 routeName As String, start As Point, goal As Point, degrees As Integer, Optional closerView As Boolean = False)
        Dim scenario = $"{character} in Game {slotNumber} on {routeName}"
        If closerView Then scenario &= " with a closer view and a blocked crossing"
        Dim folder = IO.Directory.CreateTempSubdirectory("NeoBot-shared-")
        Try
            Using game As New Game(character, slotNumber, folder.FullName)
                Dim local = New FarmRouteStore(IO.Path.Combine(folder.FullName, $"return-{slotNumber}.json"))
                check(IO.File.Exists(IO.Path.Combine(folder.FullName, "routes", "shared", $"route-{routeName}.json")) AndAlso
                      Not IO.File.Exists(local.RoutePath(routeName)) AndAlso game.Plan.ForMap(routeName)?.RoadOwner = FarmRoadSteering.SharedRoad,
                      $"{scenario} loads the shared road without a private route")

                game.Nav.PrepareRespawnRecording(character)
                DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
                game.Nav.BeginRespawnRecording(character)
                game.PollMap = True
                For Each panelRect As Rectangle In {Rectangle.Empty, New Rectangle(New Point(848, 0), MapNavigator.CompactMapSize)}
                    game.MapPanel = panelRect
                    game.Observe(Nothing, character:=character, map:=routeName)
                    game.Observe(Nothing, character:=character, map:=routeName)
                Next
                check(game.MapKeys = 2 AndAlso game.MapReleases = 2 AndAlso game.Nav.CheckingSpawn AndAlso game.Clicks = 0,
                      $"{scenario} opens the map after death and waits for expanded coordinates")

                Dim current = start
                game.MapPanel = New Rectangle(510, 0, 514, 520)
                game.Observe(current, character:=character, map:=routeName)
                game.Observe(current, character:=character, map:=routeName)
                Dim road = DirectCast(GetType(MapNavigator).GetField("_roadSteering", Members).GetValue(game.Nav), FarmRoadSteering)
                check(game.State.ActiveMap = routeName AndAlso road?.Owner = character AndAlso game.Clicks = 0 AndAlso
                      game.Remaining.LastOrDefault() = goal, $"{scenario} starts the correct road after two readings at {start}")
                If road Is Nothing Then Return
                game.Observe(current, character:=character, map:=routeName)
                ' A frame from before the tilt and zoom can already have expired.
                ' Recovery then requires two new readings before the first click.
                game.Observe(current, character:=character, map:=routeName, age:=2000)
                game.Observe(current, character:=character, map:=routeName)
                check(game.CameraDrags = 1 AndAlso game.CameraReleases = 1 AndAlso game.Clicks = 0,
                      $"{scenario} holds the first click until coordinates recover after camera setup")
                Dim blocked = 0
                For i = 1 To 55
                    Dim before = game.Clicks
                    game.Observe(current, character:=character, map:=routeName)
                    If game.Clicks = before Then Exit For
                    ' Simulate shorter strides at closer zoom and an obstacle at the crossing.
                    Dim landing = JinaCameraChecks.Landing(current, game.GroundClicks.Last(), degrees * Math.PI / 180, If(closerView, 0.75, 1.0))
                    If closerView AndAlso current.X > 245 AndAlso landing.X <= 245 AndAlso
                        Math.Abs(current.Y - 818) <= 1 AndAlso Math.Abs(landing.Y - 818) <= 1 Then
                        blocked += 1
                    Else
                        current = landing
                    End If
                Next
                If closerView Then check(blocked > 0, "The closer Jina view encounters the simulated crossing obstacle")
                check(RespawnPlan.Distance(current, goal) <= 7 AndAlso game.State.Phase = RespawnPhase.AwaitArrival AndAlso game.Nav.BlocksCombat,
                      $"{scenario} reaches the 7-unit farm area around {goal} from {start} (last {current})")
                check(game.CameraDrags = 1 AndAlso game.ZoomInCount = 32 AndAlso game.ZoomOutCount = ExpectedFarmZoomOut,
                      $"{scenario} keeps the same camera angle and zoom through all waypoints")
                game.Observe(current, character:=character, map:=routeName)
                game.Observe(current, character:=character, map:=routeName)
                check(Not game.Nav.BlocksCombat AndAlso game.State.Phase = RespawnPhase.Monitoring,
                      $"{scenario} resumes combat after positive HP readings at the farm")
                check(Not game.Nav.RestoreInterruptedWaypoint("OtherPlayer", routeName, goal),
                      $"{scenario} rejects a shared road handoff for another character")
            End Using
        Finally
            folder.Delete(recursive:=True)
        End Try
    End Sub

    Private Sub CheckCloseJinaSpawn(check As Action(Of Boolean, String))
        Const player As String = "xCOSMICGAROUx", jina As String = RespawnPlan.JinaMap
        Dim spawn As New Point(335, 821), drift As New Point(334, 822), anchor As New Point(336, 818)
        Dim path As New ReturnMap With {.Landmark = RespawnPlan.JinaLabel, .SpawnRadius = 25, .FarmRadius = 7,
            .Route = Enumerable.Range(0, 55).Select(Function(i) New Point(336 + i * 3, 818)).ToList()}
        Using game As New Game(player, 2) With {.TrackCoordinates = True, .PollMap = True, .HudPanel = New Rectangle(182, 0, 170, 76)}
            game.Plan.SetMap(jina, path)
            game.State.AwaitOrdinaryRespawn(player, game.Clock)
            For frame = 1 To 4
                game.Observe(spawn, character:=player, map:=jina)
            Next
            check(game.GroundClicks.SequenceEqual({New Point(412, 408)}) AndAlso game.Remaining.FirstOrDefault() = anchor,
                  "Game 2 starts the saved eastbound Jina walk with the first waypoint still pending")
            GetType(MapNavigator).GetField("_stepAt", Members).SetValue(game.Nav, game.Clock - 2100)
            game.Observe(drift, character:=player, map:=jina)
            game.Observe(drift, character:=player, map:=jina)
            check(game.MapKeys = 1 AndAlso game.Clicks = 1 AndAlso game.MapDrags = 0,
                  "The southwest drift requests a clear view without clicking the map or dragging it over the HUD")
            game.MapPanel = Rectangle.Empty
            game.Observe(Nothing, character:=player, map:=jina)
            game.Observe(Nothing, character:=player, map:=jina)
            check(game.MapKeys = 2 AndAlso game.Clicks = 1 AndAlso game.Remaining.FirstOrDefault() = anchor,
                  "Game 2 holds 336/818 until the map reopens")
            game.MapPanel = New Rectangle(New Point(796, 0), MapNavigator.CompactMapSize)
            game.Observe(drift, character:=player, map:=jina)
            check(game.Clicks = 1, "A single small-map reading cannot authorize the next click")
            game.Observe(drift, character:=player, map:=jina)
            Dim correction = game.GroundClicks.LastOrDefault()
            Dim landing = JinaCameraChecks.Landing(drift, correction, 153 * Math.PI / 180, 0.19)
            check(game.Clicks = 2 AndAlso game.MovementKeyEvents = 0 AndAlso Not game.MapPanel.Contains(correction) AndAlso
                  landing.X > drift.X AndAlso landing.Y < drift.Y AndAlso game.Nav.BlocksCombat,
                  $"A verified small map lets Game 2 turn toward the road on click two ({correction} to {landing})")
        End Using
    End Sub

    Private Sub CheckCustomJinaClicks(check As Action(Of Boolean, String))
        Const player As String = "bartman", jina As String = RespawnPlan.JinaMap
        Dim current As New Point(334, 826), start As New Point(319, 819)
        Dim path As New ReturnMap With {.UseWasd = True, .SpawnRadius = 25, .FarmRadius = 7,
            .Route = Enumerable.Range(0, 44).Select(Function(i) New Point(319 - CInt(123 * i / 43), 819)).ToList()}
        Using game As New Game(player, 7) With {.TrackCoordinates = True, .MapPanel = New Rectangle(0, 0, 514, 520)}
            game.Plan.SetMap(jina, path)
            game.State.AwaitOrdinaryRespawn(player, game.Clock)
            game.Observe(current, character:=player, map:=jina)
            game.Observe(current, character:=player, map:=jina)
            Dim pending = game.Remaining
            check(game.Nav.ReturningToFarm AndAlso Not FarmRoadSteering.IsRoad(jina, path) AndAlso
                  pending.FirstOrDefault() = start AndAlso pending.LastOrDefault() = New Point(196, 819) AndAlso game.Clicks = 0,
                  "Game 7 accepts bartman at 334/826 and keeps 319/819 pending because the next turn is over 30 units away")
            game.Observe(current, character:=player, map:=jina)
            check(game.CameraReleases = 1 AndAlso game.ZoomInCount = 32 AndAlso game.ZoomOutCount = ExpectedFarmZoomOut AndAlso
                  game.Clicks = 0 AndAlso game.MovementKeyEvents = 0,
                  "The custom return finishes its camera drag and zoom before moving")
            game.Observe(current, character:=player, map:=jina)
            check(game.Clicks = 1 AndAlso game.MovementKeyEvents = 0, "A legacy UseWasd=true Jina return starts with a ground click")

            ' Age only the sent click. The next frame still has to supply fresh, matching coordinates.
            Dim stepAt = GetType(MapNavigator).GetField("_stepAt", Members)
            stepAt.SetValue(game.Nav, game.Clock - 2100)
            game.Observe(current, character:=player, map:=jina)
            check(game.Nav.BlocksCombat AndAlso game.Remaining.SequenceEqual(pending) AndAlso game.Clicks = 2 AndAlso
                  game.GroundClicks.Distinct().Count() = 2 AndAlso game.GroundClicks.All(Function(p) game.ClientRectangle.Contains(p) AndAlso
                      Not game.MapPanel.Contains(p)) AndAlso game.MovementKeyEvents = 0,
                  "A stalled click retries on different exposed ground without skipping the waypoint or pressing movement keys")
            stepAt.SetValue(game.Nav, game.Clock - 2100)
            game.Observe(start, character:=player, map:=jina)
            check(game.Nav.ReturningToFarm AndAlso game.Remaining.SequenceEqual(pending.Skip(1)) AndAlso game.Clicks = 3 AndAlso
                  game.CameraReleases = 1 AndAlso game.MovementKeyEvents = 0,
                  "A 16.55-unit step onto 319/819 advances the custom walk with another click and no new tilt")
            game.Observe(start - New Size(26, 0), character:=player, map:=jina)
            check(game.State.Phase = RespawnPhase.Paused AndAlso game.Nav.RecoveryNotice.Contains("limit 25") AndAlso
                  game.Clicks = 3 AndAlso game.MovementKeyEvents = 0,
                  "The custom Jina return stops on a 26-unit jump without sending more movement")
        End Using
    End Sub

    Private Sub CheckRestarts(check As Action(Of Boolean, String))
        Using game As New Game()
            Dim nav = game.Nav
            check(game.Restore(Checkpoint) AndAlso nav.BlocksCombat AndAlso nav.WaitingForWaypoint,
                  "Restarting at a known intermediate checkpoint restores the hold before accepting any movement")
            game.Observe(Checkpoint)
            game.Observe(Checkpoint)
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Remaining.SequenceEqual({Farm}) AndAlso game.Clicks = 0,
                  "An exact restart handoff removes the reached waypoint and never replays the already completed prefix")
        End Using
        Using game As New Game()
            Dim nav = game.Nav
            game.Plan.FarmRadius = 7
            game.Restore(Farm)
            Dim edge = Farm + New Size(7, 0), outside = Farm + New Size(7, 1)
            game.Observe(outside)
            game.Observe(outside)
            check(nav.WaitingForWaypoint AndAlso game.Remaining.SequenceEqual({Farm}) AndAlso nav.BlocksCombat AndAlso game.Clicks = 0,
                  "A 7-by-1 offset is outside the circular farm radius and leaves the final waypoint pending")
            game.Observe(edge)
            check(nav.WaitingForWaypoint AndAlso game.Remaining.SequenceEqual({Farm}),
                  "One restart reading at the farm radius edge keeps the handoff pending")
            game.Observe(edge)
            check(game.State.Phase = RespawnPhase.AwaitArrival AndAlso game.Remaining.Length = 0 AndAlso nav.BlocksCombat AndAlso game.Clicks = 0,
                  "Two matching readings exactly seven units from the farm end movement and keep combat paused for arrival confirmation")
            game.Observe(edge, hp:=64)
            check(nav.RecoveryNotice.Contains("1/2") AndAlso Not nav.RecoveryNotice.Contains("65% required"),
                  "The first positive HP reading at the edge counts even below the old threshold")
            game.Observe(edge, hp:=64, age:=100)
            check(nav.BlocksCombat, "A duplicate positive HP capture cannot complete the farm handoff")
            game.Observe(edge, hp:=2)
            check(Not nav.BlocksCombat AndAlso game.State.Phase = RespawnPhase.Monitoring,
                  "Two fresh positive HP readings at the farm radius edge release combat without reaching the center")
        End Using
        For Each cause In {"missing checkpoint", "duplicate checkpoint", "unknown map", "wrong character"}
            Using game As New Game()
                If cause = "duplicate checkpoint" Then game.Plan.Route = {Spawn, Turn, Checkpoint, Turn, Checkpoint, Farm}.ToList()
                Dim restored = game.Restore(If(cause = "missing checkpoint", Checkpoint + New Size(1, 0), Checkpoint),
                    If(cause = "wrong character", "SomeoneElse", CharacterName), If(cause = "unknown map", "Unknown", MapName))
                check(Not restored AndAlso Not game.Nav.WaitingForWaypoint AndAlso game.Clicks = 0 AndAlso
                      (cause = "wrong character" OrElse (game.State.Phase = RespawnPhase.Paused AndAlso game.Nav.BlocksCombat)),
                      $"A {cause} cannot restore a saved waypoint or issue a movement")
            End Using
        Next
    End Sub

    Private Sub CheckSavedGap(check As Action(Of Boolean, String))
        Dim checkpoint As New Point(131, 100), destination As New Point(138, 100)
        Dim path = {Spawn, checkpoint, destination}.ToList()
        Using game As New Game()
            game.Plan.Route = path
            game.Plan.HasManualGaps = True
            game.State.AwaitOrdinaryRespawn(CharacterName, game.Clock)
            ' The spawn is verified within radius, even though the far end is already within 30 of this position.
            game.Observe(New Point(103, 100))
            game.Observe(New Point(103, 100))
            game.Observe(New Point(120, 100))
            check(game.Nav.WaitingForWaypoint AndAlso game.Clicks = 0 AndAlso game.Remaining.SequenceEqual({checkpoint, destination}),
                  "A respawn beside an unrecorded stretch holds combat and sends no ground click across it")
            game.Observe(checkpoint)
            game.Observe(checkpoint, age:=100)
            check(game.Nav.WaitingForWaypoint, "A repeated capture at the far end of a recording gap cannot release its hold")
            game.Observe(checkpoint)
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Remaining.SequenceEqual({destination}) AndAlso game.Clicks = 0,
                  "Two fresh readings at the far endpoint resume the remaining recorded stretch")
        End Using
        Using game As New Game()
            Dim firstTurn As New Point(110, 100), afterGap As New Point(142, 104), farm As New Point(149, 104)
            game.Plan.Route = {Spawn, firstTurn, afterGap, farm}.ToList()
            game.Plan.HasManualGaps = True
            game.State.AwaitOrdinaryRespawn(CharacterName, game.Clock)
            game.Observe(Spawn)
            game.Observe(Spawn)
            game.Observe(firstTurn)
            game.Observe(New Point(125, 102))
            check(game.Nav.WaitingForWaypoint AndAlso game.Clicks = 0 AndAlso game.Remaining.SequenceEqual({afterGap, farm}),
                  "After a recorded first leg, nearby ground cannot trigger a click into the following gap")
            game.Observe(afterGap)
            game.Observe(afterGap)
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Remaining.SequenceEqual({farm}),
                  "A verified middle gap resumes on the correct remaining leg")
        End Using
        Using game As New Game()
            Dim planFile = CStr(GetType(MapNavigator).GetMethod("PlanPath", Members).Invoke(game.Nav, Nothing))
            Try
                game.Plan.MandaraRoadOwner = CharacterName
                Dim saved = game.Nav.SaveRecordedFarmRoute(MapName, path) AndAlso game.Nav.SaveRecordedFarmRoute(RespawnPlan.JinaMap, path)
                Dim stored = New FarmRouteStore(planFile).Load()
                check(stored.MandaraRoadOwner Is Nothing, "A replacement route does not inherit Mandara road steering")
                check(saved AndAlso {MapName, RespawnPlan.JinaMap}.All(Function(name) stored.ForMap(name).HasRoute() AndAlso
                      stored.ForMap(name).HasManualGaps AndAlso stored.ForMap(name).Route.SequenceEqual(path)),
                      "Saving and reloading Mandara and Jina preserves only the observed gap endpoints for both maps")
            Finally
                Dim testDir = IO.Path.GetDirectoryName(planFile)
                If IO.Directory.Exists(testDir) AndAlso IO.Path.GetFileName(testDir).StartsWith("NeoBot-waypoint-") Then IO.Directory.Delete(testDir, recursive:=True)
            End Try
        End Using
    End Sub

    Private Sub CheckRestartOrigin(check As Action(Of Boolean, String))
        Dim origin As New Point(108, 106)
        Using game As New Game()
            game.Restore(Checkpoint, origin:=origin)
            game.Observe(origin, age:=2000)
            game.Observe(origin)
            game.Observe(origin, age:=100)
            check(game.Nav.WaitingForWaypoint AndAlso game.Nav.BlocksCombat AndAlso game.Clicks = 0,
                  "A restart origin needs two distinct fresh matching captures before movement")
            game.Observe(origin)
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Remaining.SequenceEqual({Checkpoint, Farm}) AndAlso game.Clicks = 0,
                  "A verified point on the current leg resumes toward the named waypoint without consuming it or clicking immediately")
        End Using
        For Each wrong In {New Point(106, 106), Spawn, New Point(110, 96), New Point(118, 112)}
            Using game As New Game()
                game.Restore(Checkpoint, origin:=wrong)
                game.Observe(wrong)
                game.Observe(wrong)
                check(game.Nav.WaitingForWaypoint AndAlso game.Remaining.First() = Checkpoint AndAlso game.Clicks = 0,
                      $"An off-segment, extended, previous or later route position {wrong} keeps the original waypoint hold")
            End Using
        Next
        Using game As New Game()
            game.Restore(Checkpoint, origin:=origin)
            game.Observe(origin + New Size(1, 0))
            game.Observe(origin)
            game.Observe(origin)
            check(game.Nav.WaitingForWaypoint AndAlso game.Clicks = 0, "A different fresh position discards the optional restart origin")
        End Using
    End Sub

    Private Sub CheckInterruptions(check As Action(Of Boolean, String))
        For Each cause In {"different map", "different character", "second death", "Stop"}
            Using game As New Game()
                game.Restore(Checkpoint)
                game.Observe(Checkpoint)
                Select Case cause
                    Case "different map"
                        game.Observe(Checkpoint, map:="Another map")
                    Case "different character"
                        game.Observe(Checkpoint, character:="AnotherPlayer")
                    Case "second death"
                        game.Observe(Checkpoint, hp:=0, prompt:=True)
                    Case "Stop"
                        game.Nav.Halt("Stopped.")
                End Select
                game.Observe(Checkpoint)
                game.Observe(Checkpoint)
                check(Not game.Nav.WaitingForWaypoint AndAlso Not game.Nav.ReturningToFarm AndAlso game.Clicks = 0,
                      $"A {cause} cancels the old waypoint watch even if matching coordinates reappear")
            End Using
        Next
    End Sub

    Friend Sub CheckStartup(check As Action(Of Boolean, String), root As SimpleKeyPresserForm, game As SimpleKeyPresserForm,
                            nav As MapNavigator, slot As LauncherWindowNumbering.NumberedLauncher)
        Dim formType = GetType(SimpleKeyPresserForm)
        Dim start = formType.GetMethod("StartPressing", Members), stopBot = formType.GetMethod("StopPressing", Members)
        Dim plan = DirectCast(GetType(MapNavigator).GetField("_returnPlan", Members).GetValue(nav), RespawnPlan)
        Dim farmPoint = plan.Route.Last()
        Dim account = $"{slot.Number}:{slot.Pid}:{slot.Started}:RouteSix"
        Dim resumeToken = "--resume-return=" & account
        Dim pointToken = $"--return-waypoint={account}|{MapName}|{farmPoint.X}|{farmPoint.Y}"
        Dim restart As Action(Of String()) =
            Sub(args)
                stopBot.Invoke(game, {"Waypoint startup check"})
                game.ReportReturnCompleted()
                root.ReadReturnHandoff(args)
                start.Invoke(game, Nothing)
            End Sub
        restart({pointToken})
        check(Not nav.BlocksCombat, "An unpaired waypoint argument cannot restore a previous account recovery")
        restart({resumeToken,
            $"--return-waypoint={slot.Number}:{slot.Pid + 1}:{slot.Started}:RouteSix|{MapName}|{farmPoint.X}|{farmPoint.Y}",
            $"--return-waypoint={slot.Number}:{slot.Pid}:{slot.Started}:WrongName|{MapName}|{farmPoint.X}|{farmPoint.Y}"})
        check(nav.CheckingSpawn AndAlso Not nav.WaitingForWaypoint AndAlso nav.BlocksCombat,
              "Waypoint arguments for a different PID or character leave the matching account at ordinary spawn verification")
        restart({resumeToken, $"--return-waypoint={account}|{MapName}|{farmPoint.X + 1}|{farmPoint.Y}"})
        check(Not nav.CheckingSpawn AndAlso Not nav.WaitingForWaypoint AndAlso nav.BlocksCombat AndAlso nav.DashboardRecoveryAlert <> "",
              "An exact startup identity with an unknown waypoint raises a warning before the first combat timer tick")
        restart({pointToken, resumeToken, pointToken})
        check(nav.WaitingForWaypoint AndAlso nav.BlocksCombat AndAlso nav.RecoveryNotice.Contains($"{farmPoint.X} / {farmPoint.Y}"),
              "StartPressing honors the paired return waypoint and handles an identical duplicate in either argument order")
        Dim route = plan.ForMap(MapName).WalkingWaypoints()
        Dim previous = route(route.Count - 2)
        Dim stateField = GetType(MapNavigator).GetField("_returnState", Members)
        Dim originField = GetType(RespawnState).GetField("_restartOrigin", Members)
        restart({resumeToken, $"{pointToken}|{previous.X}|{previous.Y}"})
        check(nav.WaitingForWaypoint AndAlso Object.Equals(originField.GetValue(stateField.GetValue(nav)), previous),
              "Startup passes a supplied origin only through the matching live account and saved leg")
        restart({resumeToken, $"{pointToken}|invalid|0"})
        check(nav.WaitingForWaypoint AndAlso originField.GetValue(stateField.GetValue(nav)) Is Nothing,
              "Malformed optional coordinates preserve the ordinary waypoint hold")
        restart(Array.Empty(Of String)())
        check(Not nav.BlocksCombat, "A completed startup consumes its paired waypoint arguments exactly once")
    End Sub
End Module
