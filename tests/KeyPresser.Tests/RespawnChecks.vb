Imports System.Drawing
Imports TantraBot

Friend Module RespawnChecks
    Public Sub Run(check As Action(Of Boolean, String))
        Dim spawn As New Drawing.Point(100, 200), farm As New Drawing.Point(112, 206)
        Dim plan As New RespawnPlan With {.Route = New List(Of Drawing.Point) From {spawn, New Drawing.Point(106, 202), farm}}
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
        state.Observe(plan, 5400, "Test", 49, False, farm)
        state.Observe(plan, 5800, "Test", 60, False, farm)
        check(state.Phase = RespawnPhase.AwaitArrival, "Low HP cannot count as the first healthy arrival")
        state.Observe(plan, 6200, "Test", 60, False, farm)
        check(state.Phase = RespawnPhase.Monitoring, "Two healthy readings inside the farming area restore combat")
        state = New RespawnState()
        walk()
        state.Observe(plan, 5000, "Test", 0, False, spawn)
        check(state.Phase = RespawnPhase.Paused AndAlso state.Notice = "Died during return", "Second death leaves return paused")
        state = New RespawnState()
        dead()
        state.Observe(plan, 4000, "Test", 80, False, farm)
        state.Observe(plan, 4400, "Test", 80, False, farm)
        check(state.Phase = RespawnPhase.Paused AndAlso state.Notice.Contains("112 / 206"), "Unknown spawn reports coordinates without moving")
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

    Private Sub CheckMapRoutes(check As Action(Of Boolean, String), plan As RespawnPlan, frame As GameTextReading)
        Const map = "Second map"
        Dim safe = plan.Route.First(), farm As New Drawing.Point(safe.X, safe.Y + 18)
        Dim path As New ReturnMap With {.Landmark = plan.Button, .SpawnRadius = 2, .FarmRadius = 3,
            .Route = New List(Of Drawing.Point) From {safe, farm}}
        plan.OtherMaps.Add(map, path)
        check(MapNavigator.IdentifyMap(frame, Nothing, plan) = map, "A learned landmark identifies its map without Mandara artwork")
        plan.OtherMaps.Add("Conflicting map", path)
        check(MapNavigator.IdentifyMap(frame, Nothing, plan) = "", "Ambiguous landmarks never select a route")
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
        check(state.Phase = RespawnPhase.Paused, "Another map's larger spawn radius cannot authorize a return")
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
                Dim assign = GetType(MapNavigator).GetMethod("UseRecordedRoute", flags)
                assign.Invoke(nav, Nothing)
                check(System.Text.Json.JsonSerializer.Deserialize(Of RespawnPlan)(IO.File.ReadAllText(planFile)).Route.SequenceEqual(original),
                      "The editor rejects a recording made on another map")
                choice.SelectedItem = name
                assign.Invoke(nav, Nothing)
                Dim loaded = System.Text.Json.JsonSerializer.Deserialize(Of RespawnPlan)(IO.File.ReadAllText(planFile))
                check(loaded.Route.SequenceEqual(original) AndAlso loaded.ForMap(name).Route.SequenceEqual(route.Waypoints),
                      "Assigning a recording changes only its map's return route")
                Dim radius = DirectCast(GetType(MapNavigator).GetField("_spawnRadius", flags).GetValue(nav), System.Windows.Forms.NumericUpDown)
                radius.Value = 5
                choice.SelectedItem = RespawnPlan.BuiltInMap
                check(radius.Value = plan.SpawnRadius, "Switching maps restores the selected safe-zone radius")
                choice.SelectedItem = name
                check(radius.Value = 5, "The learned map retains its edited radius")
            End Using
        Finally
            folder.Delete(True)
        End Try
    End Sub
End Module
