Imports System.Drawing
Imports System.Reflection
Imports TantraBot

Friend Module BreadcrumbJoinChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Private Const Jina As String = RespawnPlan.JinaMap

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim path As New ReturnMap With {.SpawnRadius = 60,
            .Route = Enumerable.Range(0, 49).Select(Function(i) New Point(300 + 4 * i, 818)).ToList()}
        Dim raw = path.Route.ToArray()
        Dim middle As New Point(392, 818), edge As New Point(392, 878)
        Dim entry = FarmRouteJoin.Find(path, edge)
        check(entry IsNot Nothing AndAlso entry.Anchor = middle AndAlso entry.Points(entry.Index) = New Point(396, 818),
              "The nearest middle breadcrumb keeps its downstream waypoint even 60 units off the road")
        check(FarmRouteJoin.Find(path, edge + New Size(0, 1)) Is Nothing,
              "A position 61 units from the nearest breadcrumb cannot start a walk")
        Dim generated As New ReturnMap With {.Route = {New Point(100, 100), New Point(130, 100), New Point(142, 100)}.ToList()}
        Dim inserted = FarmRouteJoin.Find(generated, New Point(115, 160))
        check(inserted IsNot Nothing AndAlso inserted.Anchor = New Point(115, 100) AndAlso inserted.Index = 1,
              "An inserted midpoint also has a 60-unit join area")
        Dim gap As New ReturnMap With {.HasManualGaps = True,
            .Route = {New Point(100, 100), New Point(110, 100), New Point(200, 100), New Point(220, 100)}.ToList()}
        check(FarmRouteJoin.Find(gap, gap.Route.Last(), 1) Is Nothing AndAlso
              FarmRouteJoin.Find(gap, gap.Route.Last(), 2) Is Nothing,
              "Neither a pending gap nor a retry before it can jump to its far side")

        Using game As New WaypointRecoveryChecks.Game()
            game.BlockAfterFirstTurn()
            Dim away As New Point(110, 172)
            game.Observe(away)
            game.Observe(away, age:=100)
            check(game.Nav.WaitingForWaypoint AndAlso game.Clicks = 0,
                  "A duplicate reading 60 units from a held waypoint cannot release the hold")
            game.Observe(away)
            check(game.Nav.ReturningToFarm AndAlso game.Remaining.FirstOrDefault() = New Point(110, 112) AndAlso
                  game.Nav.BlocksCombat AndAlso game.Clicks = 0,
                  "Two readings 60 units from a held waypoint start the approach without marking it reached")
        End Using

        Using game As New WaypointRecoveryChecks.Game With {.TrackCoordinates = True}
            game.Plan.SetMap(Jina, path)
            game.State.AwaitOrdinaryRespawn(game.ActiveCharacter, game.Clock)
            game.Observe(edge, map:=Jina)
            check(game.Clicks = 0 AndAlso game.CameraDrags = 0 AndAlso Not game.Nav.ReturningToFarm,
                  "One reading away from spawn cannot authorize a mid-route start")
            game.Observe(edge, map:=Jina)
            check(game.Nav.ReturningToFarm AndAlso game.Remaining.SequenceEqual({middle}.Concat(entry.Points.Skip(entry.Index))),
                  "A confirmed mid-route respawn approaches the raw breadcrumb and drops the completed prefix")
            Dim file = CStr(GetType(MapNavigator).GetMethod("CheckpointFile", Members).Invoke(game.Nav, Nothing))
            check(IO.File.Exists(file) AndAlso ReturnCheckpoint.Load(file).NextIndex = entry.Index,
                  "A temporary breadcrumb persists the correct downstream checkpoint index")
            For i = 1 To 8
                game.Observe(edge, map:=Jina)
                If game.Clicks > 0 Then Exit For
            Next
            check(game.Clicks = 1 AndAlso game.MovementKeyEvents = 0,
                  "The first click can close a 60-unit gap to a middle breadcrumb")
            For Each distance In {40, 20, 0}
                GetType(MapNavigator).GetField("_stepAt", Members).SetValue(game.Nav, game.Clock - 2100)
                game.Observe(middle + New Size(0, distance), map:=Jina)
            Next
            check(game.Nav.ReturningToFarm AndAlso game.Remaining.SequenceEqual(entry.Points.Skip(entry.Index)) AndAlso
                  game.Nav.BlocksCombat AndAlso path.Route.SequenceEqual(raw),
                  "Reaching the breadcrumb resumes forward without editing the saved route or starting combat")
            game.Nav.ClearReturnCheckpoint()
        End Using

        Using game As New WaypointRecoveryChecks.Game("xCOSMICGAROUx", 2) With {
            .TrackCoordinates = True, .MapPanel = New Rectangle(0, 0, 514, 520)}
            Dim here As New Point(329, 814)
            Dim walk As New ReturnMap With {.SpawnRadius = 60, .Route = Enumerable.Range(0, 41).
                Select(Function(i) New Point(336 + i * 4, 818)).Append(New Point(498, 818)).ToList()}
            game.Plan.SetMap(Jina, walk)
            Dim file = CStr(GetType(MapNavigator).GetMethod("CheckpointFile", Members).Invoke(game.Nav, Nothing))
            Dim saved As New ReturnCheckpoint With {.MapName = Jina, .Character = game.ActiveCharacter, .Position = here,
                .Slot = 2, .Hold = True, .NextIndex = 1, .Revision = ReturnCheckpoint.Signature(walk), .SavedUtc = DateTime.UtcNow}
            saved.Save(file)
            game.Nav.RestoreReturnCheckpoint(game.ActiveCharacter, game.ActiveCharacter)
            Dim poll = DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), System.Windows.Forms.Timer)
            poll.Stop()
            game.Clock = Environment.TickCount64
            game.Observe(here, character:=game.ActiveCharacter, map:=Jina)
            ' Arming the checkpoint starts live polling. Only the simulated frames
            ' below should supply evidence during the camera drag and retries.
            poll.Stop()
            game.Observe(here, character:=game.ActiveCharacter, map:=Jina)
            check(game.Nav.ReturningToFarm AndAlso game.Remaining.FirstOrDefault() = New Point(336, 818) AndAlso game.Clicks = 0,
                  "Game 2 restores the 329/814 hold toward 336/818 before 360/818")
            For i = 1 To 30
                If game.Clicks > 0 Then GetType(MapNavigator).GetField("_stepAt", Members).SetValue(game.Nav, Environment.TickCount64 - 2100)
                game.Observe(here, character:=game.ActiveCharacter, map:=Jina)
                If game.Clicks >= 11 OrElse Not game.Nav.ReturningToFarm Then Exit For
            Next
            check(game.Clicks = 11 AndAlso game.GroundClicks.Take(10).Distinct().Count() >= 2 AndAlso
                  game.MovementKeyEvents = 0 AndAlso game.Nav.BlocksCombat AndAlso game.Nav.ReturningToFarm,
                  $"Game 2 tries ten exposed clicks, then rejoins without a manual walk ({game.Clicks}, {game.Nav.RecoveryNotice})")
            GetType(MapNavigator).GetField("_stepAt", Members).SetValue(game.Nav, game.Clock - 2100)
            game.Observe(walk.Route.First(), character:=game.ActiveCharacter, map:=Jina)
            check(game.Remaining.FirstOrDefault() = New Point(360, 818) AndAlso game.Nav.ReturningToFarm,
                  "After the obstruction clears Game 2 advances to 360/818")
            game.Nav.ClearReturnCheckpoint()
        End Using
    End Sub
End Module
