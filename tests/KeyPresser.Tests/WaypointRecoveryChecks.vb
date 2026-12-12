Imports System.Drawing
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module WaypointRecoveryChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Private Const CharacterName As String = "RouteTest"
    Private Const MapName As String = RespawnPlan.BuiltInMap
    Private ReadOnly Spawn As New Point(100, 100)
    Private ReadOnly Turn As New Point(110, 100)
    Private ReadOnly Checkpoint As New Point(110, 112)
    Private ReadOnly Farm As New Point(122, 112)

    Private Class Game
        Inherits Form
        Friend ReadOnly Nav As MapNavigator
        Friend ReadOnly Plan As RespawnPlan
        Friend Clock As Long = Environment.TickCount64
        Friend Clicks As Integer
        Friend ReadOnly GroundClicks As New List(Of Point)
        Private ReadOnly _reading As Type = GetType(MapNavigator).GetNestedType("NavigationReading", BindingFlags.NonPublic)

        Friend Sub New()
            ClientSize = MapNavigator.GameSize
            Dim slot As New LauncherWindowNumbering.NumberedLauncher With {.Number = 3, .Handle = Handle, .Pid = Environment.ProcessId}
            Dim directory = IO.Path.Combine(IO.Path.GetTempPath(), "NeoBot-waypoint-" & Guid.NewGuid().ToString("N"))
            Nav = New MapNavigator(slot, IO.Path.Combine(directory, "map-3.json"), Function() False)
            Nav.BindReturn(Function() True, Function() Rectangle.Empty, Function() 0, Function() False, Function() True, Function() CharacterName)
            Plan = DirectCast(GetType(MapNavigator).GetField("_returnPlan", Members).GetValue(Nav), RespawnPlan)
            Plan.Route = {Spawn, Turn, Checkpoint, Farm}.ToList()
            Plan.Enabled = True
            Plan.FarmRadius = 4
            Plan.ResumeHp = 65
        End Sub

        Friend ReadOnly Property State As RespawnState
            Get
                Return DirectCast(GetType(MapNavigator).GetField("_returnState", Members).GetValue(Nav), RespawnState)
            End Get
        End Property

        Friend ReadOnly Property Remaining As Point()
            Get
                Dim pending = DirectCast(GetType(MapNavigator).GetField("_targets", Members).GetValue(Nav), Queue(Of Point))
                Return If(pending?.ToArray(), Array.Empty(Of Point)())
            End Get
        End Property

        Friend Function Restore(waypoint As Point, Optional character As String = CharacterName, Optional map As String = MapName,
                                Optional origin As Point? = Nothing) As Boolean
            Dim restored = Nav.RestoreInterruptedWaypoint(character, map, waypoint, origin)
            ' The real restart uses TickCount64 for the handoff. Start the simulated captures after that timestamp.
            Clock = Environment.TickCount64
            Return restored
        End Function

        Friend Sub Observe(position As Point?, Optional hp As Integer = 85, Optional character As String = CharacterName,
                           Optional map As String = MapName, Optional age As Long = 0, Optional prompt As Boolean = False)
            Dim road = Not String.IsNullOrEmpty(character) AndAlso Plan.ForMap(map)?.RoadOwner = character
            If road Then
                ' Road clicks recheck the real time after dispatch. A mock frame
                ' must be newer than the handoff without being in the future.
                If Not Threading.SpinWait.SpinUntil(Function() Environment.TickCount64 > Clock, 1000) Then Throw New TimeoutException()
                Clock = Environment.TickCount64
            Else
                Clock += 100
            End If
            Dim sample = Activator.CreateInstance(_reading, True)
            _reading.GetField("Position").SetValue(sample, position)
            _reading.GetField("Character").SetValue(sample, character)
            _reading.GetField("MapName").SetValue(sample, map)
            _reading.GetField("Hp").SetValue(sample, hp)
            _reading.GetField("Prompt").SetValue(sample, prompt)
            _reading.GetField("CapturedAt").SetValue(sample, Clock - age)
            If road Then
                _reading.GetField("MapPanel").SetValue(sample, New Rectangle(510, 0, 514, 520))
                _reading.GetField("MapPanelVisible").SetValue(sample, True)
                _reading.GetField("CanRequestMap").SetValue(sample, True)
                _reading.GetField("InventoryInspected").SetValue(sample, True)
                GetType(MapNavigator).GetField("_latestReading", Members).SetValue(Nav, sample)
                GetType(MapNavigator).GetField("_stepAt", Members).SetValue(Nav, Clock - 2100)
            End If
            Dim tick = DirectCast(GetType(MapNavigator).GetMethod("HandleReturn", Members).Invoke(Nav, {sample, Clock}), Task)
            While Not tick.IsCompleted
                Application.DoEvents()
                Threading.Thread.Sleep(2)
            End While
            tick.GetAwaiter().GetResult()
            Application.DoEvents()
        End Sub

        Friend Sub BlockAfterFirstTurn()
            State.AwaitOrdinaryRespawn(CharacterName, Clock)
            Observe(Spawn)
            Observe(Spawn)
            ' The first turn has just been reached; the character is still settling on this frame.
            GetType(MapNavigator).GetField("_stillSince", Members).SetValue(Nav, Clock)
            Observe(Turn)
            Nav.HoldBlockedWaypoint("Click did not move the character.", Clock)
        End Sub

        Protected Overrides Sub WndProc(ByRef message As Message)
            If message.Msg = &H201 Then
                Clicks += 1
                GroundClicks.Add(New Point(message.LParam.ToInt32()))
            End If
            MyBase.WndProc(message)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then Nav?.Dispose()
            MyBase.Dispose(disposing)
        End Sub
    End Class

    Friend Sub Run(check As Action(Of Boolean, String))
        CheckJinaRoad(check)
        CheckMandaraRoad(check)
        CheckStalledKeyboard(check)
        CheckRestartOrigin(check)
        CheckSavedGap(check)
        Using game As New Game()
            game.BlockAfterFirstTurn()
            Dim nav = game.Nav
            Dim blockedNotice = nav.DashboardRecoveryAlert
            check(nav.WaitingForWaypoint AndAlso nav.BlocksCombat AndAlso blockedNotice.StartsWith("Click did not move the character.") AndAlso
                  blockedNotice.Contains("110 / 112"), "A blocked return shows the actual movement failure before the saved waypoint coordinates")
            Dim outside = Checkpoint + New Size(2, 0)
            game.Observe(outside)
            check(nav.DashboardRecoveryAlert = blockedNotice AndAlso nav.RecoveryNotice = blockedNotice,
                  "A fresh map read preserves the movement failure and waypoint on both the route page and dashboard")
            nav.AcknowledgeDashboardNotice()
            game.Observe(outside)
            check(nav.WaitingForWaypoint AndAlso nav.DashboardRecoveryAlert = "" AndAlso game.Clicks = 0,
                  "One dashboard click clears the warning while standing two units from an intermediate waypoint keeps the route held")
            game.Observe(Checkpoint, age:=2000)
            game.Observe(Checkpoint)
            game.Observe(Checkpoint, age:=100)
            check(nav.WaitingForWaypoint AndAlso game.Clicks = 0, "Stale or repeated capture timestamps cannot verify the held waypoint")
            Dim adjacent = Checkpoint + New Size(1, 1)
            game.Observe(adjacent)
            check(nav.WaitingForWaypoint AndAlso game.Clicks = 0, "A coordinate change inside the intermediate radius starts a fresh confirmation")
            game.Observe(adjacent)
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Remaining.SequenceEqual({Farm}) AndAlso nav.BlocksCombat AndAlso game.Clicks = 0,
                  "Two matching fresh reads within 1.5 units release exactly the remaining route without clicking on the confirming frame")
        End Using
        CheckRestarts(check)
        CheckInterruptions(check)
    End Sub

    Friend Sub CheckMandaraRoad(check As Action(Of Boolean, String))
        Using game As New Game()
            Dim origin As New Point(494, 190), first As New Point(496, 174), farm As New Point(331, 166)
            game.Plan.Route = MandaraRoadChecks.RecordedRoute()
            game.Plan.MandaraRoadOwner = CharacterName
            check(game.Restore(first, origin:=origin), "A Mandara restart recognizes the first saved turn")
            DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
            game.Observe(origin)
            game.Observe(origin)
            check(game.Nav.ReturningToFarm AndAlso game.Clicks = 0 AndAlso game.Remaining.FirstOrDefault() = first,
                  "Two matching Mandara readings at 494/190 restore the next turn without clicking early")
            For i = 1 To 3
                game.Observe(origin)
            Next
            check(game.Nav.BlocksCombat AndAlso game.GroundClicks.Distinct().Count() = 3 AndAlso game.Remaining.FirstOrDefault() = first,
                  "Blocked clicks beside the Maiden retry and keep the Mandara turn pending")
            Dim position = origin
            For i = 1 To 55
                If game.Clicks = 0 Then Exit For
                Dim before = game.Clicks
                position = JinaCameraChecks.Landing(position, game.GroundClicks.Last(), Math.PI / 3)
                game.Observe(position)
                If position = farm OrElse game.Clicks = before Then Exit For
            Next
            check(position = farm AndAlso game.Remaining.Length = 0 AndAlso game.State.Phase = RespawnPhase.AwaitArrival,
                  $"Mandara returns to the exact farm and waits for healthy readings (last {position})")
            game.Observe(farm)
            game.Observe(farm)
            check(game.State.Phase = RespawnPhase.Monitoring AndAlso Not game.Nav.BlocksCombat,
                  "Healthy Mandara arrival releases combat")
        End Using
    End Sub

    Friend Sub CheckJinaRoad(check As Action(Of Boolean, String))
        Using game As New Game()
            Const jina As String = RespawnPlan.JinaMap
            Dim start As New Point(334, 820), goal As New Point(193, 819)
            game.Plan.OtherMaps(jina) = New ReturnMap With {.RoadOwner = CharacterName, .Route = New List(Of Point) From {
                New Point(335, 821), New Point(311, 820), New Point(288, 818), New Point(264, 818),
                New Point(240, 818), New Point(216, 817), New Point(199, 817), goal}}
            game.Clock -= 200
            game.State.AwaitOrdinaryRespawn(CharacterName, game.Clock)
            For i = 1 To 5
                game.Observe(start, map:=jina)
            Next
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.GroundClicks.Distinct().Count() = 3,
                  "Jina tries fresh ground after two blocked clicks with background WASD selected")
            ' Feed back the actual displacement of each click in the rotated
            ' camera. A fixed trace would report west even for a sideways click.
            Dim position = start
            For stepNumber = 1 To 35
                Dim clicksBefore = game.Clicks
                Dim landing = JinaCameraChecks.Landing(position, game.GroundClicks.LastOrDefault(), 55 * Math.PI / 180)
                If landing = goal Then
                    check(game.Remaining.LastOrDefault() = goal AndAlso game.State.Phase = RespawnPhase.Walking,
                          "The final stride leaves 193/819 pending until it is observed")
                End If
                position = landing
                game.Observe(position, map:=jina)
                If position = goal OrElse game.Clicks = clicksBefore Then Exit For
            Next
            check(position = goal AndAlso game.Remaining.Length = 0 AndAlso game.State.Phase = RespawnPhase.AwaitArrival,
                  $"The rotated Jina road crosses the bridge and reaches the exact farm (last {position})")
            If position <> goal Then Return
            Dim count = game.Clicks
            game.Observe(goal, hp:=40, map:=jina)
            game.Observe(goal, map:=jina)
            check(game.State.Phase = RespawnPhase.AwaitArrival AndAlso game.Nav.BlocksCombat, "Arrival still needs two healthy farm readings")
            game.Observe(goal, map:=jina)
            check(game.State.Phase = RespawnPhase.Monitoring AndAlso Not game.Nav.BlocksCombat AndAlso count = game.Clicks,
                  "Two healthy readings at 193/819 release combat without another click")

            Dim offRoad As New Point(325, 828), nextPoint As New Point(311, 820)
            check(game.Restore(nextPoint, map:=jina, origin:=offRoad), "The original xBLASTx town stall has a recoverable waypoint")
            DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), Timer).Stop()
            game.Observe(offRoad, map:=jina)
            game.Observe(offRoad, map:=jina)
            check(game.Nav.ReturningToFarm AndAlso game.Clicks = count AndAlso game.Remaining.FirstOrDefault() = nextPoint,
                  "Two readings at 325/828 rejoin the first leg without skipping its waypoint")
            game.Observe(offRoad, map:=jina)
            check(game.GroundClicks.LastOrDefault() = New Point(420, 365) AndAlso game.Clicks = count + 1,
                  "The first recovery click at 325/828 goes toward the road")

            ' The first click slides along the obstacle, then the character stays pinned.
            Dim stuck As New Point(327, 829), beforeBlock = game.Clicks
            For attempt = 1 To 24
                game.Observe(stuck, map:=jina)
                If game.State.Phase <> RespawnPhase.Walking OrElse game.Clicks >= beforeBlock + 19 Then Exit For
            Next
            Dim retries = game.GroundClicks.Skip(beforeBlock).ToArray()
            Dim client As New Rectangle(Point.Empty, MapNavigator.GameSize), panel As New Rectangle(510, 0, 514, 520)
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Nav.BlocksCombat AndAlso
                  game.Remaining.FirstOrDefault() = nextPoint AndAlso retries.Skip(16).Distinct().Count() >= 2 AndAlso
                  retries.All(Function(p) client.Contains(p) AndAlso Not panel.Contains(p)),
                  "After 16 blocked moves at 327/829 Jina still tries different exposed ground toward 311/820")

            count = game.Clicks
            For Each reading In {New Point(323, 825), New Point(317, 822), nextPoint}
                game.Observe(reading, map:=jina)
            Next
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Clicks > count AndAlso
                  game.Remaining.FirstOrDefault() = New Point(288, 818),
                  "Clearing the town obstacle continues to the next Jina leg without a manual restart")
            count = game.Clicks
            game.Observe(nextPoint, character:="AnotherPlayer", map:=jina)
            game.Observe(nextPoint, map:=jina)
            check(game.State.Phase = RespawnPhase.Paused AndAlso game.Clicks = count AndAlso game.Nav.BlocksCombat,
                  "A character change cancels Jina retries even if the previous name reappears")
        End Using
    End Sub

    Private Sub CheckStalledKeyboard(check As Action(Of Boolean, String))
        Using game As New Game()
            game.State.AwaitOrdinaryRespawn(CharacterName, game.Clock)
            game.Observe(Spawn)
            game.Observe(Spawn)
            Dim remaining = game.Remaining
            Dim keyboard = DirectCast(GetType(MapNavigator).GetField("_steering", Members).GetValue(game.Nav), MapKeyboardSteering)
            If remaining.Length = 0 OrElse keyboard Is Nothing Then
                check(False, "A saved return has an active keyboard waypoint after confirming spawn")
                Return
            End If
            Dim target = remaining.First()
            keyboard.Choose(Spawn, target)
            keyboard.Observe(Spawn, Spawn)
            ' Only a completed key pulse sets _stepFrom. Present a second completed
            ' pulse and its settled, fresh coordinate through the ordinary return loop.
            keyboard.Choose(Spawn, target)
            GetType(MapNavigator).GetField("_stepFrom", Members).SetValue(game.Nav, Spawn)
            GetType(MapNavigator).GetField("_stepAt", Members).SetValue(game.Nav, game.Clock - 3200)
            GetType(MapNavigator).GetField("_stillSince", Members).SetValue(game.Nav, game.Clock - 3200)
            game.Observe(Spawn)
            check(game.Nav.WaitingForWaypoint AndAlso game.Nav.BlocksCombat AndAlso game.Clicks = 0 AndAlso
                  game.Remaining.SequenceEqual(remaining) AndAlso game.Nav.RecoveryNotice.Contains($"WASD made no progress toward {target.X} / {target.Y}"),
                  "Two completed, settled WASD steps with no movement hold the same waypoint and explain the stall without ground clicks")
        End Using
    End Sub

    Private Sub CheckRestarts(check As Action(Of Boolean, String))
        Using game As New Game()
            Dim nav = game.Nav
            check(game.Restore(Checkpoint) AndAlso nav.BlocksCombat AndAlso nav.WaitingForWaypoint,
                  "Restarting at a known intermediate checkpoint restores the hold before accepting any movement")
            game.Observe(Checkpoint)
            game.Observe(Checkpoint)
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Remaining.SequenceEqual({Farm}) AndAlso game.Clicks = 0,
                  "An exact restart handoff removes the reached waypoint and never replays the already completed prefix")
        End Using
        Using game As New Game()
            Dim nav = game.Nav
            game.Restore(Farm)
            Dim edge = Farm + New Size(4, 0)
            game.Observe(edge)
            game.Observe(edge)
            check(nav.WaitingForWaypoint AndAlso game.Remaining.SequenceEqual({Farm}) AndAlso nav.BlocksCombat AndAlso game.Clicks = 0,
                  "Two stable readings at the farm radius edge keep the exact final waypoint pending")
            game.Observe(Farm)
            check(nav.WaitingForWaypoint AndAlso game.Remaining.SequenceEqual({Farm}),
                  "A single reading at the exact final waypoint keeps its handoff pending")
            game.Observe(Farm)
            check(game.State.Phase = RespawnPhase.AwaitArrival AndAlso game.Remaining.Length = 0 AndAlso nav.BlocksCombat AndAlso game.Clicks = 0,
                  "Two matching exact endpoint readings release the last waypoint and keep combat held for farm and HP confirmation")
            game.Observe(edge, hp:=64)
            game.Observe(edge, hp:=90)
            game.Observe(edge, hp:=90, age:=100)
            check(nav.BlocksCombat, "A low-HP farm sample followed by one healthy capture and its duplicate keeps combat held")
            game.Observe(edge, hp:=90)
            check(Not nav.BlocksCombat AndAlso game.State.Phase = RespawnPhase.Monitoring,
                  "Two fresh healthy readings at the configured farm radius edge after reaching the exact endpoint release combat")
        End Using
        For Each cause In {"missing checkpoint", "duplicate checkpoint", "unknown map", "wrong character"}
            Using game As New Game()
                If cause = "duplicate checkpoint" Then game.Plan.Route = {Spawn, Turn, Checkpoint, Turn, Checkpoint, Farm}.ToList()
                Dim restored = game.Restore(If(cause = "missing checkpoint", Checkpoint + New Size(1, 0), Checkpoint),
                    If(cause = "wrong character", "SomeoneElse", CharacterName), If(cause = "unknown map", "Unknown", MapName))
                check(Not restored AndAlso Not game.Nav.WaitingForWaypoint AndAlso game.Clicks = 0 AndAlso
                      (cause = "wrong character" OrElse (game.State.Phase = RespawnPhase.Paused AndAlso game.Nav.BlocksCombat)),
                      $"A {cause} cannot restore a saved waypoint or issue a movement")
            End Using
        Next
    End Sub

    Private Sub CheckSavedGap(check As Action(Of Boolean, String))
        Dim checkpoint As New Point(131, 100), destination As New Point(138, 100)
        Dim path = {Spawn, checkpoint, destination}.ToList()
        Using game As New Game()
            game.Plan.Route = path
            game.Plan.HasManualGaps = True
            game.State.AwaitOrdinaryRespawn(CharacterName, game.Clock)
            ' The spawn is verified within radius, even though the far end is already within 30 of this position.
            game.Observe(New Point(103, 100))
            game.Observe(New Point(103, 100))
            game.Observe(New Point(120, 100))
            check(game.Nav.WaitingForWaypoint AndAlso game.Clicks = 0 AndAlso game.Remaining.SequenceEqual({checkpoint, destination}),
                  "A respawn beside an unrecorded stretch holds combat and sends no ground click across it")
            game.Observe(checkpoint)
            game.Observe(checkpoint, age:=100)
            check(game.Nav.WaitingForWaypoint, "A repeated capture at the far end of a recording gap cannot release its hold")
            game.Observe(checkpoint)
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Remaining.SequenceEqual({destination}) AndAlso game.Clicks = 0,
                  "Two fresh readings at the far endpoint resume the remaining recorded stretch")
        End Using
        Using game As New Game()
            Dim firstTurn As New Point(110, 100), afterGap As New Point(142, 104), farm As New Point(149, 104)
            game.Plan.Route = {Spawn, firstTurn, afterGap, farm}.ToList()
            game.Plan.HasManualGaps = True
            game.State.AwaitOrdinaryRespawn(CharacterName, game.Clock)
            game.Observe(Spawn)
            game.Observe(Spawn)
            game.Observe(firstTurn)
            game.Observe(New Point(125, 102))
            check(game.Nav.WaitingForWaypoint AndAlso game.Clicks = 0 AndAlso game.Remaining.SequenceEqual({afterGap, farm}),
                  "After a recorded first leg, nearby ground cannot trigger a click into the following gap")
            game.Observe(afterGap)
            game.Observe(afterGap)
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Remaining.SequenceEqual({farm}),
                  "A verified middle gap resumes on the correct remaining leg")
        End Using
        Using game As New Game()
            Dim planFile = CStr(GetType(MapNavigator).GetMethod("PlanPath", Members).Invoke(game.Nav, Nothing))
            Try
                game.Plan.MandaraRoadOwner = CharacterName
                Dim saved = game.Nav.SaveRecordedFarmRoute(MapName, path) AndAlso game.Nav.SaveRecordedFarmRoute(RespawnPlan.JinaMap, path)
                Dim stored = System.Text.Json.JsonSerializer.Deserialize(Of RespawnPlan)(IO.File.ReadAllText(planFile))
                check(stored.MandaraRoadOwner Is Nothing, "A replacement route does not inherit Mandara road steering")
                check(saved AndAlso {MapName, RespawnPlan.JinaMap}.All(Function(name) stored.ForMap(name).HasRoute() AndAlso
                      stored.ForMap(name).HasManualGaps AndAlso stored.ForMap(name).Route.SequenceEqual(path)),
                      "Saving and reloading Mandara and Jina preserves only the observed gap endpoints for both maps")
            Finally
                IO.File.Delete(planFile)
                If IO.Directory.Exists(IO.Path.GetDirectoryName(planFile)) Then IO.Directory.Delete(IO.Path.GetDirectoryName(planFile))
            End Try
        End Using
    End Sub

    Private Sub CheckRestartOrigin(check As Action(Of Boolean, String))
        Dim origin As New Point(108, 106)
        Using game As New Game()
            game.Restore(Checkpoint, origin:=origin)
            game.Observe(origin, age:=2000)
            game.Observe(origin)
            game.Observe(origin, age:=100)
            check(game.Nav.WaitingForWaypoint AndAlso game.Nav.BlocksCombat AndAlso game.Clicks = 0,
                  "A restart origin needs two distinct fresh matching captures before movement")
            game.Observe(origin)
            check(game.State.Phase = RespawnPhase.Walking AndAlso game.Remaining.SequenceEqual({Checkpoint, Farm}) AndAlso game.Clicks = 0,
                  "A verified point on the current leg resumes toward the named waypoint without consuming it or clicking immediately")
        End Using
        For Each wrong In {New Point(106, 106), Spawn, New Point(110, 96), New Point(118, 112)}
            Using game As New Game()
                game.Restore(Checkpoint, origin:=wrong)
                game.Observe(wrong)
                game.Observe(wrong)
                check(game.Nav.WaitingForWaypoint AndAlso game.Remaining.First() = Checkpoint AndAlso game.Clicks = 0,
                      $"An off-segment, extended, previous or later route position {wrong} keeps the original waypoint hold")
            End Using
        Next
        Using game As New Game()
            game.Restore(Checkpoint, origin:=origin)
            game.Observe(origin + New Size(1, 0))
            game.Observe(origin)
            game.Observe(origin)
            check(game.Nav.WaitingForWaypoint AndAlso game.Clicks = 0, "A different fresh position discards the optional restart origin")
        End Using
    End Sub

    Private Sub CheckInterruptions(check As Action(Of Boolean, String))
        For Each cause In {"different map", "different character", "second death", "Stop"}
            Using game As New Game()
                game.Restore(Checkpoint)
                game.Observe(Checkpoint)
                Select Case cause
                    Case "different map"
                        game.Observe(Checkpoint, map:="Another map")
                    Case "different character"
                        game.Observe(Checkpoint, character:="AnotherPlayer")
                    Case "second death"
                        game.Observe(Checkpoint, hp:=0, prompt:=True)
                    Case "Stop"
                        game.Nav.Halt("Stopped.")
                End Select
                game.Observe(Checkpoint)
                game.Observe(Checkpoint)
                check(Not game.Nav.WaitingForWaypoint AndAlso Not game.Nav.ReturningToFarm AndAlso game.Clicks = 0,
                      $"A {cause} cancels the old waypoint watch even if matching coordinates reappear")
            End Using
        Next
    End Sub

    Friend Sub CheckStartup(check As Action(Of Boolean, String), root As SimpleKeyPresserForm, game As SimpleKeyPresserForm,
                            nav As MapNavigator, slot As LauncherWindowNumbering.NumberedLauncher)
        Dim formType = GetType(SimpleKeyPresserForm)
        Dim start = formType.GetMethod("StartPressing", Members), stopBot = formType.GetMethod("StopPressing", Members)
        Dim plan = DirectCast(GetType(MapNavigator).GetField("_returnPlan", Members).GetValue(nav), RespawnPlan)
        Dim farmPoint = plan.Route.Last()
        Dim account = $"{slot.Number}:{slot.Pid}:{slot.Started}:RouteSix"
        Dim resumeToken = "--resume-return=" & account
        Dim pointToken = $"--return-waypoint={account}|{MapName}|{farmPoint.X}|{farmPoint.Y}"
        Dim restart As Action(Of String()) =
            Sub(args)
                stopBot.Invoke(game, {"Waypoint startup check"})
                game.ReportReturnCompleted()
                root.ReadReturnHandoff(args)
                start.Invoke(game, Nothing)
            End Sub
        restart({pointToken})
        check(Not nav.BlocksCombat, "An unpaired waypoint argument cannot restore a previous account recovery")
        restart({resumeToken,
            $"--return-waypoint={slot.Number}:{slot.Pid + 1}:{slot.Started}:RouteSix|{MapName}|{farmPoint.X}|{farmPoint.Y}",
            $"--return-waypoint={slot.Number}:{slot.Pid}:{slot.Started}:WrongName|{MapName}|{farmPoint.X}|{farmPoint.Y}"})
        check(nav.CheckingSpawn AndAlso Not nav.WaitingForWaypoint AndAlso nav.BlocksCombat,
              "Waypoint arguments for a different PID or character leave the matching account at ordinary spawn verification")
        restart({resumeToken, $"--return-waypoint={account}|{MapName}|{farmPoint.X + 1}|{farmPoint.Y}"})
        check(Not nav.CheckingSpawn AndAlso Not nav.WaitingForWaypoint AndAlso nav.BlocksCombat AndAlso nav.DashboardRecoveryAlert <> "",
              "An exact startup identity with an unknown waypoint raises a warning before the first combat timer tick")
        restart({pointToken, resumeToken, pointToken})
        check(nav.WaitingForWaypoint AndAlso nav.BlocksCombat AndAlso nav.RecoveryNotice.Contains($"{farmPoint.X} / {farmPoint.Y}"),
              "StartPressing honors the paired return waypoint and handles an identical duplicate in either argument order")
        Dim route = plan.ForMap(MapName).WalkingWaypoints()
        Dim previous = route(route.Count - 2)
        Dim stateField = GetType(MapNavigator).GetField("_returnState", Members)
        Dim originField = GetType(RespawnState).GetField("_restartOrigin", Members)
        restart({resumeToken, $"{pointToken}|{previous.X}|{previous.Y}"})
        check(nav.WaitingForWaypoint AndAlso Object.Equals(originField.GetValue(stateField.GetValue(nav)), previous),
              "Startup passes a supplied origin only through the matching live account and saved leg")
        restart({resumeToken, $"{pointToken}|invalid|0"})
        check(nav.WaitingForWaypoint AndAlso originField.GetValue(stateField.GetValue(nav)) Is Nothing,
              "Malformed optional coordinates preserve the ordinary waypoint hold")
        restart(Array.Empty(Of String)())
        check(Not nav.BlocksCombat, "A completed startup consumes its paired waypoint arguments exactly once")
    End Sub
End Module
