Imports System.Drawing
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module ReturnSurvivalChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Private ReadOnly Spawn As New Point(100, 200)
    Private ReadOnly Farm As New Point(112, 206)

    Private Function Walking(plan As RespawnPlan, Optional startAt As Long = 0) As RespawnState
        Dim state As New RespawnState()
        state.AwaitOrdinaryRespawn("Hero", startAt + 100)
        state.Observe(plan, startAt + 200, "Hero", 25, False, Spawn)
        state.Observe(plan, startAt + 300, "Hero", 25, False, Spawn)
        Return state
    End Function

    Friend Sub Run(check As Action(Of Boolean, String))
        LoginSpawnChecks.Run(check)
        Dim plan As New RespawnPlan With {.Route = New List(Of Point) From {Spawn, New Point(106, 202), Farm}}
        Dim state = Walking(plan)
        state.Observe(plan, 400, "Hero", 0, False, Spawn)
        state.Observe(plan, 500, "Hero", 70, False, Spawn)
        state.Observe(plan, 600, "Hero", 70, False, Spawn, capturedAt:=500)
        check(state.RecheckingHealth, "A duplicate living frame cannot resume an interrupted leg")
        state.Observe(plan, 700, "Hero", 70, False, Farm)
        check(state.Phase = RespawnPhase.ConfirmDeath AndAlso Not state.RecheckingHealth,
              "A changed position after zero HP cannot inherit the old leg")
        state = Walking(plan)
        state.Observe(plan, 400, "Hero", 0, False, Spawn)
        state.Observe(plan, 500, "Hero", 75, False, Spawn)
        check(state.Observe(plan, 600, "Hero", 0, True, Spawn) = RespawnAction.None AndAlso Not state.RecheckingHealth AndAlso
              state.Observe(plan, 700, "Hero", 0, True, Spawn) = RespawnAction.ClickRespawn,
              "A real dialog interrupts the health recheck and still requires two fresh death frames")
        state = Walking(plan)
        state.Observe(plan, 400, "Hero", 0, True, Nothing)
        check(state.Observe(plan, 500, "Hero", 0, True, Nothing, capturedAt:=400) = RespawnAction.None AndAlso
            state.Phase = RespawnPhase.ConfirmDeath, "One repeated death frame cannot click twice")
        state.Observe(plan, 600, "", Nothing, True, Nothing)
        check(state.Observe(plan, 700, "Hero", 0, True, Nothing) = RespawnAction.None,
              "Unreadable HUD breaks the repeated death confirmation")
        check(state.Observe(plan, 800, "Hero", 0, True, Nothing) = RespawnAction.ClickRespawn AndAlso state.ActiveRoute Is Nothing,
              "Two matching death frames abandon the old leg and request one respawn")
        check(state.Observe(plan, 900, "Hero", 0, True, Nothing) = RespawnAction.None, "A persistent second dialog cannot click again")
        state.Observe(plan, 1000, "Hero", 30, False, Spawn)
        check(state.Observe(plan, 1100, "Hero", 30, False, Spawn, capturedAt:=1000) = RespawnAction.None AndAlso
            state.Observe(plan, 1200, "Hero", 30, False, Spawn) = RespawnAction.StartRoute,
            "Retry requires two fresh living fixes at the saved spawn")
        state.Arrived(1300)
        state.Observe(plan, 1400, "Hero", 0, True, Farm)
        check(state.Observe(plan, 1500, "Hero", 0, True, Farm) = RespawnAction.ClickRespawn, "Death during arrival is recoverable")
        state.Observe(plan, 1600, "Hero", 25, False, Spawn)
        state.Observe(plan, 1700, "Hero", 25, False, Spawn)
        state.WaitForWaypoint(Farm, 3, 1800)
        state.Observe(plan, 1900, "Hero", 0, True, Nothing)
        check(state.Observe(plan, 2000, "Hero", 0, True, Nothing) = RespawnAction.None AndAlso
            state.Phase = RespawnPhase.Paused AndAlso state.RetryingDeath, "Two failed retries hold the next dialog and stop the loop")

        state = Walking(plan)
        state.WaitForWaypoint(Farm, 3, 350)
        state.Observe(plan, 400, "Hero", 0, True, Nothing, autoRespawn:=False)
        check(state.Observe(plan, 500, "Hero", 0, True, Nothing, autoRespawn:=False) = RespawnAction.None AndAlso
            state.Phase = RespawnPhase.AwaitSpawn AndAlso state.FollowingOrdinaryRespawn,
            "Auto-respawn off waits for the player even while rejoining a waypoint")
        state.Observe(plan, 600, "Hero", 20, False, Farm, autoRespawn:=False)
        check(state.Observe(plan, 700, "Hero", 20, False, Farm, autoRespawn:=False) = RespawnAction.StartRoute AndAlso
              state.Phase = RespawnPhase.Walking,
            "A manual respawn already at the farm can join there and still requires arrival confirmation")
        state = Walking(plan)
        state.Observe(plan, 400, "Hero", 0, True, Nothing)
        check(state.Observe(plan, 500, "Other", 0, True, Nothing) = RespawnAction.None AndAlso state.Phase = RespawnPhase.Paused,
              "A different character cannot inherit the return click")
        state = Walking(plan)
        state.Observe(plan, 400, "Hero", 0, True, Nothing)
        state.Observe(plan, 500, "Hero", 0, True, Nothing)
        state.Observe(plan, 600, "Hero", 90, False, Spawn, "Another map")
        check(state.Phase = RespawnPhase.Paused, "A different map cannot inherit the saved route after death")
        CheckRouteKeys(check)
    End Sub

    Private Sub CheckRouteKeys(check As Action(Of Boolean, String))
        Using session As New MobFilterCombatChecks.Session()
            Dim nav = DirectCast(session.Field("_map"), MapNavigator)
            Dim plan = DirectCast(GetType(MapNavigator).GetField("_returnPlan", Members).GetValue(nav), RespawnPlan)
            plan.Enabled = True
            plan.Route = New List(Of Point) From {Spawn, New Point(106, 202), Farm}
            Dim state = Walking(plan, Environment.TickCount64 - 300)
            GetType(MapNavigator).GetField("_returnState", Members).SetValue(nav, state)
            GetType(MapNavigator).GetField("_targets", Members).SetValue(nav, New Queue(Of Point)({Farm}))
            Dim reading = GetType(MapNavigator).GetNestedType("NavigationReading", BindingFlags.NonPublic)
            Dim sample = Activator.CreateInstance(reading, True)
            Dim put As Action(Of String, Object) = Sub(name, value) reading.GetField(name).SetValue(sample, value)
            GetType(MapNavigator).GetField("_latestReading", Members).SetValue(nav, sample)
            put("Hp", 20)
            put("Mana", 0)
            put("Character", "Hero")
            put("MapName", RespawnPlan.BuiltInMap)
            put("Position", Spawn)
            put("Prompt", False)
            put("CanRequestMap", True)
            put("MapPanelVisible", True)
            put("InventoryInspected", True)
            For Each rule In {session.Rules.HealthPixel, session.Rules.ManaPixel}
                rule.Enabled = True
                rule.Bar = New BarCalibration With {.StartBelow = 35, .RecoverTo = 75}
            Next
            session.Rules.HealthPixel.Key = "9"
            session.Rules.ManaPixel.Key = "0"
            session.Rules.CriticalPixel.Enabled = True
            session.Rules.CriticalPixel.Key = "F"
            session.Rules.CriticalPixel.Bar = New BarCalibration()
            session.Rules.BuffPixel.Enabled = True
            session.Rules.BuffPixel.Key = "F3"
            session.Due()
            Dim lastFrame As Long
            Dim tick As Action = Sub()
                ' These calls represent fresh frames. Three milliseconds can
                ' still fall within the same Windows TickCount64 interval.
                If Not Threading.SpinWait.SpinUntil(Function() Environment.TickCount64 > lastFrame, 1000) Then Throw New TimeoutException()
                lastFrame = Environment.TickCount64
                put("CapturedAt", lastFrame)
                session.Tick()
            End Sub
            Dim received = session.Game.Received
            tick()
            session.Tick()
            session.Tick()
            check(received.Count = 0, "Repeated timer ticks over one low frame do not confirm recovery")
            put("OtherPanelOpen", True)
            tick()
            put("OtherPanelOpen", False)
            tick()
            tick()
            check(received.Count = 0, "An obstructed frame resets potion confirmation")
            tick()
            session.SetField("_deferUntil", 0L)
            session.Tick()
            check(received.SequenceEqual({Keys.D9, Keys.D0}), "Only configured HP and mana fire while attacks, buffs and F stay paused")
            received.Clear()
            tick()
            check(received.Count = 0, "New route frames respect the normal recovery cooldowns")
            Dim stamp As Long, hp, mana As Integer
            Dim valid As Func(Of Boolean) = Function() nav.TryRouteVitals("Hero", Environment.TickCount64, stamp, hp, mana)
            For Each pair In New (Field As String, Invalid As Object)() {
                ("Hp", 0), ("Character", "Other"), ("MapName", "Another map"), ("Prompt", True),
                ("NpcChatOpen", True), ("SkillPanel", New Rectangle(1, 1, 200, 200)),
                ("Inventory", New Rectangle(1, 1, 100, 100)),
                ("MapLayoutAmbiguous", True), ("CapturedAt", Environment.TickCount64 - 1600)}
                Dim original = reading.GetField(pair.Field).GetValue(sample)
                put(pair.Field, pair.Invalid)
                check(Not valid(), $"Route potions require safe {pair.Field} evidence")
                put(pair.Field, original)
            Next
            Dim clock = Environment.TickCount64
            Dim observe As Action = Sub()
                clock += 100
                put("CapturedAt", clock)
                DirectCast(GetType(MapNavigator).GetMethod("HandleReturn", Members).Invoke(nav, {sample, clock}), Task).GetAwaiter().GetResult()
            End Sub
            state.Observe(plan, clock, "Hero", 20, False, Spawn)
            put("Hp", 0)
            observe()
            put("Hp", 20)
            observe()
            check(state.RecheckingHealth AndAlso nav.BlocksCombat, "The first living fix after zero HP still holds movement and combat")
            observe()
            check(nav.ReturningToFarm AndAlso Not state.RetryingDeath AndAlso
                  GetType(MapNavigator).GetField("_targets", Members).GetValue(nav) IsNot Nothing AndAlso received.Count = 0,
                  "A single false zero keeps the pending leg after two fresh, unchanged living fixes")
            state.WaitForWaypoint(Farm, 3, clock)
            check(Not valid() AndAlso nav.OwnsRespawnClick, "A waypoint hold stops potions and retains exclusive death handling")

            ' A simultaneous ordinary notification cannot replace the route state,
            ' and lingering Aceptar frames must post exactly once.
            session.Game.ClientSize = MapNavigator.GameSize
            session.Account.ReportCharacterDeath()
            Dim respawnClicks As Integer
            AddHandler nav.RespawnRequested, Sub() respawnClicks += 1
            put("Hp", 0)
            put("Prompt", True)
            put("RespawnButton", New Point(500, 380))
            observe()
            check(respawnClicks = 0 AndAlso state.Phase = RespawnPhase.ConfirmDeath AndAlso
                  GetType(MapNavigator).GetField("_targets", Members).GetValue(nav) Is Nothing,
                  "The first death frame clears the pending leg without clicking")
            observe()
            observe()
            check(respawnClicks = 1 AndAlso nav.OwnsRespawnClick AndAlso nav.CheckingSpawn,
                  "Only the map controller posts Aceptar for a repeated death")
            put("Hp", 15)
            put("Prompt", False)
            put("RespawnButton", Nothing)
            observe()
            observe()
            check(nav.ReturningToFarm AndAlso nav.BlocksCombat AndAlso respawnClicks = 1,
                  "Two matching respawn frames rebuild the original route with combat still held")
        End Using
    End Sub
End Module
