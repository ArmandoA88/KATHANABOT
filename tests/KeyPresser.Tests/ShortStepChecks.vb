Imports System.Drawing
Imports TantraBot

Friend Module ShortStepChecks
    Private ReadOnly Origin As New Point(333, 816)
    Private ReadOnly Goal As New Point(360, 818)

    Friend Sub Run(check As Action(Of Boolean, String))
        For Each offset In {1, -2}
            CheckReversals(check, offset)
            CheckWiderClick(check, offset)
        Next
        CheckForwardStep(check)
        CheckJinaApproach(check)
        CheckBuiltInRoad(check)
        CheckStallClock(check)
    End Sub

    Private Sub CheckJinaApproach(check As Action(Of Boolean, String))
        Dim farm As New MapGroundSteering(farmRoute:=True)
        Dim panel As New Rectangle(510, 0, 514, 520)
        Dim clicks As New HashSet(Of Point)
        Dim position = Origin
        For Each nextPosition In {New Point(333, 817), Origin, New Point(336, 818)}
            Dim pixel = farm.Choose(position, New Point(336, 818), Function(p) panel.Contains(p))
            If Not pixel.HasValue OrElse Not FarmGround.Clear(pixel.Value) OrElse
                RespawnPlan.Distance(pixel.Value, FarmGround.Feet) < 150 OrElse ReportsFailure(farm.StepStatus(pixel)) Then Exit For
            clicks.Add(pixel.Value)
            farm.Sent(pixel.Value)
            farm.Observe(position, nextPosition)
            position = nextPosition
        Next
        check(clicks.Count = 3, "Game 1 uses three distinct wide clicks at 333/816, including the reversal on the approach to 336/818")
    End Sub

    Private Function ReportsFailure(status As String) As Boolean
        Return status.Contains("No movement", StringComparison.OrdinalIgnoreCase) OrElse
            status.Contains("without progress", StringComparison.OrdinalIgnoreCase) OrElse
            status.Contains("failed", StringComparison.OrdinalIgnoreCase) OrElse
            status.Contains("unsuccessful", StringComparison.OrdinalIgnoreCase)
    End Function

    Private Sub CheckReversals(check As Action(Of Boolean, String), offset As Integer)
        Dim farm As New MapGroundSteering(farmRoute:=True)
        Dim current = Origin, shifted = Origin + New Size(0, offset)
        Dim steps = 0, status = ""
        For i = 1 To 16
            Dim aim = farm.Choose(current, Goal, Nothing)
            status = farm.StepStatus(aim)
            If Not aim.HasValue OrElse Not FarmGround.Clear(aim.Value) OrElse ReportsFailure(status) Then Exit For
            farm.Sent(aim.Value)
            Dim nextPoint = If(current = Origin, shifted, Origin)
            farm.Observe(current, nextPoint)
            current = nextPoint
            steps += 1
            If farm.FarmAttemptsExhausted Then Exit For
        Next
        check(steps = 16 AndAlso Not farm.FarmAttemptsExhausted,
              $"Vertical steps of {Math.Abs(offset)} unit(s) back and forth keep steering without a click error ({steps}/16, {status})")

        ' A real wall after the oscillation still gets exactly ten stationary clicks.
        Dim stationary = 0
        While stationary < 11
            Dim aim = farm.Choose(current, Goal, Nothing)
            If Not aim.HasValue Then Exit While
            farm.Sent(aim.Value)
            farm.Observe(current, current)
            stationary += 1
        End While
        check(stationary = 10 AndAlso farm.FarmAttemptsExhausted AndAlso farm.StepStatus(Nothing).Contains("10 ground clicks"),
              $"After vertical steps of {Math.Abs(offset)} unit(s), only ten genuinely stationary clicks exhaust the retry budget")
    End Sub

    Private Sub CheckWiderClick(check As Action(Of Boolean, String), offset As Integer)
        Dim farm As New MapGroundSteering(farmRoute:=True)
        farm.StartLeg(Origin, Goal)
        Dim shifted = Origin + New Size(0, offset)
        Dim north = FarmGround.DoubleOffset(New Point(496, 373))
        Dim south = FarmGround.DoubleOffset(New Point(491, 405))
        farm.Sent(north)
        farm.Observe(Origin, shifted)
        farm.Sent(south)
        farm.Observe(shifted, Origin)
        Dim panel As New Rectangle(510, 0, 514, 520)
        Dim aim = farm.Choose(Origin, Goal, Function(p) panel.Contains(p))
        check(aim.HasValue AndAlso aim.Value <> north AndAlso aim.Value <> south AndAlso FarmGround.Clear(aim.Value) AndAlso
              Not panel.Contains(aim.Value) AndAlso RespawnPlan.Distance(aim.Value, FarmGround.Feet) >= 150 AndAlso
              Not ReportsFailure(farm.StepStatus(aim)),
              $"A short vertical reversal of {Math.Abs(offset)} unit(s) selects different exposed ground at least 150 pixels from the character")
        If Not aim.HasValue Then Return
        Dim covered = farm.Choose(Origin, Goal, Function(p) True)
        Dim alternative = farm.Choose(Origin, Goal, Function(p) p = aim.Value)
        check(Not covered.HasValue AndAlso alternative.HasValue AndAlso alternative.Value <> aim.Value AndAlso
              FarmGround.Clear(alternative.Value) AndAlso Not farm.FarmAttemptsExhausted,
              "The wider retry waits when all ground is covered and avoids a newly covered pixel")
    End Sub

    Private Sub CheckForwardStep(check As Action(Of Boolean, String))
        Dim farm As New MapGroundSteering(farmRoute:=True)
        Dim current = Origin
        For i = 1 To 12
            Dim aim = farm.Choose(current, Goal, Nothing)
            If Not aim.HasValue OrElse ReportsFailure(farm.StepStatus(aim)) Then Exit For
            farm.Sent(aim.Value)
            Dim advanced = current + New Size(1, 0)
            farm.Observe(current, advanced)
            current = advanced
        Next
        check(current.X = Origin.X + 12 AndAlso Not farm.FarmAttemptsExhausted AndAlso farm.Tracking(Goal),
              "One-unit advances toward 360/818 remain valid movement on the same leg")
    End Sub

    Private Sub CheckBuiltInRoad(check As Action(Of Boolean, String))
        Dim road = FarmRoadSteering.ForRoute("ScoutOne", RespawnPlan.JinaMap, JinaRoute.Create())
        Dim start As New Point(311, 820), current As New Point(303, 819), shifted As New Point(303, 820)
        road.SetLeg(start, New Point(288, 818))
        road.Choose(start, Rectangle.Empty)
        road.Observe(start, current)
        road.Choose(current, Rectangle.Empty)
        road.Observe(current, shifted)
        Dim aim = road.Choose(shifted, Rectangle.Empty)
        check(aim.HasValue AndAlso Not ReportsFailure(road.StepStatus) AndAlso
              RespawnPlan.Distance(aim.Value, FarmGround.Feet) >= FarmGround.WideClearance,
              $"A short step on a straight built-in road keeps steering on wide ground ({road.StepStatus})")
        road.Observe(shifted, current)
        check(road.Choose(current, Rectangle.Empty).HasValue AndAlso Not ReportsFailure(road.StepStatus) AndAlso
              Not road.StepStatus.Contains("retry"), "A short reversal on the built-in road does not count as a failed click")
    End Sub

    Private Sub CheckStallClock(check As Action(Of Boolean, String))
        Dim progress As New FarmProgress()
        progress.Check(Goal, 3, 1000, Origin, 1000)
        Dim one = Origin + New Size(1, 0)
        progress.Check(Goal, 3, 6000, one, 6000)
        check(progress.Check(Goal, 3, 6300, one, 6300) = 0, "Two readings confirm a single step toward a diagonal goal")
        progress.Reset()
        For secondsElapsed = 0 To 120
            Dim timestamp = 1000L + secondsElapsed * 1000L
            Dim position = If(secondsElapsed Mod 2 = 0, Origin, Origin + New Size(0, 2))
            progress.Check(Goal, 3, timestamp, position, timestamp)
        Next
        check(progress.Stage = 120 AndAlso progress.StalledSeconds = 120,
              "North-south movement alone cannot keep an unproductive leg alive past the two-minute stall limit")
    End Sub
End Module
