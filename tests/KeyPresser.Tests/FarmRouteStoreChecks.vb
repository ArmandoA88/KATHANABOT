Imports System.Drawing
Imports System.IO
Imports System.Text.Json
Imports System.Windows.Forms
Imports TantraBot

Friend Module FarmRouteStoreChecks
    Private Const Mandara As String = RespawnPlan.BuiltInMap
    Private Const Jina As String = RespawnPlan.JinaMap
    Private Const ForestMap As String = "Forest pass"

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim temp = Directory.CreateTempSubdirectory("NeoBot-routes-")
        Try
            ReturnCheckpointChecks.Run(check, temp.CreateSubdirectory("checkpoints").FullName)
            Dim folder = temp.CreateSubdirectory("profiles").FullName
            CheckMigration(check, folder)
            CheckNames(check, folder)
            CheckEditor(check, folder)
            CheckShambalaRadius(check, temp.CreateSubdirectory("radius").FullName)
            CheckJinaSpawnRadius(check, temp.CreateSubdirectory("jina-spawn").FullName)
            CheckSharedFarmRadius(check, temp.CreateSubdirectory("legacy-shared").FullName)
            CheckSharedSpawnRadius(check, temp.CreateSubdirectory("shared-spawn").FullName)
            CheckSharedRoutes(check, temp.CreateSubdirectory("games").FullName)
            CheckSharedWorkspace(check, temp.CreateSubdirectory("workspace").FullName)
            CheckManualSharedReturns(check, temp.CreateSubdirectory("manual").FullName)
        Finally
            temp.Delete(recursive:=True)
        End Try
    End Sub

    Private Function EditorField(Of T As Class)(nav As MapNavigator, name As String) As T
        Dim flags = Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic
        Return DirectCast(GetType(MapNavigator).GetField(name, flags).GetValue(nav), T)
    End Function

    Private Sub CheckSharedWorkspace(check As Action(Of Boolean, String), folder As String)
        Dim flags = Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic
        Dim formType = GetType(SimpleKeyPresserForm)
        Using root As New SimpleKeyPresserForm()
            formType.GetField("_settingsPath", flags).SetValue(root, Path.Combine(folder, "settings.json"))
            root.InitializeSharedRoutes()
            Dim constructor = formType.GetConstructor(flags, Nothing, {formType, GetType(LauncherWindowNumbering.NumberedLauncher)}, Nothing)
            For Each slot In {2, 7}
                Dim window As New LauncherWindowNumbering.NumberedLauncher With {.Number = slot}
                Using game = DirectCast(constructor.Invoke({root, CObj(window)}), SimpleKeyPresserForm)
                    Dim nav = DirectCast(formType.GetField("_map", flags).GetValue(game), MapNavigator)
                    Dim choice = EditorField(Of ComboBox)(nav, "_mapChoice")
                    Dim plan = EditorField(Of RespawnPlan)(nav, "_returnPlan")
                    check(Not plan.Enabled, $"New slot {slot} gets shared paths without enabling automatic returns")
                    For Each name In {Mandara, Jina, ShambalaRoute.MapName}
                        choice.SelectedItem = name
                        Dim route = plan.ForMap(name)
                        check(route.FarmRadius = 7 AndAlso EditorField(Of NumericUpDown)(nav, "_farmRadius").Value = 7,
                              $"Game {slot} loads and displays a 7-unit farm radius on the shared {name} road")
                        check(route.SpawnRadius = 60 AndAlso EditorField(Of NumericUpDown)(nav, "_spawnRadius").Value = 60 AndAlso
                              route.AtSpawn($"Player{slot}", name, route.Route.First() + New Size(36, 48)) AndAlso
                              Not route.AtSpawn($"Player{slot}", name, route.Route.First() + New Size(37, 48)),
                              $"Game {slot} displays a 60-unit circular spawn area on the shared {name} road")
                        Dim state As New RespawnState()
                        Dim player = $"Player{slot}"
                        state.AwaitOrdinaryRespawn(player, 1000)
                        Dim first = state.Observe(plan, 1200, player, 80, False, route.Route.First(), name)
                        Dim second = state.Observe(plan, 1400, player, 80, False, route.Route.First(), name)
                        check(choice.Text = name AndAlso first = RespawnAction.None AndAlso second = RespawnAction.StartRoute AndAlso
                              state.ActiveRoute Is route AndAlso FarmRoadSteering.ForRoute(player, name, route)?.Owner = player,
                              $"Game {slot} lists {name} and two spawn readings select the shared road for {player}")
                    Next
                End Using
            Next
        End Using
    End Sub

    Private Sub CheckManualSharedReturns(check As Action(Of Boolean, String), folder As String)
        Dim flags = Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic
        Dim t = GetType(MapNavigator), reading = t.GetNestedType("NavigationReading", Reflection.BindingFlags.NonPublic)
        Dim library As New FarmRouteStore.SharedRoutes(folder)
        For Each example In {
            (map:=Jina, player:="xCOSMICGAROUx", start:=New Point(335, 819), accepted:=True),
            (map:=Mandara, player:="bartman", start:=New Point(494, 190), accepted:=True),
            (map:=Mandara, player:="xBLASTx", start:=New Point(507, 236), accepted:=False),
            (map:=ShambalaRoute.MapName, player:="xHOMEROx", start:=New Point(129, 512), accepted:=True)}
            Dim player = example.player
            Using nav As New MapNavigator(New LauncherWindowNumbering.NumberedLauncher With {.Number = 7},
                                          Path.Combine(folder, "map-7.json"), Function() True, sharedRoutes:=library)
                nav.BindReturn(Function() False, Function() Rectangle.Empty, Function() 0, Function() False, Function() False, Function() player)
                Dim choice = EditorField(Of ComboBox)(nav, "_mapChoice")
                choice.SelectedItem = If(example.map = Mandara, Jina, Mandara)
                Dim sample = Activator.CreateInstance(reading, True)
                reading.GetField("Character").SetValue(sample, player)
                reading.GetField("MapName").SetValue(sample, example.map)
                reading.GetField("Position").SetValue(sample, example.start)
                reading.GetField("CanRequestMap").SetValue(sample, True)
                reading.GetField("Hp").SetValue(sample, 70)
                reading.GetField("Prompt").SetValue(sample, False)
                reading.GetField("CapturedAt").SetValue(sample, Environment.TickCount64)
                t.GetField("_latestReading", flags).SetValue(nav, sample)
                t.GetField("_position", flags).SetValue(nav, example.start)
                t.GetField("_currentMap", flags).SetValue(nav, example.map)
                t.GetField("_readAt", flags).SetValue(nav, Environment.TickCount64)
                t.GetMethod("TestReturnRoute", flags).Invoke(nav, Nothing)
                Dim road = EditorField(Of FarmRoadSteering)(nav, "_roadSteering")
                Dim queue = EditorField(Of Queue(Of Point))(nav, "_targets")
                check(choice.Text = example.map AndAlso If(example.accepted,
                        road IsNot Nothing AndAlso road.Owner = player AndAlso road.MapName = example.map AndAlso
                        queue IsNot Nothing AndAlso queue.Last() = library.Read(example.map).Route.Last(),
                        road Is Nothing AndAlso queue Is Nothing AndAlso Not CBool(t.GetField("_mapCleanupPending", flags).GetValue(nav))),
                      $"Manual follow checks the actual {example.map} spawn at {example.start} for {player} regardless of the editor map")
                If example.accepted AndAlso example.map <> ShambalaRoute.MapName AndAlso queue IsNot Nothing Then
                    While queue.Count > 1
                        t.GetField("_recordedLegOrigin", flags).SetValue(nav, queue.Dequeue())
                    End While
                    Dim edge = queue.Peek() + New Size(7, 0)
                    reading.GetField("Position").SetValue(sample, edge)
                    Dim tick = DirectCast(t.GetMethod("Advance", flags).Invoke(nav, {edge, Environment.TickCount64, sample}), Task)
                    check(tick.IsCompletedSuccessfully AndAlso t.GetField("_targets", flags).GetValue(nav) Is Nothing AndAlso
                          EditorField(Of Label)(nav, "_notice").Text.Contains($"Arrived at {edge.X} / {edge.Y}"),
                          $"Manual {example.map} playback finishes at the observed farm edge without a step toward the center")
                End If
            End Using
        Next
    End Sub

    Private Sub CheckSharedFarmRadius(check As Action(Of Boolean, String), folder As String)
        Dim sharedFolder = Directory.CreateDirectory(Path.Combine(folder, "routes", "shared"))
        Dim roads As New Dictionary(Of String, ReturnMap) From {
            {Mandara, MandaraRoute.Create()}, {Jina, JinaRoute.Create()}, {ShambalaRoute.MapName, ShambalaRoute.Create()}}
        Dim fileFor As Func(Of String, String) = Function(name) Path.Combine(sharedFolder.FullName, $"route-{name}.json")
        For Each entry In roads
            Dim road = entry.Value
            Dim old = New With {.Version = 1, .Map = entry.Key, .UseRoad = True, .Landmark = road.Landmark,
                .Route = road.Route, .HasManualGaps = road.HasManualGaps,
                .SpawnRadius = If(entry.Key = ShambalaRoute.MapName, 20, 4), .FarmRadius = 2}
            File.WriteAllText(fileFor(entry.Key), JsonSerializer.Serialize(old))
        Next

        Dim library As New FarmRouteStore.SharedRoutes(folder)
        Using nav As New MapNavigator(New LauncherWindowNumbering.NumberedLauncher With {.Number = 3},
                                      Path.Combine(folder, "map-3.json"), Function() True, sharedRoutes:=library)
            Dim choice = EditorField(Of ComboBox)(nav, "_mapChoice")
            Dim radius = EditorField(Of NumericUpDown)(nav, "_farmRadius")
            For Each name In roads.Keys
                choice.SelectedItem = name
                Dim loaded = library.Read(name)
                check(loaded IsNot Nothing AndAlso loaded.FarmRadius = 7 AndAlso loaded.SpawnRadius = 60 AndAlso
                      loaded.Route.SequenceEqual(roads(name).Route) AndAlso choice.Text = name AndAlso radius.Value = 7,
                      $"The version 1 {name} road adopts the 7-unit farm radius and 60-unit spawn radius without changing its path")
                radius.Value = 2
            Next
        End Using

        Dim reopened As New FarmRouteStore.SharedRoutes(folder)
        For Each name In roads.Keys
            Using saved = JsonDocument.Parse(File.ReadAllText(fileFor(name)))
                Dim loaded = reopened.Read(name)
                check(saved.RootElement.GetProperty("Version").GetInt32() = 3 AndAlso saved.RootElement.GetProperty("FarmRadius").GetInt32() = 2 AndAlso
                      loaded IsNot Nothing AndAlso loaded.FarmRadius = 2 AndAlso loaded.HasRoute(),
                      $"An explicit 2-unit farm radius on {name} survives a version 3 save and restart")
            End Using
        Next
    End Sub

    Private Sub CheckSharedSpawnRadius(check As Action(Of Boolean, String), folder As String)
        Dim sharedFolder = Directory.CreateDirectory(Path.Combine(folder, "routes", "shared"))
        Dim longPath = Enumerable.Range(0, 37).Select(Function(i) New Point(336 + CInt(159 * i / 36), 822)).ToList()
        Dim shortPath As New List(Of Point) From {New Point(100, 200), New Point(115, 200), New Point(130, 200)}
        Dim files As New List(Of String)
        For Each name In {Jina, Mandara}
            Dim old = New With {.Version = 2, .Map = name, .UseRoad = False, .Landmark = If(name = Jina, RespawnPlan.JinaLabel, Nothing),
                .Route = If(name = Jina, longPath, shortPath), .HasManualGaps = False, .SpawnRadius = If(name = Jina, 25, 4), .FarmRadius = 7}
            files.Add(Path.Combine(sharedFolder.FullName, $"route-{name}.json"))
            File.WriteAllText(files.Last(), JsonSerializer.Serialize(old))
        Next
        Dim intact = Untouched(files)
        Dim library As New FarmRouteStore.SharedRoutes(folder)
        Dim longWalk = library.Read(Jina), shortWalk = library.Read(Mandara)
        check(longWalk IsNot Nothing AndAlso longWalk.SpawnRadius = 60 AndAlso longWalk.PreviousSpawnRadius.GetValueOrDefault() = 25 AndAlso
              longWalk.FarmRadius = 7 AndAlso
              longWalk.Route.SequenceEqual(longPath) AndAlso intact(),
              "Existing 25-unit Jina recordings open at 60 without rewriting their coordinates or files")
        check(shortWalk IsNot Nothing AndAlso shortWalk.SpawnRadius = 22 AndAlso shortWalk.FarmRadius = 7 AndAlso
              shortWalk.Route.SequenceEqual(shortPath) AndAlso shortWalk.HasRoute() AndAlso intact(),
              "A shorter recording keeps the largest spawn circle that cannot touch the farm area")
        Using game As New MapNavigator(New LauncherWindowNumbering.NumberedLauncher With {.Number = 7},
                                       Path.Combine(folder, "map-7.json"), Function() True, sharedRoutes:=library)
            Dim choice = EditorField(Of ComboBox)(game, "_mapChoice")
            choice.SelectedItem = Jina
            Dim spawn = EditorField(Of NumericUpDown)(game, "_spawnRadius")
            spawn.Value = 25
            check(game.SaveRecordedFarmRoute(ShambalaRoute.MapName, shortPath) AndAlso
                  spawn.Value = 22 AndAlso spawn.Maximum = 22 AndAlso library.Read(ShambalaRoute.MapName).HasRoute(),
                  "Replacing a long route with a short walk clamps the spawn radius in the editor and on disk")
        End Using
        Dim reopened = New FarmRouteStore.SharedRoutes(folder).Read(Jina)
        check(reopened IsNot Nothing AndAlso reopened.SpawnRadius = 25 AndAlso Not reopened.PreviousSpawnRadius.HasValue AndAlso
              reopened.Route.SequenceEqual(longPath),
              "A smaller spawn radius chosen after migration survives the next restart")
    End Sub

    Private Sub CheckSharedRoutes(check As Action(Of Boolean, String), folder As String)
        Const newMap As String = "Hills"
        Dim firstFile = Path.Combine(folder, "return-1.json"), secondFile = Path.Combine(folder, "return-2.json")
        Dim old = LegacyPlan()
        old.SetMap(newMap, New ReturnMap With {.Landmark = Pattern(310)})
        File.WriteAllText(firstFile, JsonSerializer.Serialize(old))
        Dim store As New FarmRouteStore(firstFile)
        Dim original = store.Load()
        Dim preserved = Untouched({firstFile, store.RoutePath(Mandara)})
        Dim sharedRoutes As New FarmRouteStore.SharedRoutes(folder)
        Dim sharedFolder = Path.Combine(folder, "routes", "shared")
        Dim names = {Mandara, Jina, ShambalaRoute.MapName}
        Dim broken = Path.Combine(folder, "return-17.json")
        File.WriteAllText(broken, "{")
        Dim brokenStore As New FarmRouteStore(broken)
        Dim withShared = brokenStore.Load(sharedRoutes)
        check(Not withShared.Enabled AndAlso Not withShared.RecordAfterRespawn AndAlso brokenStore.Warnings.Count > 0 AndAlso
              names.All(Function(name) withShared.ForMap(name).HasRoute()) AndAlso File.ReadAllText(broken) = "{",
              "An unreadable old profile leaves all shared roads available without enabling automation")
        Dim files = names.Select(Function(name) Path.Combine(sharedFolder, $"route-{name}.json")).ToArray()
        Dim created = files.All(Function(f) File.Exists(f))
        check(created, "Mandara, Jina and Shambala each get a shared route file")
        If Not created Then Return
        Dim untouchedSiblings = Untouched(files.Skip(1))
        Dim expected = {MandaraRoute.Create(), JinaRoute.Create(), ShambalaRoute.Create()}
        For Each slot In {1, 2, 6}
            Dim plan = New FarmRouteStore(Path.Combine(folder, $"return-{slot}.json")).Load(sharedRoutes)
            For i = 0 To names.Length - 1
                Dim route = plan.ForMap(names(i))
                check(route IsNot Nothing AndAlso route.HasRoute() AndAlso route.Route.SequenceEqual(expected(i).Route) AndAlso
                      FarmRoadSteering.ForRoute($"Player{slot}", names(i), route) IsNot Nothing,
                      $"Slot {slot} can walk the shared {names(i)} road")
            Next
        Next
        Dim overlay = store.Load(sharedRoutes)
        check(preserved() AndAlso original.Route.SequenceEqual(old.Route) AndAlso original.Route.Count <> 51 AndAlso
              overlay.Route.Count = 51 AndAlso overlay.ForMap(Mandara).ResumeHp.Equals(63) AndAlso
              overlay.ForMap(ForestMap).FarmRadius = 2 AndAlso overlay.ForMap(ForestMap).Route.SequenceEqual(old.ForMap(ForestMap).Route),
              "The 51-point Mandara road overrides the old recording while retaining its file, local HP and unrelated maps")

        Dim points As New List(Of Point) From {New Point(100, 200), New Point(115, 201), New Point(130, 202)}
        Dim secondStore As New FarmRouteStore(secondFile)
        Dim oldPreferences = secondStore.Load(sharedRoutes)
        oldPreferences.ForMap(Mandara).ResumeHp = 47
        oldPreferences.ForMap(Mandara).UseWasd = True
        secondStore.SavePreferences(oldPreferences, Mandara)
        Dim unchanged = Untouched({files(0)})
        Using first As New MapNavigator(New LauncherWindowNumbering.NumberedLauncher With {.Number = 1},
                                       Path.Combine(folder, "map-1.json"), Function() True, sharedRoutes:=sharedRoutes),
              second As New MapNavigator(New LauncherWindowNumbering.NumberedLauncher With {.Number = 2},
                                        Path.Combine(folder, "map-2.json"), Function() True, sharedRoutes:=sharedRoutes)
            check(unchanged() AndAlso {first, second}.All(Function(nav) Not ModernUiChecks.Descendants(nav).OfType(Of CheckBox)().
                  Any(Function(box) box.Text.Contains("WASD"))),
                  "Neither a new nor a legacy movement setting exposes a keyboard toggle or rewrites the shared road")
            Dim prior = EditorField(Of RespawnPlan)(second, "_returnPlan").ForMap(Mandara)
            EditorField(Of NumericUpDown)(first, "_spawnRadius").Value = 8
            EditorField(Of NumericUpDown)(first, "_farmRadius").Value = 5
            Dim live = EditorField(Of RespawnPlan)(second, "_returnPlan")
            check(EditorField(Of NumericUpDown)(second, "_spawnRadius").Value = 8 AndAlso
                  EditorField(Of NumericUpDown)(second, "_farmRadius").Value = 5 AndAlso
                  live.SpawnRadius = 8 AndAlso live.FarmRadius = 5 AndAlso live.ForMap(Mandara).ResumeHp.Equals(47) AndAlso
                  live.ForMap(Mandara).UseWasd.Equals(True),
                  "A live Mandara tab receives both radius changes while preserving its legacy metadata")
            check(prior.SpawnRadius = expected(0).SpawnRadius AndAlso prior.FarmRadius = expected(0).FarmRadius,
                  "A shared edit leaves the route captured by an earlier walk unchanged")
            Dim saved = first.SaveRecordedFarmRoute(newMap, points)
            Dim learned = EditorField(Of RespawnPlan)(second, "_returnPlan").ForMap(newMap)
            check(saved AndAlso EditorField(Of RespawnPlan)(first, "_returnPlan").ForMap(newMap).UseWasd.Equals(False) AndAlso
                  learned IsNot Nothing AndAlso learned.Route.SequenceEqual(points) AndAlso
                  SamePattern(learned.Landmark, old.ForMap(newMap).Landmark) AndAlso
                  EditorField(Of ComboBox)(second, "_mapChoice").Items.Contains(newMap),
                  "A new click-only farm recording makes its path and landmark available in an open tab")
        End Using

        Dim reopened As New FarmRouteStore.SharedRoutes(folder)
        Dim one = New FarmRouteStore(firstFile).Load(reopened), two = New FarmRouteStore(secondFile).Load(reopened)
        Dim fresh = New FarmRouteStore(Path.Combine(folder, "return-3.json")).Load(reopened)
        check({one, two, fresh}.All(Function(p) p.SpawnRadius = 8 AndAlso p.FarmRadius = 5 AndAlso p.Route.Count = 51) AndAlso
              one.ForMap(Mandara).ResumeHp.Equals(63) AndAlso two.ForMap(Mandara).ResumeHp.Equals(47) AndAlso
              one.ForMap(Mandara).UseWasd.Equals(False) AndAlso two.ForMap(Mandara).UseWasd.Equals(True) AndAlso
              untouchedSiblings() AndAlso preserved(),
              "Shared radii and per-tab preferences survive restart without rewriting Jina, Shambala or the original private route")
        Dim added = fresh.ForMap(newMap)
        check(added IsNot Nothing AndAlso added.Route.SequenceEqual(points) AndAlso added.HasRoute() AndAlso
              SamePattern(added.Landmark, old.ForMap(newMap).Landmark) AndAlso File.Exists(Path.Combine(sharedFolder, $"route-{newMap}.json")),
              "A new slot loads the saved custom farm route and its landmark from the shared library")

        Using tab As New MapNavigator(New LauncherWindowNumbering.NumberedLauncher With {.Number = 6},
                                      Path.Combine(folder, "map-6.json"), Function() True, sharedRoutes:=reopened)
            Dim saved = tab.SaveRecordedFarmRoute(ShambalaRoute.MapName, expected(2).Route)
            Dim shambala = store.Load(New FarmRouteStore.SharedRoutes(folder)).ForMap(ShambalaRoute.MapName)
            check(saved AndAlso ShambalaRoute.IsRecorded(shambala) AndAlso shambala.SpawnRadius = 60,
                  "Saving an identical shared Shambala walk keeps the portal and spawn tolerance for other tabs")
        End Using
        File.WriteAllText(files(0), "{")
        Dim damaged = store.Load(New FarmRouteStore.SharedRoutes(folder))
        check(Not damaged.RouteValid() AndAlso store.Warnings.Contains("shared/route-Mandara.json") AndAlso
              damaged.ForMap(Jina).HasRoute() AndAlso ShambalaRoute.IsRecorded(damaged.ForMap(ShambalaRoute.MapName)) AndAlso
              preserved() AndAlso File.ReadAllText(files(0)) = "{",
              "A damaged shared Mandara file cannot activate an older private path or affect the other maps")
        Dim blocked = Path.Combine(folder, "unavailable")
        Directory.CreateDirectory(Path.Combine(blocked, "routes"))
        File.WriteAllText(Path.Combine(blocked, "routes", "shared"), "blocked")
        Dim unavailable = store.Load(New FarmRouteStore.SharedRoutes(blocked))
        check(Not unavailable.RouteValid() AndAlso Not unavailable.ForMap(Jina).HasRoute() AndAlso
              store.Warnings.Count = 3, "An inaccessible shared folder reports unavailable roads without failing startup")
    End Sub

    Private Function Pattern(y As Integer) As PromptPattern
        Return New PromptPattern With {.Area = New Rectangle(150, y, 20, 10),
            .Light = Enumerable.Range(0, 24).ToArray(), .Dark = Enumerable.Range(24, 24).ToArray()}
    End Function

    Private Function LegacyPlan() As RespawnPlan
        Dim plan As New RespawnPlan With {
            .Enabled = True, .RecordAfterRespawn = False, .ResumeHp = 63,
            .Message = Pattern(120), .Button = Pattern(180),
            .Route = MandaraRoadChecks.RecordedRoute(), .MandaraRoadOwner = "xHOMEROx",
            .SpawnRadius = 7, .FarmRadius = 3}
        plan.OtherMaps(Jina) = New ReturnMap With {.Landmark = RespawnPlan.JinaLabel, .RoadOwner = "xBLASTx",
            .SpawnRadius = 5, .FarmRadius = 1, .Route = New List(Of Point) From {
                New Point(335, 821), New Point(315, 818), New Point(295, 818), New Point(275, 818),
                New Point(255, 818), New Point(235, 818), New Point(215, 818), New Point(193, 819)}}
        plan.OtherMaps(ForestMap) = New ReturnMap With {.Landmark = Pattern(230), .HasManualGaps = True,
            .SpawnRadius = 3, .FarmRadius = 2, .Route = New List(Of Point) From {
                New Point(80, 210), New Point(60, 200), New Point(166, 310), New Point(164, 320)}}
        Return plan
    End Function

    Private Function SamePattern(a As PromptPattern, b As PromptPattern) As Boolean
        If a Is Nothing OrElse b Is Nothing Then Return a Is b
        Return a.Area = b.Area AndAlso a.Light.SequenceEqual(b.Light) AndAlso a.Dark.SequenceEqual(b.Dark)
    End Function

    ' An old timestamp catches unnecessary rewrites even when the contents are identical.
    Private Function Untouched(files As IEnumerable(Of String)) As Func(Of Boolean)
        Dim snapshots = files.Select(
            Function(fileName)
                File.SetLastWriteTimeUtc(fileName, New DateTime(2003, 1, 1, 0, 0, 0, DateTimeKind.Utc))
                Return (Name:=fileName, Modified:=File.GetLastWriteTimeUtc(fileName), Data:=File.ReadAllBytes(fileName))
            End Function).ToArray()
        Return Function() snapshots.All(Function(s) File.Exists(s.Name) AndAlso File.GetLastWriteTimeUtc(s.Name) = s.Modified AndAlso
            File.ReadAllBytes(s.Name).SequenceEqual(s.Data))
    End Function

    Private Sub CheckMigration(check As Action(Of Boolean, String), folder As String)
        Dim legacy = Path.Combine(folder, "return-6.json"), other = Path.Combine(folder, "return-2.json")
        Dim original = LegacyPlan(), names = {Mandara, Jina, ForestMap}
        File.WriteAllText(legacy, JsonSerializer.Serialize(original))
        File.Copy(legacy, other)
        Dim manual = Path.Combine(folder, "map-6.json")
        File.WriteAllText(manual, "{""RouteMap"":""Mandara"",""UseWasd"":true,""Waypoints"":[]}")
        Dim backups = Untouched({legacy, other, manual})
        Dim store As New FarmRouteStore(legacy), sibling As New FarmRouteStore(other)
        Dim plan = store.Load(), otherPlan = sibling.Load()
        Dim files = names.Select(Function(n) store.RoutePath(n)).ToArray()
        Dim otherFiles = names.Select(Function(n) sibling.RoutePath(n)).ToArray()
        Dim allFiles = files.Concat(otherFiles).ToArray()
        Dim separate = allFiles.All(Function(f) File.Exists(f)) AndAlso
            allFiles.Distinct(StringComparer.OrdinalIgnoreCase).Count() = allFiles.Length
        check(separate AndAlso backups(), "Migration creates one file per slot and map and leaves both original plans intact")
        If Not separate Then Return
        check(plan.Ready() AndAlso plan.Enabled AndAlso Not plan.RecordAfterRespawn AndAlso
              SamePattern(plan.Message, original.Message) AndAlso SamePattern(plan.Button, original.Button),
              "Migration preserves account preferences and learned death prompts")
        For Each name In names
            Dim expected = original.ForMap(name), restored = plan.ForMap(name)
            check(restored IsNot Nothing AndAlso restored.Route.SequenceEqual(expected.Route) AndAlso
                  restored.SpawnRadius = expected.SpawnRadius AndAlso restored.FarmRadius = expected.FarmRadius AndAlso
                  restored.RoadOwner = expected.RoadOwner AndAlso restored.HasManualGaps = expected.HasManualGaps AndAlso
                  SamePattern(restored.Landmark, expected.Landmark) AndAlso restored.ResumeHp.Equals(63) AndAlso
                  restored.UseWasd.Equals(True) AndAlso otherPlan.ForMap(name).UseWasd.Equals(False),
                  $"Migration preserves {name} data and legacy flags while new accounts default to ground clicks")
        Next

        Dim siblings = Untouched(allFiles.Where(Function(f) f <> store.RoutePath(Mandara)))
        Dim edited = plan.ForMap(Mandara)
        edited.UseWasd = False
        edited.ResumeHp = 42
        edited.SpawnRadius = 6
        store.Save(plan, Mandara)
        store = New FarmRouteStore(legacy)
        plan = store.Load()
        check(siblings() AndAlso plan.ForMap(Mandara).UseWasd.Equals(False) AndAlso
              plan.ForMap(Mandara).ResumeHp.Equals(42) AndAlso plan.ForMap(Mandara).SpawnRadius = 6 AndAlso
              plan.ForMap(Jina).UseWasd.Equals(True) AndAlso plan.ForMap(Jina).ResumeHp.Equals(63),
              "Editing Mandara persists its own metadata, HP and radius without rewriting another map or slot")
        Dim routes = Untouched(allFiles)
        plan.RecordAfterRespawn = True
        store.Save(plan, Nothing)
        store = New FarmRouteStore(legacy)
        plan = store.Load()
        otherPlan = New FarmRouteStore(other).Load()
        check(plan.RecordAfterRespawn AndAlso Not otherPlan.RecordAfterRespawn AndAlso
              otherPlan.ForMap(Jina).UseWasd.Equals(False) AndAlso routes() AndAlso backups(),
              "A shared preference survives a restart without touching any routes or the legacy backups")

        Dim broken = store.RoutePath(ForestMap)
        File.WriteAllText(broken, "{")
        store = New FarmRouteStore(legacy)
        plan = store.Load()
        check(Not plan.OtherMaps.ContainsKey(ForestMap) AndAlso plan.ForMap(Mandara).HasRoute() AndAlso plan.ForMap(Jina).HasRoute(),
              "A malformed custom map is skipped without losing either healthy route")
        plan.ForMap(Jina).FarmRadius = 4
        store.Save(plan, Jina)
        Dim missing = store.RoutePath(Mandara)
        File.Delete(missing)
        store = New FarmRouteStore(legacy)
        plan = store.Load()
        check(plan.ForMap(Jina).FarmRadius = 4 AndAlso File.ReadAllText(broken) = "{" AndAlso
              Not plan.ForMap(Mandara).HasRoute() AndAlso Not File.Exists(missing) AndAlso backups(),
              "Healthy edits survive corruption and deleted maps stay deleted despite an intact legacy backup")
    End Sub

    Private Sub CheckNames(check As Action(Of Boolean, String), folder As String)
        Dim legacy = Path.Combine(folder, "return-9.json")
        Dim store As New FarmRouteStore(legacy)
        Dim plan = store.Load()
        Dim names = {"../ridge", "..\ridge", "A/B", "A:B", "A?B", "CON", "Río del Sol"}
        Dim root = Path.GetFullPath(Path.Combine(folder, "routes", "9"))
        Dim files = names.Select(Function(n) Path.GetFullPath(store.RoutePath(n))).ToArray()
        Dim isolated = files.All(Function(f) String.Equals(Path.GetDirectoryName(f), root, StringComparison.OrdinalIgnoreCase)) AndAlso
            files.Distinct(StringComparer.OrdinalIgnoreCase).Count() = names.Length
        check(isolated, "Special names and traversal-like map labels resolve to distinct files inside the correct slot")
        If Not isolated Then Return
        For i = 0 To names.Length - 1
            plan.SetMap(names(i), New ReturnMap With {.Landmark = Pattern(250 + i * 10), .FarmRadius = 2,
                .Route = New List(Of Point) From {New Point(100, 100), New Point(110 + i, 100)}})
            store.Save(plan, names(i))
        Next
        Dim loaded = New FarmRouteStore(legacy).Load()
        check(Enumerable.Range(0, names.Length).All(Function(i) File.Exists(files(i)) AndAlso
              loaded.OtherMaps.ContainsKey(names(i)) AndAlso loaded.ForMap(names(i)).Route.Last() = New Point(110 + i, 100)),
              "Unicode, reserved and similarly punctuated names retain independent routes after restart")
    End Sub

    Private Sub CheckJinaSpawnRadius(check As Action(Of Boolean, String), folder As String)
        Const player As String = "bartman"
        Dim library As New FarmRouteStore.SharedRoutes(folder)
        Dim siblingFiles = Untouched({Mandara, ShambalaRoute.MapName}.Select(
            Function(name) Path.Combine(folder, "routes", "shared", $"route-{name}.json")))
        ' Reproduce a custom 44-point recording with Game 7's start and endpoint.
        Dim points = Enumerable.Range(0, 44).Select(Function(i) New Point(319 - CInt(123 * i / 43), 819)).ToList()
        Using game As New MapNavigator(New LauncherWindowNumbering.NumberedLauncher With {.Number = 7},
                                       Path.Combine(folder, "map-7.json"), Function() True, sharedRoutes:=library)
            Dim saved = game.SaveRecordedFarmRoute(Jina, points)
            Dim spawn = EditorField(Of NumericUpDown)(game, "_spawnRadius")
            Dim farm = EditorField(Of NumericUpDown)(game, "_farmRadius")
            check(saved AndAlso spawn.Maximum = 60 AndAlso spawn.Value = 60 AndAlso farm.Maximum = 15 AndAlso farm.Value = 7,
                  "A custom Jina walk allows a 60-unit spawn radius and keeps its separate farm settings")
            If Not saved OrElse spawn.Maximum < 60 Then Return
            spawn.Value = 4
            spawn.Value = 60
        End Using

        Dim reopened As New FarmRouteStore.SharedRoutes(folder)
        Dim plan = New FarmRouteStore(Path.Combine(folder, "return-2.json")).Load(reopened)
        Dim route = plan.ForMap(Jina)
        check(route IsNot Nothing AndAlso route.SpawnRadius = 60 AndAlso route.FarmRadius = 7 AndAlso
              route.Route.SequenceEqual(points) AndAlso Not FarmRoadSteering.IsRoad(Jina, route) AndAlso siblingFiles(),
              "Game 2 reloads Game 7's Jina edit without changing the recorded walk, Mandara or Shambala")
        If route Is Nothing Then Return
        Dim actual As New Point(336, 824)
        Dim state As New RespawnState()
        state.AwaitOrdinaryRespawn(player, 1000)
        Dim first = state.Observe(plan, 1200, player, 65, False, actual, Jina)
        Dim repeated = state.Observe(plan, 1300, player, 65, False, actual, Jina, capturedAt:=1200)
        check(first = RespawnAction.None AndAlso repeated = RespawnAction.None AndAlso state.Phase = RespawnPhase.AwaitSpawn,
              "A repeated capture cannot confirm a custom Jina spawn")
        Dim second = state.Observe(plan, 1400, player, 65, False, actual, Jina)
        check(second = RespawnAction.StartRoute AndAlso state.ActiveRoute Is route,
              "Two matching Jina readings at 336/824 start bartman's saved walk from 319/819 to 196/819")
        Dim edge = points.First() + New Size(36, 48)
        Dim outside = points.First() + New Size(61, 0)
        check(route.AtSpawn(player, Jina, edge) AndAlso Not route.AtSpawn(player, Jina, outside) AndAlso
              Not route.AtSpawn(player, Jina, edge + New Size(1, 0)),
              "Jina includes the diagonal 60-unit boundary and rejects both 61 units and a point just outside the circle")
        state = New RespawnState()
        state.AwaitOrdinaryRespawn(player, 2000)
        state.Observe(plan, 2200, player, 65, False, outside, Jina)
        check(state.Observe(plan, 2400, player, 65, False, outside, Jina) = RespawnAction.WaitForSavedSpawn AndAlso
              state.Notice.Contains("within 60 units of 319 / 819"), "The outside-spawn hold reports Jina's saved 60-unit limit")
        state.Observe(plan, 2600, player, 65, False, actual, Mandara)
        check(state.Phase = RespawnPhase.Paused, "Matching coordinates on another map cannot release the Jina hold")
        route.SpawnRadius = 61
        check(Not route.HasRoute(Jina), "A 61-unit spawn radius is invalid even on Jina")
    End Sub

    Private Sub CheckShambalaRadius(check As Action(Of Boolean, String), folder As String)
        Dim plan = LegacyPlan()
        Dim route = ShambalaRoute.Create()
        plan.SetMap(ShambalaRoute.MapName, route)
        Dim store As New FarmRouteStore(Path.Combine(folder, "return-2.json"))
        store.Save(plan, Mandara)
        store.Save(plan, Jina)
        store.Save(plan, ShambalaRoute.MapName)
        Dim untouchedMaps = Untouched({store.RoutePath(Mandara), store.RoutePath(Jina)})
        Dim flags = Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic
        Using nav As New MapNavigator(New LauncherWindowNumbering.NumberedLauncher With {.Number = 2},
                                     Path.Combine(folder, "map-2.json"), Function() True)
            Dim getField As Func(Of String, Object) = Function(key) GetType(MapNavigator).GetField(key, flags).GetValue(nav)
            Dim choice = DirectCast(getField("_mapChoice"), System.Windows.Forms.ComboBox)
            Dim radius = DirectCast(getField("_spawnRadius"), System.Windows.Forms.NumericUpDown)
            Dim farm = DirectCast(getField("_farmRadius"), System.Windows.Forms.NumericUpDown)
            choice.SelectedItem = ShambalaRoute.MapName
            check(choice.Text = ShambalaRoute.MapName AndAlso radius.Maximum = 60 AndAlso radius.Value = 60 AndAlso
                  farm.Maximum = 15 AndAlso farm.Value = 7 AndAlso ShambalaRoute.LandingRadius = 20,
                  "Game 2 restores the 60-unit Shambala spawn independently of its 7-unit farm radius and 20-unit portal landing")
            For Each name In {Jina, Mandara}
                choice.SelectedItem = name
                check(radius.Maximum = 60 AndAlso radius.Value = plan.ForMap(name).SpawnRadius,
                      $"The Shambala radius cannot change the {name} limits or settings")
            Next
            choice.SelectedItem = ShambalaRoute.MapName
            radius.Value = 19
            radius.Value = 20
            check(untouchedMaps() AndAlso store.Load().ForMap(ShambalaRoute.MapName).SpawnRadius = 20,
                  "The Shambala radius survives editing and reloading its own file")
        End Using
        route.SpawnRadius = 61
        check(Not route.HasRoute(), "A 61-unit spawn radius is invalid on the recorded Shambala route")
    End Sub

    Private Sub CheckEditor(check As Action(Of Boolean, String), folder As String)
        Dim legacy = Path.Combine(folder, "return-12.json")
        Dim plan = LegacyPlan()
        plan.ForMap(Jina).ResumeHp = 82
        plan.SetMap("New label", New ReturnMap With {.Landmark = Pattern(310)})
        File.WriteAllText(legacy, JsonSerializer.Serialize(plan))
        Dim store As New FarmRouteStore(legacy)
        plan = store.Load()
        check(plan.OtherMaps.ContainsKey("New label") AndAlso Not plan.ForMap("New label").HasRoute(),
              "A learned landmark survives migration before the first walk is recorded")
        For Each name In {Mandara, Jina}
            store.SaveManual(plan, New MapNavigator.SavedRoute With {.RouteMap = name, .UseWasd = (name = Mandara), .Spot = plan.ForMap(name).Route.First(),
                .Waypoints = plan.ForMap(name).Route.ToList()})
        Next
        Dim siblingFiles = Untouched({store.RoutePath(Mandara), store.RoutePath(ForestMap), store.ManualPath(Mandara),
            store.ManualPath(Jina), Path.Combine(Path.GetDirectoryName(store.RoutePath(Jina)), "settings.json")})
        Dim previous = File.ReadAllText(store.RoutePath(Jina))
        Dim flags = Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic
        Using nav As New MapNavigator(New LauncherWindowNumbering.NumberedLauncher With {.Number = 12}, Path.Combine(folder, "map-12.json"), Function() True)
            Dim getField As Func(Of String, Object) = Function(key) GetType(MapNavigator).GetField(key, flags).GetValue(nav)
            Dim choice = DirectCast(getField("_mapChoice"), System.Windows.Forms.ComboBox)
            Dim radius = DirectCast(getField("_farmRadius"), System.Windows.Forms.NumericUpDown)
            Dim selectedPath = Function() DirectCast(getField("_saved"), MapNavigator.SavedRoute)
            choice.SelectedItem = Jina
            radius.Value = 7
            check(File.ReadAllText(store.RoutePath(Jina) & ".bak") = previous, "Replacing Jina retains its exact previous file")
            check(Not selectedPath().UseWasd AndAlso selectedPath().Waypoints.SequenceEqual(plan.ForMap(Jina).Route) AndAlso selectedPath().Spot.Equals(plan.ForMap(Jina).Route.First()),
                  "Switching maps loads the matching manual path and saved spot")
            choice.SelectedItem = Mandara
            check(radius.Value = 3 AndAlso selectedPath().UseWasd AndAlso selectedPath().Waypoints.SequenceEqual(plan.Route) AndAlso
                  selectedPath().Spot.Equals(plan.Route.First()) AndAlso Not ModernUiChecks.Descendants(nav).OfType(Of CheckBox)().Any(Function(box) box.Text.Contains("WASD")),
                  "The editor loads a legacy manual path, radius and spot without restoring keyboard controls")
            choice.SelectedItem = Jina
            check(radius.Value = 7 AndAlso Not selectedPath().UseWasd AndAlso siblingFiles(), "Jina controls cannot change another saved route or account settings")
            Dim loaded = store.Load()
            Dim state As New RespawnState()
            state.AwaitOrdinaryRespawn("xBLASTx", 100)
            Dim spawn = loaded.ForMap(Jina).Route.First(), farm = loaded.ForMap(Jina).Route.Last()
            state.Observe(loaded, 200, "xBLASTx", 70, False, spawn, Jina)
            state.Observe(loaded, 300, "xBLASTx", 70, False, spawn, Jina)
            state.Arrived(400)
            Dim near = farm + New Size(3, 0)
            state.Observe(loaded, 500, "xBLASTx", 12, False, near, Jina)
            check(state.Phase = RespawnPhase.AwaitArrival, "The saved route requires a second fresh arrival reading")
            state.Observe(loaded, 600, "xBLASTx", 12, False, near, Jina)
            check(state.Phase = RespawnPhase.Monitoring, "Arrival inside the edited radius releases combat despite both legacy HP settings")
            Using locked As New FileStream(store.RoutePath(Jina), FileMode.Open, FileAccess.Read, FileShare.Read)
                radius.Value = 9
                check(radius.Value = 7 AndAlso siblingFiles(), "A failed atomic replace rolls back the editor and leaves sibling files intact")
            End Using
            Dim saved = store.Load().ForMap(Jina)
            check(saved.FarmRadius = 7 AndAlso saved.ResumeHp.Equals(82), "A locked route keeps its radius and legacy settings on disk")
        End Using
        File.WriteAllText(store.ManualPath(Jina), "{")
        File.Copy(store.RoutePath(Jina), store.RoutePath(ForestMap), overwrite:=True)
        plan = store.Load()
        check(Not plan.OtherMaps.ContainsKey(ForestMap) AndAlso plan.ForMap(Jina).HasRoute() AndAlso store.LoadManual(Jina).Waypoints.Count = 0 AndAlso
              store.LoadManual(Mandara).Waypoints.SequenceEqual(plan.Route) AndAlso store.Warnings.Count = 2,
              "A mismatched file name and a broken manual path cannot redirect the other routes")
    End Sub

End Module
