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
        check(first.Equals(New Point(499, 293)) AndAlso correction.HasValue AndAlso Panel.Contains(correction.Value) AndAlso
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
