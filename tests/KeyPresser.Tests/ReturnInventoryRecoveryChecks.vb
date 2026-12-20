Imports System.Drawing
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module ReturnInventoryRecoveryChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Private Const SharedMembers As BindingFlags = BindingFlags.Static Or BindingFlags.NonPublic
    Private Const Hero As String = "bartman"
    Private ReadOnly Reading As Type = GetType(MapNavigator).GetNestedType("NavigationReading", BindingFlags.NonPublic)

    ' Reuse the V2 samples used for refilling. The second grid has its own
    ' window ornament and shares the bottom border of Inventario.
    Private Function InventoryFrame(origin As Point, expanded As Boolean) As GameTextReading
        Dim size = MapNavigator.GameSize
        Dim frame As New GameTextReading With {.ClientSize = size, .CapturedArea = New Rectangle(Point.Empty, size),
            .Pixels = Enumerable.Repeat(&H333333, size.Width * size.Height).ToArray()}
        ManaRefillChecks.Stamp(frame, "InventoryTitleSamples.png", origin + New Size(58, 35), 12)
        For panel = 0 To If(expanded, 1, 0)
            Dim top = origin.Y + panel * 465
            frame.Pixels((top + 7) * size.Width + origin.X + 6) = &HC08B59
            frame.Pixels((top + 8) * size.Width + origin.X + 8) = &H855320
            ManaRefillChecks.PutGrid(frame.Pixels, origin, panel = 1)
        Next
        Return frame
    End Function

    Private Class Receiver
        Inherits WaypointRecoveryChecks.Game
        Friend InventoryDown, InventoryUp As Integer
        Friend LastSample As Object

        Friend Sub New()
            MyBase.New(Hero, 7)
            Plan.OtherMaps(RespawnPlan.JinaMap) = JinaRoute.Create()
            GetType(MapNavigator).GetField("_lastRouteReadout", Members).SetValue(Nav, MapNavigator.MapArea)
            State.AwaitOrdinaryRespawn(Hero, Clock)
        End Sub

        Protected Overrides Sub WndProc(ByRef message As Message)
            If message.WParam.ToInt64() = CInt(Keys.I) Then
                If message.Msg = NativeMethods.WM_KEYDOWN Then InventoryDown += 1
                If message.Msg = NativeMethods.WM_KEYUP Then InventoryUp += 1
            End If
            MyBase.WndProc(message)
        End Sub

        ' The map is hidden until the game receives M. Exercise the same
        ' panel recognition and message ordering as an automatic return poll.
        Friend Function PollHidden(frame As GameTextReading, Optional owner As String = Hero,
                                   Optional capturedAt As Long? = Nothing) As Boolean
            Clock += 100
            Dim sample = Activator.CreateInstance(Reading, True)
            LastSample = sample
            Reading.GetField("CapturedAt").SetValue(sample, capturedAt.GetValueOrDefault(Clock))
            Reading.GetField("Character").SetValue(sample, owner)
            Reading.GetField("CanRequestMap").SetValue(sample, True)
            Reading.GetField("Prompt").SetValue(sample, False)
            Reading.GetField("Hp").SetValue(sample, 40)
            If frame Is Nothing Then
                Reading.GetField("InventoryInspected").SetValue(sample, True)
            Else
                GetType(MapNavigator).GetMethod("InspectReturnPanels", SharedMembers).Invoke(Nothing, {frame, sample})
                GetType(MapNavigator).GetMethod("InspectGroundPanels", SharedMembers).Invoke(Nothing, {frame, sample})
            End If
            GetType(MapNavigator).GetField("_latestReading", Members).SetValue(Nav, sample)
            Dim held = CBool(GetType(MapNavigator).GetMethod("HoldForRespawnInventory", Members).Invoke(Nav, {sample, Clock}))
            If Not held Then
                GetType(MapNavigator).GetMethod("RequestMapIfNeeded", Members).Invoke(Nav, {sample, Clock})
                DirectCast(GetType(MapNavigator).GetMethod("HandleReturn", Members).Invoke(Nav, {sample, Clock}), Task).GetAwaiter().GetResult()
            End If
            Application.DoEvents()
            Return held
        End Function
    End Class

    Friend Sub Run(check As Action(Of Boolean, String))
        For Each expanded In {False, True}
            Dim origin As New Point(If(expanded, 744, 550), 0)
            Dim frame = InventoryFrame(origin, expanded)
            Dim mode = If(expanded, "expanded", "single")
            ManaRefillChecks.Stamp(frame, "CharacterHud.png", New Point(298, 0), 76)
            Dim detected = GetType(MapNavigator).GetMethod("InspectNavigationFrame", SharedMembers).Invoke(
                Nothing, {frame, True, True, Rectangle.Empty, New RespawnPlan(), 0, False})
            check(CStr(Reading.GetField("Character").GetValue(detected)) = "seiya" AndAlso
                  CBool(Reading.GetField("CanRequestMap").GetValue(detected)) AndAlso
                  Not CBool(Reading.GetField("MapPanelVisible").GetValue(detected)) AndAlso
                  Not CBool(Reading.GetField("MapLayoutAmbiguous").GetValue(detected)) AndAlso
                  Not CBool(Reading.GetField("OtherPanelOpen").GetValue(detected)) AndAlso
                  DirectCast(Reading.GetField("Inventory").GetValue(detected), Rectangle).Location = origin,
                  $"The full navigation reader sees the living HUD, hidden map and {mode} inventory together")
            Using game As New Receiver()
                game.PollHidden(frame, capturedAt:=game.Clock - 2000)
                Dim held = game.PollHidden(frame)
                Dim extra = DirectCast(Reading.GetField("ExtraInventory").GetValue(game.LastSample), Rectangle)
                check(DirectCast(Reading.GetField("Inventory").GetValue(game.LastSample), Rectangle) =
                      New Rectangle(origin, New Size(280, If(expanded, 645, 466))) AndAlso
                      extra = If(expanded, New Rectangle(origin.X, 465, 280, 180), Rectangle.Empty) AndAlso
                      Not CBool(Reading.GetField("OtherPanelOpen").GetValue(game.LastSample)),
                      $"Game 7 identifies the {mode} inventory with no map or coordinate strip")
                game.PollHidden(frame, capturedAt:=game.Clock)
                check(held AndAlso game.InventoryDown = 0 AndAlso game.MapKeys = 0,
                      $"Stale or duplicate {mode} inventory images cannot authorize I or M")
                game.PollHidden(frame)
                game.PollHidden(frame)
                check(game.InventoryDown = 1 AndAlso game.InventoryUp = 1 AndAlso game.MapKeys = 0 AndAlso game.Clicks = 0,
                      $"Game 7 closes the {mode} inventory with one I pair and waits without toggling again")
                Dim first = game.PollHidden(Nothing)
                Dim repeated = game.PollHidden(Nothing, capturedAt:=game.Clock)
                check(first AndAlso repeated AndAlso game.MapKeys = 0 AndAlso game.Nav.BlocksCombat,
                      $"One clear {mode} inventory image cannot release the hold, even when repeated")
                game.PollHidden(Nothing)
                game.PollHidden(Nothing)
                game.PollHidden(Nothing)
                check(game.MapKeys = 1 AndAlso game.MapReleases = 1 AndAlso game.InventoryDown = 1 AndAlso
                      game.State.Phase = RespawnPhase.AwaitSpawn, $"Game 7 requests the map once after {mode} inventory closure")
                Dim spawn As New Point(335, 821)
                game.ObserveArrival(spawn, 40, RespawnPlan.JinaMap)
                Dim waiting = game.State.Phase = RespawnPhase.AwaitSpawn
                game.ObserveArrival(spawn, 40, RespawnPlan.JinaMap)
                check(waiting AndAlso game.Nav.ReturningToFarm AndAlso game.Remaining.FirstOrDefault() = New Point(311, 820) AndAlso
                      game.Nav.BlocksCombat AndAlso game.Clicks = 0, $"Two Jina spawn fixes restart the route after {mode} inventory closure")
                game.Nav.ClearReturnCheckpoint()
            End Using
            Using changed As New Receiver()
                changed.PollHidden(frame)
                changed.PollHidden(frame, owner:="DifferentPlayer")
                check(changed.InventoryDown = 0 AndAlso changed.MapKeys = 0,
                      $"A different character cannot close the {mode} inventory or open the map")
            End Using
        Next

        Dim both = InventoryFrame(New Point(744, 0), True)
        Using ignored As New Receiver()
            ignored.PollHidden(both)
            ignored.PollHidden(both)
            ignored.Clock += 4000
            ignored.PollHidden(both)
            check(ignored.InventoryDown = 1 AndAlso ignored.InventoryUp = 1 AndAlso ignored.MapKeys = 0 AndAlso
                  ignored.State.Phase = RespawnPhase.Paused AndAlso ignored.Nav.DashboardRecoveryAlert.Contains("Inventory"),
                  "An ignored inventory key pauses with an alert instead of sending another toggle or M")
        End Using
        ' Keep the lower ornament but remove one grid intersection. This
        ' could be another window in front of the main inventory.
        both.Pixels(485 * MapNavigator.GameSize.Width + 744 + 24) = 0
        Using covered As New Receiver()
            GetType(MapNavigator).GetField("_lastRouteReadout", Members).SetValue(covered.Nav, Rectangle.Empty)
            covered.PollHidden(both)
            covered.PollHidden(both)
            check(CBool(Reading.GetField("OtherPanelOpen").GetValue(covered.LastSample)) AndAlso
                  covered.InventoryDown = 0 AndAlso covered.MapKeys = 0 AndAlso covered.Nav.BlocksCombat,
                  "An unidentified panel below Inventario cannot authorize I or M")
        End Using
    End Sub
End Module
