Imports System.Drawing
Imports TantraBot

Friend Module ManaRefillChecks
    Private Const W As Integer = 1024
    Private ReadOnly Bag As New Rectangle(710, 68, 280, 466)
    Private ReadOnly Source As New Point(892, 371)

    Friend Sub Run(check As Action(Of Boolean, String))
        CheckFrames(check)
        Dim closed As New ManaSlotReading With {.Slot = ManaSlotState.Empty}
        Dim available As New ManaSlotReading With {.Slot = ManaSlotState.Empty, .Inventory = Bag, .Bottle = Source}
        Dim emptyBag As New ManaSlotReading With {.Slot = ManaSlotState.Empty, .Inventory = Bag}
        Dim filled As New ManaSlotReading With {.Slot = ManaSlotState.Bottle, .Inventory = Bag}
        Dim occupied As New ManaSlotReading With {.Slot = ManaSlotState.Occupied, .Inventory = Bag}
        Dim moved As New ManaSlotReading With {.Slot = ManaSlotState.Empty, .Inventory = New Rectangle(300, 80, 280, 466),
            .Bottle = New Point(342, 383)}
        Dim settings As New KeyPresserSettings With {.AutoRefillManaSlot = True}
        Dim test As New Replay()
        test.Play(settings, closed, closed, filled)
        check(test.Events = "rrr", "Two empty frames followed by a bottle never open inventory")
        test.Play(settings, closed, closed, closed, closed, available, available, available, filled)
        check(test.Events = "rrrIrrrrDrI" AndAlso test.Result = "" AndAlso test.Check.Attempts = 0,
              "Open once, await the grid, drag the bottle, verify slot 10 and restore the original inventory state")
        test.Play(settings, available, available, available, filled)
        check(test.Events = "rrrDr" AndAlso test.Result = "", "An inventory left open by the player stays open")
        test.Play(settings, occupied)
        check(test.Events = "r" AndAlso test.Result = ManaRefillCheck.Occupied, "A different item in slot 10 is left alone")
        test.Play(settings, available, available, Nothing)
        check(test.Events = "rrr", "Lost character evidence blocks the drag")
        test.Play(settings, available, available, moved)
        check(test.Events = "rrr", "A moved inventory invalidates the candidate")
        test.Play(settings, available, available, emptyBag, emptyBag)
        check(test.Events = "rrrr" AndAlso test.Result = ManaRefillCheck.NoStock, "A vanished bottle cancels the drag and reports missing stock")
        test.Play(settings, Enumerable.Repeat(available, 12).ToArray())
        check(test.Events = "rrrDrrrDrrrDrrr" AndAlso test.Check.Attempts = 3 AndAlso test.Result = ManaRefillCheck.Failed,
              "An ignored drag requires three more empty readings and stops after three attempts")
        test.Previous = test.Check.Attempts
        test.Play(settings, closed, closed, closed)
        check(test.Events = "rrr" AndAlso test.Result = ManaRefillCheck.Failed, "The retry limit survives later checks")
        test.Play(settings, filled)
        check(test.Check.Attempts = 0, "Manually replacing a bottle clears the retry limit")
        test.Previous = 0
        test.Play(settings, Enumerable.Repeat(closed, 8).ToArray())
        check(test.Events = "rrrIrrrrr", "An ignored I never triggers blind toggles or clicks")
        settings.ManaRefillRestoreInventory = False
        test.Play(settings, closed, closed, closed, available, available, available, filled)
        check(test.Events = "rrrIrrrDr", "Restoring inventory visibility can be disabled")
        settings.ManaRefillOpenInventory = False
        test.Play(settings, closed, closed, closed)
        check(test.Events = "rrr", "Manual inventory mode never sends I")
    End Sub

    Private Class Replay
        Friend Events As String
        Friend Result As String
        Friend Check As ManaRefillCheck
        Friend Previous As Integer

        Friend Sub Play(settings As KeyPresserSettings, ParamArray frames As ManaSlotReading())
            Events = ""
            Dim queue As New Queue(Of ManaSlotReading)(frames)
            Check = New ManaRefillCheck()
            Result = Check.RunAsync(settings, Previous,
                Function()
                    Events &= "r"
                    Return Task.FromResult(queue.Dequeue())
                End Function,
                Function()
                    Events &= "I"
                    Return True
                End Function,
                Function(p)
                    If p <> Source OrElse Not Check.Adjusting Then Throw New InvalidOperationException("Unverified drag")
                    Events &= "D"
                    Return Task.FromResult(True)
                End Function).GetAwaiter().GetResult()
        End Sub
    End Class

    Private Sub Stamp(frame As GameTextReading, name As String, p As Point, height As Integer)
        Using stream = GetType(ManaRefillChecks).Assembly.GetManifestResourceStream(name), bitmap As New Bitmap(stream)
            For y = 0 To Math.Min(height, bitmap.Height) - 1
                For x = 0 To bitmap.Width - 1
                    frame.Pixels((y + p.Y) * W + x + p.X) = bitmap.GetPixel(x, y).ToArgb()
                Next
            Next
        End Using
    End Sub

    Private Sub PutBottle(px As Integer(), p As Point)
        Dim i = p.Y * W + p.X
        For Each mark In {(-12 * W - 1, &HE9E6F6), (-10 * W + 1, &HB2351E), (-6 * W, &HD8713E), (-5 * W - 1, &HF2E9DC),
                           (-3, &HFDFDFD), (2, &H9AEEFC), (2 * W - 4, &HFDFDFD), (2 * W + 4, &HC6F3FD), (4 * W, &H0091CC),
                           (6 * W - 5, &H00A0D6), (6 * W + 4, &H00A1CD), (8 * W - 4, &HAEEFFD), (10 * W, &H00669C), (10 * W + 4, &H003655)}
            ' The shortcut number is drawn over the bottle neck.
            If p <> ManaSlotReader.Destination OrElse mark.Item1 > -W Then px(i + mark.Item1) = mark.Item2
        Next
    End Sub

    Private Sub PutGrid(px As Integer(), origin As Point, extra As Boolean)
        Dim top = origin.Y + If(extra, 485, 285)
        Dim ink = If(extra, {&H8D7E64, &HC5B67A, &HBDA268, &H84714E, &H606152, &H5D6C67, &H83A7A4},
                            {&H564D46, &H988055, &H856D45, &H5B4C33, &H484639, &H47524E, &H799692})
        For row = 0 To 4
            For col = 0 To 6
                px((top + row * 35) * W + origin.X + 24 + col * 35) = ink(col)
            Next
        Next
    End Sub

    Private Sub CheckFrames(check As Action(Of Boolean, String))
        Dim client = MapNavigator.GameSize
        Dim frame As New GameTextReading With {.ClientSize = client, .CapturedArea = New Rectangle(Point.Empty, client),
            .Pixels = New Integer(W * client.Height - 1) {}}
        Dim px = frame.Pixels
        Dim plan As New RespawnPlan()
        Stamp(frame, "CharacterHud.png", New Point(419, 636), 76)
        Dim read As Func(Of ManaSlotReading) = Function() ManaSlotReader.Inspect(frame, "seiya", plan)
        check(read() Is Nothing, "A missing skill bar cannot be read as empty")
        For y = 369 To 400
            Array.Fill(px, &H445533, y * W + 6, 32)
        Next
        px(366 * W + 2) = &HE2DFC5
        px(366 * W + 28) = &H4A3726
        px(403 * W + 2) = &HF7FFF0
        px(403 * W + 37) = &H504723
        px(382 * W + 38) = &HC9AC85
        For y = 375 To 382
            px(y * W + 13) = &HFFFFFF
            px(y * W + 14) = 0
            px(y * W + 19) = &HFFFFFF
            px(y * W + 17) = &HFFFFFF
            px(y * W + 21) = &HFFFFFF
            px(y * W + 22) = 0
        Next
        Dim sample = read()
        check(sample IsNot Nothing AndAlso sample.Slot = ManaSlotState.Empty AndAlso ManaSlotReader.Inspect(frame, "Other", plan) Is Nothing,
              "Empty slot 10 requires its own live character")
        px(369 * W + 6) = &H151312
        px(369 * W + 15) = &H060707
        px(369 * W + 37) = &H24160B
        check(ManaSlotReader.ReadSlot(px) = ManaSlotState.Occupied, "A skill icon on cooldown stays in slot 10")
        Array.Fill(px, &H445533, 369 * W + 6, 32)
        For y = 385 To 397
            px(y * W + (y - 375)) = &HB8BCAC
        Next
        check(ManaSlotReader.ReadSlot(px) = ManaSlotState.Empty, "A visible paving seam through the empty slot is allowed")
        px(390 * W + 15) = &H00FAFF
        check(ManaSlotReader.ReadSlot(px) = ManaSlotState.Occupied, "A bright blue highlight alone cannot trigger replacement")
        px(390 * W + 15) = &HB8BCAC
        Stamp(frame, "InventoryTitleSamples.png", Bag.Location + New Size(58, 35), 12)
        check(read() Is Nothing, "An inventory title without the native grid is insufficient")
        PutGrid(px, Bag.Location, False)
        PutBottle(px, Source)
        sample = read()
        check(sample IsNot Nothing AndAlso sample.Inventory = Bag AndAlso sample.Bottle.Equals(Source),
              "A blue bottle in the moved inventory is located by cell")
        px((Source.Y - 6) * W + Source.X) = &H00FFFF
        sample = read()
        check(sample IsNot Nothing AndAlso Not sample.Bottle.HasValue, "Blue artwork without the bottle neck is rejected")
        Dim last As New Point(Bag.X + 217, Bag.Y + 609)
        PutBottle(px, last)
        sample = read()
        check(sample IsNot Nothing AndAlso Not sample.Bottle.HasValue, "A blue icon outside the bag grid cannot be selected")
        PutGrid(px, Bag.Location, True)
        sample = read()
        check(sample IsNot Nothing AndAlso sample.Bottle.Equals(last), "A verified second inventory includes its last cell")
        For y = 398 To 400
            Array.Clear(px, y * W + 6, 32)
        Next
        check(ManaSlotReader.ReadSlot(px) = ManaSlotState.Occupied, "An opaque inventory shortcut is not empty")
        PutBottle(px, ManaSlotReader.Destination)
        check(ManaSlotReader.ReadSlot(px) = ManaSlotState.Bottle, "The assigned shortcut confirms the drop")
    End Sub
End Module
