Imports System.Drawing
Imports TantraBot

Friend Module BreadcrumbRoadChecks
    Private ReadOnly Panel As New Rectangle(510, 0, 514, 520)

    Friend Sub Run(check As Action(Of Boolean, String))
        WalkToSample(check, RespawnPlan.JinaMap, JinaRoute.Create(), New Point(252, 878), New Point(252, 818))
        WalkToSample(check, RespawnPlan.BuiltInMap, MandaraRoute.Create(), New Point(427, 98), New Point(427, 158))
        WalkToSample(check, ShambalaRoute.MapName, ShambalaRoute.Create(), New Point(89, 573), New Point(89, 513))

        Dim road = FarmRoadSteering.ForRoute("ScoutOne", RespawnPlan.JinaMap, JinaRoute.Create())
        Dim origin As New Point(264, 818), target As New Point(240, 818), sample As New Point(252, 818)
        check(Not road.StartAtBreadcrumb(New Point(252, 879), sample, origin, target),
              "Jina rejects an initial approach 61 units from the selected breadcrumb")
        check(Not road.StartAtBreadcrumb(sample, New Point(251, 818), origin, target) AndAlso
              Not road.StartAtBreadcrumb(sample, sample, New Point(288, 818), origin) AndAlso
              Not road.StartAtBreadcrumb(sample, sample, target, origin),
              "A middle join requires a recorded sample on the selected forward leg")
        Dim far As New Point(252, 878)
        Dim accepted = road.StartAtBreadcrumb(far, sample, origin, target)
        road.SetLeg(target, New Point(216, 817))
        check(accepted AndAlso Not road.Choose(far, Panel, canExpose:=True).HasValue,
              "Changing legs cancels the wide approach before another click")

        Dim portal = FarmRoadSteering.ForRoute("ScoutOne", ShambalaRoute.MapName, ShambalaRoute.Create())
        check(Not portal.StartAtBreadcrumb(ShambalaRoute.Entry, ShambalaRoute.Entry, ShambalaRoute.Entry, ShambalaRoute.Landing) AndAlso
              Not portal.StartAtBreadcrumb(ShambalaRoute.Landing, ShambalaRoute.Landing, ShambalaRoute.Entry, New Point(165, 364)),
              "A Shambala join cannot turn the portal or a leg spanning the portal into ground clicks")
    End Sub

    Private Sub WalkToSample(check As Action(Of Boolean, String), name As String, path As ReturnMap, start As Point, sample As Point)
        Dim join = FarmRouteJoin.Find(path, start)
        If join Is Nothing OrElse join.Anchor <> sample OrElse join.Index < 2 OrElse join.Points(join.Index) = sample Then
            check(False, $"{name} should select the middle breadcrumb {sample} from {start}")
            Return
        End If
        Dim origin = join.Points(join.Index - 1), target = join.Points(join.Index)
        For Each degrees In {0, 90, 180, 270}
            Dim road = FarmRoadSteering.ForRoute("ScoutOne", name, path)
            If Not road.StartAtBreadcrumb(start, sample, origin, target) Then
                check(False, $"{name} could not join {sample} from 60 units away")
                Return
            End If
            Dim current = start, joined = False
            For i = 1 To 45
                ' Normal polling sets the same leg on every frame.
                road.SetLeg(origin, target)
                Dim click = road.Choose(current, Panel, canExpose:=True)
                If Not click.HasValue Then Exit For
                Dim nextPoint = JinaCameraChecks.Landing(current, click.Value, degrees * Math.PI / 180)
                road.Observe(current, nextPoint)
                current = nextPoint
                If RespawnPlan.Distance(current, sample) <= 4 Then joined = True
                If current = target OrElse road.Passed(current, target) Then Exit For
            Next
            check(joined AndAlso (current = target OrElse road.Passed(current, target)) AndAlso
                  Not road.Choose(start, Panel, canExpose:=True).HasValue,
                  $"{name} joins at {sample} from 60 away at {degrees} degrees, continues to {target} and restores ordinary detour limits")
        Next
    End Sub
End Module
