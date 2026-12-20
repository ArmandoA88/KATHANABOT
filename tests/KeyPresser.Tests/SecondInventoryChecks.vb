Imports System.Drawing
Imports TantraBot

Friend Module SecondInventoryChecks
    Private ReadOnly Bag As New Rectangle(710, 68, 280, 466)
    Private ReadOnly Extra As New Rectangle(710, 533, 280, 180)
    Private ReadOnly TabPoint As New Point(959, 381)
    Private ReadOnly Source As New Point(752, 572)

    Private Class Replay
        Friend Slot As Integer
        Friend Settings As New KeyPresserSettings With {.AutoRefillManaSlot = True, .AutoRefillHpSlot = True}
        Friend Refill As ManaRefillCheck
        Friend TabResponds As Boolean = True

        ' r = capture, I = inventory key, T = click II, D = drag from the second grid.
        Friend Function Trace(ParamArray frames As ManaSlotReading()) As String
            Dim events = ""
            Dim queue As New Queue(Of ManaSlotReading)(frames)
            Refill = New ManaRefillCheck(Slot)
            Refill.RunAsync(Settings, 0,
                Function()
                    events &= "r"
                    Return Task.FromResult(If(queue.Count > 0, queue.Dequeue(), Nothing))
                End Function,
                Function()
                    events &= "I"
                    Return True
                End Function,
                Function(p)
                    events &= If(p = Source AndAlso Refill.Adjusting, "D", "!")
                    Return Task.FromResult(True)
                End Function,
                Function(p)
                    events &= If(p = TabPoint AndAlso Refill.Adjusting, "T", "!")
                    Return TabResponds
                End Function).GetAwaiter().GetResult()
            Return events
        End Function
    End Class

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim closed As New ManaSlotReading With {.Slot = ManaSlotState.Empty}
        Dim main As New ManaSlotReading With {.Slot = ManaSlotState.Empty, .Inventory = Bag, .ExtraTab = TabPoint}
        Dim stock As New ManaSlotReading With {.Slot = ManaSlotState.Empty, .Inventory = Bag, .ExtraInventory = Extra,
            .ExtraTab = TabPoint, .Bottle = Source, .BottleKind = ManaBottleKind.Straight}
        Dim filled As New ManaSlotReading With {.Slot = ManaSlotState.Bottle, .Inventory = Bag, .ExtraInventory = Extra, .ExtraTab = TabPoint}
        Dim empty As New ManaSlotReading With {.Slot = ManaSlotState.Empty, .Inventory = Bag, .ExtraInventory = Extra, .ExtraTab = TabPoint}

        For Each slot In {0, 2}
            Dim test As New Replay With {.Slot = slot}
            Dim potion = If(slot = 0, "Mana", "HP")
            check(test.Trace(closed, closed, closed, main, main, main, stock, stock, stock, filled) = "rrrIrrrTrrrDrI" AndAlso
                  test.Refill.Attempts = 0, $"{potion} verifies both grids and the filled shortcut, then closes both with I")
            check(test.Trace(main, main, main, stock, stock, stock, filled) = "rrrTrrrDrT" AndAlso test.Refill.Attempts = 0,
                  $"{potion} restores the player's open main inventory by closing only II")
            check(test.Trace(stock, stock, stock, filled) = "rrrDr", $"{potion} leaves two already open inventories unchanged")
            check(test.Trace(main, main, main, empty, empty, empty) = "rrrTrrrT" AndAlso
                  test.Refill.OutOfStock AndAlso test.Refill.OpenedInventory,
                  $"{potion} reports missing stock only after checking the second grid")
            test.Settings.ManaRefillRestoreInventory = slot <> 0
            test.Settings.HpRefillRestoreInventory = slot = 0
            check(test.Trace(main, main, main, stock, stock, stock, filled) = "rrrTrrrDr", $"{potion} can leave II open")
            test.Settings.ManaRefillOpenInventory = slot <> 0
            test.Settings.HpRefillOpenInventory = slot = 0
            check(test.Trace(main, main, main) = "rrr", $"{potion} manual inventory mode never opens II")
        Next

        Dim probe As New Replay()
        Dim noTab As New ManaSlotReading With {.Slot = ManaSlotState.Empty, .Inventory = Bag}
        Dim moved As New ManaSlotReading With {.Slot = ManaSlotState.Empty, .Inventory = Bag, .ExtraTab = TabPoint,
            .ExtraInventory = New Rectangle(700, 533, 280, 180), .Bottle = Source, .BottleKind = ManaBottleKind.Straight}
        check(probe.Trace(noTab, noTab, noTab) = "rrr", "No II control means no speculative click")
        check(probe.Trace(noTab, noTab, main).All(Function(e) e = "r"c), "A newly appearing II control needs repeated verification")
        check(probe.Trace(main, main, main, main, main, main, main, main) = "rrrTrrrrr", "An ignored II click times out without a second click")
        check(probe.Trace(main, main, main, stock, stock, moved) = "rrrTrrr", "A moved second inventory cancels the pending drag")
        check(probe.Trace(main, main, main, stock, stock, stock, Nothing) = "rrrTrrrDr", "Lost confirmation prevents a blind click to close II")
        filled.ExtraTab = Nothing
        check(probe.Trace(main, main, main, stock, stock, stock, filled) = "rrrTrrrDr", "Restoring II requires fresh tab evidence")
        filled.ExtraTab = New Point(939, 381)
        check(probe.Trace(main, main, main, stock, stock, stock, filled) = "rrrTrrrDr", "A moved II control cannot receive the restore click")
        probe.TabResponds = False
        check(probe.Trace(main, main, main) = "rrrT", "A failed II click cannot start a drag or retry")
    End Sub
End Module
