Imports System.Drawing
Imports System.IO
Imports TantraBot

Friend Module FarmObstacleChecks
    Friend Sub Run(check As Action(Of Boolean, String))
        Dim folder = Directory.CreateTempSubdirectory("MANCO-obstacles-")
        Try
            Exercise(check, folder.FullName)
        Finally
            folder.Delete(recursive:=True)
        End Try
    End Sub

    Private Sub Exercise(check As Action(Of Boolean, String), root As String)
        Dim start As New Point(336, 818), finish As New Point(360, 818)
        Dim route As New ReturnMap With {.Route = New List(Of Point) From {
            start, finish, New Point(384, 818), New Point(408, 818)}}
        Dim here As New Point(344, 818), nextPoint As New Point(345, 818)
        Dim recovery As New FarmObstacleRecovery(root, "Jina", route)
        recovery.StartLeg(start, finish)
        check(Not recovery.Choose(here, 2).HasValue, "Normal walking keeps its target before the first recovery stage")
        Dim forward = recovery.Choose(here, 3).Value
        check(forward.X > here.X AndAlso Math.Abs(forward.Y - here.Y) = 2 AndAlso
              recovery.Choose(here, 3).Value = forward, "Three seconds tries an angled forward step. Previewing does not spend it")
        recovery.CancelAim()
        recovery.Observe(here, here)
        check(recovery.Choose(here, 3).Value = forward, "A superseded aim is not marked as a failed attempt")
        recovery.Observe(here, here)
        check(recovery.Choose(here, 3).Value <> forward AndAlso Not recovery.Cycling,
              "Stationary clicks change bearing without reporting a loop")
        Dim diagonal = recovery.Choose(here, 6).Value
        check(diagonal.X > here.X AndAlso Math.Abs(diagonal.Y - here.Y) > Math.Abs(forward.Y - here.Y),
              "Six seconds tries a wider diagonal")
        Dim back = recovery.Choose(here, 10).Value
        recovery.Observe(here, back)
        Dim opposite = recovery.Choose(back, 11).Value
        check(back.X < here.X AndAlso opposite.X > back.X AndAlso (back.Y - here.Y) * (opposite.Y - here.Y) < 0,
              "Ten seconds backs up once, then tries the other side")
        recovery.CancelAim()
        recovery.Observe(here, nextPoint)
        recovery.StartLeg(start, finish)
        recovery.Observe(nextPoint, here)
        check(recovery.Cycling AndAlso recovery.Choose(here, 1).HasValue,
              "A confirmed A-B-A oscillation triggers a new angle even with a short progress timer")
        recovery.CancelAim()
        recovery.Observe(here, New Point(346, 820))
        recovery.Observe(New Point(346, 820), New Point(343, 821))
        recovery.Observe(New Point(343, 821), here)
        check(recovery.Cycling, "Returning through several different X/Y positions also detects a loop")
        For n = 1 To 16
            recovery.Observe(here, here)
        Next
        recovery.Observe(here, nextPoint)
        check(recovery.RecentCount = 15 AndAlso Not recovery.Cycling, "The position window expires old visits after 15 readings")
        recovery.StartLeg(finish, route.Route(2))
        check(recovery.RecentCount = 0 AndAlso Not recovery.Cycling, "A different leg has independent movement history")
        recovery.StartLeg(Nothing, start)
        check(recovery.Choose(New Point(377, 820), 3).HasValue, "A displaced spawn can recover on the way to the first marker")
        Dim compressed = route.Copy()
        compressed.Route = New List(Of Point) From {start, here, finish, route.Route(2)}
        Dim joined As New FarmObstacleRecovery(root, "Jina", compressed)
        joined.StartLeg(here, finish)
        check(joined.Choose(here, 3).HasValue, "A raw rejoin marker inside a simplified walking leg supports recovery")

        Dim rejoin As New Point(353, 818)
        Dim learn As New FarmObstacleRecovery(root, "Jina", route)
        Dim another As New FarmObstacleRecovery(root, "Jina", route)
        another.StartLeg(start, finish)
        learn.StartLeg(start, finish)
        learn.Observe(here, here)
        Dim via = learn.Choose(here, 6).Value
        learn.Observe(here, via)
        learn.ConfirmArrival()
        check(Not HasDetour(root, route), "A sidestep alone is not evidence of a bypass")
        learn.Observe(via, rejoin)
        check(Not HasDetour(root, route), "A rejoined path is kept private until verified arrival")
        learn.StartLeg(finish, route.Route(2))
        learn.ConfirmArrival()
        check(HasDetour(root, route), "Successful arrival commits the observed bypass from a previous leg")

        check(another.Choose(here, 39).Value <> via AndAlso another.Choose(here, 40).Value = via AndAlso
              another.Status.Contains("verified"), "A character already walking can use a newly shared detour after 40 seconds")
        another.CancelAim()
        another.Observe(here, here)
        check(HasDetour(root, route), "Skipping to a safe breadcrumb does not invalidate a detour that was never issued")
        Dim revised = route.Copy()
        revised.Route = New List(Of Point)(route.Route) From {New Point(430, 818)}
        For Each isolated In {New FarmObstacleRecovery(root, "Jina", revised), New FarmObstacleRecovery(root, "Mandara", route)}
            isolated.StartLeg(start, finish)
            check(isolated.Choose(here, 40).Value <> via, "Learned steps are scoped to the full map and exact saved route")
        Next
        another.Choose(here, 40)
        another.Observe(here, here)
        check(Not HasDetour(root, route) AndAlso another.Choose(here, 40).Value <> via,
              "A proven detour which later stalls is retired for all characters")
        Dim jumped As New FarmObstacleRecovery(root, "Jina", route)
        jumped.StartLeg(start, finish)
        jumped.Observe(here, here)
        jumped.Choose(here, 6)
        jumped.Observe(here, via)
        jumped.Observe(via, route.Route.Last())
        jumped.Observe(via, rejoin)
        jumped.ConfirmArrival()
        check(Not HasDetour(root, route), "An impossible coordinate jump voids a pending detour")

        Dim invalid As New FarmRouteStore.RoadDetourStore(root, "Jina", route.Route.ToArray())
        invalid.Update({New RoadDetour With {.LegStart = 0, .LegEnd = 1, .Origin = here, .Via = New Point(370, 830)}})
        Dim guarded As New FarmObstacleRecovery(root, "Jina", route)
        guarded.StartLeg(start, finish)
        check(guarded.Choose(here, 40).Value.X <= finish.X AndAlso Not guarded.Status.Contains("verified"),
              "A malformed cached step cannot aim beyond the next turn")
        check(Not guarded.Choose(New Point(-10, 818), 40).HasValue, "Unusable coordinates do not generate a recovery aim")
        Dim turn As New ReturnMap With {.Route = New List(Of Point) From {start, New Point(336, 827), finish}}
        guarded = New FarmObstacleRecovery(root, "Jina", turn)
        guarded.StartLeg(start, finish)
        check(Not guarded.Choose(here, 6).HasValue, "A shortcut spanning a sharp corner is not a recovery leg")
        Dim gap As New ReturnMap With {.HasManualGaps = True, .Route = New List(Of Point) From {start, route.Route(2)}}
        guarded = New FarmObstacleRecovery(root, "Jina", gap)
        guarded.StartLeg(start, route.Route(2))
        check(Not guarded.Choose(here, 40).HasValue, "A manual gap never gets a recovery click")
    End Sub

    Private Function HasDetour(root As String, route As ReturnMap) As Boolean
        Return New FarmRouteStore.RoadDetourStore(root, "Jina", route.Route.ToArray()).Known.Count > 0
    End Function
End Module
