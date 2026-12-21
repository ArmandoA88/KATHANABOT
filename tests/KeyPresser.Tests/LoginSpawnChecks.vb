Imports System.Drawing
Imports TantraBot
Imports Game = KeyPresserTests.WaypointRecoveryChecks.Game

Friend Module LoginSpawnChecks
    Private ReadOnly Town As New Point(336, 818)
    Private ReadOnly Farm As New Point(498, 818)
    Private Const Jina As String = RespawnPlan.JinaMap

    Private Function NewSession() As Game
        Dim session As New Game With {.TrackCoordinates = True}
        session.Plan.RecordAfterRespawn = False
        session.Plan.SetMap(Jina, New ReturnMap With {
            .Landmark = RespawnPlan.JinaLabel, .SpawnRadius = 60,
            .Route = Enumerable.Range(0, 10).Select(Function(i) New Point(Town.X + 18 * i, Town.Y)).ToList()})
        Return session
    End Function

    Friend Sub Run(check As Action(Of Boolean, String))
        CheckInventory(check)
        Using game = NewSession()
            Dim starts, deaths As Integer
            AddHandler game.Nav.ReturnStarted, Sub(name) starts += 1
            AddHandler game.Nav.LivingRespawnConfirmed, Sub(name) deaths += 1
            game.Nav.CheckLoginSpawn(game.ActiveCharacter)
            game.Clock = Environment.TickCount64
            game.Observe(Town, map:=Jina)
            game.Observe(Town, map:=Jina, capturedAt:=game.Clock)
            check(game.Nav.BlocksCombat AndAlso starts = 0, "Login waits for two distinct, fresh spawn frames")
            game.Observe(Town, map:=Jina, age:=2000)
            game.Observe(Town, map:=Jina)
            game.Observe(Town, map:=Jina, portal:=PortalView.Destination)
            game.Observe(Town, map:=Jina)
            check(starts = 0 AndAlso game.Clicks = 0, "Stale and portal frames break the login confirmation pair")
            game.Observe(Town, map:=Jina, hp:=0)
            game.Observe(Town, map:=Jina)
            check(game.Nav.BlocksCombat AndAlso starts = 0, "A blank health bar during login requires fresh living frames")
            game.Observe(Town, map:=Jina)
            check(starts = 1 AndAlso game.Nav.ReturningToFarm AndAlso game.State.ActiveMap = Jina AndAlso
                  game.Remaining.Last() = Farm AndAlso deaths = 0 AndAlso game.Clicks = 0,
                  "Verified Jina login in town starts the saved route without reporting a death or clicking immediately")
            Dim nextWaypoint = game.Remaining.First()
            game.Nav.CombatChanged()
            game.Nav.RestoreReturnCheckpoint(game.ActiveCharacter, game.ActiveCharacter)
            game.Nav.CheckLoginSpawn(game.ActiveCharacter)
            check(game.Nav.WaitingForWaypoint AndAlso game.Remaining.First() = nextWaypoint AndAlso starts = 1,
                  "A recent saved checkpoint takes priority over the next login check")
        End Using

        For Each position In {Farm, New Point(414, 818)}
            Using game = NewSession()
                game.PollMap = True
                game.Nav.CheckLoginSpawn(game.ActiveCharacter)
                game.Clock = Environment.TickCount64
                game.Observe(position, map:=Jina)
                game.Observe(position, map:=Jina)
                check(Not game.Nav.BlocksCombat AndAlso game.Remaining.Length = 0 AndAlso game.MapKeys = 0,
                      "Login at the farm or a later breadcrumb outside town leaves combat running")
                game.Observe(position, map:=Jina)
                game.Observe(position, map:=Jina)
                game.MapPanel = Rectangle.Empty
                game.Observe(Nothing)
                game.Observe(Nothing)
                check(game.MapKeys = 1 AndAlso game.Clicks = 0, "Login cleans up the map once without reopening it")
            End Using
        Next

        For Each reason In {"owner", "stop", "deadline", "death"}
            Using game = NewSession()
                game.Nav.CheckLoginSpawn(game.ActiveCharacter)
                game.Clock = Environment.TickCount64
                game.Observe(Town, map:=Jina)
                Select Case reason
                    Case "owner"
                        game.Observe(Town, character:="Other", map:=Jina)
                    Case "stop"
                        game.Nav.Halt("Navigation stopped manually.")
                    Case "deadline"
                        game.ObserveArrival(Town, 90, Jina, 16000)
                        game.Clock = Environment.TickCount64
                    Case "death"
                        game.Observe(Town, hp:=0, prompt:=True, map:=Jina)
                End Select
                game.Observe(Town, map:=Jina)
                game.Observe(Town, map:=Jina)
                check(Not game.Nav.BlocksCombat AndAlso game.Remaining.Length = 0 AndAlso game.Clicks = 0,
                      $"Login check ends on {reason} and does not rearm on later town frames")
            End Using
        Next

        Using game = NewSession()
            game.Plan.RecordAfterRespawn = True
            game.Nav.CheckLoginSpawn(game.ActiveCharacter)
            check(Not game.Nav.BlocksCombat, "Login leaves respawn recording mode alone")
            game.Plan.RecordAfterRespawn = False
            game.Plan.Enabled = False
            game.Nav.CheckLoginSpawn(game.ActiveCharacter)
            check(Not game.Nav.BlocksCombat, "Login honors disabled returns")
            game.Plan.Enabled = True
            game.Restore(New Point(110, 112))
            game.Nav.CheckLoginSpawn(game.ActiveCharacter)
            check(game.Nav.WaitingForWaypoint AndAlso game.Remaining.First() = New Point(110, 112),
                  "An interrupted return keeps its waypoint ahead of the login check")
        End Using

        Using game = NewSession()
            Dim road = game.Plan.ForMap(Jina)
            road.HasManualGaps = True
            road.Route.RemoveRange(1, 2)
            game.Nav.CheckLoginSpawn(game.ActiveCharacter)
            game.Clock = Environment.TickCount64
            game.Observe(road.Route(1), map:=Jina)
            game.Observe(road.Route(1), map:=Jina)
            check(Not game.Nav.BlocksCombat AndAlso game.Remaining.Length = 0,
                  "A nearby breadcrumb across a manual gap cannot start a login walk")
        End Using
    End Sub

    Private Function LoginWithInventory() As ReturnInventoryRecoveryChecks.Receiver
        Dim game As New ReturnInventoryRecoveryChecks.Receiver With {.TrackCoordinates = True}
        game.Plan.RecordAfterRespawn = False
        game.Nav.CombatChanged()
        game.Nav.CheckLoginSpawn(game.ActiveCharacter)
        game.Clock = Environment.TickCount64
        Return game
    End Function

    Private Sub CheckInventory(check As Action(Of Boolean, String))
        Dim frame = ReturnInventoryRecoveryChecks.InventoryFrame(New Point(744, 0), True)
        Using game = LoginWithInventory()
            game.PollHidden(frame, capturedAt:=game.Clock - 2000)
            game.PollHidden(frame)
            game.PollHidden(frame, capturedAt:=game.Clock)
            check(game.InventoryDown = 0 AndAlso game.MapKeys = 0 AndAlso game.Nav.BlocksCombat,
                  "Login requires two fresh views of Inventario before sending I")
            game.PollHidden(frame)
            game.PollHidden(frame)
            game.PollHidden(Nothing)
            game.PollHidden(Nothing, capturedAt:=game.Clock)
            check(game.InventoryDown = 1 AndAlso game.InventoryUp = 1 AndAlso game.MapKeys = 0,
                  "Login sends a single I and waits for two clear inventory frames before M")
            game.PollHidden(Nothing)
            game.PollHidden(Nothing)
            game.ObserveArrival(New Point(335, 821), 40, Jina)
            game.ObserveArrival(New Point(335, 821), 40, Jina)
            check(game.MapKeys = 1 AndAlso game.Nav.ReturningToFarm AndAlso game.Clicks = 0,
                  "Login confirms Jina spawn and starts the saved route after closing Inventario")
        End Using
        For Each elapsed In {4200, 16000}
            Using game = LoginWithInventory()
                game.PollHidden(frame)
                game.PollHidden(frame)
                game.Clock += elapsed
                game.PollHidden(frame)
                check(game.InventoryDown = 1 AndAlso game.MapKeys = 0 AndAlso Not game.Nav.BlocksCombat AndAlso
                      game.State.Phase = RespawnPhase.Monitoring AndAlso game.Nav.DashboardRecoveryAlert = "",
                      $"Ignored inventory toggle at {elapsed}ms ends login without pausing or retrying")
                game.State.AwaitOrdinaryRespawn(game.ActiveCharacter, game.Clock)
                game.PollHidden(frame)
                game.PollHidden(frame)
                check(game.InventoryDown = 2 AndAlso game.State.Phase = RespawnPhase.AwaitSpawn,
                      "A later respawn starts a clean inventory check after login expiry")
            End Using
        Next
        Using game = LoginWithInventory()
            game.PollHidden(frame)
            game.PollHidden(frame, owner:="Other")
            check(game.InventoryDown = 0 AndAlso game.MapKeys = 0 AndAlso Not game.Nav.BlocksCombat,
                  "An owner mismatch cancels the login inventory check without pressing I")
        End Using
        Using game = LoginWithInventory()
            frame.Pixels(485 * MapNavigator.GameSize.Width + 744 + 24) = 0
            game.PollHidden(frame)
            game.PollHidden(frame)
            check(game.InventoryDown = 0 AndAlso game.MapKeys = 0 AndAlso game.Nav.BlocksCombat,
                  "Login sends no keys with an unknown panel covering Inventario")
        End Using
    End Sub
End Module
