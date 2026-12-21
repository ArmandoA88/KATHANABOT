Imports System.Drawing
Imports System.IO
Imports TantraBot

Friend Module RoadCameraChecks
    Private Const Owner As String = "ScoutOne"
    Private ReadOnly Start As New Point(288, 818)
    Private ReadOnly Goal As New Point(264, 818)

    Private Function Road(Optional history As FarmCameraHistory = Nothing) As FarmRoadSteering
        Dim walk = FarmRoadSteering.ForRoute(Owner, RespawnPlan.JinaMap, JinaRoute.Create())
        walk.UseCameraHistory(history)
        walk.SetLeg(Start, Goal)
        Return walk
    End Function

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim walk = Road(), current As New Point(280, 818)
        walk.Choose(Start, Rectangle.Empty)
        walk.Observe(Start, current)
        Dim aimed = walk.Choose(current, Rectangle.Empty)
        Dim landing = JinaCameraChecks.Landing(current, aimed.Value, 0)
        check(current.X - landing.X >= 10 AndAlso current.X - landing.X <= 12 AndAlso landing.Y = current.Y,
              "A calibrated open road looks 10 to 12 units ahead without passing the next bend")
        Dim wobble As New Point(current.X, current.Y + 2)
        walk.Observe(current, wobble)
        Dim forward = walk.Choose(wobble, Rectangle.Empty)
        Dim beyond = JinaCameraChecks.Landing(wobble, forward.Value, 0)
        check(beyond.Y = wobble.Y AndAlso beyond.X <= wobble.X - 10 AndAlso
              Not walk.StepStatus.Contains("retry"), "A two-unit wobble inside the lane keeps the forward heading")
        walk.Observe(wobble, current)
        Dim nextAim = walk.Choose(current, Rectangle.Empty)
        check(nextAim.HasValue AndAlso Not nextAim.Equals(aimed) AndAlso Not walk.MadeProgress,
              "A short reversal changes the click without claiming progress")
        For Each degrees In {90, 180, 270}
            CheckTurn(check, degrees)
        Next
        CheckHistory(check)
    End Sub

    Private Sub CheckTurn(check As Action(Of Boolean, String), degrees As Integer)
        Dim walk = Road(), current As New Point(280, 818)
        walk.Choose(Start, Rectangle.Empty)
        walk.Observe(Start, current)
        For attempt = 1 To 20
            Dim click = walk.Choose(current, Rectangle.Empty)
            If Not click.HasValue Then Exit For
            Dim landed = JinaCameraChecks.Landing(current, click.Value, degrees * Math.PI / 180)
            walk.Observe(current, landed)
            current = landed
            If walk.Passed(current, Goal) Then Exit For
        Next
        check(walk.Passed(current, Goal), $"Jina recovers from a {degrees} degree camera change while walking, last {current}")
    End Sub

    Private Sub CheckHistory(check As Action(Of Boolean, String))
        Dim temp = Directory.CreateTempSubdirectory("MancoRoadCamera-")
        Try
            Dim history As New FarmCameraHistory(temp.FullName, Owner, RespawnPlan.JinaMap, JinaRoute.Create())
            Dim walk = Road(history)
            Dim first = walk.Choose(Start, Rectangle.Empty).Value
            Dim current = JinaCameraChecks.Landing(Start, first, 0)
            walk.Observe(Start, current)
            walk.ConfirmArrival()
            check(Not history.VerifiedScale(0, 1).HasValue, "A single live probe cannot seed camera history")
            walk = Road(history)
            walk.Choose(Start, Rectangle.Empty)
            walk.Observe(Start, current)
            Dim second = walk.Choose(current, Rectangle.Empty).Value
            walk.Observe(current, JinaCameraChecks.Landing(current, second, 0))
            check(Not history.VerifiedScale(0, 1).HasValue, "Live camera samples stay private until arrival")
            walk.ConfirmArrival()
            check(history.VerifiedScale(0, 1).HasValue, "Two consistent settled steps save a scale on confirmed arrival")
            Dim rotated = Road(history)
            Dim probe = rotated.Choose(Start, Rectangle.Empty).Value
            Dim shifted = JinaCameraChecks.Landing(Start, probe, Math.PI / 2)
            rotated.Observe(Start, shifted)
            Dim correction = rotated.Choose(shifted, Rectangle.Empty).Value
            Dim corrected = JinaCameraChecks.Landing(shifted, correction, Math.PI / 2)
            check(first = probe AndAlso Math.Abs(corrected.Y - Goal.Y) < Math.Abs(shifted.Y - Goal.Y),
                  "A fresh probe recovers from a quarter turn despite a saved camera angle")

            Dim scaled As New FarmCameraHistory(Path.Combine(temp.FullName, "scaled"), Owner, RespawnPlan.JinaMap, JinaRoute.Create())
            scaled.RecordSuccess(0, 1.15, 3)
            Dim guided = Road(scaled)
            Dim live = guided.Choose(Start, Rectangle.Empty)
            guided.Observe(Start, current)
            Dim adjusted = guided.Choose(current, Rectangle.Empty)
            check(live.Equals(first) AndAlso adjusted.HasValue AndAlso adjusted.Value <> second,
                  "A matching saved scale refines the next click only after a live camera measurement")
            Dim mismatch = Road(scaled)
            mismatch.Choose(Start, Rectangle.Empty)
            mismatch.Observe(Start, shifted)
            check(mismatch.Choose(shifted, Rectangle.Empty).Equals(correction),
                  "A mismatched saved scale has no effect when the live camera has turned")
        Finally
            temp.Delete(recursive:=True)
        End Try
    End Sub
End Module
