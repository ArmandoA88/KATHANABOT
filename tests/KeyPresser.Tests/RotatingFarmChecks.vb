Imports System.Drawing
Imports TantraBot

Friend Module RotatingFarmChecks
    Private ReadOnly Spawn As New Point(336, 818)
    Private ReadOnly Farm As New Point(498, 818)

    Friend Sub Run(check As Action(Of Boolean, String))
        ProbeChecks(check)
        LiveStepChecks(check)
        CloseJinaSpawn(check)
        StalledReturnChecks(check)
        Dim road = {Spawn, New Point(360, 818), New Point(384, 818), New Point(408, 818),
                    New Point(432, 818), New Point(456, 818), New Point(480, 818), Farm}
        Dim bends = {Spawn, New Point(356, 818), New Point(356, 824), New Point(367, 824),
                     New Point(367, 815), New Point(387, 815)}
        Sweep(check, "Long straight return", {Spawn, Farm}, False, 32)
        Sweep(check, "Saved straight waypoints", road, False, 35)
        Sweep(check, "Camera rotated 125 degrees during the walk", road, True, 42)
        Sweep(check, "Tight 90 degree bends", bends, False, 32)
        Dim before = New Point(352, 818), after = New Point(359, 818)
        check(Not FarmCameraGuide.Passed(before, after, Spawn, bends(1), bends(2)) AndAlso
              Not FarmCameraGuide.Passed(before, after, Spawn, bends(1), Spawn) AndAlso
              Not FarmCameraGuide.Passed(before, after, Spawn, bends(1), Farm),
              "A straight-line shortcut cannot skip a turn, reversal or manual gap")
    End Sub

    Private Sub CloseJinaSpawn(check As Action(Of Boolean, String))
        ' Game 2's Jina return started at 335/821. A left click moved it
        ' southwest, and three longer clicks in that direction led to a wall.
        Dim guide As New FarmCameraGuide()
        Dim start As New Point(335, 821), first As New Point(334, 822), nextMarker As New Point(360, 818)
        Dim panel As New Rectangle(510, 0, 514, 520)
        guide.StartLeg(Nothing, Spawn)
        Dim initial = guide.Choose(start, Spawn, nextMarker, Function(p) panel.Contains(p)).Value
        guide.Observe(start, first, initial)
        check(initial = New Point(412, 408) AndAlso guide.HasBearing AndAlso Not guide.Angle.HasValue AndAlso
              Not guide.Predict(first, initial).HasValue, "The 335/821 to 334/822 drift guides a probe without certifying the camera")
        Dim correction = guide.Choose(first, Spawn, nextMarker, Nothing).Value
        Dim landing = JinaCameraChecks.Landing(first, correction, 153 * Math.PI / 180, 0.19)
        check(FarmGround.Clear(correction) AndAlso panel.Contains(correction) AndAlso
              landing.X > first.X AndAlso landing.Y < first.Y AndAlso RespawnPlan.Distance(landing, Spawn) < RespawnPlan.Distance(start, Spawn),
              $"Game 2 requests the covered side and turns back toward 336/818 on click two ({correction} to {landing})")
        guide.Observe(first, landing, correction)
        check(guide.Angle.HasValue AndAlso guide.Scale > 0.15 AndAlso guide.Scale < 0.23,
              "Two matching small moves calibrate a close view below the normal single-step threshold")

        guide.ResetView()
        guide.Observe(start, first, initial)
        guide.Observe(first, New Point(333, 824), New Point(284, 421))
        check(guide.Angle.HasValue AndAlso guide.Choose(New Point(333, 824), Spawn, nextMarker, Nothing).Value.X > 512,
              "The actual first two settled movements also agree on the way back to the Jina road")
        guide.ResetView()
        Dim wall As New Point(328, 830)
        For attempt = 1 To 2
            Dim stuck = guide.Choose(wall, Spawn, nextMarker, Function(p) panel.Contains(p)).Value
            guide.Observe(wall, wall, stuck)
        Next
        Dim escape = guide.Choose(wall, Spawn, nextMarker, Nothing).Value
        check(guide.TryOppositeSide AndAlso Not guide.HasBearing AndAlso panel.Contains(escape) AndAlso
              FarmGround.Clear(escape) AndAlso RespawnPlan.Distance(JinaCameraChecks.Landing(wall, escape, 153 * Math.PI / 180, 0.19), Spawn) <
              RespawnPlan.Distance(wall, Spawn), "At 328/830 two blocked left clicks request a probe on the other side of the map")
        guide.ResetView()
        check(Not guide.TryOppositeSide AndAlso Not guide.HasBearing, "A new camera view discards both the probe and the blocked side")
    End Sub

    Private Sub StalledReturnChecks(check As Action(Of Boolean, String))
        Dim points = {Spawn, New Point(360, 818), New Point(381, 818), New Point(403, 818),
                      New Point(428, 818), New Point(451, 818), New Point(474, 818), Farm}
        Dim previous As New Point(377, 815), current As New Point(382, 816)
        check(FarmCameraGuide.CrossedCount(previous, current, Nothing, points) = 3 AndAlso
              FarmCameraGuide.ForwardRejoin(current, Nothing, points).Equals(New Point(390, 818)),
              "Game 3 rejoins at 382/816 and retires stale 336, 360 and 381 on the same straight road")
        check(FarmCameraGuide.CrossedCount(current, current, Nothing, points) = 0 AndAlso
              FarmCameraGuide.CrossedCount(Spawn, current, Nothing, points) = 0 AndAlso
              FarmCameraGuide.CrossedCount(New Point(386, 816), current, Nothing, points) = 0 AndAlso
              FarmCameraGuide.CrossedCount(previous, New Point(382, 810), Nothing, points) = 0,
              "Stationary readings, impossible jumps, reversals and wide misses cannot consume the queue")
        check(FarmCameraGuide.CrossedCount(previous, current, Nothing, {Spawn, points(1), New Point(360, 810), points(2), points(3)}) = 0 AndAlso
              FarmCameraGuide.CrossedCount(previous, current, Nothing, {Spawn, points(2), points(3)}) = 0 AndAlso
              FarmCameraGuide.CrossedCount(previous, current, Nothing, {Spawn, points(1), Spawn, points(1), points(2), points(3)}) = 0,
              "A long rejoin never jumps a corner, gap or reversal to reach a later matching segment")

        Dim guide As New FarmCameraGuide()
        guide.StartLeg(points(3), points(4))
        guide.Observe(points(3), New Point(409, 818), FarmProjection.Ground(-6, 0, -Math.PI / 4, 0.4))
        Dim here As New Point(409, 818)
        Dim click = guide.Choose(here, points(4), points(5), Nothing).Value
        guide.Observe(here, here, click)
        Dim retry = guide.Choose(here, points(4), points(5), Nothing).Value
        Dim landing = guide.Predict(here, retry).Value
        check(click <> retry AndAlso landing.X > here.X AndAlso landing.Y = here.Y AndAlso
              FarmCameraGuide.SimilarBearing(click, retry) AndAlso Not FarmCameraGuide.SimilarBearing(click, Nothing) AndAlso
              Not FarmCameraGuide.SimilarBearing(click, FarmProjection.Ground(0, 5, -Math.PI / 4, 1)),
              "Game 7 retries an ignored click on nearby ground without zigzagging or accepting a sideways map dodge")
        Dim fence As New Point(426, 811)
        guide.Observe(here, landing, retry)
        Dim aim = guide.Choose(fence, points(4), points(5), Nothing).Value
        Dim stepToRoad = guide.Predict(fence, aim).Value
        check(stepToRoad.Y >= 815 AndAlso stepToRoad.X >= fence.X AndAlso stepToRoad.X <= 430,
              "Game 4 corrects its seven-unit drift toward 428/818 before another long eastbound click")
        Dim before = guide.Angle, scale = guide.Scale
        Dim deflected As New Point(431, 811), approach As New Point(421, 820)
        Dim east = FarmProjection.Ground(-6, 0, before.Value, scale)
        guide.Observe(approach, deflected, east)
        check(guide.Angle.Equals(before) AndAlso guide.Scale = scale,
              "A single deflection of 42 degrees cannot more than double the measured zoom")
        guide.Observe(deflected, New Point(441, 802), east)
        check(guide.Scale > scale * 2, "Two consistent movements can still confirm a genuine scale change")
    End Sub

    Private Sub LiveStepChecks(check As Action(Of Boolean, String))
        Dim guide As New FarmCameraGuide()
        Dim start As New Point(335, 821), first As New Point(337, 821), second As New Point(340, 821)
        Dim target As New Point(360, 818), following As New Point(381, 818)
        guide.StartLeg(Nothing, Spawn)
        guide.Observe(start, first, New Point(412, 408))
        check(Not guide.Angle.HasValue, "Game 1's first two-unit step alone cannot establish a heading")
        guide.Observe(first, second, New Point(355, 414))
        Dim direct = guide.Choose(second, Spawn, target, Nothing)
        check(guide.Angle.HasValue AndAlso guide.Scale > 0.33 AndAlso guide.Scale < 0.41 AndAlso
              direct.HasValue AndAlso guide.Predict(second, direct.Value).Value.X > second.X,
              "Two short matching Game 1 movements calibrate the closer camera and keep moving east")
        guide.StartLeg(Spawn, target)
        Dim heading = guide.Angle
        For i = 1 To 6
            guide.Observe(first, second, New Point(355, 414))
        Next
        Dim nextClick = guide.Choose(second, target, following, Nothing).Value
        check(guide.Angle.Equals(heading) AndAlso guide.Predict(second, nextClick).Value.X > second.X AndAlso
              guide.Predict(second, nextClick).Value.Y <= second.Y, "Small forward steps never trigger an angle sweep")
        guide.Observe(second, New Point(336, 821), nextClick)
        check(guide.Angle.Equals(heading), "One deflected step cannot reverse a measured camera")
        Dim rotated As New Point(340, 818)
        guide.Observe(second, rotated, New Point(355, 414))
        check(guide.Angle.Equals(heading), "One short sideways step leaves the live heading intact")
        guide.Observe(rotated, New Point(340, 815), New Point(355, 414))
        check(Math.Abs(guide.Angle.Value) < 0.05, "Consecutive matching three-unit steps can confirm a real camera rotation")
        check(FarmCameraGuide.Passed(New Point(449, 815), New Point(455, 813), New Point(428, 818),
                                     New Point(451, 818), New Point(474, 818)),
              "Game 6 passes 451/818 while five units to the side and keeps the next waypoint")
        Dim beyond As New Point(403, 818)
        check(FarmCameraGuide.Passed(New Point(378, 810), New Point(385, 812), Spawn, target, following, beyond) AndAlso
              Not FarmCameraGuide.Passed(New Point(378, 810), New Point(385, 812), Spawn, target, following, New Point(381, 830)),
              "Passing a second straight leg can retire the stale target only when there is no intervening turn")
        Dim alongside As New Point(385, 809)
        check(Not FarmCameraGuide.Passed(New Point(378, 810), alongside, Spawn, target, following, beyond) AndAlso
              FarmCameraGuide.ForwardRejoin(alongside, Spawn, target, following, beyond).Equals(New Point(393, 818)) AndAlso
              FarmCameraGuide.Passed(alongside, New Point(385, 813), Spawn, target, following, beyond),
              "A wide miss aims downstream, then confirms the crossing when the player moves back alongside the road")
        check(Not FarmCameraGuide.ForwardRejoin(alongside, Spawn, target, New Point(360, 834), Nothing).HasValue AndAlso
              Not FarmCameraGuide.ForwardRejoin(alongside, Spawn, target, Farm, Nothing).HasValue,
              "A forward correction never aims through a corner or gap")
        Dim path As New ReturnMap With {.Route = {New Point(428, 818), New Point(437, 818), New Point(444, 818),
            New Point(448, 818), New Point(451, 818), New Point(474, 818)}.ToList()}
        Dim position As New Point(446, 833)
        check(FarmRouteJoin.Find(path, position).Anchor.X = 444 AndAlso FarmRouteJoin.Find(path, position, 1).Anchor.X = 448,
              "Game 4 at 446/833 keeps the closest spawn join but favors 448/818 over 444/818 when recovering")
    End Sub

    Private Sub ProbeChecks(check As Action(Of Boolean, String))
        Dim guide As New FarmCameraGuide()
        guide.StartLeg(Spawn, Farm)
        Dim probe = guide.Choose(Spawn, Farm, Nothing, Nothing).Value
        check(FarmGround.Clear(probe) AndAlso RespawnPlan.Distance(probe, FarmGround.Feet) < 150 AndAlso
              Not guide.Predict(Spawn, probe).HasValue AndAlso guide.Choose(Spawn, Farm, Nothing, Nothing).Value = probe,
              "Startup uses a short safe probe. A preview cannot calibrate the camera")
        check(Not guide.Choose(Spawn, Farm, Nothing, Function(p) True).HasValue,
              "A fully covered window gets no click")
        Dim panel As New Rectangle(probe.X - 45, probe.Y - 60, 90, 120)
        Dim exposed = guide.Choose(Spawn, Farm, Nothing, Function(p) panel.Contains(p))
        check(exposed.HasValue AndAlso Not panel.Contains(exposed.Value) AndAlso FarmGround.Clear(exposed.Value),
              "A covered startup bearing uses exposed ground")
        Dim blocked As New HashSet(Of Point)
        For n = 1 To 5
            Dim attempt = guide.Choose(Spawn, Farm, Nothing, Nothing).Value
            blocked.Add(attempt)
            guide.Observe(Spawn, Spawn, attempt)
        Next
        check(blocked.Count = 5 AndAlso Not guide.Angle.HasValue,
              "Blocked probes vary the click and leave the camera unmeasured")
        Dim shortClick = guide.Choose(Spawn, Farm, Nothing, Nothing).Value
        Dim slide As New Point(336, 820)
        guide.Observe(Spawn, slide, shortClick)
        Dim retry = guide.Choose(slide, Farm, Nothing, Nothing).Value
        check(Not guide.Angle.HasValue AndAlso FarmGround.Clear(retry) AndAlso
              RespawnPlan.Distance(retry, FarmGround.Feet) >= FarmGround.WideClearance,
              "A two-unit slide leads to a wider probe without training on the slide")
        Dim radians = 2.15
        Dim moved = JinaCameraChecks.Landing(slide, retry, radians, 0.75)
        guide.Observe(slide, moved, retry)
        Dim nextClick = guide.Choose(moved, Farm, Nothing, Nothing).Value
        Dim predicted = guide.Predict(moved, nextClick)
        check(predicted.HasValue AndAlso RespawnPlan.Distance(predicted.Value,
              JinaCameraChecks.Landing(moved, nextClick, radians, 0.75)) <= 2,
              "A settled longer step calibrates the direction and travel scale after a blockage")
        Dim oldAngle = guide.Angle
        guide.Observe(moved, New Point(moved.X + 1, moved.Y), nextClick)
        check(guide.Angle.Equals(oldAngle) AndAlso Not guide.Choose(moved, Farm, Nothing, Function(p) True).HasValue,
              "A short movement cannot rotate an established camera or override coverage")
        guide.ResetView()
        check(Not guide.Angle.HasValue AndAlso Not guide.Predict(moved, nextClick).HasValue,
              "A changed view discards the previous calibration")
    End Sub

    Private Sub Sweep(check As Action(Of Boolean, String), label As String, road As Point(), rotate As Boolean, limit As Integer)
        Dim longest = 0, worstOffset = 0, worstReverse = 0
        Dim straight = Not rotate AndAlso road.Last() = Farm
        For Each scale In {0.3, 0.36, 0.42, 0.75, 1.0, 1.25}
            For degrees = 0 To 360 Step 15
                Dim guide As New FarmCameraGuide()
                Dim current = road(0), leg = 1, clicks = 0
                Dim scenario = $"{label}, {degrees} degrees at {scale}x"
                ' At the closest zoom a heading toward chat may only have
                ' room for two units per click. Still require forward travel.
                While clicks < If(scale < 0.5, 3 * limit, limit) AndAlso leg < road.Length
                    Dim start = road(leg - 1), target = road(leg)
                    Dim following As Point? = Nothing
                    If leg < road.Length - 1 Then following = road(leg + 1)
                    guide.StartLeg(start, target)
                    Dim click = guide.Choose(current, target, following, Nothing)
                    If Not click.HasValue OrElse Not FarmGround.Clear(click.Value) Then
                        check(False, $"{scenario} has no safe aim at {current} toward {target}")
                        Return
                    End If
                    ' Use an independent client projection. The guide sees only
                    ' integer positions and never receives the simulation angle.
                    Dim radians = (degrees + If(rotate AndAlso clicks >= 7, 125, 0)) * Math.PI / 180
                    Dim previous = current
                    current = JinaCameraChecks.Landing(previous, click.Value, radians, scale)
                    guide.Observe(previous, current, click.Value)
                    clicks += 1
                    If straight AndAlso clicks >= 3 Then
                        worstOffset = Math.Max(worstOffset, Math.Abs(current.Y - Spawn.Y))
                        worstReverse = Math.Max(worstReverse, previous.X - current.X)
                    End If
                    If Not following.HasValue Then
                        If RespawnPlan.Distance(current, target) <= 7 Then leg += 1
                    ElseIf RespawnPlan.Distance(current, target) <= 1.5 OrElse
                        FarmCameraGuide.Passed(previous, current, start, target, following.Value) OrElse
                        MapGroundSteering.PassedRoutePoint(previous, current, start, target, following.Value, 1.5) Then
                        leg += 1
                    End If
                End While
                If leg < road.Length Then
                    check(False, $"{scenario} stalled at {current} toward {road(leg)} after {clicks} clicks")
                    Return
                End If
                guide.ConfirmArrival()
                longest = Math.Max(longest, clicks)
            Next
        Next
        Dim summary = $"{label} covered 0 through 360 degrees at six scales in at most {longest} clicks."
        If straight Then summary &= $" After two clicks the maximum drift was {worstOffset} units and maximum reverse travel was {worstReverse}."
        check(worstOffset <= 3 AndAlso worstReverse = 0, summary)
    End Sub
End Module
