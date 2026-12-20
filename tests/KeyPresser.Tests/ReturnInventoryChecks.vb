Imports System.Drawing
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module ReturnInventoryChecks
    Private Class InventoryWindow
        Inherits Form
        Public InventoryKeys As Integer
        Protected Overrides Sub WndProc(ByRef m As Message)
            If (m.Msg = NativeMethods.WM_KEYDOWN OrElse m.Msg = NativeMethods.WM_KEYUP) AndAlso m.WParam.ToInt32() = CInt(Keys.I) Then InventoryKeys += 1
            MyBase.WndProc(m)
        End Sub
    End Class

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim inventory As Rectangle
        Using stream = GetType(ReturnInventoryChecks).Assembly.GetManifestResourceStream("InventoryTitleSamples.png"), samples As New Bitmap(stream)
            For index = 0 To 1
                Dim origin As New Point(If(index = 0, 232, 406), 103)
                Dim frame As New GameTextReading With {.ClientSize = MapNavigator.GameSize, .CapturedArea = New Rectangle(origin, New Size(51, 12)),
                    .Pixels = New Integer(51 * 12 - 1) {}}
                For y = 0 To 11
                    For x = 0 To 50
                        frame.Pixels(y * 51 + x) = samples.GetPixel(x, index * 12 + y).ToArgb()
                    Next
                Next
                inventory = MapNavigator.FindReturnInventory(frame)
                check(inventory = New Rectangle(origin.X - 58, 68, 280, 466), "The native inventory is located from its movable Inventario tab, including under the translucent notice")
                Array.Clear(frame.Pixels, 51 * 4, 51)
                check(MapNavigator.FindReturnInventory(frame).IsEmpty, "A damaged inventory title cannot request I")
            Next
        End Using
        Using game As New InventoryWindow With {.ClientSize = MapNavigator.GameSize, .FormBorderStyle = FormBorderStyle.None, .ShowInTaskbar = False}
            Dim target As New LauncherWindowNumbering.NumberedLauncher With {.Number = 4, .Handle = game.Handle, .Pid = Environment.ProcessId}
            Using nav As New MapNavigator(target, IO.Path.Combine(IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"), "map-4.json"), Function() False)
                nav.BindReturn(Function() True, Function() Rectangle.Empty, Function() 5, Function() False, Function() True, Function() "xHOMEROx")
                Const flags As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
                Dim kind = GetType(MapNavigator).GetNestedType("NavigationReading", BindingFlags.NonPublic)
                Dim sample = Activator.CreateInstance(kind, True)
                Dim setValue As Action(Of String, Object) = Sub(field, value) kind.GetField(field).SetValue(sample, value)
                setValue("InventoryInspected", True)
                setValue("Inventory", inventory)
                setValue("Character", "xHOMEROx")
                setValue("Hp", 80)
                setValue("Prompt", False)
                Dim hold = GetType(MapNavigator).GetMethod("HoldForInventory", flags)
                Dim now = Environment.TickCount64
                Dim inspect As Func(Of Point?, Boolean) = Function(click)
                    now += 400
                    setValue("CapturedAt", now)
                    Dim held = CBool(hold.Invoke(nav, {sample, now, click}))
                    Application.DoEvents()
                    Return held
                End Function
                check(Not inspect(New Point(20, 410)) AndAlso game.InventoryKeys = 0, "An unrelated open inventory does not receive I")
                check(inspect(New Point(495, 506)) AndAlso game.InventoryKeys = 2, "A ground click inside Inventario is held and a single I pair is sent to that game")
                check(inspect(Nothing) AndAlso game.InventoryKeys = 2, "A still-open inventory cannot receive another toggle or ground click")
                setValue("Inventory", Rectangle.Empty)
                check(inspect(Nothing) AndAlso Not inspect(Nothing), "The saved return continues only after two clear inventory captures")
                setValue("Inventory", inventory)
                setValue("CoordinateStrip", New Rectangle(520, 503, 80, 13))
                check(inspect(Nothing) AndAlso game.InventoryKeys = 4, "A verified inventory covering unreadable X/Y can also be closed")
                setValue("Inventory", Rectangle.Empty)
                inspect(Nothing)
                inspect(Nothing)
                Dim plan = DirectCast(GetType(MapNavigator).GetField("_returnPlan", flags).GetValue(nav), RespawnPlan)
                Dim state = DirectCast(GetType(MapNavigator).GetField("_returnState", flags).GetValue(nav), RespawnState)
                plan.Enabled = True
                plan.OtherMaps.Add("Jina", New ReturnMap With {.Landmark = RespawnPlan.JinaLabel,
                    .Route = New List(Of Point) From {New Point(335,821),New Point(311,820)}})
                Dim parked As New Rectangle(0,0,514,520)
                setValue("Inventory", New Rectangle(138,52,280,466))
                setValue("MapPanelVisible", True)
                setValue("MapPanel", parked)
                setValue("CanRequestMap", True)
                setValue("CoordinateStrip", New Rectangle(6,503,80,13))
                setValue("DisplayPosition", New Point(335,821))
                check(Not inspect(Nothing) AndAlso game.InventoryKeys = 4, "Ordinary play leaves an inventory over a map landmark alone")
                state.AwaitOrdinaryRespawn("xHOMEROx", now)
                setValue("Character", "DifferentCharacter")
                check(Not inspect(Nothing) AndAlso game.InventoryKeys = 4, "A different character cannot close inventory to uncover a saved landmark")
                setValue("Character", "xHOMEROx")
                check(inspect(Nothing) AndAlso game.InventoryKeys = 4, "An already parked full map with readable X/Y needs a second matching inventory obstruction")
                check(nav.RecoveryNotice.Contains("map label (1/2)"), "The inventory wait identifies the covered map label and pending confirmation")
                check(inspect(Nothing) AndAlso inspect(Nothing) AndAlso game.InventoryKeys = 6,
                      "At respawn exactly one I pair uncovers JINA TOWN when the saved route identity is still unknown")
                check(nav.RecoveryNotice.Contains("Sent I") AndAlso nav.RecoveryNotice.Contains("4s left"),
                      "The inventory wait counts down until the existing timeout without sending another key")
                setValue("Inventory", Rectangle.Empty)
                check(inspect(Nothing) AndAlso Not inspect(Nothing) AndAlso game.InventoryKeys = 6,
                      "After two empty inventory captures the original full map is ready for fresh identity and spawn verification")
            End Using
        End Using
    End Sub
End Module
