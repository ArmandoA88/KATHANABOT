Imports System.Drawing
Imports TantraBot

Friend Module ShambalaSteeringChecks
    Private Const ShambalaCharacter As String = "xCOSMICGAROUx"
    Private ReadOnly Panel As New Rectangle(510, 0, 514, 520)
    Private ReadOnly Hud As New Rectangle(419, 638, 170, 76)
    Private ReadOnly Notices As Rectangle() = {New Rectangle(0, 0, 330, 466)}

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim path = ShambalaRoute.Create(), points = ShambalaRoute.Waypoints()
        Dim road = FarmRoadSteering.ForRoute(ShambalaCharacter, ShambalaRoute.MapName, path)
        check(road IsNot Nothing AndAlso points.Count = 19, "Shambala accepts the two recorded walks")
        If road Is Nothing Then Return
        Dim another = FarmRoadSteering.ForRoute("xBLASTx", ShambalaRoute.MapName, path)
        check(another IsNot Nothing AndAlso another.Owner = "xBLASTx" AndAlso road.Owner = ShambalaCharacter AndAlso
              path.RoadOwner = "*", "The shared Shambala road binds each walk to its own character")
        check(FarmRoadSteering.ForRoute(ShambalaCharacter, RespawnPlan.JinaMap, path) Is Nothing,
              "Shambala steering requires the matching map")
        road.SetLeg(ShambalaRoute.Entry, ShambalaRoute.Landing)
        check(Not road.Choose(ShambalaRoute.Entry, Panel, canExpose:=True).HasValue AndAlso
              Not road.NearRoute(ShambalaRoute.Landing), "The teleport never authorizes a walking step")
        road.SetLeg(points(0), points(2))
        check(Not road.Choose(points(0), Panel, canExpose:=True).HasValue, "Cannot skip a Shambala checkpoint")
        Dim recovery = FarmRoadSteering.ForRoute(ShambalaCharacter, ShambalaRoute.MapName, path)
        recovery.SetLeg(points(1), points(2))
        Dim drift As New Point(110, 527)
        Dim firstStep = recovery.Choose(drift, Panel, canExpose:=True)
        recovery.Observe(drift, drift)
        Dim retry = recovery.Choose(drift, Panel, canExpose:=True)
        check(firstStep.HasValue AndAlso retry.HasValue AndAlso firstStep.Value <> retry.Value AndAlso
              recovery.StepStatus.Contains("retry 1") AndAlso Not recovery.Passed(drift, points(2)),
              "A nearby Shambala detour retries on the current walking leg without skipping its bend")
        recovery.SetLeg(ShambalaRoute.Entry, ShambalaRoute.Landing)
        check(Not recovery.Choose(ShambalaRoute.Entry, Panel, canExpose:=True).HasValue,
              "A pending recovery never turns the portal into a walking step")
        CheckBacktrack(check, road, points)

        Dim portal = points.IndexOf(ShambalaRoute.Entry)
        CheckDisplacedStarts(check, path, points, portal)
        CheckSectionStarts(check, path, points, portal)
        For Each first In {0, portal + 1}
            Dim last = If(first = 0, portal, points.Count - 1)
            Dim blocked = 0, chained = 0
            For Each scale In {0.75, 1.0, 1.3}
                For degrees = 0 To 355 Step 5
                    For Each obstacle In {False, True}
                        Dim failure = SimulateWalk(path, points, first, last, degrees * Math.PI / 180, scale, obstacle, blocked, chained)
                        If failure <> "" Then
                            check(False, $"Shambala from {points(first)}, {degrees} degrees, scale {scale}, obstacle {obstacle}: {failure}")
                            Return
                        End If
                    Next
                Next
            Next
            check(blocked > 0 AndAlso chained > 0, $"Shambala reaches {points(last)} exactly after detours and moving steps")
        Next
    End Sub

    Private Sub CheckSectionStarts(check As Action(Of Boolean, String), path As ReturnMap, points As List(Of Point), portal As Integer)
        ' Both circles include the cardinal edges and the 12/16 diagonals.
        Dim offsets = {New Size(6, -8), New Size(-9, 12), New Size(20, 0), New Size(-20, 0),
                       New Size(0, 20), New Size(0, -20), New Size(12, 16), New Size(-12, 16),
                       New Size(12, -16), New Size(-12, -16)}
        Dim town = FarmRoadSteering.ForRoute(ShambalaCharacter, ShambalaRoute.MapName, path)
        town.SetLeg(ShambalaRoute.Spawn, points(1))
        For Each first In {0, portal + 1}
            Dim last = If(first = 0, portal, points.Count - 1)
            Dim blocked = 0, chained = 0
            For Each offset In offsets
                Dim start = points(first) + offset
                If town.InTownApproach(start) <> (first = 0) OrElse
                    (first <> 0 AndAlso town.Choose(start, Panel, canExpose:=True).HasValue) Then
                    check(False, $"Shambala selected the wrong walking section at {start}")
                    Return
                End If
                For Each scale In {0.75, 1.0, 1.3}
                    For degrees = 0 To 330 Step 30
                        Dim failure = SimulateWalk(path, points, first, last, degrees * Math.PI / 180, scale, False, blocked, chained, start)
                        If failure <> "" Then
                            check(False, $"Shambala from {start} near {points(first)}, {degrees} degrees, scale {scale}: {failure}")
                            Return
                        End If
                    Next
                Next
            Next
            check(True, $"Shambala measures the camera up to 20 units from {points(first)} and walks to {points(last)}")
        Next
    End Sub

    Private Sub CheckDisplacedStarts(check As Action(Of Boolean, String), path As ReturnMap, points As List(Of Point), portal As Integer)
        Dim blocked = 0, chained = 0
        For Each start In {New Point(129, 512), New Point(134, 512), New Point(122, 500), New Point(122, 524), New Point(114, 519),
                           New Point(137, 512), New Point(122, 497), New Point(122, 527), New Point(107, 512)}
            For Each scale In {0.75, 1.0, 1.3}
                For degrees = 0 To 345 Step 15
                    Dim failure = SimulateWalk(path, points, 0, portal, degrees * Math.PI / 180, scale, True, blocked, chained, start)
                    If failure <> "" Then
                        check(False, $"Shambala respawn at {start}, {degrees} degrees, scale {scale}: {failure}")
                        Return
                    End If
                Next
            Next
        Next
        check(blocked > 0, "Displaced Shambala respawns recover from blocked probes, pass the NPC at 119/512 and reach 78/513")

        ' A wall crossing the road cannot be bypassed with a single four-tile sidestep.
        blocked = 0
        For Each wallX In {115, 119, 122, 125}
            For Each scale In {0.75, 1.0, 1.3}
                For degrees = 0 To 350 Step 10
                    Dim failure = SimulateWalk(path, points, 0, portal, degrees * Math.PI / 180, scale, True, blocked, chained,
                                               New Point(129, 512), wallX)
                    If failure <> "" Then
                        check(False, $"Shambala wall at X={wallX}, {degrees} degrees, scale {scale}: {failure}")
                        Return
                    End If
                Next
            Next
        Next
        check(blocked > 0, "Shambala stays beside a wide town wall until it can rejoin the route to Ciudad Anu")
    End Sub

    Private Function CrossesWall(a As Point, b As Point, x As Integer) As Boolean
        If x < Math.Min(a.X, b.X) OrElse x > Math.Max(a.X, b.X) Then Return False
        If a.X = b.X Then Return Math.Max(a.Y, b.Y) >= 505 AndAlso Math.Min(a.Y, b.Y) <= 519
        Dim y = a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X)
        Return Math.Abs(y - 512) <= 7
    End Function

    Private Sub CheckBacktrack(check As Action(Of Boolean, String), road As FarmRoadSteering, points As List(Of Point))
        Dim origin = points(1), target = points(2), angle = Math.PI / 4
        road.SetLeg(origin, target)
        Dim probe = road.Choose(origin, Panel, canExpose:=True)
        If Not probe.HasValue Then
            check(False, "Missing camera probe at the second Shambala leg")
            Return
        End If
        Dim stuck = JinaCameraChecks.Landing(origin, probe.Value, angle)
        road.Observe(origin, stuck)
        ' Only retreating can free a character wedged between two obstacles.
        Dim current = stuck, retreated = False
        For i = 1 To 15
            road.SetLeg(origin, target)
            Dim aim = road.Choose(current, Panel, canExpose:=True)
            If Not aim.HasValue Then Continue For
            Dim p = JinaCameraChecks.Landing(current, aim.Value, angle)
            If p.X > stuck.X Then retreated = True
            If Not retreated Then p = stuck
            road.Observe(current, p)
            current = p
            If current = target Then Exit For
        Next
        check(retreated AndAlso current = target, "Shambala backs up and rejoins the same leg after repeated blocked clicks")
    End Sub

    Private Function SimulateWalk(path As ReturnMap, points As List(Of Point), first As Integer, last As Integer,
                                  angle As Double, scale As Double, obstructed As Boolean,
                                  ByRef blocked As Integer, ByRef chained As Integer, Optional start As Point? = Nothing,
                                  Optional wallX As Integer? = Nothing) As String
        Dim road = FarmRoadSteering.ForRoute(ShambalaCharacter, ShambalaRoute.MapName, path)
        ' Measure from the actual position while retaining this section's first recorded leg.
        Dim current = start.GetValueOrDefault(points(first)), index = first + 1
        Dim displacedTown = first = 0 AndAlso start.HasValue
        Dim npc = If(first = 0, New Point(110, 512), New Point(163, 353))
        If displacedTown Then npc = New Point(119, 512)
        Dim probes As New HashSet(Of Point)
        For attempt = 1 To 65
            Dim target = points(index)
            road.SetLeg(points(index - 1), target)
            Dim aim = road.Choose(current, Panel, Hud, Notices, canExpose:=True)
            If Not aim.HasValue OrElse Hud.Contains(aim.Value) OrElse Notices(0).Contains(aim.Value) Then
                Return $"no safe step from {current} to {target}"
            End If
            Dim destination = JinaCameraChecks.Landing(current, aim.Value, angle, scale)
            If attempt = 1 AndAlso start.HasValue AndAlso Not obstructed AndAlso
                (destination = current OrElse Not road.NearRoute(destination)) Then
                Return $"first camera probe from {current} cannot be measured at {destination}"
            End If
            Dim moving = False
            If wallX.HasValue AndAlso CrossesWall(current, destination, wallX.Value) Then
                destination = current
                blocked += 1
            ElseIf obstructed AndAlso displacedTown AndAlso Not wallX.HasValue AndAlso attempt <= 3 Then
                ' No displacement is available to calibrate the camera until a new bearing works.
                If Not probes.Add(aim.Value) Then Return $"repeated a blocked opening click at {current}"
                destination = current
            ElseIf obstructed AndAlso Not wallX.HasValue AndAlso (RespawnPlan.Distance(destination, npc) <= 1.5 OrElse
                MapGroundSteering.PassedWaypoint(current, destination, npc, 1.5)) Then
                destination = current
                blocked += 1
            Else
                Dim partialStep As New Point(destination.X - Math.Sign(destination.X - current.X),
                                             destination.Y - Math.Sign(destination.Y - current.Y))
                If road.CanContinueMoving(current, partialStep, 850) Then
                    If index = last OrElse attempt = 1 Then Return "continued through calibration or the final approach"
                    moving = True
                    chained += 1
                    destination = partialStep
                End If
            End If
            road.Observe(current, destination, moving)
            current = destination
            If index = last Then
                If road.Passed(current, target) Then Return "skipped the end of a walk"
                If current = target Then Return If(road.Choose(current, Panel, canExpose:=True).HasValue, "walked past the goal", "")
            ElseIf RespawnPlan.Distance(current, target) <= 1.5 OrElse road.Passed(current, target) Then
                If RespawnPlan.Distance(current, target) > 3 Then Return $"missed the bend at {target}"
                index += 1
            End If
        Next
        Return $"stalled at {current} on the way to {points(index)}"
    End Function
End Module
