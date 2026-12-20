Imports System.Drawing
Imports TantraBot

Friend Module ManaRefillChecks
    Private Const W As Integer = 1024
    Private ReadOnly Bag As New Rectangle(710, 68, 280, 466)
    Private ReadOnly Source As New Point(892, 371)
    Private ReadOnly BottleOffsets As Integer() = {-12 * W - 1, -10 * W + 1, -6 * W, -5 * W - 1, -3, 2, 2 * W - 4,
        2 * W + 4, 4 * W, 6 * W - 5, 6 * W + 4, 8 * W - 4, 10 * W, 10 * W + 4}
    Private ReadOnly Straight As Integer() = {&HE9E6F6, &HB2351E, &HD8713E, &HF2E9DC, &HFDFDFD, &H9AEEFC, &HFDFDFD,
        &HC6F3FD, &H0091CC, &H00A0D6, &H00A1CD, &HAEEFFD, &H00669C, &H003655}
    ' Independently sampled at inventory centers (824,371), (929,406) and (894,371).
    ' Both blue shortcuts at (21,385) match except for the white 10 over the neck.
    Private ReadOnly Teardrop As Integer() = {&H170E24, &HFDBEBA, &H01013D, &H010101, &H7AA0BC, &H0098D1, &H447399,
        &H31A7D3, &HA8CFE2, &H006BA6, &H5ACDF3, &H5CC8FD, &H45C9ED, &H00336A}
    Private ReadOnly Flask As Integer() = {&H001165, &H32454B, &HFDFDFD, &H330200, &H000000, &HC34200, &H0063A0,
        &H16B4E1, &H9CDBF1, &H8BDCF2, &H03ABD7, &HA5E3F6, &H004A80, &H008FBF}
    ' The red teardrop and straight bottle match the shortcuts in slots 1 and 2
    ' at (21,34) and (21,73). The red flask was sampled in the bag at (824,476).
    Private ReadOnly RedTeardrop As Integer() = {&H38331D, &HB3F2FD, &H7D4C21, &H00051A, &HD97E7D, &HFB0707, &HA85B5B,
        &HD73A3A, &HF10000, &HE20000, &HFD726B, &HFD7F6A, &HFB5A5A, &HAB0909}
    Private ReadOnly RedStraight As Integer() = {&HF9F2D7, &H4BAFD4, &H4AA5EF, &HCBE1F4, &HFDFAFA, &HFD9597, &HFBEAEA,
        &HFDBABA, &HFD0000, &HFD191A, &HFD2126, &HFAA3A3, &HDA0000, &H320000}
    Private ReadOnly RedFlask As Integer() = {&H9E2401, &H935A7F, &HFDFDFD, &H0B3781, &H814540, &H249DE9, &HD80000,
        &HFD2626, &HF19A9A, &HF78485, &HFD1217, &HF39D9D, &HC30000, &HD40F15}

    ' Common pixels across seven captures. # is white, 0 is the black shadow.
    Private ReadOnly NumberRows As String() = {
        "..#0.. .##0.. #0#0.. 0.#0.. ..#0.. ..#0.. ..#0.. ..#0.. ..0...",
        ".###0. #000#0 0...#0 ....#0 ...#0. ..#0.. .#0... #####0 00000.",
        ".###0. #000#0 0...#0 ..##0. ..00#0 ....#0 #0..#0 0###0. .000..",
        "...#0. ..##0. .#0#0. .#0#0. #0.#0. #####0 000#0. ...#0. ...0..",
        ".####0 .#000. #0.... ####0. 0000#0 ....#0 #0..#0 0###0. .000..",
        ".###0. #000#0 #0..0. ####0. #000#0 #0..#0 #0..#0 0###0. .000..",
        "#####0 000#0. ...#0. ..#0.. ..#0.. .#0... .#0... .#0... .0....",
        ".###0. #000#0 #0..#0 0###0. #000#0 #0..#0 #0..#0 0###0. .000..",
        ".###0. #000#0 #0..#0 #0..#0 0####0 .000#0 #0..#0 0###0. .000.."}

    Friend Sub Run(check As Action(Of Boolean, String))
        CheckFrames(check)
        SecondInventoryChecks.Run(check)
        Dim closed As New ManaSlotReading With {.Slot = ManaSlotState.Empty}
        Dim available As New ManaSlotReading With {.Slot = ManaSlotState.Empty, .Inventory = Bag, .Bottle = Source, .BottleKind = ManaBottleKind.Straight}
        Dim emptyBag As New ManaSlotReading With {.Slot = ManaSlotState.Empty, .Inventory = Bag}
        Dim filled As New ManaSlotReading With {.Slot = ManaSlotState.Bottle, .Inventory = Bag}
        Dim occupied As New ManaSlotReading With {.Slot = ManaSlotState.Occupied, .Inventory = Bag}
        Dim moved As New ManaSlotReading With {.Slot = ManaSlotState.Empty, .Inventory = New Rectangle(300, 80, 280, 466),
            .Bottle = New Point(342, 383), .BottleKind = ManaBottleKind.Straight}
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
        CheckHpLoop(check, closed, available, emptyBag, filled, occupied)
    End Sub

    Private Sub CheckHpLoop(check As Action(Of Boolean, String), closed As ManaSlotReading, available As ManaSlotReading,
                            emptyBag As ManaSlotReading, filled As ManaSlotReading, occupied As ManaSlotReading)
        Dim settings As New KeyPresserSettings With {
            .AutoRefillHpSlot = True, .HpRefillMaxAttempts = 1, .HpRefillOpenInventory = True, .HpRefillRestoreInventory = True,
            .ManaRefillMaxAttempts = 3, .ManaRefillOpenInventory = False, .ManaRefillRestoreInventory = False}
        Dim test As New Replay With {.HpSlot = 2}
        test.Play(settings, closed, closed, closed, available, available, available, filled)
        check(test.Events = "rrrIrrrDrI" AndAlso test.Check.OpenedInventory AndAlso test.Result = "" AndAlso test.Check.Attempts = 0,
              "HP opens and restores inventory independently of mana and confirms the new shortcut")
        test.Play(settings, closed, closed, occupied)
        check(test.Events = "rrr" AndAlso test.Result.Contains("HP slot 2") AndAlso test.Result.Contains("occupied"),
              "A skill appearing before the HP refill cancels the inventory request and identifies slot 2")
        test.Play(settings, closed, closed, closed, emptyBag, emptyBag, emptyBag)
        check(test.Events = "rrrIrrrI" AndAlso test.Check.OutOfStock AndAlso test.Result.Contains("red HP") AndAlso test.Result.Contains("slot 2"),
              "Missing HP stock restores the inventory and reports the red potion and shortcut")
        test.Play(settings, Enumerable.Repeat(available, 6).ToArray())
        check(test.Events = "rrrDrrr" AndAlso test.Check.Attempts = 1 AndAlso test.Result.Contains("HP refill failed") AndAlso
              test.Result.Contains("slot 2"), "An ignored HP drag honors the HP retry limit independently of mana")
        test.Previous = test.Check.Attempts
        test.Play(settings, closed, closed, closed)
        check(test.Events = "rrr" AndAlso test.Result.Contains("HP refill failed"), "HP retries stay exhausted across inspections")
        test.Play(settings, filled)
        check(test.Events = "r" AndAlso test.Result = "" AndAlso test.Check.Attempts = 0, "A manually restored HP shortcut clears the retry limit")
        test.Previous = 0
        settings.HpRefillRestoreInventory = False
        settings.ManaRefillRestoreInventory = True
        test.Play(settings, closed, closed, closed, available, available, available, filled)
        check(test.Events = "rrrIrrrDr", "HP can leave inventory open even when mana restores it")
        settings.HpRefillOpenInventory = False
        settings.ManaRefillOpenInventory = True
        test.Play(settings, closed, closed, closed)
        check(test.Events = "rrr" AndAlso test.Result.Contains("Open inventory") AndAlso test.Result.Contains("HP slot 2"),
              "Manual HP inventory mode identifies the selected key and sends no I")
    End Sub

    Private Class Replay
        Friend Events As String
        Friend Result As String
        Friend Check As ManaRefillCheck
        Friend Previous As Integer
        Friend HpSlot As Integer
        Friend ExpectedSource As Point = Source

        Friend Sub Play(settings As KeyPresserSettings, ParamArray frames As ManaSlotReading())
            Events = ""
            Dim queue As New Queue(Of ManaSlotReading)(frames)
            Check = New ManaRefillCheck(hpSlot:=HpSlot)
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
                    If p <> ExpectedSource OrElse Not Check.Adjusting Then Throw New InvalidOperationException("Unverified drag")
                    Events &= "D"
                    Return Task.FromResult(True)
                End Function).GetAwaiter().GetResult()
        End Sub
    End Class

    Friend Sub Stamp(frame As GameTextReading, name As String, p As Point, height As Integer)
        Using stream = GetType(ManaRefillChecks).Assembly.GetManifestResourceStream(name), bitmap As New Bitmap(stream)
            For y = 0 To Math.Min(height, bitmap.Height) - 1
                For x = 0 To bitmap.Width - 1
                    frame.Pixels((y + p.Y) * W + x + p.X) = bitmap.GetPixel(x, y).ToArgb()
                Next
            Next
        End Using
    End Sub

    Private Sub PutBottle(px As Integer(), p As Point, colors As Integer())
        Dim i = p.Y * W + p.X
        For mark = 0 To BottleOffsets.Length - 1
            px(i + BottleOffsets(mark)) = colors(mark)
        Next
        If p = ManaSlotReader.Destination Then px(i - 6 * W) = &HFFFFFF
    End Sub

    Friend Sub PutGrid(px As Integer(), origin As Point, extra As Boolean)
        Dim top = origin.Y + If(extra, 485, 285)
        Dim ink = If(extra, {&H8D7E64, &HC5B67A, &HBDA268, &H84714E, &H606152, &H5D6C67, &H83A7A4},
                            {&H564D46, &H988055, &H856D45, &H5B4C33, &H484639, &H47524E, &H799692})
        For row = 0 To 4
            For col = 0 To 6
                px((top + row * 35) * W + origin.X + 24 + col * 35) = ink(col)
            Next
        Next
    End Sub

    Private Sub PutShortcut(px As Integer(), centerY As Integer, Optional number As Integer = 0)
        For y = centerY - 16 To centerY + 15
            Array.Fill(px, &H445533, y * W + 6, 32)
        Next
        px((centerY - 19) * W + 2) = &HE2DFC5
        px((centerY - 19) * W + 28) = &H4A3726
        px((centerY + 18) * W + 2) = &HF7FFF0
        px((centerY + 18) * W + 37) = &H504723
        px((centerY - 3) * W + 38) = &HC9AC85
        If number = 0 Then Return
        Dim rows = NumberRows(number - 1).Split(" "c)
        For y = 0 To rows.Length - 1
            For x = 0 To rows(y).Length - 1
                Dim mark = rows(y)(x)
                If mark <> "."c Then px((centerY - 10 + y) * W + 14 + x) = If(mark = "#"c, &HFFFFFF, 0)
            Next
        Next
    End Sub

    Private Sub CheckHpShortcuts(check As Action(Of Boolean, String), frame As GameTextReading, plan As RespawnPlan)
        Dim px = frame.Pixels
        check(ManaSlotReader.Inspect(frame, "seiya", plan, 1) Is Nothing, "A visible mana shortcut cannot substitute for a missing HP slot")
        For slot = 1 To 9
            Dim y = 34 + 39 * (slot - 1)
            PutShortcut(px, y, (slot Mod 9) + 1)
            check(ManaSlotReader.ReadSlot(px, slot) = ManaSlotState.Unclear, $"The wrong number at HP slot {slot} blocks a refill")
            PutShortcut(px, y, slot)
            check(ManaSlotReader.DestinationFor(slot) = New Point(21, y) AndAlso ManaSlotReader.ReadSlot(px, slot) = ManaSlotState.Empty,
                  $"HP key {slot} uses its own numbered shortcut at 21 / {y}")
        Next
        For Each invalid In {-1, 10}
            check(ManaSlotReader.DestinationFor(invalid).IsEmpty AndAlso ManaSlotReader.ReadSlot(px, invalid) = ManaSlotState.Unclear AndAlso
                  ManaSlotReader.Inspect(frame, "seiya", plan, invalid) Is Nothing, $"Invalid HP key {invalid} cannot redirect to mana")
        Next
        check(ManaSlotReader.DestinationFor(0) = New Point(21, 385) AndAlso ManaSlotReader.ReadSlot(px) = ManaSlotState.Empty,
              "Number key 0 still refers to mana shortcut 10")
        check(ManaSlotReader.Inspect(frame, "Other", plan, 1) Is Nothing, "A different character cannot authorize the HP refill")
        px(15 * W + 2) = 0
        check(ManaSlotReader.ReadSlot(px, 1) = ManaSlotState.Unclear, "A missing HP shortcut border blocks the refill")
        PutShortcut(px, 34, 1)
        px(18 * W + 6) = &H151312
        px(18 * W + 15) = &H060707
        px(18 * W + 37) = &H24160B
        px(57 * W + 6) = &H080807
        px(57 * W + 15) = &H020303
        px(57 * W + 37) = &H0E0904
        check(ManaSlotReader.ReadSlot(px, 1) = ManaSlotState.Occupied AndAlso ManaSlotReader.ReadSlot(px, 2) = ManaSlotState.Occupied,
              "An active skill in slot 1 and a dimmed cooldown skill in slot 2 both stay occupied")
        PutShortcut(px, 34, 1)
        PutShortcut(px, 73, 2)
        Array.Clear(px, 86 * W + 6, 32)
        check(ManaSlotReader.ReadSlot(px, 2) = ManaSlotState.Occupied, "An opaque item in HP slot 2 stays occupied")
        PutShortcut(px, 73, 2)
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
        PutShortcut(px, 385)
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
        CheckHpShortcuts(check, frame, plan)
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
        CheckV2Graphics(check, frame, plan)
        CheckBottleVariants(check, frame, plan)
        CheckHpBottles(check, frame, plan)
        PutBottle(px, Source, Straight)
        sample = read()
        check(sample IsNot Nothing AndAlso sample.Inventory = Bag AndAlso sample.Bottle.Equals(Source) AndAlso sample.BottleKind = ManaBottleKind.Straight,
              "A blue bottle in the moved inventory is located by cell")
        px((Source.Y - 6) * W + Source.X) = &H00FFFF
        sample = read()
        check(sample IsNot Nothing AndAlso Not sample.Bottle.HasValue, "Blue artwork without the bottle neck is rejected")
        Dim last As New Point(Bag.X + 217, Bag.Y + 609)
        PutBottle(px, last, Straight)
        sample = read()
        check(sample IsNot Nothing AndAlso Not sample.Bottle.HasValue, "A blue icon outside the bag grid cannot be selected")
        PutGrid(px, Bag.Location, True)
        sample = read()
        check(sample IsNot Nothing AndAlso sample.Bottle.Equals(last), "A verified second inventory includes its last cell")
        For y = 398 To 400
            Array.Clear(px, y * W + 6, 32)
        Next
        check(ManaSlotReader.ReadSlot(px) = ManaSlotState.Occupied, "An opaque inventory shortcut is not empty")
        PutBottle(px, ManaSlotReader.Destination, RedTeardrop)
        check(ManaSlotReader.ReadSlot(px) = ManaSlotState.Occupied, "A red shortcut stays occupied")
        PutBottle(px, ManaSlotReader.Destination, Straight)
        check(ManaSlotReader.ReadSlot(px) = ManaSlotState.Bottle, "The assigned shortcut confirms the drop")
    End Sub

    Private Function Shaded(colors As Integer(), factor As Double) As Integer()
        Return colors.Select(Function(value)
            Dim rgb = 0
            For shift = 0 To 16 Step 8
                rgb = rgb Or (Math.Min(255, CInt(((value >> shift) And 255) * factor)) << shift)
            Next
            Return rgb
        End Function).ToArray()
    End Function

    Private Sub CheckV2Graphics(check As Action(Of Boolean, String), blank As GameTextReading, plan As RespawnPlan)
        Dim px = DirectCast(blank.Pixels.Clone(), Integer())
        Dim frame As New GameTextReading With {.ClientSize = blank.ClientSize, .CapturedArea = blank.CapturedArea, .Pixels = px}
        Dim hp = ManaSlotReader.DestinationFor(1), mana = ManaSlotReader.Destination
        For Each pair In {(Red:=RedStraight, Blue:=Straight), (Red:=RedTeardrop, Blue:=Teardrop), (Red:=RedFlask, Blue:=Flask)}
            Dim other As New Point(Source.X + 35, Source.Y)
            PutBottle(px, Source, Shaded(pair.Red, 0.88))
            PutBottle(px, other, Shaded(pair.Blue, 0.89))
            check(ManaSlotReader.Inspect(frame, "seiya", plan, 1).Bottle.Equals(Source) AndAlso
                  ManaSlotReader.Inspect(frame, "seiya", plan).Bottle.Equals(other),
                  "Shaded HP and mana in adjacent cells retain the correct color and bottle shape")
            PutBottle(px, hp, Shaded(pair.Red, 0.4))
            PutBottle(px, mana, Shaded(pair.Blue, 0.4))
            check(ManaSlotReader.ReadSlot(px, 1) = ManaSlotState.Bottle AndAlso ManaSlotReader.ReadSlot(px) = ManaSlotState.Bottle,
                  "A dimmed shortcut still confirms the correct bottle")
            PutBottle(px, hp, Shaded(pair.Blue, 0.4))
            PutBottle(px, mana, Shaded(pair.Red, 0.4))
            check(ManaSlotReader.ReadSlot(px, 1) = ManaSlotState.Occupied AndAlso ManaSlotReader.ReadSlot(px) = ManaSlotState.Occupied,
                  "Dimmed opposite-color bottles cannot be overwritten")
            px((Source.Y - 6) * W + Source.X) = &H00FF00
            px((other.Y - 6) * W + other.X) = &H00FF00
            check(Not ManaSlotReader.Inspect(frame, "seiya", plan, 1).Bottle.HasValue AndAlso
                  Not ManaSlotReader.Inspect(frame, "seiya", plan).Bottle.HasValue,
                  "Shading cannot excuse a damaged neck on either inventory bottle")
        Next

        Array.Copy(blank.Pixels, px, px.Length)
        Dim origin = Bag.Y * W + Bag.X
        Dim read As Func(Of ManaSlotReading) = Function() ManaSlotReader.Inspect(frame, "seiya", plan, 1)
        Dim tab As New Point(Bag.X + 249, Bag.Y + 313)
        ' The unhovered II button and the expansion year as read in V2.
        For Each p In {(240, 304, &H947972), (246, 309, &HB6A59C), (246, 312, &HAE9B92), (248, 312, &H23040A),
                       (250, 314, &HA18B84), (253, 314, &H23040A), (250, 318, &HDDD2CB), (261, 313, &H978F8B)}
            px(origin + p.Item2 * W + p.Item1) = p.Item3
        Next
        check(Not read().ExtraTab.HasValue, "An II button without the dated expansion label stays untouched")
        For Each word In {("Expandir", 30), ("inventario", 86), ("2026", 136)}
            Dim x = word.Item2
            For Each letter In word.Item1
                Dim ch = letter
                Dim glyph = CharacterNameReader.Glyphs.Value.Single(Function(entry) entry.Value.Contains(ch)).Key
                For i = 0 To glyph.Length - 1 Step 4
                    Dim bits = Convert.ToInt32(glyph.Substring(i, 4), 16)
                    For y = 0 To 12
                        If (bits And (1 << y)) <> 0 Then px(origin + (438 + y) * W + x) = &HFFFFFF
                    Next
                    x += 1
                Next
                x += 1
            Next
        Next
        check(read().ExtraTab.Equals(tab) AndAlso read().ExtraInventory.IsEmpty,
              "The verified collapsed II control follows a moved V2 inventory")
        px(origin + 312 * W + 246) = 0
        check(Not read().ExtraTab.HasValue, "An obscured second tab cannot authorize a click")
    End Sub

    Private Sub CheckBottleVariants(check As Action(Of Boolean, String), blank As GameTextReading, plan As RespawnPlan)
        Dim settings As New KeyPresserSettings With {.AutoRefillManaSlot = True}
        Dim test As New Replay(), previous As ManaSlotReading = Nothing
        Dim last As New Point(Bag.X + 217, Bag.Y + 609)
        For Each kind In {ManaBottleKind.Teardrop, ManaBottleKind.Flask}
            Dim colors = If(kind = ManaBottleKind.Teardrop, Teardrop, Flask)
            Dim px = DirectCast(blank.Pixels.Clone(), Integer())
            Dim frame As New GameTextReading With {.ClientSize = blank.ClientSize, .CapturedArea = blank.CapturedArea, .Pixels = px}
            Dim read As Func(Of ManaSlotReading) = Function() ManaSlotReader.Inspect(frame, "seiya", plan)
            PutGrid(px, Bag.Location, True)
            PutBottle(px, New Point(Bag.X + 42, Bag.Y + 303), RedTeardrop)
            PutBottle(px, Source, colors)
            Dim available = read()
            check(available IsNot Nothing AndAlso available.Slot = ManaSlotState.Empty AndAlso available.Bottle.Equals(Source) AndAlso
                  available.BottleKind = kind, $"{kind} in the main bag is selected past a red bottle")
            px((Source.Y - 6) * W + Source.X) = &H00FFFF
            Dim damaged = read()
            check(damaged IsNot Nothing AndAlso Not damaged.Bottle.HasValue AndAlso damaged.BottleKind = ManaBottleKind.None,
                  $"A red bottle and a damaged {kind} neck cannot supply mana")
            PutBottle(px, last, colors)
            Dim extra = read()
            check(extra IsNot Nothing AndAlso extra.Bottle.Equals(last) AndAlso extra.BottleKind = kind,
                  $"{kind} is recognized in the last extra inventory cell")

            PutBottle(px, ManaSlotReader.Destination, colors)
            Dim filled = read()
            check(filled IsNot Nothing AndAlso filled.Slot = ManaSlotState.Bottle, $"Slot 10 recognizes {kind} with the number over its neck")
            test.Play(settings, available, available, available, filled)
            check(test.Events = "rrrDr" AndAlso test.Result = "" AndAlso test.Check.Attempts = 0, $"{kind} confirms the refill after one drag")
            If previous IsNot Nothing Then
                test.Play(settings, previous, previous, available, available, filled)
                check(test.Events = "rrrrDr" AndAlso test.Result = "", "A new bottle kind in the same cell needs another matching frame before a drag")
            End If
            previous = available
            px((ManaSlotReader.Destination.Y + 4) * W + ManaSlotReader.Destination.X) = &HFFFFFF
            check(ManaSlotReader.ReadSlot(px) = ManaSlotState.Occupied, $"A damaged {kind} body in slot 10 stays occupied")
        Next
    End Sub

    Private Sub CheckHpBottles(check As Action(Of Boolean, String), blank As GameTextReading, plan As RespawnPlan)
        Dim settings As New KeyPresserSettings With {.AutoRefillHpSlot = True}
        Dim first As New Point(Bag.X + 42, Bag.Y + 303), last As New Point(Bag.X + 217, Bag.Y + 609)
        Dim redCharm = {&H7D4A40, &H4D3A0B, &H1A0000, &H643B34, &H6F2A20, &H000000, &H5C1B12,
                        &H304344, &HFF8270, &H200100, &H130000, &H100000, &HFF0800, &HA80000}
        Dim variants As (Slot As Integer, Kind As ManaBottleKind, Red As Integer(), Blue As Integer())() = {
            (1, ManaBottleKind.Teardrop, RedTeardrop, Teardrop),
            (2, ManaBottleKind.Straight, RedStraight, Straight),
            (9, ManaBottleKind.Flask, RedFlask, Flask)}
        For Each pair In variants
            Dim px = DirectCast(blank.Pixels.Clone(), Integer())
            Dim frame As New GameTextReading With {.ClientSize = blank.ClientSize, .CapturedArea = blank.CapturedArea, .Pixels = px}
            Dim slot = pair.Slot, kind = pair.Kind
            Dim target As New Point(21, 34 + (slot - 1) * 39)
            Dim read As Func(Of ManaSlotReading) = Function() ManaSlotReader.Inspect(frame, "seiya", plan, slot)
            PutBottle(px, first, pair.Blue)
            PutBottle(px, first + New Size(35, 0), redCharm)
            PutBottle(px, Source, pair.Red)
            px((Source.Y - 6) * W + Source.X) = &H00FFFF
            PutBottle(px, last, pair.Red)
            Dim damaged = read()
            check(damaged IsNot Nothing AndAlso Not damaged.Bottle.HasValue AndAlso damaged.BottleKind = ManaBottleKind.None,
                  $"A damaged red {kind}, a blue bottle and an unverified extra bag cannot supply HP")
            PutGrid(px, Bag.Location, True)
            Dim extra = read()
            check(extra IsNot Nothing AndAlso extra.Bottle.Equals(last) AndAlso extra.BottleKind = kind,
                  $"The last verified extra bag cell can supply a red {kind}")
            PutBottle(px, Source, pair.Red)
            Dim available = read()
            Dim mana = ManaSlotReader.Inspect(frame, "seiya", plan)
            check(available IsNot Nothing AndAlso available.Slot = ManaSlotState.Empty AndAlso available.Bottle.Equals(Source) AndAlso
                  available.BottleKind = kind AndAlso mana IsNot Nothing AndAlso mana.Bottle.Equals(first) AndAlso mana.BottleKind = kind,
                  $"HP and mana prefer matching red and blue {kind} in the main bag and skip a red charm")

            PutBottle(px, target, pair.Blue)
            Dim occupied = read()
            check(occupied IsNot Nothing AndAlso occupied.Slot = ManaSlotState.Occupied,
                  $"A blue {kind} in HP slot {slot} cannot be overwritten or confirm the refill")
            PutBottle(px, target, pair.Red)
            Dim filled = read()
            check(filled IsNot Nothing AndAlso filled.Slot = ManaSlotState.Bottle AndAlso ManaSlotReader.ReadSlot(px) = ManaSlotState.Empty,
                  $"A red {kind} in HP slot {slot} is recognized independently of mana")
            Dim test As New Replay With {.HpSlot = slot}
            test.Play(settings, available, available, available, filled)
            check(test.Events = "rrrDr" AndAlso test.Result = "" AndAlso test.Check.Attempts = 0,
                  $"HP slot {slot} confirms a red {kind} dragged from the main bag")
            test.ExpectedSource = last
            test.Play(settings, extra, extra, extra, filled)
            check(test.Events = "rrrDr" AndAlso test.Result = "" AndAlso test.Check.Attempts = 0,
                  $"HP slot {slot} confirms a red {kind} dragged from the extra bag")
            px((target.Y - 6) * W + target.X) = &H00FFFF
            check(ManaSlotReader.ReadSlot(px, slot) = ManaSlotState.Occupied, $"HP slot {slot} requires an intact {kind} neck")
        Next
    End Sub
End Module
