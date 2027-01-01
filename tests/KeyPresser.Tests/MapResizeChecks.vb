Imports System.Drawing
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module MapResizeChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Private Const Player As String = "RouteTest"
    Private ReadOnly NavType As Type = GetType(MapNavigator)
    Private ReadOnly Reading As Type = NavType.GetNestedType("NavigationReading", BindingFlags.NonPublic)
    Private ReadOnly Spawn As New Point(335, 819)
    Private ReadOnly Nearby As New Point(332, 819)

    Private Class Receiver
        Inherits Form

        Friend ReadOnly Inputs As New List(Of Integer)
        Friend ReadOnly DragPoints As New List(Of Point)

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = NativeMethods.WM_KEYDOWN OrElse m.Msg = NativeMethods.WM_KEYUP Then
                Inputs.Add(If(m.WParam.ToInt32() = CInt(Keys.M), m.Msg, -1))
                Return
            ElseIf m.Msg >= &H200 AndAlso m.Msg <= &H205 Then
                Inputs.Add(m.Msg)
                If m.Msg = &H201 OrElse m.Msg = &H202 Then DragPoints.Add(New Point(m.LParam.ToInt32()))
                Return
            End If
            MyBase.WndProc(m)
        End Sub

        Friend Function OnlyMapPairs(count As Integer) As Boolean
            Dim pair = {NativeMethods.WM_KEYDOWN, NativeMethods.WM_KEYUP}
            Return Inputs.SequenceEqual(Enumerable.Repeat(pair, count).SelectMany(Function(p) p))
        End Function
    End Class

    ' The expanded toolbar identifies the panel even when chat obscures the digits.
    ' Only a readable expanded frame supplies the map name and verified position.
    Private Function Observe(nav As MapNavigator, stamp As Long, view As String, Optional handleReturn As Boolean = False,
                             Optional unreadableRight As Boolean = False) As Object
        Dim sample = Activator.CreateInstance(Reading, True)
        Dim field As Action(Of String, Object) = Sub(name, value) Reading.GetField(name).SetValue(sample, value)
        field("CapturedAt", stamp)
        field("Character", If(view = "wrong owner", "OtherPlayer", Player))
        field("Hp", 80)
        field("Prompt", False)
        field("CanRequestMap", True)
        field("InventoryInspected", True)
        field("HudPanel", New Rectangle(415, 630, 170, 76))
        field("MapPanelVisible", view <> "hidden")
        field("MapLayoutAmbiguous", view = "ambiguous")
        field("OtherPanelOpen", view = "dialog")
        If view = "compact" Then
            Dim compact As New Rectangle(Point.Empty, MapNavigator.CompactMapSize)
            field("CompactMapVisible", True)
            field("MapPanel", compact)
            field("ReadoutArea", compact)
            field("CoordinateStrip", New Rectangle(6, 164, 68, 8))
            field("DisplayPosition", Nearby)
        ElseIf view <> "hidden" Then
            Dim x = If(view = "right dock" OrElse unreadableRight, 510, 0)
            field("MapPanel", New Rectangle(x, 0, 514, 520))
            field("CoordinateStrip", New Rectangle(x + 6, 503, 80, 13))
            If view = "inventory" Then field("Inventory", New Rectangle(0, 80, 280, 466))
            If Not unreadableRight AndAlso view <> "unreadable" AndAlso view <> "inventory" AndAlso view <> "ambiguous" Then
                field("ReadoutArea", New Rectangle(x, 230, 136, 290))
                field("DisplayPosition", Spawn)
                field("Position", Spawn)
                field("MapName", RespawnPlan.JinaMap)
            End If
        End If
        NavType.GetMethod("TrackRoutePosition", Members).Invoke(nav, {sample, stamp})
        NavType.GetField("_latestReading", Members).SetValue(nav, sample)
        NavType.GetMethod("RequestMapIfNeeded", Members).Invoke(nav, {sample, stamp})
        If handleReturn Then
            Dim tick = DirectCast(NavType.GetMethod("HandleReturn", Members).Invoke(nav, {sample, stamp}), Task)
            If Not tick.IsCompleted Then Throw New InvalidOperationException("Unexpected movement on a spawn or hidden frame.")
            tick.GetAwaiter().GetResult()
        End If
        Application.DoEvents()
        Return sample
    End Function

    Private Function PrepareSpawn(game As Receiver, nav As MapNavigator) As Long
        game.Inputs.Clear()
        game.DragPoints.Clear()
        nav.BindReturn(Function() True, Function() Rectangle.Empty, Function() 0, Function() False, Function() True, Function() Player)
        Dim plan = DirectCast(NavType.GetField("_returnPlan", Members).GetValue(nav), RespawnPlan)
        plan.Enabled = True
        plan.OtherMaps(RespawnPlan.JinaMap) = JinaRoute.Create()
        Dim state = DirectCast(NavType.GetField("_returnState", Members).GetValue(nav), RespawnState)
        Dim start = Environment.TickCount64 - 1250
        state.AwaitOrdinaryRespawn(Player, start - 125)
        Return start
    End Function

    Private Sub CheckWalk(check As Action(Of Boolean, String), game As Receiver, nav As MapNavigator, view As String)
        Dim start = PrepareSpawn(game, nav)
        If view = "blocked dock" Then
            Dim plan = DirectCast(NavType.GetField("_returnPlan", Members).GetValue(nav), RespawnPlan)
            plan.OtherMaps(RespawnPlan.JinaMap).RoadOwner = Nothing
        End If
        Observe(nav, start, "right dock", handleReturn:=True)
        Dim first = Observe(nav, start + 125, "right dock", handleReturn:=True)
        If Not nav.ReturningToFarm Then Throw New InvalidOperationException("Jina spawn was not confirmed.")
        NavType.GetField("_routeCameraPending", Members).SetValue(nav, False)

        If view = "before drag" OrElse view = "blocked dock" Then
            If view = "blocked dock" Then Reading.GetField("HudPanel").SetValue(first, New Rectangle(182, 0, 170, 76))
            Dim move = DirectCast(NavType.GetMethod("TryMoveExpandedMap", Members).Invoke(nav,
                {first, Spawn, New Point(635, 387), start + 125, False, True}), Task(Of Boolean))
            Dim deferred = move.IsCompleted AndAlso move.Result AndAlso game.OnlyMapPairs(0)
            Dim nextFrame = Observe(nav, start + 250, "right dock")
            check(deferred AndAlso game.OnlyMapPairs(1) AndAlso CBool(Reading.GetField("HoldForResize").GetValue(nextFrame)),
                  If(view = "blocked dock", "Game 2 verifies the map twice before resizing when the HUD blocks the left dock",
                     "A large map covering the next click uses M before dragging the coordinates into chat"))
            Return
        End If

        Observe(nav, start + 250, view)
        Observe(nav, start + 250, view)
        Dim held = game.OnlyMapPairs(0)
        Observe(nav, start + 375, view)
        Dim requested = game.OnlyMapPairs(1)
        Observe(nav, start + 500, view)
        If view <> "readable" AndAlso view <> "unreadable" Then
            check(game.OnlyMapPairs(0), $"A Jina walk leaves the expanded map alone with {view}")
            Return
        End If
        check(held AndAlso requested AndAlso game.OnlyMapPairs(1), $"Two distinct {view} overlap frames send M once while the map is still expanded")
        Dim hidden = Observe(nav, start + 625, "hidden", handleReturn:=True)
        Dim firstHidden = game.OnlyMapPairs(1) AndAlso Reading.GetField("Position").GetValue(hidden) Is Nothing
        hidden = Observe(nav, start + 750, "hidden", handleReturn:=True)
        check(firstHidden AndAlso game.OnlyMapPairs(2) AndAlso Reading.GetField("Position").GetValue(hidden) Is Nothing AndAlso
              nav.ReturningToFarm AndAlso nav.BlocksCombat, $"Hidden frames after {view} overlap request compact once without moving")
        For Each offset In {875, 1000, 1125}
            Dim compact = Observe(nav, start + offset, "compact")
            check(game.OnlyMapPairs(2) AndAlso CBool(Reading.GetField("CompactRouteConfirmed").GetValue(compact)) AndAlso
                  CStr(Reading.GetField("MapName").GetValue(compact)) = RespawnPlan.JinaMap AndAlso
                  Object.Equals(Reading.GetField("Position").GetValue(compact), Nearby),
                  $"Nearby compact coordinates continue Jina after {view} overlap without another M at +{offset} ms")
        Next
    End Sub

    Private Sub CheckUnreadableWalk(check As Action(Of Boolean, String), game As Receiver, nav As MapNavigator)
        Dim start = PrepareSpawn(game, nav)
        Dim plan = DirectCast(NavType.GetField("_returnPlan", Members).GetValue(nav), RespawnPlan)
        plan.OtherMaps(RespawnPlan.JinaMap).RoadOwner = Nothing
        Observe(nav, start, "right dock", handleReturn:=True)
        Observe(nav, start + 125, "right dock", handleReturn:=True)
        If Not nav.ReturningToFarm OrElse NavType.GetField("_roadSteering", Members).GetValue(nav) IsNot Nothing Then
            Throw New InvalidOperationException("The recorded Jina walk was not confirmed.")
        End If
        NavType.GetField("_routeCameraPending", Members).SetValue(nav, False)
        Dim targets = DirectCast(NavType.GetField("_targets", Members).GetValue(nav), Queue(Of Point))
        Dim pending = targets.ToArray()
        Dim progress = DirectCast(NavType.GetField("_farmProgress", Members).GetValue(nav), FarmProgress)
        progress.Check(targets.Peek(), targets.Count, start - 2750)
        progress.Check(targets.Peek(), targets.Count, start + 249)
        Observe(nav, start + 180, "unreadable", unreadableRight:=True)
        Observe(nav, start + 249, "unreadable", unreadableRight:=True)
        check(game.OnlyMapPairs(0), "Unreadable X/Y away from chat leaves a recorded walk alone before three stalled seconds")

        progress.Check(targets.Peek(), targets.Count, start + 250)
        Dim stamp = start + 250
        For Each blocked In {"wrong owner", "inventory", "dialog", "ambiguous"}
            Observe(nav, stamp, blocked, unreadableRight:=True)
            Observe(nav, stamp + 30, blocked, unreadableRight:=True)
            stamp += 60
        Next
        check(game.OnlyMapPairs(0), "A stalled recorded walk cannot resize for another character, an open panel or an ambiguous toolbar")

        Dim first = Observe(nav, stamp, "unreadable", unreadableRight:=True)
        Observe(nav, stamp, "unreadable", unreadableRight:=True)
        check(game.OnlyMapPairs(0) AndAlso CBool(Reading.GetField("HoldForResize").GetValue(first)),
              "A duplicate unreadable right-dock frame cannot confirm a map toggle")
        Observe(nav, stamp + 75, "unreadable", unreadableRight:=True)
        Observe(nav, stamp + 75, "unreadable", unreadableRight:=True)
        Observe(nav, stamp + 150, "unreadable", unreadableRight:=True)
        check(game.OnlyMapPairs(1), "Two distinct unreadable right-dock frames send M once while the panel closes")

        For Each view In {"hidden", "compact"}
            stamp += 225
            Observe(nav, stamp, view)
            Observe(nav, stamp, view)
            Dim held = game.OnlyMapPairs(If(view = "hidden", 1, 2))
            Observe(nav, stamp + 75, view)
            check(held AndAlso game.OnlyMapPairs(If(view = "hidden", 2, 3)),
                  $"The {view} transition needs a second fresh frame after losing the full map landmark")
        Next
        Dim reopened = Observe(nav, stamp + 100, "unreadable", unreadableRight:=True)
        Dim duplicate = Observe(nav, stamp + 100, "unreadable", unreadableRight:=True)
        Dim move = Observe(nav, stamp + 175, "unreadable", unreadableRight:=True)
        check(game.OnlyMapPairs(3) AndAlso Not CBool(Reading.GetField("MoveMapOffChat").GetValue(reopened)) AndAlso
              Not CBool(Reading.GetField("MoveMapOffChat").GetValue(duplicate)) AndAlso CBool(Reading.GetField("MoveMapOffChat").GetValue(move)),
              "Only a second fresh unreadable expanded panel can authorize a fallback drag")
        Dim drag = DirectCast(NavType.GetMethod("MoveMapOffChat", Members).Invoke(nav, {move}), Task)
        While Not drag.IsCompleted
            Application.DoEvents()
            Threading.Thread.Sleep(2)
        End While
        drag.GetAwaiter().GetResult()
        Application.DoEvents()
        Dim eventCount = game.Inputs.Count
        Observe(nav, stamp + 225, "unreadable", unreadableRight:=True)
        Observe(nav, stamp + 275, "unreadable", unreadableRight:=True)
        Observe(nav, stamp + 300, "right dock")
        check(game.Inputs.Count = eventCount AndAlso game.DragPoints.SequenceEqual({New Point(602, 7), New Point(522, 7)}) AndAlso
              targets.SequenceEqual(pending) AndAlso nav.ReturningToFarm AndAlso nav.BlocksCombat,
              "Right-dock recovery drags only the title once, leaves the recorded leg pending and keeps combat on hold")
    End Sub

    Private Sub CheckCoveredSpawn(check As Action(Of Boolean, String), game As Receiver, nav As MapNavigator)
        Dim start = PrepareSpawn(game, nav)
        Dim sample As Object = Nothing
        For Each view In {"unreadable", "hidden", "compact", "unreadable"}
            For n = 1 To 2
                sample = Observe(nav, start, view, handleReturn:=True)
                start += 125
            Next
        Next
        check(nav.CheckingSpawn AndAlso game.OnlyMapPairs(3) AndAlso CBool(Reading.GetField("MoveMapOffChat").GetValue(sample)),
              "A compact position without a recent full-map fix returns to the large map for spawn verification")
        Dim drag = DirectCast(NavType.GetMethod("MoveMapOffChat", Members).Invoke(nav, {sample}), Task)
        While Not drag.IsCompleted
            Application.DoEvents()
            Threading.Thread.Sleep(2)
        End While
        drag.GetAwaiter().GetResult()
        Application.DoEvents()
        Dim events = game.Inputs.Count
        Observe(nav, start, "unreadable", handleReturn:=True)
        Observe(nav, start + 125, "unreadable", handleReturn:=True)
        check(game.Inputs.Count = events AndAlso game.DragPoints.SequenceEqual({New Point(92, 7), New Point(602, 7)}),
              "Persistent chat overlap moves only the map title bar once without looping M or clicking the ground")
        Observe(nav, start + 250, "right dock", handleReturn:=True)
        Dim held = nav.CheckingSpawn
        Observe(nav, start + 375, "right dock", handleReturn:=True)
        check(held AndAlso nav.ReturningToFarm AndAlso game.Inputs.Count = events,
              "Two fresh full-map readings start the saved return after moving the map away from chat")
    End Sub

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim folder = IO.Directory.CreateTempSubdirectory("MANCO-map-resize-")
        Try
            Using self = Diagnostics.Process.GetCurrentProcess(),
                game As New Receiver With {.ShowInTaskbar = False, .StartPosition = FormStartPosition.Manual,
                    .Location = New Point(-20000, -20000), .AutoScaleMode = AutoScaleMode.None,
                    .FormBorderStyle = FormBorderStyle.None, .ClientSize = MapNavigator.GameSize}
                game.Show()
                Application.DoEvents()
                Dim slot As New LauncherWindowNumbering.NumberedLauncher With {.Number = 3, .Handle = game.Handle,
                    .Pid = self.Id, .Started = self.StartTime.ToUniversalTime().Ticks}
                For Each view In {"readable", "unreadable", "right dock", "ambiguous", "wrong owner", "inventory", "dialog", "before drag", "blocked dock", "spawn", "recorded"}
                    Using nav As New MapNavigator(slot, IO.Path.Combine(folder.FullName, "map-3.json"), Function() False, Function() False)
                        If view = "spawn" Then
                            CheckCoveredSpawn(check, game, nav)
                        ElseIf view = "recorded" Then
                            CheckUnreadableWalk(check, game, nav)
                        Else
                            CheckWalk(check, game, nav, view)
                        End If
                    End Using
                Next
            End Using
        Finally
            folder.Delete(recursive:=True)
        End Try
    End Sub
End Module
