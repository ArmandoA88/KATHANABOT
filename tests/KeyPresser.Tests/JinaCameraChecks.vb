Imports System.Drawing
Imports TantraBot

Friend Module JinaCameraChecks
    Private ReadOnly Farm As New Point(193, 819)
    Private ReadOnly Panel As New Rectangle(510, 0, 514, 520)

    Friend Sub Run(check As Action(Of Boolean, String))
        For Each angle In {0, 55}
            For Each start In {New Point(334, 820), New Point(325, 828)}
                Walk(check, start, angle, False)
            Next
            Walk(check, New Point(334, 820), angle, True)
        Next
        CheckWallRecovery(check)
        CheckOffRoadRecovery(check)
        CheckCloseViews(check, RespawnPlan.JinaMap, JinaRoute.Create())
        CheckCloseViews(check, RespawnPlan.BuiltInMap, MandaraRoute.Create())
        CheckCloseViews(check, ShambalaRoute.MapName, ShambalaRoute.Create())
        CheckCloseTurn(check)
    End Sub

    Private Sub CheckCloseTurn(check As Action(Of Boolean, String))
        Dim steering = NewSteering()
        Dim current As New Point(335, 821)
        For Each angle In {0.0, Math.PI / 2, Math.PI / 2}
            Dim click = steering.Choose(current, Panel, canExpose:=True)
            If Not click.HasValue Then Exit For
            Dim nextPoint = Landing(current, click.Value, angle, 0.42)
            steering.Observe(current, nextPoint)
            current = nextPoint
        Next
        check(Math.Abs(steering.LiveAngle.GetValueOrDefault() - Math.PI / 2) < 0.22 AndAlso
              Math.Abs(steering.LiveScale.GetValueOrDefault() - 0.42) < 0.08,
              "Two agreeing steps after a camera turn retain close zoom on an included road")
    End Sub

    Private Sub CheckCloseViews(check As Action(Of Boolean, String), name As String, path As ReturnMap)
        Dim points = path.WalkingWaypoints()
        For Each scale In {0.3, 0.36, 0.42, 0.5}
            For degrees = 0 To 345 Step 15
                Dim steering = FarmRoadSteering.ForRoute("ScoutOne", name, path)
                Dim current = points.First()
                steering.SetLeg(current, points(1))
                For stepNumber = 1 To 14
                    Dim click = steering.Choose(current, Panel, canExpose:=True)
                    If Not click.HasValue OrElse Not FarmGround.Clear(click.Value) Then Exit For
                    Dim nextPoint = Landing(current, click.Value, degrees * Math.PI / 180, scale)
                    steering.Observe(current, nextPoint)
                    current = nextPoint
                    If RespawnPlan.Distance(current, points(1)) <= 1.5 OrElse steering.Passed(current, points(1)) Then Exit For
                Next
                If Not steering.LiveAngle.HasValue OrElse
                    (RespawnPlan.Distance(current, points(1)) > 1.5 AndAlso Not steering.Passed(current, points(1))) Then
                    check(False, $"{name} close view failed at {degrees} degrees, scale {scale}, last {current} targeting {points(1)}. {steering.StepStatus}")
                    Return
                End If
            Next
        Next
        check(True, $"{name} calibrates and reaches its first waypoint across 24 directions at four close camera scales")
    End Sub

    Private Sub CheckOffRoadRecovery(check As Action(Of Boolean, String))
        Dim path = JinaRoute.Create(), start As New Point(340, 843), turn As New Point(311, 820)
        Dim hud As New Rectangle(419, 638, 170, 76)
        Dim otherLeg = FarmRoadSteering.ForRoute("ScoutOne", RespawnPlan.JinaMap, path)
        otherLeg.SetLeg(New Point(288, 818), New Point(264, 818))
        check(Not otherLeg.Choose(start, Panel, canExpose:=True).HasValue,
              "A nearby spawn cannot pull a later Jina leg back to town")
        Dim overshot As New Point(285, 819)
        otherLeg.SetLeg(path.Route.First(), turn)
        Dim retrace = otherLeg.Choose(overshot, Panel, canExpose:=True)
        check(Not otherLeg.Passed(overshot, turn) AndAlso retrace.HasValue AndAlso Landing(overshot, retrace.Value, 0).X > overshot.X,
              "An overshoot beyond the crossing limit steps back toward the pending bend instead of walking farther west")
        Dim reverse = FarmRoadSteering.ForRoute("ScoutOne", RespawnPlan.JinaMap, path)
        reverse.SetLeg(path.Route.First(), turn)
        Dim probe = reverse.Choose(start, Panel, hud, canExpose:=True)
        If Not probe.HasValue Then
            check(False, "Expected a short Jina recovery probe")
            Return
        End If
        Dim wrongWay = Landing(start, probe.Value, Math.PI)
        reverse.Observe(start, wrongWay)
        Dim back = reverse.Choose(wrongWay, Panel, hud, canExpose:=True)
        check(back.HasValue AndAlso Landing(wrongWay, back.Value, Math.PI) = start AndAlso
              reverse.StepStatus.Contains("reversing"), "A reversed camera gets a backstep after the first probe leads away from the road")
        Dim covered As New Rectangle(Point.Empty, MapNavigator.GameSize)
        check(Not reverse.Choose(wrongWay, Panel, covered, canExpose:=True).HasValue AndAlso
              Not reverse.Choose(wrongWay, Panel, notices:={covered}, canExpose:=True).HasValue,
              "Neither a backstep nor a diagonal retry can click through a HUD or a notice")
        For Each scale In {0.75, 1.0, 1.3}
            For degrees = 0 To 355 Step 5
                For Each blocks In {0, 3, 15}
                    Dim steering = FarmRoadSteering.ForRoute("ScoutOne", RespawnPlan.JinaMap, path)
                    Dim current = start, clicks = 0
                    For frame = 1 To 45
                        steering.SetLeg(path.Route.First(), turn)
                        Dim click = steering.Choose(current, Panel, hud, canExpose:=True)
                        If Not click.HasValue Then Continue For
                        clicks += 1
                        Dim p = If(clicks <= blocks, current, Landing(current, click.Value, degrees * Math.PI / 180, scale))
                        steering.Observe(current, p)
                        current = p
                        If steering.Passed(current, turn) OrElse current = turn Then Exit For
                    Next
                    If current <> turn AndAlso Not steering.Passed(current, turn) Then
                        check(False, $"Jina from 340/843 failed to rejoin at {degrees} degrees, scale {scale}, {blocks} blocks, last {current}. {steering.StepStatus}")
                        Return
                    End If
                Next
            Next
        Next
        check(True, "Jina at 340/843 rejoins and reaches 311/820 across 72 camera angles, three travel scales and 0, 3 or 15 blocked steps")
    End Sub

    Private Function NewSteering() As FarmRoadSteering
        Dim road As New ReturnMap With {.RoadOwner = "xBLASTx", .Route = New List(Of Point) From {
            New Point(335, 821), New Point(315, 818), New Point(295, 818), New Point(275, 818),
            New Point(255, 818), New Point(235, 818), New Point(215, 818), Farm}}
        Return FarmRoadSteering.ForRoute("xBLASTx", RespawnPlan.JinaMap, road)
    End Function

    Private Sub CheckWallRecovery(check As Action(Of Boolean, String))
        Dim notice As New Rectangle(0, 0, 330, 466), hud As New Rectangle(419, 638, 170, 76)
        Dim steering = NewSteering()
        Dim stuck As New Point(327, 829), alongWall As New Point(322, 829)
        Dim first = steering.Choose(stuck, Panel, hud, {notice}, canExpose:=True)
        steering.Observe(stuck, alongWall)
        Dim correction = steering.Choose(alongWall, Panel, hud, {notice}, canExpose:=True)
        check(first.Equals(New Point(486, 189)) AndAlso correction.HasValue AndAlso Panel.Contains(correction.Value) AndAlso
              Landing(alongWall, correction.Value, Math.PI).Y < alongWall.Y,
              "At 327/829 the measured reverse view requests a correction behind the map, away from the wall")

        ' Simulate the map being moved or temporarily cleared before any
        ' covered click. A wall across the middle five tiles requires a detour.
        Dim backedUp As Boolean
        For degrees = 0 To 355 Step 5
            For Each start In {stuck, New Point(325, 828), New Point(334, 820), New Point(309, 818)}
                steering = NewSteering()
                Dim current = start, blocked As Boolean = False
                For attempt = 1 To 80
                    Dim aim = steering.Choose(current, Panel, hud, {notice}, canExpose:=True)
                    If Not aim.HasValue OrElse notice.Contains(aim.Value) OrElse hud.Contains(aim.Value) Then Exit For
                    Dim p = Landing(current, aim.Value, degrees * Math.PI / 180)
                    Dim west = current.X - p.X
                    If current.X >= 321 AndAlso p.X <= 321 AndAlso west > 0 AndAlso
                        Math.Abs(current.Y + (p.Y - current.Y) * (current.X - 321.0) / west - 818) <= 2 Then
                        p = current
                        blocked = True
                    ElseIf west >= 6 Then
                        Dim partialStep As New Point(current.X - 5, current.Y + CInt((p.Y - current.Y) * 5 / west))
                        If steering.CanContinueMoving(current, partialStep, 880) Then p = partialStep
                    End If
                    If blocked AndAlso p.X > current.X + 1 Then backedUp = True
                    steering.Observe(current, p)
                    current = p
                    If current = Farm Then Exit For
                Next
                If current <> Farm Then
                    check(False, $"Jina wall recovery failed from {start} in the {degrees} degree view at {current}")
                    Return
                End If
            Next
        Next
        check(backedUp, "All 72 camera directions recover from four starts, including reversing around the town wall")
    End Sub

    ' Convert a client click back to map displacement, rotating before rounding
    ' to the integer X/Y the game would report after the step settles.
    Friend Function Landing(current As Point, click As Point, radians As Double, Optional scale As Double = 1) As Point
        Dim x = click.X - 512, y = click.Y - 397
        Dim west = (2 * x + 19 * y) / 374.75
        Dim lateral = (19.5 * x - 2.125 * y) / 374.75
        Return New Point(current.X - CInt(scale * (west * Math.Cos(radians) - lateral * Math.Sin(radians))),
                         current.Y + CInt(scale * (west * Math.Sin(radians) + lateral * Math.Cos(radians))))
    End Function

    Private Sub Walk(check As Action(Of Boolean, String), start As Point, degrees As Integer, obstructed As Boolean)
        Dim steering = NewSteering()
        Dim client As New Rectangle(Point.Empty, MapNavigator.GameSize)
        Dim current = start, blocked = 0, steps = 0
        Dim scenario = $"Jina from {start.X}/{start.Y}, camera {degrees} degrees, obstacle {obstructed}"
        While steering IsNot Nothing AndAlso current <> Farm AndAlso steps < 35
            Dim click = steering.Choose(current, Panel)
            If Not click.HasValue Then Exit While
            If Not client.Contains(click.Value) OrElse Panel.Contains(click.Value) Then
                check(False, $"{scenario} clicked covered or out-of-bounds ground at {click.Value}")
                Return
            End If
            Dim destination = Landing(current, click.Value, degrees * Math.PI / 180)
            ' A stationary NPC blocks level crossings at X=245 but leaves both shoulders open.
            If obstructed AndAlso current.X > 245 AndAlso destination.X <= 245 AndAlso
                Math.Abs(current.Y - 818) <= 1 AndAlso Math.Abs(destination.Y - 818) <= 1 Then
                destination = current
                blocked += 1
            End If
            steering.Observe(current, destination)
            current = destination
            steps += 1
            If steps >= 6 AndAlso current.X > 203 AndAlso Math.Abs(current.Y - 818) > 3 Then
                check(False, $"{scenario} drifted from the road to {current} after {steps} steps")
                Return
            End If
        End While
        check(current = Farm AndAlso (Not obstructed OrElse blocked > 0) AndAlso Not steering.Choose(current, Panel).HasValue,
              $"{scenario} reaches 193/819 and stops (last {current}, {steps} steps, {blocked} blocked)")
    End Sub
End Module
