Imports System.Drawing
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module RouteCameraChecks
    Friend Const ExpectedFarmZoomOut As Integer = 8
    Friend Const ExpectedFarmZoomEvents As Integer = 32 + ExpectedFarmZoomOut
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Private Const Player As String = "RouteTest"
    Private ReadOnly Origin As New Point(100, 100)
    Private ReadOnly NavType As Type = GetType(MapNavigator)
    Private ReadOnly Reading As Type = NavType.GetNestedType("NavigationReading", BindingFlags.NonPublic)

    Private Class Receiver
        Inherits Form

        Friend ReadOnly Messages As New List(Of Message)
        Friend OnDragMove As Action
        Friend OnWheel As Action

        Friend ReadOnly Property Notches As Integer
            Get
                Return Messages.Where(Function(m) m.Msg = PreviewInput.Wheel).Count()
            End Get
        End Property

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Protected Overrides Sub WndProc(ByRef m As Message)
            If (m.Msg >= &H200 AndAlso m.Msg <= PreviewInput.Wheel) OrElse m.Msg = NativeMethods.WM_KEYDOWN OrElse m.Msg = NativeMethods.WM_KEYUP Then
                Messages.Add(m)
                If m.Msg = &H200 AndAlso m.WParam.ToInt32() = 2 Then OnDragMove?.Invoke()
                If m.Msg = PreviewInput.Wheel Then OnWheel?.Invoke()
                Return
            End If
            MyBase.WndProc(m)
        End Sub
    End Class

    Private Function Frame(nav As MapNavigator, panel As Rectangle, Optional blocked As Boolean = False,
                           Optional age As Integer = 0, Optional character As String = Player) As Object
        Dim sample = Activator.CreateInstance(Reading, True)
        Dim field As Action(Of String, Object) = Sub(name, value) Reading.GetField(name).SetValue(sample, value)
        Dim stamp = Environment.TickCount64 - age
        field("CapturedAt", stamp)
        field("Character", character)
        field("Hp", 80)
        field("Prompt", False)
        field("CanRequestMap", True)
        field("MapName", RespawnPlan.BuiltInMap)
        field("Position", Origin)
        field("DisplayPosition", Origin)
        field("InventoryInspected", True)
        field("OtherPanelOpen", blocked)
        field("HudPanel", New Rectangle(415, 630, 170, 76))
        field("MapPanelVisible", True)
        field("MapPanel", panel)
        field("ReadoutArea", New Rectangle(panel.X, MapNavigator.MapArea.Y, MapNavigator.MapArea.Width, MapNavigator.MapArea.Height))
        NavType.GetField("_latestReading", Members).SetValue(nav, sample)
        NavType.GetField("_currentMap", Members).SetValue(nav, RespawnPlan.BuiltInMap)
        NavType.GetField("_position", Members).SetValue(nav, Origin)
        NavType.GetField("_readAt", Members).SetValue(nav, stamp)
        Return sample
    End Function

    Private Sub StartWalk(nav As MapNavigator, panel As Rectangle)
        Frame(nav, panel)
        ' Keep the first step on the exposed side so a map drag cannot count as movement.
        Dim dx = If(panel.Left = 0, -5, 5)
        Dim route = {Origin, New Point(Origin.X + dx, Origin.Y), New Point(Origin.X + 2 * dx, Origin.Y)}
        NavType.GetMethod("BeginWalk", Members).Invoke(nav, New Object() {route, route, Nothing})
    End Sub

    Private Sub Advance(nav As MapNavigator, sample As Object, Optional pumpMs As Integer = 2)
        Dim tick = DirectCast(NavType.GetMethod("Advance", Members).Invoke(nav, {Origin, Environment.TickCount64, sample}), Task)
        Dim deadline = Environment.TickCount64 + 5000
        While Not tick.IsCompleted
            If Environment.TickCount64 > deadline Then Throw New TimeoutException("Camera adjustment did not finish.")
            Application.DoEvents()
            If Not tick.IsCompleted Then Threading.Thread.Sleep(pumpMs)
        End While
        tick.GetAwaiter().GetResult()
        Application.DoEvents()
    End Sub

    Private Function IsVerticalDrag(messages As List(Of Message), panel As Rectangle) As Boolean
        If messages.Count < 6 OrElse messages(0).Msg <> &H200 OrElse messages(0).WParam <> IntPtr.Zero OrElse
            messages(1).Msg <> &H204 OrElse messages(1).WParam.ToInt32() <> 2 OrElse messages(0).LParam <> messages(1).LParam OrElse
            messages.Last().Msg <> &H205 OrElse messages.Last().WParam <> IntPtr.Zero OrElse
            messages.Last().LParam <> messages(messages.Count - 2).LParam Then Return False
        Dim client As New Rectangle(Point.Empty, MapNavigator.GameSize)
        Dim previous As New Point(messages(1).LParam.ToInt32())
        Dim startY = previous.Y
        If Not client.Contains(previous) OrElse panel.Contains(previous) Then Return False
        For i = 2 To messages.Count - 2
            Dim m = messages(i), p As New Point(m.LParam.ToInt32())
            If m.Msg <> &H200 OrElse m.WParam.ToInt32() <> 2 OrElse p.X <> previous.X OrElse p.Y <= previous.Y OrElse
                Not client.Contains(p) OrElse panel.Contains(p) Then Return False
            previous = p
        Next
        Return previous.Y - startY = 400
    End Function

    Private Function SingleGroundClick(messages As List(Of Message), panel As Rectangle) As Boolean
        If messages.Any(Function(m) m.Msg = NativeMethods.WM_KEYDOWN OrElse m.Msg = NativeMethods.WM_KEYUP) Then Return False
        Dim buttons = messages.Where(Function(m) m.Msg = PreviewInput.LeftDown OrElse m.Msg = PreviewInput.LeftUp).ToArray()
        If buttons.Length <> 2 OrElse buttons(0).Msg <> PreviewInput.LeftDown OrElse buttons(1).Msg <> PreviewInput.LeftUp OrElse
            buttons(0).LParam <> buttons(1).LParam Then Return False
        Dim p As New Point(buttons(0).LParam.ToInt32())
        Return New Rectangle(Point.Empty, MapNavigator.GameSize).Contains(p) AndAlso Not panel.Contains(p)
    End Function

    Private Sub StartFarm(nav As MapNavigator, panel As Rectangle, automatic As Boolean)
        Dim destination As New Point(If(panel.Left = 0, 80, 120), Origin.Y)
        Dim path As New ReturnMap With {.Route = New List(Of Point) From {Origin, destination}, .UseWasd = automatic}
        If Not automatic Then
            Frame(nav, panel)
            NavType.GetMethod("BeginWalk", Members).Invoke(nav, New Object() {path.WalkingWaypoints(), path.Route, path})
            Return
        End If
        Dim plan = DirectCast(NavType.GetField("_returnPlan", Members).GetValue(nav), RespawnPlan)
        plan.Enabled = True
        plan.SetMap(RespawnPlan.BuiltInMap, path)
        Dim state = DirectCast(NavType.GetField("_returnState", Members).GetValue(nav), RespawnState)
        state.AwaitOrdinaryRespawn(Player, Environment.TickCount64 - 300)
        For Each age In {200, 100}
            Dim sample = Frame(nav, panel, age:=age)
            Dim tick = DirectCast(NavType.GetMethod("HandleReturn", Members).Invoke(nav, {sample, Environment.TickCount64}), Task)
            tick.GetAwaiter().GetResult()
        Next
        If Not nav.ReturningToFarm Then Throw New InvalidOperationException("Farm return did not start.")
    End Sub

    Private Function SignedWord(bits As Long) As Integer
        Return CInt((bits And &HFFFFL) Xor &H8000L) - &H8000
    End Function

    Private Function CorrectZoom(game As Receiver, panel As Rectangle, startingDistance As Integer) As Boolean
        Dim distance = startingDistance, count = 0
        Dim chat As New Rectangle(0, 502, 412, 266)
        For Each m In game.Messages.SkipWhile(Function(msg) msg.Msg <> PreviewInput.RightUp).Skip(1)
            If m.Msg = PreviewInput.MouseMove AndAlso m.WParam = IntPtr.Zero Then Continue For
            If m.Msg <> PreviewInput.Wheel OrElse (m.WParam.ToInt64() And &HFFFFL) <> 0 Then Return False
            Dim delta = SignedWord(m.WParam.ToInt64() >> 16)
            Dim p = game.PointToClient(New Point(SignedWord(m.LParam.ToInt64()), SignedWord(m.LParam.ToInt64() >> 16)))
            If delta <> If(count < 32, 120, -120) OrElse Not game.ClientRectangle.Contains(p) OrElse
                panel.Contains(p) OrElse chat.Contains(p) Then Return False
            distance = Math.Clamp(distance - Math.Sign(delta), 0, 32)
            count += 1
        Next
        Return count = ExpectedFarmZoomEvents AndAlso distance = ExpectedFarmZoomOut
    End Function

    Private Sub CheckFarmZoom(check As Action(Of Boolean, String), game As Receiver, nav As MapNavigator, scenario As String)
        Dim automatic = scenario = "automatic", interrupted = False
        Dim panel As New Rectangle(If(automatic, 0, 510), 0, 514, 520)
        nav.BindReturn(Function() automatic, Function() Rectangle.Empty, Function() 0, Function() interrupted, Function() True, Function() Player)
        game.Messages.Clear()
        StartFarm(nav, panel, automatic)
        Dim sample = Frame(nav, panel)
        Advance(nav, sample)
        Advance(nav, sample)
        Advance(nav, Frame(nav, panel, age:=2000))
        Advance(nav, Frame(nav, panel, character:="OtherPlayer"))
        Advance(nav, Frame(nav, panel, blocked:=True))
        check(IsVerticalDrag(game.Messages, panel), $"Farm camera ({scenario}) tilts once and waits for a new clear frame before zooming")

        ' Interrupt the respawn at the previous five-notch limit. The remaining
        ' three wheel events must finish before the first ground click.
        Dim pauseAfter = If(automatic, 5, 2)
        game.OnWheel = Sub()
            If scenario = "stop" AndAlso game.Notches = 4 Then nav.Halt("Navigation stopped.")
            If game.Notches = 32 + pauseAfter Then interrupted = True
        End Sub
        For attempt = 1 To 45
            ' A busy UI can exhaust the life of a reading before the last notch.
            Threading.Thread.Sleep(20)
            sample = Frame(nav, panel)
            Advance(nav, sample, pumpMs:=If(automatic AndAlso attempt = 1, 90, 2))
            If scenario = "stop" AndAlso game.Notches >= 4 Then
                check(game.Notches = 4 AndAlso game.Messages.Last().Msg = PreviewInput.Wheel AndAlso
                      NavType.GetField("_targets", Members).GetValue(nav) Is Nothing,
                      "Stop cancels a farm zoom on the fourth notch without moving")
                game.OnWheel = Nothing
                Return
            End If
            If interrupted Then
                Threading.Thread.Sleep(20)
                Advance(nav, Frame(nav, panel))
                check(game.Notches = 32 + pauseAfter AndAlso game.Messages.Last().Msg = PreviewInput.Wheel,
                      $"An interrupted {scenario} farm zoom holds after {pauseAfter} outward notches without moving")
                interrupted = False
            End If
            If game.Notches >= ExpectedFarmZoomEvents OrElse game.Notches = 0 Then Exit For
        Next
        game.OnWheel = Nothing
        Advance(nav, sample)
        check(scenario <> "stop" AndAlso CorrectZoom(game, panel, If(automatic, 0, 32)),
              $"The {scenario} farm walk sends 32 inward and {ExpectedFarmZoomOut} outward notches over exposed ground before movement")
        Threading.Thread.Sleep(125)
        Advance(nav, Frame(nav, panel))
        check(game.Notches = ExpectedFarmZoomEvents AndAlso game.Messages.Where(Function(m) m.Msg = PreviewInput.RightDown).Count() = 1 AndAlso
              SingleGroundClick(game.Messages, panel),
              $"A later frame sends one {scenario} farm ground click without keys or another tilt or zoom (legacy UseWasd={automatic})")
        nav.Halt("Navigation stopped.")
    End Sub

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim folder = IO.Directory.CreateTempSubdirectory("MANCO-camera-")
        Try
            Using self = Diagnostics.Process.GetCurrentProcess(),
                game As New Receiver With {.ShowInTaskbar = False, .StartPosition = FormStartPosition.Manual,
                    .Location = New Point(-20000, -20000), .AutoScaleMode = AutoScaleMode.None,
                    .FormBorderStyle = FormBorderStyle.None, .ClientSize = MapNavigator.GameSize}
                game.Show()
                Application.DoEvents()
                Dim slot As New LauncherWindowNumbering.NumberedLauncher With {.Number = 3, .Handle = game.Handle,
                    .Pid = self.Id, .Started = self.StartTime.ToUniversalTime().Ticks}
                Using nav As New MapNavigator(slot, IO.Path.Combine(folder.FullName, "map-3.json"), Function() True, Function() False)
                    Dim interrupted = False
                    nav.BindReturn(Function() False, Function() Rectangle.Empty, Function() 0, Function() interrupted, Function() False, Function() Player)
                    Dim messages = game.Messages
                    For Each panelX In {510, 0}
                        Dim panel As New Rectangle(panelX, 0, 514, 520)
                        Dim side = If(panelX = 0, "left", "right")
                        messages.Clear()
                        StartWalk(nav, panel)
                        Advance(nav, Frame(nav, panel, age:=2000))
                        Advance(nav, Frame(nav, panel, character:="OtherPlayer"))
                        Advance(nav, Frame(nav, panel, blocked:=True))
                        check(messages.Count = 0, $"Stale, wrong-character and obstructed frames hold camera adjustment and movement with the map on the {side}")
                        Advance(nav, Frame(nav, panel))
                        check(IsVerticalDrag(messages, panel), $"A manual walk with the map on the {side} first drags down on exposed ground and releases right")
                        Threading.Thread.Sleep(250)
                        Advance(nav, Frame(nav, panel))
                        check(game.Notches = 0 AndAlso messages.Where(Function(m) m.Msg = &H204).Count() = 1 AndAlso SingleGroundClick(messages, panel),
                              $"Fresh coordinates allow one ground click without keys, zoom or a second tilt with the map on the {side}")
                    Next

                    messages.Clear()
                    Dim rightPanel As New Rectangle(510, 0, 514, 520)
                    StartWalk(nav, rightPanel)
                    Advance(nav, Frame(nav, rightPanel), pumpMs:=170)
                    check(IsVerticalDrag(messages, rightPanel), "A slow message loop still finishes the full downward stroke on one reading")

                    messages.Clear()
                    StartWalk(nav, rightPanel)
                    Dim covered = Frame(nav, rightPanel)
                    Reading.GetField("Inventory").SetValue(covered, New Rectangle(0, 0, 280, 466))
                    Reading.GetField("HudPanel").SetValue(covered, New Rectangle(280, 300, 170, 76))
                    Reading.GetField("NoticePanels").SetValue(covered, New List(Of Rectangle) From {New Rectangle(450, 220, 60, 100)})
                    Advance(nav, covered)
                    check(messages.Count = 0, "A map, inventory, HUD and notice covering the available paths hold the walk")

                    game.OnDragMove = Sub() interrupted = True
                    Advance(nav, Frame(nav, rightPanel))
                    check(messages.Select(Function(m) m.Msg).SequenceEqual({&H200, &H204, &H200, &H205}),
                          "An interruption releases the camera at the last safe point")
                    interrupted = False
                    game.OnDragMove = Nothing
                    messages.Clear()
                    Dim narrow = Frame(nav, rightPanel)
                    Dim inventory As New Rectangle(112, 40, 280, 466)
                    Reading.GetField("Inventory").SetValue(narrow, inventory)
                    Advance(nav, narrow)
                    check(IsVerticalDrag(messages, rightPanel) AndAlso New Point(messages(1).LParam.ToInt32()).X >= inventory.Right,
                          "A partial drag retries in the gap between inventory and map before any ground click")

                    messages.Clear()
                    StartWalk(nav, rightPanel)
                    game.OnDragMove = Sub() nav.Halt("Navigation stopped.")
                    Advance(nav, Frame(nav, rightPanel))
                    check(messages.Select(Function(m) m.Msg).SequenceEqual({&H200, &H204, &H200, &H205}) AndAlso
                          messages(3).WParam = IntPtr.Zero AndAlso messages(3).LParam = messages(2).LParam,
                          "Stopping during the first drag move releases right once at that point and sends no movement")
                End Using
                game.OnDragMove = Nothing
                Using nav As New MapNavigator(slot, IO.Path.Combine(folder.FullName, "map-3.json"), Function() True, Function() False)
                    For Each scenario In {"stop", "manual", "automatic"}
                        CheckFarmZoom(check, game, nav, scenario)
                    Next
                End Using
            End Using
        Finally
            folder.Delete(recursive:=True)
        End Try
    End Sub
End Module
