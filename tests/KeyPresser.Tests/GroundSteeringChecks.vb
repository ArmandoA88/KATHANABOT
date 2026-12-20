Imports System.Drawing
Imports TantraBot

Friend Module GroundSteeringChecks
    Friend Sub Run(check As Action(Of Boolean, String))
        Dim origin As New Point(100, 100), target As New Point(116, 100)
        Dim steering As New MapGroundSteering()
        Dim first = steering.Choose(origin, target, Nothing).Value
        Dim farm As New MapGroundSteering(farmRoute:=True)
        Dim feet As New Point(512, 397)
        Dim east = farm.Choose(origin, target, Nothing).Value
        Dim west = farm.NextWestProbe(New Point(337, 824), New Point(319, 819), knownMapCamera:=True)
        check(first = New Point(420, 405) AndAlso east = New Point(328, 413) AndAlso
              RespawnPlan.Distance(feet, east) >= 2 * RespawnPlan.Distance(feet, first),
              "A recorded farm walk doubles the eastbound offset without changing ordinary navigation")
        check(west.HasValue AndAlso west.Value = New Point(668, 199),
              "The Jina spawn probe doubles the offset from the character in both axes")
        Dim pixels As New List(Of Point)
        Dim blocked = farm.Choose(origin, target, Function(p)
                                                      pixels.Add(p)
                                                      Return True
                                                  End Function)
        check(Not blocked.HasValue AndAlso pixels.Contains(east) AndAlso pixels.Contains(west.GetValueOrDefault()) AndAlso
              pixels.All(Function(p) RespawnPlan.Distance(p, feet) >= 80 AndAlso p.Y <= 616 AndAlso
                                     (p.X >= 412 OrElse p.Y < 502)),
              "Panel checks see the final farm pixels, clear of the character, chat and hotkeys")
        Dim reference As New List(Of Point)
        steering.Choose(origin, target, Function(p)
                                            reference.Add(p)
                                            Return True
                                        End Function)
        check(reference.All(Function(p)
                                Dim projected = FarmGround.DoubleOffset(p)
                                Return RespawnPlan.Distance(projected, feet) >= 2 * RespawnPlan.Distance(p, feet) AndAlso
                                       pixels.Contains(projected) = FarmGround.Clear(projected)
                            End Function),
              "All standard farm offsets at least double, and unsafe projected pixels are excluded")
        check(farm.PreferredForLeg(origin, target, Nothing).GetValueOrDefault() = east,
              "Map placement uses the same enlarged click as the recorded walk")
        CheckFarmRetryBudget(check)
        check(steering.StepStatus(first).Contains("new direction"), "The first ground click explains that the direction is untested")
        steering.Sent(first)
        steering.Observe(origin, origin)
        Dim second = steering.Choose(origin, target, Nothing)
        check(second.HasValue AndAlso second.Value <> first, "A stationary ground click tries another direction for that character")
        check(steering.StepStatus(second).Contains("No movement (retry 1)"), "The next ground click explains why it retries")
        Dim tested As New HashSet(Of Point) From {first}
        While second.HasValue AndAlso tested.Add(second.Value)
            steering.Sent(second.Value)
            steering.Observe(origin, origin)
            second = steering.Choose(origin, target, Nothing)
        End While
        check(Not second.HasValue AndAlso tested.Count <= 8, "An entirely blocked ground route stops after a bounded set of distinct clicks")
        check(steering.StepStatus(second).Contains(tested.Count.ToString()) AndAlso steering.StepStatus(second).Contains("click"),
              "A stopped ground route reports how many clicks failed")

        Dim other As New MapGroundSteering()
        check(Not other.Choose(origin, target, Function(p) True).HasValue AndAlso other.StepStatus(Nothing).Contains("covers all"),
              "Covered ground and an unsuccessful movement have distinct stop reasons")
        check(other.Choose(origin, target, Nothing).Value = first, "Ground calibration and stalled directions stay with their own game window")
        Dim measured As New Dictionary(Of Point, Size) From {
            {New Point(420, 405), New Size(1, 1)}, {New Point(603, 405), New Size(-2, -1)},
            {New Point(641, 399), New Size(0, -6)}, {New Point(666, 399), New Size(0, -7)},
            {New Point(684, 399), New Size(0, -11)}, {New Point(573, 381), New Size(-4, -5)},
            {New Point(477, 374), New Size(-5, 3)},
            {New Point(430, 375), New Size(-6, 7)}, {New Point(590, 375), New Size(-6, -6)},
            {New Point(496, 373), New Size(-2, 2)}, {New Point(495, 506), New Size(1, -1)},
            {New Point(474, 438), New Size(1, 0)}, {New Point(473, 376), New Size(-1, 2)},
            {New Point(546, 449), New Size(0, -1)}, {New Point(548, 376), New Size(-2, 0)},
            {New Point(650, 540), New Size(7, -4)}, {New Point(538, 535), New Size(7, -1)},
            {New Point(458, 540), New Size(2, 0)}, {New Point(535, 405), New Size(0, -1)},
            {New Point(491, 405), New Size(0, 1)}, {New Point(512, 388), New Size(-2, 0)},
            {New Point(512, 420), New Size(2, 0)}}
        Dim current = origin
        Dim covered As New Rectangle(510, 0, 514, 520)
        Dim clickedPanel = False
        For i = 1 To 24
            Dim click = other.Choose(current, target, Function(p) covered.Contains(p))
            If Not click.HasValue OrElse RespawnPlan.Distance(current, target) <= 1.5 Then Exit For
            clickedPanel = clickedPanel OrElse covered.Contains(click.Value)
            other.Sent(click.Value)
            Dim previous = current
            current += measured(click.Value)
            other.Observe(previous, current)
        Next
        check(Not clickedPanel AndAlso RespawnPlan.Distance(current, target) <= 1.5,
              "A rotated camera reaches the waypoint from observed movements without clicking the open map")
        check(MapGroundSteering.PassedWaypoint(origin, New Point(106, 100), New Point(103, 101), 1.5) AndAlso
              Not MapGroundSteering.PassedWaypoint(origin, New Point(106, 100), New Point(103, 104), 1.5),
              "A short measured step can cross an intermediate breadcrumb while preserving a real corner")
        Dim gateStart As New Point(225, 817), gateEnd As New Point(214, 817), gate As New Point(216, 817)
        check(MapGroundSteering.PassedWaypoint(gateStart, gateEnd, gate, 1.5) AndAlso
              Not MapGroundSteering.PassedWaypoint(gateStart, gateEnd, New Point(216, 820), 1.5) AndAlso
              Not MapGroundSteering.PassedWaypoint(gateEnd, New Point(210, 817), gate, 1.5) AndAlso
              Not MapGroundSteering.PassedWaypoint(gateStart, New Point(199, 817), gate, 1.5),
              "An eleven-unit ground step crosses its intermediate waypoint, while missed corners, backtrack targets behind the step and unexpected jumps do not")
        check(MapGroundSteering.PassedWaypoint(gateStart, New Point(200, 817), gate, 1.5),
              "A ground step of exactly 25 units can cross an intermediate waypoint")
        Dim wideLeft As New Point(430, 375), wideRight As New Point(590, 375)
        Dim before As New Point(220,819), after As New Point(209,819), roadStart As New Point(240,818), roadPoint As New Point(216,817)
        check(MapGroundSteering.PassedRoutePoint(before, after, roadStart, roadPoint, New Point(202,816), 1.5) AndAlso
              Not MapGroundSteering.PassedRoutePoint(before, after, roadStart, roadPoint, New Point(216,826), 1.5) AndAlso
              Not MapGroundSteering.PassedRoutePoint(after, before, roadStart, roadPoint, New Point(202,816), 1.5),
              "A two-unit crossing can advance a straight Jina leg while sharp corners and backwards crossings still require the original radius")
        Dim gateSteering As New MapGroundSteering(), gatePosition As New Point(213, 812)
        gateSteering.StartLeg(New Point(240, 817), gate)
        Dim correction = gateSteering.Choose(gatePosition, gate, Function(p) p <> wideLeft)
        Dim opposite = New MapGroundSteering().Choose(gatePosition, New Point(207, 818), Function(p) p <> wideRight)
        check(correction.HasValue AndAlso correction.Value = wideLeft AndAlso opposite.HasValue AndAlso opposite.Value = wideRight,
              "The wider upper-left and upper-right ground clicks give the gate approach a correction when nearby ground is obstructed")
        CheckNarrowRoad(check)
    End Sub

    Private Sub CheckFarmRetryBudget(check As Action(Of Boolean, String))
        Dim start As New Point(337, 824), target As New Point(319, 819)
        Dim farm As New MapGroundSteering(farmRoute:=True)
        Dim clicks As New List(Of Point)
        For attempt = 1 To 11
            Dim aim = farm.Choose(start, target, Nothing)
            If Not aim.HasValue Then Exit For
            clicks.Add(aim.Value)
            farm.Sent(aim.Value)
            farm.Observe(start, start)
        Next
        check(clicks.Count = 10 AndAlso clicks.Distinct().Count() = 10 AndAlso clicks.All(Function(p) FarmGround.Clear(p)) AndAlso
              farm.FarmAttemptsExhausted AndAlso farm.StepStatus(Nothing).Contains("10 ground clicks"),
              "A stationary Jina return tries ten distinct exposed farm pixels before reporting ten failed clicks")

        Dim west = FarmGround.DoubleOffset(New Point(603, 405)), alternate = FarmGround.DoubleOffset(New Point(641, 399))
        Dim onlyTwo As Func(Of Point, Boolean) = Function(p) p <> west AndAlso p <> alternate
        farm = New MapGroundSteering(farmRoute:=True)
        clicks.Clear()
        For attempt = 1 To 11
            Dim aim = farm.Choose(start, target, onlyTwo)
            If Not aim.HasValue Then Exit For
            clicks.Add(aim.Value)
            If attempt = 3 Then
                Dim covered = farm.Choose(start, target, Function(p) True)
                check(Not covered.HasValue AndAlso farm.StepStatus(Nothing).Contains("covers all") AndAlso
                      farm.Choose(start, target, Function(p) p <> clicks(1)).Equals(clicks(1)),
                      "A newly covered direction is skipped and a fully covered view sends no retry")
                For frame = 1 To 12
                    farm.Choose(start, target, onlyTwo)
                    farm.PreferredForLeg(start, target, onlyTwo)
                    farm.Observe(start, start)
                Next
                farm.GroundExposed()
            End If
            farm.Sent(aim.Value)
            farm.Observe(start, start)
        Next
        check(clicks.Count = 10 AndAlso clicks.Distinct().Count() = 2 AndAlso
              clicks.All(Function(p) Not onlyTwo(p)) AndAlso clicks.Skip(2).SequenceEqual(clicks.Take(8)) AndAlso
              farm.FarmAttemptsExhausted,
              "Two visible directions alternate for ten actual failed clicks despite extra frames, map movement and planning")
        check(Not farm.NextWestProbe(start, target, knownMapCamera:=True).HasValue AndAlso
              Not farm.RoadTakeoff(start, target, west, onlyTwo).HasValue AndAlso
              Not farm.CorrectionBehindMap(start, target, Function(p) True).HasValue,
              "A west probe or map correction cannot bypass the exhausted click budget")

        farm = New MapGroundSteering(farmRoute:=True)
        farm.StartLeg(start, target)
        Dim trial = farm.NextWestProbe(start, target, knownMapCamera:=True).Value
        farm.Sent(trial)
        farm.Observe(start, start)
        For attempt = 2 To 9
            Dim aim = farm.Choose(start, target, onlyTwo)
            If Not aim.HasValue Then Exit For
            farm.Sent(aim.Value)
            farm.Observe(start, start)
        Next
        Dim tenth = farm.Choose(start, target, onlyTwo)
        check(tenth.HasValue AndAlso farm.StepStatus(tenth).Contains("retry 9"),
              "An opening west probe counts even before normal steering estimates the first step")
        If Not tenth.HasValue Then Return
        farm.Sent(tenth.Value)
        Dim advanced As New Point(333, 823)
        farm.Observe(start, advanced)
        Dim nextAim = farm.Choose(advanced, target, onlyTwo)
        check(nextAim.HasValue AndAlso Not farm.FarmAttemptsExhausted AndAlso Not farm.StepStatus(nextAim).Contains("retry"),
              "Confirmed movement toward the waypoint on the tenth click resets the farm retry budget")
    End Sub

    Private Sub CheckNarrowRoad(check As Action(Of Boolean, String))
        Dim spawn As New Point(335, 821), farm As New Point(311, 820)
        Dim ground As New Dictionary(Of Point, Size) From {
            {New Point(420, 405), New Size(5, 0)}, {New Point(603, 405), Size.Empty},
            {New Point(641, 399), New Size(-6, 0)}, {New Point(666, 399), New Size(-7, 0)},
            {New Point(684, 399), New Size(-11, 0)}, {New Point(573, 381), New Size(-5, 4)},
            {New Point(477, 374), New Size(3, 5)}, {New Point(650, 540), New Size(-4, -7)},
            {New Point(538, 535), New Size(-1, -7)}, {New Point(535, 405), Size.Empty},
            {New Point(546, 449), New Size(-1, 0)}}
        Dim steering As New MapGroundSteering(), current As New Point(335, 819)
        Dim farRight = False, hitWall = False
        For i = 1 To 24
            steering.StartLeg(spawn, farm)
            Dim key = steering.Choose(current, farm, Function(p) Not ground.ContainsKey(p))
            If Not key.HasValue OrElse RespawnPlan.Distance(current, farm) <= 1.5 Then Exit For
            steering.Sent(key.Value)
            Dim previous = current, proposed = current + ground(key.Value)
            Dim roadY = spawn.Y + CDbl(proposed.X - spawn.X) * (farm.Y - spawn.Y) / (farm.X - spawn.X)
            If Math.Abs(roadY - proposed.Y) >= 4 Then
                hitWall = True
            Else
                current = proposed
            End If
            farRight = farRight OrElse key.Value = New Point(684, 399)
            steering.Observe(previous, current)
        Next
        check(farRight AndAlso Not hitWall AndAlso RespawnPlan.Distance(current, farm) <= 1.5,
              "On a narrow Jina road the bot uses level ground beyond the character to reach the western waypoint without walking into the wall")

        Dim recover As New MapGroundSteering(), start As New Point(100, 100), goal As New Point(80, 100)
        Dim west As New Point(603, 405), east As New Point(420, 405)
        recover.StartLeg(start, goal)
        Dim outward = recover.Choose(start, goal, Function(p) p <> west AndAlso p <> east)
        recover.Sent(outward.Value)
        Dim offRoad = start + New Size(-3, -4)
        recover.Observe(start, offRoad)
        Dim homeward = recover.Choose(offRoad, goal, Function(p) p <> west AndAlso p <> east)
        check(homeward.HasValue AndAlso homeward.Value = east,
              "After a camera probe leaves the road, the bot can retrace a visited point even when it lies farther from the waypoint")

        recover = New MapGroundSteering()
        recover.StartLeg(start, goal)
        Dim forwardRight As New Point(573, 381)
        Dim rejoin = recover.Choose(New Point(92, 95), goal, Function(p) p <> west AndAlso p <> forwardRight)
        check(rejoin.HasValue AndAlso rejoin.Value = forwardRight,
              "An off-center respawn uses the recorded road to choose a correction before continuing west")

        Dim diagonals As New Dictionary(Of Point, Size) From {{forwardRight, New Size(-3, 3)}, {New Point(650, 540), New Size(-4, -3)}}
        recover = New MapGroundSteering()
        recover.StartLeg(start, goal)
        For Each pair In diagonals
            recover.Sent(pair.Key)
            recover.Observe(start, start + pair.Value)
        Next
        current = start
        goal = New Point(86, 100)
        recover.StartLeg(start, goal)
        For stepNumber = 1 To 4
            Dim key = recover.Choose(current, goal, Function(p) Not diagonals.ContainsKey(p))
            If Not key.HasValue Then Exit For
            Dim previous = current
            current += diagonals(key.Value)
            If Math.Abs(current.Y - start.Y) > 3 Then Exit For
            recover.Sent(key.Value)
            recover.Observe(previous, current)
        Next
        check(current = goal, "Two available measured diagonals alternate within the corridor when each first step costs more than standing still")

        Dim correction As New MapGroundSteering(), roadOrigin As New Point(264,818), ahead As New Point(240,818)
        Dim low As New Point(258,815), high As New Point(261,821), rejoined As New Point(255,817)
        Dim crossClick As New Point(477,374), backClick As New Point(590,375)
        correction.StartLeg(roadOrigin, ahead)
        correction.Sent(crossClick)
        correction.Observe(low, high)
        correction.Sent(backClick)
        correction.Observe(high, rejoined)
        Dim onlyPair As Func(Of Point, Boolean) = Function(p) p <> crossClick AndAlso p <> backClick
        Dim across = correction.Choose(low, ahead, onlyPair)
        check(across.Equals(crossClick) AndAlso correction.Choose(high, ahead, onlyPair).Equals(backClick),
              "Measured recovery from 258/815 can cross the centerline to 261/821 and rejoin at 255/817")

        Dim normalCamera As New MapGroundSteering()
        normalCamera.StartLeg(start, goal)
        normalCamera.Sent(New Point(684,399))
        normalCamera.Observe(start, start + New Size(-11,0))
        normalCamera.Sent(New Point(603,405))
        normalCamera.Observe(start, start + New Size(1,0))
        Dim north As New Point(548,376), south As New Point(458,540)
        check(normalCamera.PreferredForLeg(start, start + New Size(0,8), Function(p) p <> north AndAlso p <> south).Equals(north),
              "A one-unit opposite slide against a wall cannot rotate all of the character's unmeasured ground directions")

        Dim groundAfterCrossing As New MapGroundSteering(), resumeAt As New Point(253,820)
        groundAfterCrossing.StartLeg(roadOrigin, ahead)
        Dim mainWest As New Point(684,399), openGround As Func(Of Point, Boolean) = Function(p) p.X <= 513
        check(groundAfterCrossing.RoadTakeoff(resumeAt, ahead, mainWest, openGround).Equals(mainWest),
              "A cold return to the main side of the road tests the original west direction")
        groundAfterCrossing.Sent(north)
        groundAfterCrossing.Observe(New Point(263,817), New Point(261,817))
        check(groundAfterCrossing.RoadTakeoff(resumeAt, ahead, mainWest, openGround).Equals(north),
              "An observed level 548/376 west step takes priority over a fresh estimate after the map returns")
        Dim coldCamera As New MapGroundSteering(), nearRoad As New Point(272,819)
        coldCamera.StartLeg(New Point(288,818), roadOrigin)
        Dim probe As New Point(590,298)
        check(coldCamera.NeedsLevelWestProbe(nearRoad, roadOrigin) AndAlso coldCamera.NextWestProbe(nearRoad, roadOrigin, True).Equals(probe) AndAlso
              Not coldCamera.NextWestProbe(nearRoad, roadOrigin).HasValue, "A cold westbound Jina route within one road unit can test the fitted 590/298 pixel once")
        coldCamera.Sent(probe)
        coldCamera.Observe(nearRoad, nearRoad + New Size(-4,0))
        check(Not coldCamera.NeedsLevelWestProbe(nearRoad, roadOrigin) AndAlso coldCamera.Choose(nearRoad, roadOrigin, Function(p) p <> probe).Equals(probe),
              "Only settled westward movement promotes the probe to normal measured steering")
        coldCamera = New MapGroundSteering()
        coldCamera.StartLeg(New Point(288,818), roadOrigin)
        Dim shortProbe As New Point(561,341)
        coldCamera.Sent(shortProbe)
        coldCamera.Observe(nearRoad, New Point(267,819))
        coldCamera.Sent(shortProbe)
        coldCamera.Observe(New Point(267,819), New Point(262,819))
        coldCamera.StartLeg(roadOrigin, ahead)
        check(coldCamera.Choose(New Point(262,819), ahead, Function(p) p.X <= 513).Equals(shortProbe),
              "The measured 561/341 level west ray stays preferred to unmeasured long clicks on the next Jina waypoint")
        check(coldCamera.CalibratedWestTakeoff(New Point(259,819), ahead).Equals(shortProbe),
              "A centerline crossing can return to the verified 561/341 pixel even when the original 684/399 pixel failed")
    End Sub
End Module
