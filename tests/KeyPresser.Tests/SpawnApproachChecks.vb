Imports System.Drawing
Imports System.Reflection
Imports TantraBot

Friend Module SpawnApproachChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Private Const Jina As String = RespawnPlan.JinaMap

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim path As New ReturnMap With {.SpawnRadius = 60, .Route = Enumerable.Range(0, 44).
            Select(Function(i) New Point(319 - CInt(123 * i / 43), 819)).ToList()}
        Dim start = path.Route.First(), edge = start + New Size(60, 0), outside = edge + New Size(0, 1)
        Using game As New WaypointRecoveryChecks.Game() With {.TrackCoordinates = True, .MapPanel = New Rectangle(0, 0, 514, 520)}
            game.Plan.SetMap(Jina, path)
            game.State.AwaitOrdinaryRespawn(game.ActiveCharacter, game.Clock)
            game.Observe(outside, map:=Jina)
            game.Observe(outside, map:=Jina)
            check(game.State.Phase = RespawnPhase.AwaitSavedSpawn AndAlso game.Clicks = 0 AndAlso game.CameraDrags = 0,
                  "A custom Jina spawn even slightly beyond 60 units holds before camera or movement input")
            game.Observe(edge, map:=Jina)
            check(game.Nav.WaitingForSavedSpawn, "One reading on the 60-unit boundary cannot release the spawn hold")
            game.Observe(edge, map:=Jina)
            check(game.Nav.ReturningToFarm AndAlso game.Remaining.FirstOrDefault() = start,
                  "Two matching readings at 60 units retain the first recorded point as the approach target")
            For frame = 1 To 5
                game.Observe(edge, map:=Jina)
                If game.Clicks > 0 Then Exit For
            Next
            check(game.Nav.ReturningToFarm AndAlso game.Clicks = 1 AndAlso game.MovementKeyEvents = 0,
                  $"A 60-unit approach sends a mouse step instead of rejecting the first point ({game.Nav.RecoveryNotice})")
            Dim probe = game.GroundClicks.SingleOrDefault()
            check(FarmGround.Clear(probe) AndAlso Not game.MapPanel.Contains(probe) AndAlso
                  RespawnPlan.Distance(probe, FarmGround.Feet) <= 110,
                  $"The initial camera probe clears the character and stays on exposed ground ({probe})")
            For Each distance In {40, 20, 0}
                GetType(MapNavigator).GetField("_stepAt", Members).SetValue(game.Nav, game.Clock - 2100)
                game.Observe(start + New Size(distance, 0), map:=Jina)
            Next
            check(game.Nav.ReturningToFarm AndAlso game.Remaining.SequenceEqual(path.WalkingWaypoints().Skip(1)) AndAlso
                  game.CameraDrags = 1 AndAlso game.MovementKeyEvents = 0,
                  "The custom spawn approach joins the original route without resetting the camera")
        End Using

        For Each name In {Jina, RespawnPlan.BuiltInMap, ShambalaRoute.MapName}
            Dim road = If(name = Jina, JinaRoute.Create(), If(name = RespawnPlan.BuiltInMap, MandaraRoute.Create(), ShambalaRoute.Create()))
            Dim position = road.Route.First() + New Size(60, 0)
            Using game As New WaypointRecoveryChecks.Game() With {.MapPanel = New Rectangle(0, 0, 514, 520)}
                game.Plan.SetMap(name, road)
                game.State.AwaitOrdinaryRespawn(game.ActiveCharacter, game.Clock)
                For frame = 1 To 6
                    game.Observe(position, map:=name)
                    If game.Clicks > 0 Then Exit For
                Next
                check(game.Nav.ReturningToFarm AndAlso game.Clicks = 1 AndAlso game.MovementKeyEvents = 0 AndAlso
                      game.Remaining.SequenceEqual(road.WalkingWaypoints().Skip(1)),
                      $"The included {name} walk accepts and moves at exactly 60 units ({game.Nav.RecoveryNotice})")
                check(game.GroundClicks.Count = 1 AndAlso game.GroundClicks.All(
                      Function(p) RespawnPlan.Distance(p, New Point(512, 397)) >= 80 AndAlso Not game.MapPanel.Contains(p)),
                      $"The {name} spawn click clears both the character and the map")
            End Using
        Next

        ' The longer first step is a farm-only allowance. A bare Go to X/Y
        ' target uses the ordinary leg guard and must stop before input.
        Dim kind = GetType(MapNavigator)
        Dim fileName = IO.Path.Combine(IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"), "map-3.json")
        Using nav As New MapNavigator(New LauncherWindowNumbering.NumberedLauncher With {.Number = 3},
                                     fileName, Function() True, Function() False)
            kind.GetField("_targets", Members).SetValue(nav, New Queue(Of Point)({start}))
            Dim tick = DirectCast(kind.GetMethod("Advance", Members).Invoke(nav, {edge, Environment.TickCount64, Nothing}), Task)
            tick.GetAwaiter().GetResult()
            Dim notice = DirectCast(kind.GetField("_notice", Members).GetValue(nav), System.Windows.Forms.Label)
            check(kind.GetField("_targets", Members).GetValue(nav) Is Nothing AndAlso notice.Text.Contains("too far away"),
                  "The spawn allowance cannot authorize a 60-unit Go to X/Y request")
        End Using

        For Each candidate In {path, JinaRoute.Create()}
            Using game As New WaypointRecoveryChecks.Game() With {.TrackCoordinates = True}
                game.Plan.SetMap(Jina, candidate)
                Dim index = If(FarmRoadSteering.IsRoad(Jina, candidate), 1, 0)
                Dim position = candidate.Route.First() + New Size(60, 0)
                Dim checkpoint As New ReturnCheckpoint With {.NextIndex = index, .Position = position, .Character = game.ActiveCharacter,
                    .MapName = Jina, .Slot = 3, .Revision = ReturnCheckpoint.Signature(candidate), .SavedUtc = DateTime.UtcNow}
                checkpoint.Save(CStr(kind.GetMethod("CheckpointFile", Members).Invoke(game.Nav, Nothing)))
                game.Nav.RestoreReturnCheckpoint(game.ActiveCharacter, game.ActiveCharacter)
                DirectCast(kind.GetField("_timer", Members).GetValue(game.Nav), System.Windows.Forms.Timer).Stop()
                game.Clock = Environment.TickCount64
                game.Observe(position, map:=Jina)
                check(game.Nav.WaitingForWaypoint AndAlso game.Clicks = 0, "A restored approach needs a second position")
                game.Observe(position, map:=Jina)
                check(game.Nav.ReturningToFarm AndAlso game.Remaining.SequenceEqual(candidate.WalkingWaypoints().Skip(index)),
                      $"A verified disconnect on the 60-unit approach restores the same leg at index {index}")
                game.Nav.ClearReturnCheckpoint()
            End Using
        Next

        Dim original = path.Copy()
        original.SpawnRadius = 25
        Dim saved As New ReturnCheckpoint With {.Revision = ReturnCheckpoint.Signature(original)}
        check(Not saved.MatchesRoute(path), "Changing the spawn radius manually invalidates a pending walk")
        path.PreviousSpawnRadius = original.SpawnRadius
        check(saved.MatchesRoute(path), "The exact pre-upgrade spawn setting can restore a matching route")
        path.FarmRadius += 1
        check(Not saved.MatchesRoute(path), "A different farm radius still invalidates a pre-upgrade checkpoint")
    End Sub
End Module
