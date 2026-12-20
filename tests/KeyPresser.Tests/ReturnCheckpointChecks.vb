Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Text.Json
Imports TantraBot

Friend Module ReturnCheckpointChecks
    Private Const Flags As BindingFlags = BindingFlags.NonPublic Or BindingFlags.Instance
    Private Const Owner As String = "ReturningHero"
    Private Const Town As String = RespawnPlan.BuiltInMap
    Private ReadOnly Pending As New Point(140, 100)
    Private ReadOnly Origin As New Point(127, 100)

    Private Function Navigator(folder As String, Optional slot As Integer = 3, Optional enabled As Boolean = True,
                               Optional character As String = Owner, Optional radius As Integer = 5) As MapNavigator
        Dim window As New LauncherWindowNumbering.NumberedLauncher With {.Number = slot}
        Dim nav As New MapNavigator(window, Path.Combine(folder, $"map-{slot}.json"), Function() False, Function() False)
        nav.BindReturn(Function() True, Function() Rectangle.Empty, Function() 0, Function() False, Function() True, Function() character)
        Dim plan As New RespawnPlan With {.Enabled = enabled, .FarmRadius = radius,
            .Route = New List(Of Point) From {New Point(100, 100), New Point(120, 100), Pending, New Point(160, 100)}}
        plan.ForMap(Town).UseWasd = False
        GetType(MapNavigator).GetField("_returnPlan", Flags).SetValue(nav, plan)
        Return nav
    End Function

    Private Sub Observe(nav As MapNavigator, p As Point, stamp As Long, Optional townName As String = Town, Optional age As Long = 0)
        Dim reading = GetType(MapNavigator).GetNestedType("NavigationReading", BindingFlags.NonPublic)
        Dim sample = Activator.CreateInstance(reading, True)
        reading.GetField("Character").SetValue(sample, Owner)
        reading.GetField("MapName").SetValue(sample, townName)
        reading.GetField("Position").SetValue(sample, p)
        reading.GetField("CapturedAt").SetValue(sample, stamp - age)
        reading.GetField("Hp").SetValue(sample, 80)
        reading.GetField("Prompt").SetValue(sample, False)
        reading.GetField("MapPanelVisible").SetValue(sample, True)
        reading.GetField("MapPanel").SetValue(sample, New Rectangle(510, 0, 514, 520))
        reading.GetField("ReadoutArea").SetValue(sample, MapNavigator.MapArea)
        reading.GetField("CoordinateStrip").SetValue(sample, New Rectangle(516, 503, 80, 13))
        reading.GetField("InventoryInspected").SetValue(sample, True)
        DirectCast(GetType(MapNavigator).GetMethod("HandleReturn", Flags).Invoke(nav, {sample, stamp}), Task).GetAwaiter().GetResult()
    End Sub

    Friend Sub Run(check As Action(Of Boolean, String), folder As String)
        Dim fileName = Path.Combine(folder, "return-checkpoint-3.json")
        Using original = Navigator(folder)
            check(original.RestoreInterruptedWaypoint(Owner, Town, Pending, Origin), "Legacy handoff still arms a return")
            Dim stamp = Environment.TickCount64 + 100
            Observe(original, Origin, stamp)
            Observe(original, Origin, stamp + 100)
            check(original.ReturningToFarm AndAlso File.Exists(fileName), "A verified walk writes its pending leg to the numbered slot")
        End Using
        Dim saved = JsonSerializer.Deserialize(Of ReturnCheckpoint)(File.ReadAllBytes(fileName))
        check(saved.Character = Owner AndAlso saved.NextIndex = 2 AndAlso saved.Position.Equals(Origin) AndAlso
              Not saved.Fresh(2, saved.SavedUtc) AndAlso Not saved.Fresh(3, saved.SavedUtc.AddMinutes(16)) AndAlso
              Not saved.Fresh(3, saved.SavedUtc.AddSeconds(-1)), "Only a fresh checkpoint belonging to the same slot can be restored")
        Using other = Navigator(folder, 4), disabled = Navigator(folder, enabled:=False)
            other.RestoreReturnCheckpoint(Owner, Owner)
            disabled.RestoreReturnCheckpoint(Owner, Owner)
            check(Not other.BlocksCombat AndAlso Not disabled.BlocksCombat, "Other slots and disabled returns cannot take over a checkpoint")
        End Using
        Using resumed = Navigator(folder)
            resumed.RestoreReturnCheckpoint("", Owner)
            check(resumed.CheckpointNeedsOwner AndAlso resumed.BlocksCombat AndAlso Not resumed.ReturnPolling(),
                  "An unverified account cannot walk or attack during restore")
            resumed.RestoreReturnCheckpoint(Owner, Owner)
            Dim p As New Point(130, 101), stamp = Environment.TickCount64 + 100
            Observe(resumed, p, stamp)
            Observe(resumed, p, stamp)
            Observe(resumed, p, stamp + 100, age:=1800)
            Observe(resumed, p, stamp + 200)
            check(resumed.WaitingForWaypoint AndAlso resumed.BlocksCombat, "A repeated or stale frame cannot confirm a restored leg")
            Observe(resumed, p, stamp + 300)
            check(resumed.ReturningToFarm AndAlso resumed.BlocksCombat, "Two fresh fixes on the same leg resume after a small position change")
            Dim state = DirectCast(GetType(MapNavigator).GetField("_returnState", Flags).GetValue(resumed), RespawnState)
            state.Arrived(stamp + 310)
            Observe(resumed, New Point(160, 100), stamp + 400)
            Observe(resumed, New Point(160, 100), stamp + 500)
            check(Not resumed.BlocksCombat AndAlso Not File.Exists(fileName), "Arrival clears the checkpoint after two farm confirmations")
        End Using
        saved.Save(fileName)
        Using canceled = Navigator(folder)
            canceled.RestoreReturnCheckpoint(Owner, Owner)
            canceled.ClearReturnCheckpoint()
            check(Not File.Exists(fileName), "Explicit cancellation removes the pending return")
        End Using
        saved.Save(fileName)
        Using changed = Navigator(folder, radius:=6)
            changed.RestoreReturnCheckpoint(Owner, Owner)
            check(Not changed.WaitingForWaypoint AndAlso Not File.Exists(fileName), "A route revision invalidates the old checkpoint")
        End Using
        saved.Save(fileName)
        Using different = Navigator(folder, character:="Other")
            different.RestoreReturnCheckpoint("Other", "Other")
            check(Not different.WaitingForWaypoint AndAlso Not File.Exists(fileName), "Another character cannot take over a return")
        End Using
        saved.Save(fileName)
        Using changed = Navigator(folder)
            changed.RestoreReturnCheckpoint(Owner, Owner)
            Observe(changed, Origin, Environment.TickCount64 + 100, RespawnPlan.JinaMap)
            check(Not changed.ReturningToFarm AndAlso Not File.Exists(fileName), "A changed map invalidates a saved walk")
        End Using
        Dim valid = JsonSerializer.Serialize(saved)
        For Each invalid In {"{", New String(" "c, 17000), valid.Replace("""Hold"":false,", ""),
                             valid.Replace("""NextIndex"":2", """NextIndex"":2147483647"),
                             valid.Replace("""X"":127", """X"":-2147483648")}
            File.WriteAllText(fileName, invalid)
            Using bad = Navigator(folder)
                bad.RestoreReturnCheckpoint(Owner, Owner)
                check(Not bad.WaitingForWaypoint AndAlso Not bad.ReturningToFarm AndAlso Not File.Exists(fileName),
                      "Malformed, oversized or out-of-bounds checkpoints cannot arm a walk")
            End Using
        Next
        Dim leg As New ReturnCheckpoint With {.NextIndex = 1, .Position = New Point(116, 100)}
        Dim road As New List(Of Point) From {New Point(100, 100), New Point(120, 100), Pending}
        check(leg.RejoinIndex(road, New Point(124, 100)) = 2 AndAlso leg.RejoinIndex(road, Pending) = -1,
              "One short forward overshoot can rejoin without jumping to a distant waypoint")
        leg.Hold = True
        check(leg.RejoinIndex(road, New Point(116, 100)) = -1, "A manual hold cannot rejoin midway along the saved leg")
        leg.Hold = False
        road.Add(New Point(110, 100))
        check(leg.RejoinIndex(road, New Point(115, 100)) = -1, "Overlapping legs cannot authorize an automatic rejoin")
        Dim portal = ShambalaRoute.Waypoints()
        leg.NextIndex = portal.IndexOf(ShambalaRoute.Landing)
        leg.Position = ShambalaRoute.Entry
        check(leg.RejoinIndex(portal, ShambalaRoute.Entry) = -1 AndAlso leg.RejoinIndex(portal, ShambalaRoute.Landing) = -1,
              "A discontinuity cannot turn the Shambala portal into a walking leg")
        CheckFirstWaypoint(folder, check)
    End Sub

    Private Sub CheckFirstWaypoint(folder As String, check As Action(Of Boolean, String))
        Const map As String = RespawnPlan.JinaMap
        For Each scenario In {"legacy", "outside", "displaced", "mouse hold"}
            Using nav = Navigator(folder)
                Dim plan = DirectCast(GetType(MapNavigator).GetField("_returnPlan", Flags).GetValue(nav), RespawnPlan)
                Dim path As New ReturnMap With {.SpawnRadius = 25, .FarmRadius = 7, .UseWasd = True,
                    .Route = New List(Of Point) From {New Point(319, 819), New Point(294, 819), New Point(269, 819)}}
                plan.SetMap(map, path)
                Dim saved As New ReturnCheckpoint With {.Slot = 3, .Character = Owner, .MapName = map,
                    .NextIndex = 0, .Position = New Point(333, 826), .Hold = True, .SavedUtc = DateTime.UtcNow,
                    .Revision = ReturnCheckpoint.Signature(path, scenario <> "mouse hold")}
                Dim fileName = ReturnCheckpoint.FileFor(folder, 3)
                saved.Save(fileName)
                nav.RestoreReturnCheckpoint(Owner, Owner)
                Dim current = If(scenario = "outside", New Point(344, 826),
                                 If(scenario = "displaced", New Point(324, 826), New Point(334, 826)))
                Dim stamp = Environment.TickCount64 + 100
                Observe(nav, current, stamp, map)
                Observe(nav, current, stamp, map)
                check(nav.WaitingForWaypoint AndAlso nav.BlocksCombat, $"One captured frame cannot release the first waypoint ({scenario})")
                Observe(nav, current, stamp + 100, map)
                If scenario = "legacy" OrElse scenario = "mouse hold" Then
                    Dim pending = DirectCast(GetType(MapNavigator).GetField("_targets", Flags).GetValue(nav), Queue(Of Point))
                    check(nav.ReturningToFarm AndAlso pending.Peek() = path.Route.First() AndAlso
                          ReturnCheckpoint.Load(fileName).Revision = ReturnCheckpoint.Signature(path),
                          $"A verified {scenario} stall retries the first point by mouse and saves the new mode")
                Else
                    check(nav.WaitingForWaypoint AndAlso nav.BlocksCombat, $"First waypoint retains its hold ({scenario})")
                End If
                nav.ClearReturnCheckpoint()
            End Using
        Next
    End Sub
End Module
