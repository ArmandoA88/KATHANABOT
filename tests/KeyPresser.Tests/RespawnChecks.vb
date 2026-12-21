Imports System.Drawing
Imports TantraBot

Friend Module RespawnChecks
    Public Sub Run(check As Action(Of Boolean, String))
        ReturnSurvivalChecks.Run(check)
        CheckWalkingWaypoints(check)
        FarmRouteStoreChecks.Run(check)
        JinaLandmarkChecks.Run(check)
        JinaRoadChecks.Run(check)
        MandaraRoadChecks.Run(check)
        ShambalaPortalReaderChecks.Run(check)
        ShambalaSteeringChecks.Run(check)
        JinaCameraChecks.Run(check)
        MapRequestFrameChecks.Run(check)
        MapResizeChecks.Run(check)
        ReturnInventoryChecks.Run(check)
        ReturnInventoryRecoveryChecks.Run(check)
        GMNoticeChecks.Run(check)
        CoveredGroundStepChecks.Run(check)
        GroundSteeringChecks.Run(check)
        ShortStepChecks.Run(check)
        FarmObstacleChecks.Run(check)
        FarmControlChecks.Run(check)
        RotatingFarmChecks.Run(check)
        FarmAlternativeChecks.Run(check)
        FarmDiagnosticChecks.Run(check)
        SpawnApproachChecks.Run(check)
        BreadcrumbRoadChecks.Run(check)
        BreadcrumbJoinChecks.Run(check)
        WalkingWaypointChecks.Run(check)
        RouteCameraChecks.Run(check)
        WaypointRecoveryChecks.Run(check)
        Dim spawn As New Drawing.Point(100, 200), farm As New Drawing.Point(112, 206)
        Dim plan As New RespawnPlan With {.Route = New List(Of Drawing.Point) From {spawn, New Drawing.Point(106, 202), farm}}
        CheckOrdinaryIdentity(check, plan, spawn)
        CheckPlaybackReadLoss(check, plan)
        CheckLivingArrival(check)
        Dim state As New RespawnState
        Dim dead As Action = Sub()
            state.Observe(plan, 1000, "Test", 82, False, farm)
            state.Observe(plan, 1400, "Test", 0, False, Nothing)
            check(state.Phase = RespawnPhase.ConfirmDeath, "Zero HP suspends combat before a respawn click")
            check(state.Observe(plan, 1800, "", Nothing, True, Nothing) = RespawnAction.None, "One death message cannot click")
            state.Observe(plan, 2200, "", Nothing, Nothing, Nothing)
            check(state.Observe(plan, 2600, "", Nothing, True, Nothing) = RespawnAction.None, "Unreadable frame breaks confirmation")
            check(state.Observe(plan, 3000, "", Nothing, True, Nothing) = RespawnAction.ClickRespawn, "Second matching death message clicks once")
            check(state.Observe(plan, 3400, "", Nothing, True, Nothing) = RespawnAction.None, "Persistent prompt cannot click again")
        End Sub
        Dim walk As Action = Sub()
            dead()
            check(state.Observe(plan, 4000, "Test", 25, False, spawn) = RespawnAction.None, "Wait for stable respawn coordinates")
            check(state.Observe(plan, 4400, "Test", 25, False, spawn) = RespawnAction.StartRoute, "Start only at the registered spawn")
        End Sub
        walk()
        check(state.Observe(plan, 4800, "Test", 40, False, spawn) = RespawnAction.AdvanceRoute, "Healthy matching character may take one return step")
        state.Arrived(5000)
        state.Observe(plan, 5400, "Test", 1, False, farm)
        check(state.Phase = RespawnPhase.AwaitArrival, "One living farm reading still needs confirmation")
        state.Observe(plan, 5800, "Test", 1, False, farm)
        check(state.Phase = RespawnPhase.Monitoring, "Two fresh readings at 1% HP restore combat after an automatic return")
        state = New RespawnState()
        walk()
        state.Observe(plan, 5000, "Test", 0, False, spawn)
        check(state.Phase = RespawnPhase.ConfirmDeath AndAlso state.RetryingDeath, "Zero HP on the road suspends movement until the new death is confirmed")
        state = New RespawnState()
        dead()
        Dim outsideRoute = farm + New Size(61, 0)
        state.Observe(plan, 4000, "Test", 80, False, outsideRoute)
        state.Observe(plan, 4400, "Test", 80, False, outsideRoute)
        check(state.Phase = RespawnPhase.AwaitSavedSpawn AndAlso state.Notice.Contains("100 / 200") AndAlso state.ActiveRoute Is Nothing,
              "A respawn outside every breadcrumb radius reports where the walk can start")
        state = New RespawnState()
        dead()
        state.Observe(plan, 4000, "Other", 65, False, spawn)
        check(state.Phase = RespawnPhase.Paused, "Character switch cancels recovery")
        state = New RespawnState()
        state.Observe(plan, 1000, "Test", 60, False, farm)
        state.Observe(plan, 1400, "", Nothing, False, Nothing)
        check(state.Phase = RespawnPhase.Monitoring, "A hidden HUD alone does not trigger death")
        state.Observe(plan, 1800, "Test", 60, True, Nothing)
        check(state.Observe(plan, 2200, "Test", 60, True, Nothing) = RespawnAction.None, "Positive HP prevents a respawn click")
        state.Observe(plan, 40000, "", Nothing, Nothing, Nothing)
        check(state.Phase = RespawnPhase.Paused, "Missing confirmation times out with combat paused")
        state = New RespawnState()
        state.Observe(plan, 1000, "Test", 80, False, farm)
        check(state.HasRecentRoute(plan, 1400) AndAlso Not state.HasRecentRoute(plan, 20000),
              "Return owns the death prompt only while the matching character's map evidence is fresh")
        state.Observe(plan, 21000, "Test", 80, False, Nothing, "")
        state.Observe(plan, 21400, "Test", 0, True, Nothing, "")
        check(state.Observe(plan, 21800, "Test", 0, True, Nothing, "") = RespawnAction.None AndAlso state.Phase = RespawnPhase.Monitoring,
              "An unknown pre-death map leaves the Aceptar click with the ordinary death monitor")
        state.Observe(plan, 22000, "Test", 80, False, farm, "New map")
        state.Observe(plan, 22400, "Test", 0, True, Nothing, "")
        check(Not state.HasRecentRoute(plan, 22800) AndAlso state.Phase = RespawnPhase.Monitoring,
              "A recognized map with no saved path can still record its first return after death")

        Using image As New Bitmap(160, 90)
            Using g = Graphics.FromImage(image)
                g.Clear(Color.Black)
                g.DrawString("Character defeated", SystemFonts.MessageBoxFont, Brushes.White, 2, 4)
                g.DrawString("Revive", SystemFonts.MessageBoxFont, Brushes.White, 63, 55)
            End Using
            plan.Message = PromptPattern.Learn(image, New Rectangle(0, 0, 145, 30))
            plan.Button = PromptPattern.Learn(image, New Rectangle(60, 50, 70, 28))
            check(plan.Ready(), "Distinct message and respawn-button patterns can arm the saved route")
            Dim frame As New GameTextReading With {.CapturedArea = New Rectangle(0, 0, 160, 90), .Pixels = New Integer(160 * 90 - 1) {}}
            For y = 0 To image.Height - 1
                For x = 0 To image.Width - 1
                    frame.Pixels(y * image.Width + x) = image.GetPixel(x, y).ToArgb()
                Next
            Next
            check(plan.Message.Matches(frame) AndAlso plan.Button.Matches(frame), "Calibrated prompt matches its captured labels")
            Array.Clear(frame.Pixels, 0, 160 * 30)
            check(Not plan.Message.Matches(frame) AndAlso plan.Button.Matches(frame), "A shared button alone cannot match a different dialog")
            Dim stored = System.Text.Json.JsonSerializer.Serialize(plan)
            Dim restored = System.Text.Json.JsonSerializer.Deserialize(Of RespawnPlan)(stored)
            check(restored.Ready() AndAlso restored.Route.SequenceEqual(plan.Route) AndAlso restored.Button.Matches(frame),
                  "Return route and learned button survive persistence")
            CheckMapRoutes(check, plan, frame)
        End Using
    End Sub

    Private Sub CheckOrdinaryIdentity(check As Action(Of Boolean, String), plan As RespawnPlan, spawn As Point)
        Dim state As New RespawnState
        state.AwaitOrdinaryRespawn("", 1000)
        state.Observe(plan, 1300, "Test", 75, False, spawn)
        state.Observe(plan, 1700, "Test", 75, False, spawn)
        check(state.Phase = RespawnPhase.AwaitSpawn AndAlso state.ActiveRoute Is Nothing,
              "A native death without an identified character waits for account HUD confirmation before selecting a saved route")
        state.ConfirmOrdinaryIdentity("Test")
        state.Observe(plan, 2100, "Test", 75, False, spawn)
        check(state.Observe(plan, 2500, "Test", 75, False, spawn) = RespawnAction.StartRoute,
              "A confirmed native identity and two matching spawn samples unlock that character's route")
        state = New RespawnState()
        state.AwaitOrdinaryRespawn("Test", 3000)
        state.Observe(plan, 3400, "Other", 75, False, spawn)
        check(state.Phase = RespawnPhase.Paused AndAlso state.ActiveRoute Is Nothing,
              "A different living character cannot move on the ordinary death handoff")
        state = New RespawnState()
        state.AwaitOrdinaryRespawn("Test", 4000)
        Dim wrongSpawn = New Point(plan.Route.Last().X + 61, spawn.Y)
        state.Observe(plan, 4400, "Test", 75, False, wrongSpawn)
        check(state.Observe(plan, 4800, "Test", 75, False, wrongSpawn) = RespawnAction.WaitForSavedSpawn AndAlso
              state.Phase = RespawnPhase.AwaitSavedSpawn AndAlso state.ActiveRoute Is Nothing,
              "Ordinary Aceptar outside the registered spawn holds combat and waits for the player to reposition")
        state.DashboardNoticeAcknowledged = True
        check(state.Observe(plan, 90000, "Test", 75, False, wrongSpawn) = RespawnAction.None AndAlso
              state.DashboardNoticeAcknowledged AndAlso state.ActiveRoute Is Nothing,
              "Waiting outside the saved spawn for over a minute leaves the dismissed warning quiet")
        state.Observe(plan, 90400, "Test", 75, False, spawn)
        check(state.Observe(plan, 90600, "Test", 75, False, spawn, capturedAt:=90400) = RespawnAction.None,
              "Repeating the same captured frame cannot start the waiting route")
        check(state.Observe(plan, 93000, "Test", 75, False, spawn) = RespawnAction.None,
              "A long observation gap requires a new pair of stable spawn readings")
        state.Observe(plan, 93200, "", Nothing, Nothing, Nothing)
        check(state.Observe(plan, 93500, "Test", 75, False, spawn) = RespawnAction.None AndAlso
              state.Observe(plan, 93900, "Test", 75, False, spawn) = RespawnAction.StartRoute,
              "Two fresh living readings at the saved spawn after a HUD gap automatically start the return")
        state = New RespawnState()
        state.AwaitOrdinaryRespawn("Test", 1000)
        state.Observe(plan, 40000, "", Nothing, True, Nothing)
        state.Observe(plan, 60000, "Test", 75, False, spawn)
        check(state.Observe(plan, 60400, "Test", 75, False, spawn) = RespawnAction.StartRoute,
              "The player can leave Aceptar visible for over 45 seconds and still follow the saved route after clicking")
    End Sub

    Private Sub CheckPlaybackReadLoss(check As Action(Of Boolean, String), plan As RespawnPlan)
        Dim spawn = plan.Route.First(), middle = plan.Route(1), farm = plan.Route.Last()
        Dim startReturn As Func(Of RespawnState) =
            Function()
                Dim result As New RespawnState()
                result.AwaitOrdinaryRespawn("Test", 1000)
                result.Observe(plan, 1400, "Test", 75, False, spawn)
                result.Observe(plan, 1800, "Test", 75, False, spawn)
                Return result
            End Function
        Dim state = startReturn()
        state.Observe(plan, 2200, "Test", 75, False, Nothing, "")
        state.Observe(plan, 720000, "", Nothing, Nothing, Nothing, "")
        check(state.Phase = RespawnPhase.Walking AndAlso state.Notice.Contains($"{farm.X} / {farm.Y}"),
              "A long coordinate outage holds the active walk and names its farm destination")
        check(state.Observe(plan, 720400, "Test", 75, False, middle) = RespawnAction.None AndAlso
              state.Observe(plan, 720700, "Test", 75, False, middle, capturedAt:=720400) = RespawnAction.None AndAlso
              state.Observe(plan, 720800, "Test", 75, False, middle) = RespawnAction.AdvanceRoute,
              "Two fresh matching readings resume the walk where the character settled")
        state.Arrived(721000)
        state.Observe(plan, 721400, "Test", 75, False, farm)
        state.Observe(plan, 721800, "Test", 75, False, Nothing, "")
        state.Observe(plan, 820000, "Test", 1, False, farm)
        check(state.Phase = RespawnPhase.AwaitArrival, "A missing map at the endpoint keeps combat suspended during reacquisition")
        state.Observe(plan, 820400, "Test", 1, False, farm)
        check(state.Phase = RespawnPhase.Monitoring, "Two fresh living farm readings complete the return after a long read outage")
        For Each change In {"character", "map", "death"}
            state = startReturn()
            state.Observe(plan, 2200, "Test", 75, False, Nothing, "")
            state.Observe(plan, 770000, If(change = "character", "Other", "Test"), If(change = "death", 0, 75),
                          change = "death", middle, If(change = "map", "Other map", RespawnPlan.BuiltInMap))
            check(state.Phase = If(change = "death", RespawnPhase.ConfirmDeath, RespawnPhase.Paused),
                  $"A {change} during a coordinate outage stops travel pending verification")
        Next
    End Sub

    Private Sub CheckLivingArrival(check As Action(Of Boolean, String))
        Const map As String = RespawnPlan.JinaMap
        Dim plan As New RespawnPlan With {.ResumeHp = 50}
        Dim path = JinaRoute.Create()
        path.ResumeHp = 100
        plan.OtherMaps.Add(map, path)
        Dim nearby As New Point(196, 819)
        Dim atFarm As Func(Of RespawnState) =
            Function()
                Dim result As New RespawnState()
                result.RestoreRouteIdentity("Test", map, path)
                result.Arrived(1000)
                Return result
            End Function

        Dim state = atFarm()
        state.Observe(plan, 1400, "Test", 1, False, nearby, map)
        state.Observe(plan, 1600, "Test", 1, False, nearby, map, capturedAt:=1400)
        check(state.Phase = RespawnPhase.AwaitArrival, "A repeated frame at 196/819 cannot confirm the Jina farm")
        state.Observe(plan, 3500, "Test", 1, False, nearby, map, capturedAt:=1800)
        check(state.Phase = RespawnPhase.AwaitArrival, "A stale living frame cannot release combat")
        state.Observe(plan, 65000, "Test", 1, False, nearby, map)
        check(state.Phase = RespawnPhase.AwaitArrival, "Arrival still accepts a fresh pair after the former 60-second timeout")
        state.Observe(plan, 65400, "Test", 1, False, nearby, map)
        check(state.Phase = RespawnPhase.Monitoring, "Jina resumes at 196/819 with 1% HP despite legacy account and map thresholds")

        For Each missing In {"HP", "character", "map", "coordinates", "prompt"}
            state = atFarm()
            state.Observe(plan, 1400, "Test", 1, False, nearby, map)
            state.Observe(plan, 1800, If(missing = "character", "", "Test"), If(missing = "HP", CType(Nothing, Integer?), 1),
                          If(missing = "prompt", CType(Nothing, Boolean?), False), If(missing = "coordinates", CType(Nothing, Point?), nearby),
                          If(missing = "map", "", map))
            state.Observe(plan, 2200, "Test", 1, False, nearby, map)
            check(state.Phase = RespawnPhase.AwaitArrival, $"An unreadable {missing} breaks the arrival confirmation pair")
            state.Observe(plan, 2600, "Test", 1, False, nearby, map)
            check(state.Phase = RespawnPhase.Monitoring, $"Two fresh living readings resume combat once {missing} is readable")
        Next

        For Each change In {"zero HP", "death prompt", "character", "map", "outside farm"}
            state = atFarm()
            state.Observe(plan, 1400, "Test", 1, False, nearby, map)
            state.Observe(plan, 1800, If(change = "character", "Other", "Test"), If(change = "zero HP", 0, 1),
                          change = "death prompt", If(change = "outside farm", New Point(201, 819), nearby),
                          If(change = "map", RespawnPlan.BuiltInMap, map))
            Dim possibleDeath = change = "zero HP" OrElse change = "death prompt"
            check(state.Phase = If(possibleDeath, RespawnPhase.ConfirmDeath, RespawnPhase.Paused),
                  $"A change at arrival keeps combat suspended ({change})")
        Next
    End Sub

    Private Sub CheckWalkingWaypoints(check As Action(Of Boolean, String))
        Dim straight = Enumerable.Range(0, 61).Select(Function(x) New Point(x, 0))
        Dim aroundCorner = Enumerable.Range(1, 5).Select(Function(y) New Point(60, y))
        Dim backtrack = Enumerable.Range(1, 5).Select(Function(i) New Point(60, 5 - i))
        Dim diagonal = Enumerable.Range(1, 3).Select(Function(i) New Point(60 + i, i))
        Dim raw = straight.Concat(aroundCorner).Concat(backtrack).Concat(diagonal).ToArray()
        Dim map As New ReturnMap With {.Route = raw.ToList()}
        Dim walk = map.WalkingWaypoints()
        check(walk.SequenceEqual({New Point(0, 0), New Point(25, 0), New Point(50, 0), New Point(60, 0),
                                 New Point(60, 5), New Point(60, 0), New Point(63, 3)}),
              "Playback simplifies straight runs and retains the turn, reversal and diagonal endpoint")
        check(Enumerable.Range(1, walk.Count - 1).All(Function(i) RespawnPlan.Distance(walk(i - 1), walk(i)) <= 25) AndAlso
              map.Route.SequenceEqual(raw), "Playback uses legs of at most 25 units for a dense trail and preserves every raw breadcrumb")
    End Sub

    Private Sub CheckMapRoutes(check As Action(Of Boolean, String), plan As RespawnPlan, frame As GameTextReading)
        Const map = "Second map"
        Dim safe = plan.Route.First(), farm As New Drawing.Point(safe.X, safe.Y + 18)
        Dim path As New ReturnMap With {.Landmark = plan.Button, .SpawnRadius = 2, .FarmRadius = 3,
            .Route = New List(Of Drawing.Point) From {safe, farm}}
        plan.OtherMaps.Add(map, path)
        check(MapNavigator.IdentifyMap(frame, Nothing, plan) = map, "A learned landmark identifies its map without Mandara artwork")
        Dim shift As New Size(45, 70)
        Dim movedFrame As New GameTextReading With {.ClientSize = MapNavigator.GameSize, .Pixels = frame.Pixels,
            .CapturedArea = New Rectangle(frame.CapturedArea.Location + shift, frame.CapturedArea.Size)}
        Dim movedReadout As New GameTextReading With {.ClientSize = MapNavigator.GameSize,
            .CapturedArea = New Rectangle(MapNavigator.MapArea.Location + shift, MapNavigator.MapArea.Size)}
        check(MapNavigator.IdentifyMap(movedFrame, movedReadout, plan) = map AndAlso
              Not path.Landmark.Matches(movedFrame), "A moved map resolves the saved landmark relative to its coordinate readout")
        plan.OtherMaps.Add("Conflicting map", path)
        check(MapNavigator.IdentifyMap(frame, Nothing, plan) = "", "Ambiguous landmarks never select a route")
        check(MapNavigator.IdentifyMap(movedFrame, movedReadout, plan) = "", "Two matching landmarks on a moved map remain ambiguous")
        plan.OtherMaps.Remove("Conflicting map")
        Dim dead As Func(Of RespawnState) = Function()
            Dim result As New RespawnState()
            result.Observe(plan, 1000, "Test", 90, False, farm, map)
            result.Observe(plan, 1400, "Test", 0, True, Nothing, "")
            result.Observe(plan, 1800, "Test", 0, True, Nothing, "")
            Return result
        End Function
        Dim state = dead()
        state.Observe(plan, 2200, "Test", 50, False, safe, "Mandara")
        check(state.Observe(plan, 2600, "Test", 50, False, safe, map) = RespawnAction.None,
              "Identical coordinates on two different maps cannot confirm a spawn")
        check(state.Observe(plan, 3000, "Test", 50, False, safe, map) = RespawnAction.StartRoute AndAlso
              state.ActiveRoute Is path AndAlso state.ActiveMap = map, "Respawn selects the safe-zone route for the detected map")
        state.Arrived(3400)
        Dim edge As New Drawing.Point(farm.X + 3, farm.Y)
        state.Observe(plan, 3800, "Test", 80, False, edge, map)
        state.Observe(plan, 4200, "Test", 80, False, edge, map)
        check(state.Phase = RespawnPhase.Monitoring, "Arrival uses the selected map's farming area and radius")
        state = dead()
        Dim outside As New Drawing.Point(safe.X + 3, safe.Y)
        state.Observe(plan, 2200, "Test", 50, False, outside, map)
        state.Observe(plan, 2600, "Test", 50, False, outside, map)
        check(state.Phase = RespawnPhase.AwaitSavedSpawn AndAlso state.ActiveRoute Is Nothing, "Another map's larger spawn radius cannot authorize a return")
        state.Observe(plan, 3000, "Test", 50, False, safe, RespawnPlan.BuiltInMap)
        check(state.Phase = RespawnPhase.Paused AndAlso state.ActiveRoute Is Nothing, "A map change while waiting for the saved spawn pauses recovery")
        state = dead()
        state.Observe(plan, 2200, "Test", 70, False, safe, map)
        state.Observe(plan, 2600, "Test", 70, False, safe, map)
        state.Observe(plan, 3000, "Test", 70, False, safe, "Mandara")
        check(state.Phase = RespawnPhase.Paused, "Changing map during the walk blocks further movement")
        state = dead()
        state.Observe(plan, 2200, "Test", 70, False, safe, "Mandara")
        state.Observe(plan, 2600, "Test", 70, False, safe, "Mandara")
        check(state.Phase = RespawnPhase.Paused, "An unexpected map after death cannot select a different farming zone")
        Dim restored = System.Text.Json.JsonSerializer.Deserialize(Of RespawnPlan)(System.Text.Json.JsonSerializer.Serialize(plan))
        check(restored.Ready() AndAlso restored.ForMap(map).Route.Last() = farm AndAlso restored.ForMap("Mandara").Route.Last() <> farm AndAlso
              restored.ForMap(map).Landmark.Matches(frame), "Each map retains its own waypoints, zones, and landmark after restart")
        CheckRouteEditor(check, restored, map)
    End Sub

    Private Sub CheckRouteEditor(check As Action(Of Boolean, String), plan As RespawnPlan, name As String)
        Dim folder = IO.Directory.CreateTempSubdirectory("NeoMapRoutes-")
        Try
            Dim planFile = IO.Path.Combine(folder.FullName, "return-6.json")
            Dim recording = IO.Path.Combine(folder.FullName, "map-6.json")
            IO.File.WriteAllText(planFile, System.Text.Json.JsonSerializer.Serialize(plan))
            Dim original = plan.Route.ToArray()
            Dim newFarm As New Drawing.Point(original(0).X + 20, original(0).Y)
            Dim route As New MapNavigator.SavedRoute With {.RouteMap = name, .Waypoints = New List(Of Drawing.Point) From {original(0), newFarm}}
            IO.File.WriteAllText(recording, System.Text.Json.JsonSerializer.Serialize(route))
            Using nav As New MapNavigator(New LauncherWindowNumbering.NumberedLauncher(), recording, Function() True)
                Dim flags = Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic
                Dim choice = DirectCast(GetType(MapNavigator).GetField("_mapChoice", flags).GetValue(nav), System.Windows.Forms.ComboBox)
                Dim trail = RespawnRouteRecordingChecks.FindTrail(nav)
                Dim assign = GetType(MapNavigator).GetMethod("UseRecordedRoute", flags)
                assign.Invoke(nav, Nothing)
                Dim files As New FarmRouteStore(planFile)
                check(files.Load().Route.SequenceEqual(original),
                      "The editor rejects a recording made on another map")
                choice.SelectedItem = name
                assign.Invoke(nav, Nothing)
                Dim loaded = files.Load()
                check(loaded.Route.SequenceEqual(original) AndAlso loaded.ForMap(name).Route.SequenceEqual(route.Waypoints),
                      "Assigning a recording changes only its map's return route")
                Dim radius = DirectCast(GetType(MapNavigator).GetField("_spawnRadius", flags).GetValue(nav), System.Windows.Forms.NumericUpDown)
                radius.Value = 5
                choice.SelectedItem = RespawnPlan.BuiltInMap
                check(radius.Value = plan.SpawnRadius, "Switching maps restores the selected safe-zone radius")
                check(trail.TrailMap = RespawnPlan.BuiltInMap AndAlso trail.BreadcrumbCount = original.Length AndAlso
                      trail.LastBreadcrumb.GetValueOrDefault() = original.Last(), "Selecting Mandara displays its saved breadcrumbs")
                choice.SelectedItem = name
                check(radius.Value = 5, "The learned map retains its edited radius")
                check(trail.TrailMap = name AndAlso trail.LastBreadcrumb.GetValueOrDefault() = newFarm,
                      "A learned map shows its own trail even if its spawn matches Mandara's")
                Dim newRoute As New List(Of Point) From {original(0), New Point(original(0).X, original(0).Y + 16)}
                check(nav.SaveRecordedFarmRoute(name, newRoute), "A completed respawn recording can replace the learned map's path")
                check(Not trail.Recording AndAlso trail.BreadcrumbCount = newRoute.Count AndAlso trail.LastBreadcrumb.GetValueOrDefault() = newRoute.Last(),
                      "Replacing the selected map's saved route also refreshes its preview")
                loaded = files.Load()
                check(loaded.Route.SequenceEqual(original) AndAlso loaded.ForMap(name).Route.SequenceEqual(newRoute) AndAlso
                      loaded.ForMap(name).SpawnRadius = 5 AndAlso loaded.ForMap(name).Landmark.Valid(),
                      "Saving a new path retains the other map, landmark and learned map's radii after migration")
                Dim saved = IO.File.ReadAllText(files.RoutePath(name))
                check(Not nav.SaveRecordedFarmRoute("Unknown", newRoute) AndAlso
                      Not nav.SaveRecordedFarmRoute(name, New List(Of Point) From {original(0)}) AndAlso IO.File.ReadAllText(files.RoutePath(name)) = saved,
                      "Unknown maps and incomplete paths cannot overwrite a working route")
            End Using
        Finally
            folder.Delete(True)
        End Try
    End Sub
End Module
