Imports System.Drawing
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module CoveredGroundStepChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Private ReadOnly FieldType As Type = GetType(MapNavigator).GetNestedType("NavigationReading", BindingFlags.NonPublic)
    ' Saved Jina coordinates copied from the route. This test never opens an account or a game window.
    Private ReadOnly Road As Point() = {
        New Point(335,821), New Point(334,821), New Point(331,821), New Point(328,821), New Point(325,821), New Point(322,821),
        New Point(319,820), New Point(316,820), New Point(314,820), New Point(311,820), New Point(308,819), New Point(305,819),
        New Point(303,819), New Point(300,819), New Point(296,819), New Point(294,819), New Point(291,818), New Point(288,818),
        New Point(285,818), New Point(282,818), New Point(279,818), New Point(276,818), New Point(273,818), New Point(270,818),
        New Point(267,818), New Point(264,818), New Point(261,818), New Point(258,818), New Point(255,818), New Point(252,818),
        New Point(249,818), New Point(246,818), New Point(243,818), New Point(240,818), New Point(237,818), New Point(234,818),
        New Point(231,818), New Point(228,818), New Point(225,818), New Point(222,818), New Point(219,817), New Point(216,817),
        New Point(213,817), New Point(211,817), New Point(208,817), New Point(205,817), New Point(202,816), New Point(199,817),
        New Point(198,818), New Point(196,820), New Point(194,821), New Point(193,822), New Point(191,823), New Point(190,824)}

    Private Class GroundWindow
        Inherits Form
        Friend BoundsOfMap As New Rectangle(510, 0, 514, 520)
        Friend Position As Point = Road(0)
        Friend ReadOnly Hud As New Rectangle(445, 573, 170, 76)
        Friend MapPresses, InventoryPresses, GroundClicks, Drags, CoveredClicks As Integer
        Friend IgnoreDrag As Boolean
        Friend FirstStepDrifts As Boolean
        Friend BlockedAt257 As Boolean
        Friend AlternatingLane As Boolean
        Friend AlternatingInputs As New List(Of Point)
        Friend CorrectionTakeoff As Point?
        Friend DockPositions As New List(Of Point)
        Friend CorrectionReadings As New Queue(Of Point)
        Friend GroundPositions As New List(Of Point)
        Friend LastDragPosition As Point
        Private _dragging As Boolean
        Private Shared ReadOnly Steps As New Dictionary(Of Point, Size) From {
            {New Point(420,405), New Size(5,0)}, {New Point(603,405), New Size(-5,0)}, {New Point(641,399), New Size(-6,0)},
            {New Point(666,399), New Size(-7,0)}, {New Point(684,399), New Size(-11,0)}, {New Point(573,381), New Size(-5,4)},
            {New Point(477,374), New Size(3,5)}, {New Point(430,375), New Size(7,6)}, {New Point(590,375), New Size(-6,6)},
            {New Point(496,373), New Size(2,2)}, {New Point(495,506), New Size(-1,-1)}, {New Point(474,438), New Size(0,-1)},
            {New Point(473,376), New Size(2,1)}, {New Point(546,449), New Size(-1,0)}, {New Point(548,376), New Size(0,2)},
            {New Point(650,540), New Size(-4,-7)}, {New Point(538,535), New Size(-1,-7)}, {New Point(458,540), New Size(0,-2)},
            {New Point(535,405), New Size(-1,0)}, {New Point(491,405), New Size(1,0)}, {New Point(512,388), New Size(0,2)},
            {New Point(512,420), New Size(0,-2)}}

        Protected Overrides Sub WndProc(ByRef m As Message)
            Dim p As New Point(CInt(m.LParam.ToInt64() And &HFFFF), CInt((m.LParam.ToInt64() >> 16) And &HFFFF))
            If m.Msg = NativeMethods.WM_KEYDOWN AndAlso m.WParam.ToInt64() = CInt(Keys.M) Then MapPresses += 1
            If m.Msg = NativeMethods.WM_KEYDOWN AndAlso m.WParam.ToInt64() = CInt(Keys.I) Then InventoryPresses += 1
            If m.Msg = &H201 Then
                _dragging = p = BoundsOfMap.Location + New Size(92, 7)
                If _dragging Then
                    Drags += 1
                    LastDragPosition = Position
                    DockPositions.Add(Position)
                ElseIf BoundsOfMap.Contains(p) OrElse Hud.Contains(p) Then
                    CoveredClicks += 1
                Else
                    GroundClicks += 1
                    Dim stepSize As Size
                    If AlternatingLane Then
                        AlternatingInputs.Add(p)
                        If p = New Point(573,381) Then Position += New Size(-2,-2)
                        If p = New Point(477,374) Then Position += New Size(0,2)
                    ElseIf BlockedAt257 AndAlso BoundsOfMap.X = 0 Then
                        ' The live westbound leg reached 257/815 and the exposed directions stalled.
                    ElseIf CorrectionReadings.Count > 0 AndAlso BoundsOfMap.X > 0 Then
                        If p = New Point(496,373) Then Position = CorrectionReadings.Dequeue()
                        BlockedAt257 = CorrectionReadings.Count > 0
                    ElseIf Not CorrectionTakeoff.HasValue AndAlso DockPositions.Contains(New Point(257,815)) AndAlso BoundsOfMap.X = 0 Then
                        CorrectionTakeoff = p
                        If p = New Point(684,399) Then Position += New Size(-3,-2)
                    ElseIf FirstStepDrifts AndAlso GroundClicks = 1 Then
                        Position += New Size(-4,-4)
                    ElseIf Steps.TryGetValue(p, stepSize) Then
                        BlockedAt257 = False
                        Position += stepSize
                    End If
                    GroundPositions.Add(Position)
                End If
            ElseIf m.Msg = &H202 AndAlso _dragging Then
                If Not IgnoreDrag Then BoundsOfMap.Location = p - New Size(92, 7)
                _dragging = False
            End If
            MyBase.WndProc(m)
        End Sub
    End Class

    Private Sub Complete(action As Task)
        While Not action.IsCompleted
            Application.DoEvents()
            Threading.Thread.Sleep(2)
        End While
        action.GetAwaiter().GetResult()
        Application.DoEvents()
    End Sub

    Private Sub CheckParkedOrnaments(check As Action(Of Boolean, String))
        Dim size = MapNavigator.GameSize
        Dim frame As New GameTextReading With {.ClientSize = size, .CapturedArea = New Rectangle(Point.Empty, size),
            .Pixels = New Integer(size.Width * size.Height - 1) {}}
        ' Pixels from the live left-docked Jina map, with unrelated client content removed.
        For Each mark In {(134,7,&HC08B59), (136,8,&H855320), (55,22,&HE5DBBA), (31,24,&HE5DBBA),
                (196,20,&H563F22), (128,31,&H5B4726), (128,32,&HF0E0A), (511,0,&H8F7C75),
                (513,0,&HA0938D), (513,4,&H816F65)}
            frame.Pixels(mark.Item2 * size.Width + mark.Item1) = mark.Item3
        Next
        Dim inspect = GetType(MapNavigator).GetMethod("InspectGroundPanels", BindingFlags.Static Or BindingFlags.NonPublic)
        Dim blocked As Func(Of Boolean) = Function()
            Dim sample = Activator.CreateInstance(FieldType, True)
            FieldType.GetField("MapPanel").SetValue(sample, New Rectangle(0,0,514,520))
            FieldType.GetField("ReadoutArea").SetValue(sample, New Rectangle(0,230,136,290))
            inspect.Invoke(Nothing, {frame,sample})
            Return CBool(FieldType.GetField("OtherPanelOpen").GetValue(sample))
        End Function
        check(Not blocked(), "The displaced ornament on the native left-docked map rail leaves the exposed Jina road clear")
        frame.Pixels(7 * size.Width + 134) = 0
        frame.Pixels(8 * size.Width + 136) = 0
        frame.Pixels(8 * size.Width + 134) = &HC08B59
        frame.Pixels(9 * size.Width + 136) = &H855320
        check(Not blocked(), "A one-pixel shift of the native top ornament keeps the verified map bounds unchanged")
        frame.Pixels(4 * size.Width + 780) = &H816F65
        frame.Pixels(780) = &HA0938D
        frame.Pixels(778) = &H8F7C75
        check(blocked(), "A second native right cap beyond the map still protects the ground behind its panel")
        frame.Pixels(780) = 0
        frame.Pixels(31 * size.Width + 128) = 0
        check(blocked(), "An unknown ornament in the same spot without the native dropdown crossing it blocks ground input")
    End Sub

    Friend Sub Run(check As Action(Of Boolean, String))
        CheckParkedOrnaments(check)
        For Each scenario In {"Jina", "manual", "ignored drag", "death while waiting", "changed map", "moved while redrawing", "obstructed", "inventory over parked label", "GM notice over parked label", "parked Jina correction", "blocked Jina correction", "alternating road"}
            Using game As New GroundWindow With {.ClientSize = MapNavigator.GameSize, .FormBorderStyle = FormBorderStyle.None}
                Dim slot As New LauncherWindowNumbering.NumberedLauncher With {.Number = 1, .Handle = game.Handle, .Pid = Environment.ProcessId}
                Dim modifierHeld = False
                Using nav As New MapNavigator(slot, IO.Path.Combine(IO.Path.GetTempPath(), Guid.NewGuid().ToString() & ".json"), Function() True, Function() modifierHeld)
                    nav.BindReturn(Function() True, Function() game.Hud, Function() 0, Function() False, Function() True, Function() "Test")
                    Dim kind = GetType(MapNavigator), state = DirectCast(kind.GetField("_returnState", Members).GetValue(nav), RespawnState)
                    Dim path As New ReturnMap With {.Route = Road.ToList(), .FarmRadius = 2}
                    state.Phase = If(scenario = "manual", RespawnPhase.Monitoring, RespawnPhase.Walking)
                    state.ActiveMap = "Jina"
                    state.ActiveRoute = path
                    kind.GetField("_manualMap", Members).SetValue(nav, "Jina")
                    kind.GetField("_targets", Members).SetValue(nav, New Queue(Of Point)(path.WalkingWaypoints().Skip(1)))
                    kind.GetField("_recordedLegOrigin", Members).SetValue(nav, Road(0))
                    Dim now = Environment.TickCount64
                    Dim reading = Activator.CreateInstance(FieldType, True)
                    Dim field As Action(Of String, Object) = Sub(name,value) FieldType.GetField(name).SetValue(reading,value)
                    field("Character", "Test")
                    field("Hp", 80)
                    field("Prompt", False)
                    field("InventoryInspected", True)
                    field("CanRequestMap", True)
                    field("MapPanelVisible", True)
                    field("MapName", "Jina")
                    field("HudPanel", game.Hud)
                    Dim refresh As Action = Sub()
                        Dim verifying = kind.GetField("_dockProofPoint", Members).GetValue(nav) IsNot Nothing OrElse
                            kind.GetField("_coveredStep", Members).GetValue(nav) IsNot Nothing
                        now += If(verifying, 400, 1900)
                        field("Position", game.Position)
                        field("MapPanel", game.BoundsOfMap)
                        field("CapturedAt", now)
                    End Sub
                    Dim advance As Action = Sub()
                        refresh()
                        Complete(DirectCast(kind.GetMethod("Advance", Members).Invoke(nav, {game.Position, now, reading}), Task))
                    End Sub
                    game.IgnoreDrag = scenario = "ignored drag"
                    If scenario = "Jina" Then
                        modifierHeld = True
                        advance()
                        check(game.Drags = 0 AndAlso game.GroundClicks = 0 AndAlso state.Phase = RespawnPhase.Walking,
                              "A held modifier suspends the covered step without consuming the pending Jina turn")
                        check(nav.RecoveryNotice.Contains("Release Ctrl") AndAlso nav.RecoveryNotice.Contains("Waypoint"),
                              "The suspended step names the keys to release and the pending waypoint")
                        modifierHeld = False
                    End If
                    If scenario = "alternating road" Then
                        game.BoundsOfMap.Location = Point.Empty
                        game.Position = New Point(263,816)
                        game.AlternatingLane = True
                        ' This lane's only two measured steps change X by zero or two.
                        Dim start As New Point(264,818), finish As New Point(241,818)
                        path.Route = New List(Of Point) From {start, finish}
                        kind.GetField("_targets", Members).SetValue(nav, New Queue(Of Point)({finish}))
                        kind.GetField("_recordedLegOrigin", Members).SetValue(nav, start)
                        kind.GetField("_correctionTarget", Members).SetValue(nav, finish)
                        kind.GetField("_mapDockChosen", Members).SetValue(nav, True)
                        Dim steering = DirectCast(kind.GetField("_groundSteering", Members).GetValue(nav), MapGroundSteering)
                        steering.StartLeg(start, finish)
                        For Each failedPixel In {New Point(590,298), New Point(561,341)}
                            steering.Sent(failedPixel)
                            steering.Observe(game.Position, game.Position)
                        Next
                        steering.Sent(New Point(477,374))
                        steering.Observe(New Point(260,817), New Point(260,819))
                        steering.Sent(New Point(573,381))
                        steering.Observe(New Point(260,819), New Point(258,817))
                        For attempt = 1 To 120
                            If kind.GetField("_targets", Members).GetValue(nav) Is Nothing OrElse nav.WaitingForWaypoint Then Exit For
                            advance()
                        Next
                        Dim probes = game.AlternatingInputs.Zip(game.GroundPositions.Prepend(New Point(263,816)), Function(p, fromPoint) (Click:=p, FromPoint:=fromPoint)).
                            Where(Function(move) move.Click <> New Point(477,374) AndAlso move.Click <> New Point(573,381)).ToList()
                        Dim approach = probes.All(Function(move) RespawnPlan.Distance(move.FromPoint, finish) <= path.FarmRadius) AndAlso probes.Count <= 1
                        check(state.Phase = RespawnPhase.AwaitArrival AndAlso game.Position = finish AndAlso game.Drags > 2 AndAlso game.Drags <= game.GroundClicks AndAlso
                            game.CoveredClicks = 0 AndAlso game.MapPresses = 0 AndAlso approach,
                            $"Two measured corrections traverse the road and reach the exact farm coordinates ({game.Position.X}/{game.Position.Y}, {game.Drags} drags, {game.GroundClicks} clicks, {state.Phase}; probes {String.Join(", ", probes)})")
                        Continue For
                    ElseIf scenario = "parked Jina correction" Then
                        game.BoundsOfMap.Location = Point.Empty
                        game.FirstStepDrifts = True
                    ElseIf scenario = "blocked Jina correction" Then
                        game.BoundsOfMap.Location = Point.Empty
                        game.Position = New Point(257,815)
                        game.BlockedAt257 = True
                        game.CorrectionReadings = New Queue(Of Point)({New Point(257,816), New Point(256,817), New Point(255,818), New Point(254,819), New Point(253,820)})
                        Dim legs = path.WalkingWaypoints()
                        Dim start = legs.IndexOf(New Point(240,818))
                        kind.GetField("_recordedLegOrigin", Members).SetValue(nav, legs(start-1))
                        kind.GetField("_targets", Members).SetValue(nav, New Queue(Of Point)(legs.Skip(start)))
                    End If
                    If scenario = "obstructed" Then field("OtherPanelOpen", True)
                    If scenario = "inventory over parked label" Then field("Inventory", New Rectangle(138,52,280,466))
                    If scenario = "GM notice over parked label" Then
                        DirectCast(FieldType.GetField("NoticePanels").GetValue(reading), List(Of Rectangle)).Add(New Rectangle(0,0,330,466))
                    End If
                    advance()
                    If scenario = "parked Jina correction" OrElse scenario = "blocked Jina correction" Then
                        If game.FirstStepDrifts Then
                            check(game.Drags = 0 AndAlso game.Position = New Point(331,817),
                                  "An already parked full map stays put when the first live-shaped step drifts from 335/821 to 331/817")
                        End If
                        For attempt = 1 To 85
                            If kind.GetField("_targets", Members).GetValue(nav) Is Nothing OrElse nav.WaitingForWaypoint Then Exit For
                            advance()
                        Next
                        Dim boundedDock = If(game.FirstStepDrifts, game.Drags = 0 OrElse (game.Drags = 1 AndAlso RespawnPlan.Distance(game.LastDragPosition, Road.Last()) <= 8),
                                             game.Drags >= 2 AndAlso game.Drags <= 4 AndAlso game.DockPositions.Distinct().Count() = game.Drags AndAlso
                                             game.DockPositions.First() = New Point(257,815))
                        If Not game.FirstStepDrifts Then
                            check(game.DockPositions.Skip(1).FirstOrDefault() = New Point(253,820) AndAlso game.CorrectionTakeoff.Equals(New Point(684,399)),
                                  "Five verified 496/373 ground clicks reach the far side at 253/820 before restoring the original westbound direction")
                        End If
                        Dim reached = boundedDock AndAlso game.CoveredClicks = 0 AndAlso game.MapPresses = 0 AndAlso
                              state.Phase = RespawnPhase.AwaitArrival AndAlso RespawnPlan.Distance(game.Position, Road.Last()) <= path.FarmRadius
                        Dim trace = If(reached, "", " Last positions " & String.Join(", ", game.GroundPositions.TakeLast(10)))
                        check(reached, $"{scenario} rejoins the westbound road and reaches the farm ({game.Position.X}/{game.Position.Y}, {game.GroundClicks} clicks, {game.Drags} drags, {state.Phase})." & trace)
                        Continue For
                    End If
                    If scenario = "inventory over parked label" Then
                        check(game.InventoryPresses = 1 AndAlso game.GroundClicks = 0 AndAlso game.Drags = 0,
                              "Inventory covering only the proposed JINA TOWN label receives one I before the map moves")
                        field("Inventory", Rectangle.Empty)
                        advance()
                        check(game.Drags = 0 AndAlso game.InventoryPresses = 1, "One clear inventory image cannot authorize dragging the map")
                        advance()
                    ElseIf scenario = "GM notice over parked label" Then
                        check(game.BoundsOfMap.X > 0 AndAlso Not New Rectangle(0,0,330,466).IntersectsWith(
                                  MapNavigator.RouteLandmarkArea("Jina", New RespawnPlan(), game.BoundsOfMap)) AndAlso game.InventoryPresses = 0,
                              "A bounded notice moves the dock just far enough to keep the Jina label exposed without sending a panel key")
                    End If
                    If scenario = "obstructed" Then
                        check(game.Drags = 0 AndAlso game.MapPresses = 0 AndAlso game.GroundClicks = 0,
                              "An unrecognized panel prevents a map drag and ground input")
                        Continue For
                    End If
                    check(game.Drags = 1 AndAlso game.MapPresses = 0 AndAlso game.GroundClicks = 0,
                          $"A covered Jina step moves only the full map title bar in the {scenario} case")
                    If scenario = "moved while redrawing" Then
                        game.Position += New Size(-2, 0)
                        advance()
                        advance()
                        check(state.Phase = RespawnPhase.Walking AndAlso kind.GetField("_targets", Members).GetValue(nav) IsNot Nothing AndAlso
                              kind.GetField("_coveredStep", Members).GetValue(nav) Is Nothing AndAlso game.GroundClicks = 0 AndAlso game.MapPresses = 0,
                              "A settled local move while the map redraws discards the stale ground click and preserves the route")
                        Continue For
                    End If
                    If scenario = "changed map" OrElse scenario = "death while waiting" Then
                        refresh()
                        field(If(scenario = "changed map", "MapName", "Hp"), If(scenario = "changed map", CObj("Mandara"), CObj(0)))
                        Dim handled = CBool(kind.GetMethod("HandleCoveredGroundStep", Members).Invoke(nav, {reading, now}))
                        check(game.GroundClicks = 0 AndAlso game.MapPresses = 0 AndAlso
                              If(scenario = "changed map", handled AndAlso state.Phase = RespawnPhase.Paused, Not handled),
                              "The pending drag yields to a death and cancels on a changed map: " & scenario)
                        Continue For
                    End If
                    advance()
                    check(game.GroundClicks = 0 AndAlso game.MapPresses = 0, "One map reading after a drag cannot authorize a ground click")
                    For i = 1 To If(scenario = "Jina", 85, 4)
                        If kind.GetField("_targets", Members).GetValue(nav) Is Nothing OrElse nav.WaitingForWaypoint Then Exit For
                        advance()
                    Next
                    If scenario = "Jina" Then
                        check(state.Phase = RespawnPhase.AwaitArrival AndAlso RespawnPlan.Distance(game.Position, Road.Last()) <= path.FarmRadius,
                              $"The saved Jina road reaches its farming radius with the map expanded ({game.GroundClicks} ground clicks)")
                    Else
                        check(game.GroundClicks > 0, "Verified exposed ground remains available during " & scenario)
                    End If
                    Dim clearGround = game.Drags = 1 OrElse (scenario = "Jina" AndAlso game.Drags = 2 AndAlso
                                      RespawnPlan.Distance(game.LastDragPosition, Road.Last()) <= 5)
                    check(clearGround AndAlso game.MapPresses = 0 AndAlso game.CoveredClicks = 0,
                          "Walking keeps the large map open and every ground click outside the actual HUD and map: " & scenario)
                End Using
            End Using
        Next
    End Sub
End Module
