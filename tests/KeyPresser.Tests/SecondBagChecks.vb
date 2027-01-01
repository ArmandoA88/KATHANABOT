Imports System.Drawing
Imports System.Windows.Forms
Imports TantraBot

Friend Module SecondBagChecks
    Private Const Owner As String = "seiya"
    Private ReadOnly Source As New Point(786, 538)

    Private Function Inventory(Optional occupied As Boolean = True) As GameTextReading
        Dim area As New Rectangle(Point.Empty, MapNavigator.GameSize)
        Dim frame As New GameTextReading With {.CapturedArea = area, .ClientSize = area.Size, .Pixels = New Integer(area.Width * area.Height - 1) {}}
        Dim origin As New Point(744, 0)
        ManaRefillChecks.Stamp(frame, "CharacterHud.png", New Point(419, 636), 76)
        ManaRefillChecks.Stamp(frame, "InventoryTitleSamples.png", origin + New Size(58, 35), 12)
        ManaRefillChecks.PutGrid(frame.Pixels, origin, False)
        ManaRefillChecks.PutGrid(frame.Pixels, origin, True)
        ' An identical image in bag I is never a substitute for the selected bag II cell.
        For Each y In If(occupied, {338, 538}, {338})
            For line = y - 8 To y + 8
                Array.Fill(frame.Pixels, &H3D9BE7, line * 1024 + Source.X - 8, 16)
            Next
        Next
        Return frame
    End Function

    Private Sub Centered(frame As GameTextReading, label As String, y As Integer, color As Integer)
        Dim scratch As New GameTextReading With {.CapturedArea = New Rectangle(0, 0, 300, 13), .Pixels = New Integer(3899) {}}
        ValuableLootChecks.DrawGameText(scratch, label, 0, 0, color)
        Dim width = Enumerable.Range(0, 300).Last(Function(x) Enumerable.Range(0, 13).Any(Function(row) scratch.Pixels(row * 300 + x) <> 0)) + 1
        ValuableLootChecks.DrawGameText(frame, label, Source.X - width \ 2, y, color)
    End Sub

    Private Function Hover(Optional name As String = "Trizika", Optional kind As String = "Lanza", Optional sockets As Boolean = True) As GameTextReading
        Dim frame = Inventory()
        Centered(frame, name, 545, &HFFFFFF)
        If sockets Then Centered(frame, "[ 0 /10 ]", 560, &H8ACFD9)
        Centered(frame, kind, 575, &HCCCCCC)
        Return frame
    End Function

    Private Function Prompt(Optional item As String = "Trizika") As GameTextReading
        Dim frame = Inventory()
        frame.Pixels(328 * 1024 + 353) = &HC08B59
        frame.Pixels(329 * 1024 + 355) = &H855320
        ValuableLootChecks.DrawGameText(frame, "Desea tirar " & item & "?", 366, 349, &HFFFFFF)
        For Each pair In { (466, "0 400000000 18C830C1400 180430001400 B8517C10000 A0510413E00 A2530410000 A8C930C4100 10000000 10000000"),
                           (569, "600 2000000000 62618718000 602000080040 2E2F828B8040 2820828A0040 28A0828A2000 2A26188A8600 0 0") }
            Dim y = 419
            For Each encoded In pair.Item2.Split(" "c)
                Dim mask = Convert.ToUInt64(encoded, 16)
                For x = 0 To 55
                    If (mask And (1UL << x)) <> 0 Then frame.Pixels(y * 1024 + pair.Item1 + x) = &HCCCCCC
                Next
                y += 1
            Next
        Next
        Return frame
    End Function

    Private Function PromptWithMap(item As String) As GameTextReading
        Dim frame = Prompt(item)
        ' The game raises the compact map above the white inventory title as
        ' it opens the prompt. Both item grids remain fully visible below it.
        Using titles = GetType(SecondBagChecks).Assembly.GetManifestResourceStream("InventoryTitleSamples.png"),
              title As New Bitmap(titles),
              maps = GetType(SecondBagChecks).Assembly.GetManifestResourceStream("MapReadoutSamples.png"),
              map As New Bitmap(maps)
            MapRequestFrameChecks.Stamp(frame, title, New Rectangle(0, 12, title.Width, 12), New Point(802, 35))
            MapRequestFrameChecks.Stamp(frame, map, New Rectangle(0, 128, 176, 47), New Point(848, 0))
            MapRequestFrameChecks.Stamp(frame, map, New Rectangle(0, 175, 84, 17), New Point(848, 157))
        End Using
        Return frame
    End Function

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim options As New LootOptions With {.MinimumUpgrade = 5}
        Dim frame = Inventory()
        Dim sample = LootInventory.Read(frame, {}, True)
        Dim slot = sample.Slots.Single(Function(s) s.Index = 30)
        Dim first = sample.Slots.Single(Function(s) s.Index = 6)
        Dim gear = SecondBagGear.Read(Hover(), slot)
        check(gear IsNot Nothing AndAlso gear.Name = "Trizika" AndAlso gear.Kind = "Lanza" AndAlso
              Not gear.CanDrop(options, slot), "A complete equipment card never arms cleanup by default")
        If gear Is Nothing Then Return
        options.DropSecondBagGear = True
        For Each disabled In {New LootOptions With {.DropSecondBagGear = True, .Track = False},
                              New LootOptions With {.DropSecondBagGear = True, .CheckTooltips = False},
                              New LootOptions With {.DropSecondBagGear = True, .VerifyInventory = False}}
            check(Not gear.CanDrop(disabled, slot), "Tracking, bag verification and tooltip checks must all be active")
        Next
        Dim scan As New LootBagScan(), tracker As New LootTracker(1, Owner, {}, Sub(entry, created, sound) GC.KeepAlive(entry), 5)
        scan.Refresh(sample, 10, tracker)
        scan.Complete(slot, gear.Name, 20, tracker)
        check(scan.NextSlot(30, True, True) Is slot, "Turning on cleanup rechecks an already inspected bag II item")
        scan.Complete(slot, gear.Name, 35, tracker, True)
        check(scan.NextSlot(36, True, True) Is Nothing, "An unchanged protected item is skipped after inspection")
        scan.RecheckSecondBag()
        check(scan.NextSlot(40, True) Is slot, "Editing protection rules starts a fresh inspection")
        scan.FinishDrop(slot, BagDropResult.Removed, 45)
        check(scan.NextSlot(50, True, True) Is Nothing AndAlso scan.NextSlot(51) Is first, "Removal leaves the bag I reader intact")
        RetryChecks(check, sample, slot, tracker, gear, options)
        check(gear.CanDrop(options, slot) AndAlso Not gear.CanDrop(options, first) AndAlso
              Not SecondBagDrop.ClearSource(frame, Owner, first), "The same icon is protected everywhere in bag I")
        check(SecondBagDrop.ClearSource(frame, Owner, slot) AndAlso Not SecondBagDrop.ClearSource(frame, "Other", slot),
              "The exact owner, cell and both open grids are required")
        Dim changed = Inventory(False)
        check(Not SecondBagDrop.ClearSource(changed, Owner, slot), "An emptied cell cancels the drag")
        Dim cellBox = slot.Box
        slot.Box = first.Box
        check(Not SecondBagDrop.ClearSource(frame, Owner, slot), "An incorrect bag II index cannot redirect a drag to bag I")
        slot.Box = cellBox
        frame.Pixels(485 * 1024 + 744 + 24) = 0
        check(Not SecondBagDrop.ClearSource(frame, Owner, slot), "A partially covered or collapsed second bag stops cleanup")
        Dim covered = Inventory()
        covered.Pixels(285 * 1024 + 744 + 24) = 0
        check(SecondBagDrop.NeutralHover(covered, Owner).Equals(New Point(884, 18)) AndAlso
              Not SecondBagDrop.OpenTab(covered, Owner).HasValue AndAlso Not SecondBagDrop.NeutralHover(covered, "Other").HasValue,
              "A tooltip over grid I permits a hover only on the verified owner's inventory header")
        check(Not SecondBagDrop.NeutralHover(Inventory(), Owner).HasValue AndAlso
              Not SecondBagDrop.NeutralHover(Prompt(), Owner).HasValue, "No recovery hover with both grids visible or a pending question")
        For Each kind In {"Arete", "Collar", "Anillo", "Brazalete", "Armadura Exclusiva para Deva /Garuda", "Casco Exclusivo para Asura /Rakshasa",
                          "Botas Exclusivas para Naga /Kimnara", "Guantes Exclusivos para Yaksa /Gandharva",
                          "Daga", "Espada de una mano", "Hacha de dos manos", "Bastón de dos manos", "Arma de pelea"}
            check(New SecondBagGear("Example", kind).CanDrop(options, slot), "Allowed equipment type " & kind)
        Next
        For Each kind In {"Poción de Vida +400", "Poción de Mana +100", "Material", "Arma desconocida", "", "Escudo"}
            check(Not New SecondBagGear("Hard Claw", kind).CanDrop(options, slot), "Keep unknown or excluded category " & kind)
        Next
        For Each item In {("Avata of Poison", "Anillo"), ("Kambu of Muscle", "Brazalete")}
            Dim jewel = SecondBagGear.Read(Hover(item.Item1, item.Item2), slot)
            check(jewel IsNot Nothing AndAlso jewel.CanDrop(options, slot) AndAlso Not jewel.CanDrop(options, first) AndAlso
                  SecondBagDrop.CheckPrompt(Prompt(item.Item1), Owner, slot, jewel, options).HasValue,
                  $"A plain {item.Item2} in bag II qualifies with its exact native question")
            check(Not New SecondBagGear(item.Item1 & "+5", item.Item2).CanDrop(options, slot) AndAlso
                  New SecondBagGear(item.Item1 & "+4", item.Item2).CanDrop(options, slot), $"Use the upgrade threshold for {item.Item2}")
            options.Items.Add(New LootItem With {.Name = item.Item1.ToUpperInvariant()})
            check(Not jewel.CanDrop(options, slot) AndAlso Not New SecondBagGear(item.Item1 & "+2", item.Item2).CanDrop(options, slot) AndAlso
                  Not SecondBagDrop.CheckPrompt(Prompt(item.Item1), Owner, slot, jewel, options).HasValue,
                  $"The watchlist protects {item.Item2} through confirmation")
            options.Items.Clear()
        Next
        For Each item In {("Valioso", "Anillo", &HFFFF00), ("VALIOSA", "Brazalete", &HFF0000), ("Objeto valioso", "Lanza", &HCCCCCC),
                          ("[VaLiOsO]", "Arete", &H80FF40), ("Valiosas", "Armadura", &HFFFFFF), ("Valiosos", "Collar", &H8ACFD9)}
            Dim marked = Hover("Example", item.Item2)
            Centered(marked, item.Item1, 605, item.Item3)
            Dim protectedGear = SecondBagGear.Read(marked, slot)
            check(protectedGear IsNot Nothing AndAlso Not protectedGear.CanDrop(options, slot) AndAlso
                  Not SecondBagDrop.CheckPrompt(Prompt("Example"), Owner, slot, protectedGear, options).HasValue,
                  $"A colored {item.Item1} label protects {item.Item2} regardless of upgrade")
        Next
        Dim markedPrompt = Prompt()
        ValuableLootChecks.DrawGameText(markedPrompt, "Objeto Valioso", 380, 371, &HFFE07D)
        check(Not SecondBagDrop.CheckPrompt(markedPrompt, Owner, slot, gear, options).HasValue,
              "A valuable warning anywhere in the dialog prevents Aceptar")
        check(SecondBagGear.Read(Hover("Hard Claw", "Material", False), slot) Is Nothing AndAlso
              SecondBagGear.Read(Hover("Spara Amrita", "Lanza", False), slot) Is Nothing, "Missing socket header cannot be inferred from the icon")
        For minimum = 0 To 15
            options.MinimumUpgrade = minimum
            Dim threshold = minimum
            check(Enumerable.Range(1, 15).All(Function(n) New SecondBagGear($"Trizika+{n}", "Lanza").CanDrop(options, slot) =
                  (threshold > 0 AndAlso n < threshold)), $"Protect upgrades at minimum {threshold}, including Off")
        Next
        options.MinimumUpgrade = 5
        check(Not SecondBagGear.Read(Hover("Trizika+5"), slot).CanDrop(options, slot) AndAlso
              SecondBagGear.Read(Hover("Trizika+4"), slot).CanDrop(options, slot), "The item name carries the exact upgrade")
        For Each title In {"Trizika+", "Trizika+16", "Trizika+g", "Trizika?", "Atanu Amrita", "Spara Panaka", "Objeto Valioso", "VALIOSA+1"}
            check(Not New SecondBagGear(title, "Lanza").CanDrop(options, slot), "Keep ambiguous or protected name " & title)
        Next
        options.Items.Add(New LootItem With {.Name = "TRÍZIKA", .Enabled = False})
        check(Not gear.CanDrop(options, slot) AndAlso Not New SecondBagGear("Trizika+2", "Lanza").CanDrop(options, slot),
              "All watchlist names and their upgrades are protected even with tracking disabled on an item")
        options.Items.Clear()
        options.Items.Add(New LootItem With {.Name = "Other", .Icon = slot.Icon})
        check(Not gear.CanDrop(options, slot), "A marked watchlist icon overrides an unfamiliar title")
        options.Items.Clear()
        Dim promptFrame = Prompt()
        check(SecondBagDrop.CheckPrompt(promptFrame, Owner, slot, gear, options).Equals(New Point(493, 422)) AndAlso
              Not SecondBagDrop.ClearSource(promptFrame, Owner, slot), "Only the exact two-button drop prompt authorizes Aceptar after a drag")
        check(Not SecondBagDrop.CheckPrompt(promptFrame, "Other", slot, gear, options).HasValue AndAlso
              Not BagDropDialog.AcceptFor(promptFrame, "Trizika+1").HasValue AndAlso
              Not BagDropDialog.AcceptFor(Prompt("Trizika+1"), "Trizika").HasValue, "A different owner or changed upgrade blocks confirmation")
        Dim helmet = SecondBagGear.Read(Hover("Shishak Helm+2", "Casco"), slot)
        Dim baseOnly = Prompt("Shishak Helm")
        check(helmet IsNot Nothing AndAlso SecondBagDrop.CheckPrompt(baseOnly, Owner, slot, helmet, options).HasValue AndAlso
              Not SecondBagDrop.CheckPrompt(Prompt("Shishak Helm+3"), Owner, slot, helmet, options).HasValue AndAlso
              Not SecondBagDrop.CheckPrompt(Prompt("Shishak"), Owner, slot, helmet, options).HasValue,
              "An eligible +2 card requires the complete native base name in the question")
        check(Not SecondBagDrop.CheckPrompt(baseOnly, Owner, slot, New SecondBagGear("Shishak Helm+5", "Casco"), options).HasValue,
              "A base-only question never overrides protection on the full upgraded card")
        For Each name In {"Karnaka of Muscle", "Vadati Suit", "Pataka"}
            Dim overlap = PromptWithMap(name)
            Dim equipment As New SecondBagGear(name, "Armadura")
            check(LootInventory.Cells(overlap).Count = 0 AndAlso LootInventory.Cells(overlap, dropPrompt:=True).Count = 48 AndAlso
                  SecondBagDrop.CheckPrompt(overlap, Owner, slot, equipment, options).Equals(New Point(493, 422)) AndAlso
                  Not SecondBagDrop.ClearSource(overlap, Owner, slot), $"Minimap over Inventario allows only confirmation of {name}")
            check(Not SecondBagDrop.CheckPrompt(overlap, Owner, slot, gear, options).HasValue AndAlso
                  Not SecondBagDrop.CheckPrompt(overlap, "Other", slot, equipment, options).HasValue AndAlso
                  Not SecondBagDrop.CheckPrompt(overlap, Owner, first, equipment, options).HasValue AndAlso
                  Not SecondBagDrop.CheckPrompt(overlap, Owner, slot, New SecondBagGear(name & "+5", "Armadura"), options).HasValue,
                  $"The overlaid map cannot bypass name, owner, bag or upgrade checks for {name}")
        Next
        For Each pixel In {New Point(804, 37), New Point(1023, 0), New Point(862, 27), New Point(768, 285), New Point(768, 485)}
            Dim bad = PromptWithMap("Trizika")
            bad.Pixels(pixel.Y * 1024 + pixel.X) = 0
            check(Not SecondBagDrop.CheckPrompt(bad, Owner, slot, gear, options).HasValue,
                  $"Missing inventory, minimap or grid evidence at {pixel} keeps the item")
        Next
        Dim missing = PromptWithMap("Trizika")
        For i = slot.Box.Top To slot.Box.Bottom - 1
            Array.Clear(missing.Pixels, i * 1024 + slot.Box.Left, slot.Box.Width)
        Next
        check(Not SecondBagDrop.CheckPrompt(missing, Owner, slot, gear, options).HasValue, "The original bag II icon must still be present behind the prompt")
        Dim protectedDialog = PromptWithMap("Trizika")
        ValuableLootChecks.DrawGameText(protectedDialog, "Objeto Valioso", 380, 371, &HFFE07D)
        check(Not SecondBagDrop.CheckPrompt(protectedDialog, Owner, slot, gear, options).HasValue, "A value warning still blocks confirmation with the minimap raised")
        options.Items.Add(New LootItem With {.Name = "Shishak Helm"})
        check(Not SecondBagDrop.CheckPrompt(baseOnly, Owner, slot, helmet, options).HasValue, "A watched base name protects an upgraded card")
        options.Items.Clear()
        Dim dragging = Inventory()
        For Each x In {496, 527}
            For Each y In {368, 399}
                dragging.Pixels(x + y * 1024) = &HFFFFC1
            Next
        Next
        check(Not SecondBagDrop.ClearSource(dragging, Owner, slot) AndAlso Not SecondBagDrop.Released(dragging, Owner, slot),
              "An icon held at the release point prevents another drag")
        check(Not SecondBagDrop.Released(promptFrame, Owner, slot) AndAlso Not SecondBagDrop.Released(Inventory(), "Other", slot) AndAlso
              Not SecondBagDrop.Released(frame, Owner, slot) AndAlso SecondBagDrop.Released(Inventory(), Owner, slot),
              "Only a clear dialog area and both grids for the same owner allow recovery")
        Dim prior As Point? = Nothing
        Dim target = SecondBagDrop.CheckPrompt(promptFrame, Owner, slot, gear, options)
        check(Not SecondBagDrop.MatchedTwice(target, True, prior) AndAlso
              Not SecondBagDrop.MatchedTwice(target, False, prior) AndAlso Not prior.HasValue AndAlso
              Not SecondBagDrop.MatchedTwice(target, True, prior) AndAlso
              SecondBagDrop.MatchedTwice(target, True, prior),
              "A desktop click during confirmation requires two new idle matches")
        check(Not SecondBagDrop.MatchedTwice(Nothing, True, prior) AndAlso Not prior.HasValue AndAlso
              Not SecondBagDrop.MatchedTwice(target, True, prior),
              "An unreadable frame cancels the previous Aceptar match")
        options.DropSecondBagGear = False
        check(Not SecondBagDrop.CheckPrompt(promptFrame, Owner, slot, gear, options).HasValue, "Toggling off invalidates an in-flight confirmation")
        promptFrame.Pixels(419 * 1024 + 578) = 0
        check(Not BagDropDialog.AcceptFor(promptFrame, "Trizika").HasValue, "A missing Cancelar caption blocks a generic Aceptar")
    End Sub

    Private Sub RetryChecks(check As Action(Of Boolean, String), sample As LootBagReading, slot As LootSlot,
                            tracker As LootTracker, gear As SecondBagGear, options As LootOptions)
        Dim scan As New LootBagScan()
        scan.Refresh(sample, 0, tracker)
        Dim nameOnly = Hover(sockets:=False)
        Dim title = LootTooltip.Read(nameOnly, slot.Box)
        check(title = gear.Name AndAlso SecondBagGear.Read(nameOnly, slot) Is Nothing AndAlso
              Not scan.Complete(slot, title, 10, tracker, True, True) AndAlso
              scan.NextSlot(100, True, True) Is Nothing AndAlso scan.NextSlot(6010, True, True) Is slot,
              "A name without the equipment card cannot arm a drop or permanently finish a bag II cell")
        For i = 1 To 3
            Dim at = i * 6100L
            scan.Refresh(sample, at, tracker)
            scan.Complete(slot, "", at, tracker, True, True)
        Next
        scan.Refresh(sample, 48300, tracker)
        check(scan.NextSlot(48300, True, True) Is slot AndAlso
              scan.Complete(slot, gear.Name, 48301, tracker, True),
              "Repeated unreadable cards retry within 30 seconds on the same visible artwork")
        scan.FinishDrop(slot, BagDropResult.CheckGame, 48302)
        check(scan.NextSlot(48303, True, True) Is Nothing AndAlso scan.NextSlot(54302, True, True) Is slot,
              "An interrupted drop stays eligible for a new inspection after the game hold clears")
        scan.Complete(slot, gear.Name, 54303, tracker, True)
        scan.FinishDrop(slot, BagDropResult.Kept, 54304)
        scan.Refresh(sample, 900000, tracker)
        check(scan.NextSlot(900001, True, True) Is Nothing, "A protected card stays protected after a long idle period")
        Dim recovery As New BagDropRecovery(Nothing, Owner, slot)
        Dim matching = PromptWithMap(gear.PromptName())
        check(BagDropDialog.IsDropQuestion(matching) AndAlso Not recovery.Matches(matching, options),
              "A drop dialog already on screen at startup is recognized without claiming it")
        recovery.Dragged(gear, options)
        check(recovery.Matches(matching, options) AndAlso Not recovery.Matches(Prompt("Other"), options) AndAlso
              Not recovery.Matches(matching, New LootOptions With {.DropSecondBagGear = True}),
              "Recovery requires the same verified bag II drag, question and protection settings")
        recovery.Disarm()
        check(Not recovery.Matches(matching, options), "A disarmed question cannot receive another recovery click")
        ' Simulate a busy set of games with one chance to inspect a slot
        ' every 10 seconds. The first retry is due before the next scan.
        Dim busy As New LootBagReading With {.Bags = 2}
        For i = 0 To 23
            Dim cell As New Rectangle(770 + 35 * (i Mod 6), 487 + 35 * (i \ 6), 32, 32)
            busy.Slots.Add(New LootSlot With {.Index = 24 + i, .Box = cell, .Icon = slot.Icon, .Cell = slot.Cell})
        Next
        Dim rotation As New LootBagScan()
        Dim inspected As New Dictionary(Of Integer, Integer)
        For tick = 1 To 720
            Dim now = tick * 10000L
            rotation.Refresh(busy, now, tracker)
            Dim selected = rotation.NextSlot(now, True, True)
            If selected Is Nothing Then Exit For
            inspected(selected.Index) = inspected.GetValueOrDefault(selected.Index) + 1
            rotation.Complete(selected, gear.Name, now, tracker, True)
            rotation.FinishDrop(selected, BagDropResult.Deferred, now)
        Next
        check(inspected.Count = 24 AndAlso inspected.Values.All(Function(n) n = 30),
              "Two simulated hours of deferred drops give all 24 cells a turn on every pass")
        busy.Slots(0).Potion = True
        rotation.Refresh(busy, 7210000, tracker)
        check(rotation.NextSlot(7210000, True, True) Is busy.Slots(1), "A bag II potion does not take another equipment scan")
    End Sub

    Private Class Receiver
        Inherits Form
        Friend Downs As New List(Of Point)
        Friend Ups As New List(Of Point)
        Friend Card As GameTextReading
        Friend Question As GameTextReading
        Friend IgnoreAccept As Boolean
        Friend Hovers As Integer
        Private _image As Bitmap
        Private _prompt As Boolean

        Friend Sub New()
            ShowInTaskbar = False
            StartPosition = FormStartPosition.Manual
            Location = New Point(-1000, 10)
            FormBorderStyle = FormBorderStyle.None
            AutoScaleMode = AutoScaleMode.None
            ClientSize = MapNavigator.GameSize
            Display(Inventory())
        End Sub

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Private Sub Display(frame As GameTextReading)
            _image?.Dispose()
            _image = frame.CreateBitmap()
            Invalidate()
            Update()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            e.Graphics.DrawImageUnscaled(_image, 0, 0)
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = PreviewInput.MouseMove OrElse m.Msg = PreviewInput.LeftDown OrElse m.Msg = PreviewInput.LeftUp Then
                Dim p As New Point(m.LParam.ToInt32())
                Select Case m.Msg
                    Case PreviewInput.MouseMove
                        If p = Source AndAlso m.WParam = IntPtr.Zero Then Hovers += 1
                        If Not _prompt AndAlso m.WParam = IntPtr.Zero Then Display(If(p = Source, Card, Inventory()))
                    Case PreviewInput.LeftDown
                        Downs.Add(p)
                    Case PreviewInput.LeftUp
                        Ups.Add(p)
                        If p = New Point(512, 384) Then
                            _prompt = True
                            Display(Question)
                        ElseIf _prompt AndAlso p = New Point(493, 422) AndAlso Not IgnoreAccept Then
                            Display(Inventory(False))
                        ElseIf _prompt AndAlso p = New Point(596, 422) Then
                            _prompt = False
                            Display(Inventory())
                        End If
                End Select
                Return
            End If
            MyBase.WndProc(m)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _image?.Dispose()
            MyBase.Dispose(disposing)
        End Sub
    End Class

    Friend Sub WindowTest(check As Action(Of Boolean, String))
        Dim slot = LootInventory.Read(Inventory(), {}, True).Slots.Single(Function(s) s.Index = 30)
        Dim options As New LootOptions With {.DropSecondBagGear = True}
        Dim scenarios As New Queue(Of String)({"plain", "upgraded", "other", "upgrade changed", "ring", "bracelet",
                                               "valuable card", "valuable prompt", "minimap", "missed accept", "before mouse down"})
        Dim interruptions As New Dictionary(Of String, Integer)
        While scenarios.Count > 0
            Dim scenario = scenarios.Dequeue()
            Dim kind = If(scenario = "ring" OrElse scenario = "valuable card", "Anillo",
                          If(scenario = "bracelet" OrElse scenario = "valuable prompt", "Brazalete", "Lanza"))
            Dim item = If(kind = "Anillo", "Avata of Poison", If(kind = "Brazalete", "Kambu of Muscle", "Trizika"))
            Dim title = If(scenario = "upgraded" OrElse scenario = "upgrade changed", item & "+2", item)
            Dim gear = SecondBagGear.Read(Hover(title, kind), slot)
            Dim card = Hover(If(scenario = "upgrade changed", item, title), kind)
            Dim question = Prompt(If(scenario = "other", "Other", item))
            If scenario = "minimap" OrElse scenario = "missed accept" Then question = PromptWithMap(item)
            If scenario = "valuable card" Then Centered(card, "Valioso", 605, &HFFDA22)
            If scenario = "valuable prompt" Then ValuableLootChecks.DrawGameText(question, "Valioso", 383, 372, &HFFAA00)
            Using receiver As New Receiver With {.Card = card, .Question = question}, self = Diagnostics.Process.GetCurrentProcess()
                receiver.IgnoreAccept = scenario = "missed accept"
                receiver.Show()
                Application.DoEvents()
                Dim window As New LauncherWindowNumbering.NumberedLauncher With {
                    .Handle = receiver.Handle, .Pid = self.Id, .Started = self.StartTime.ToUniversalTime().Ticks}
                Dim deadline = Environment.TickCount64 + 35000
                Dim actual As BagDropResult
                Dim recovery As New BagDropRecovery(window, Owner, slot)
                Dim observedBusy As Boolean
                Dim allowInput = True
                ' WGC can miss a first frame under load. Match the scanner's
                ' retry only before any button input. Never replay a drag.
                For attempt = 1 To 3
                    ' The live scheduler waits for desktop mouse release
                    ' before spending a scan on the next card.
                    Dim idleFrom = Environment.TickCount64
                    While Environment.TickCount64 - idleFrom < 1000 AndAlso Environment.TickCount64 < deadline
                        Application.DoEvents()
                        If Not LootHover.MouseIdle() Then idleFrom = Environment.TickCount64
                        Threading.Thread.Sleep(20)
                    End While
                    observedBusy = False
                    Dim result = SecondBagDrop.TryRemoveAsync(window, Owner, slot, gear, options, Function() allowInput,
                        Sub() allowInput = (scenario <> "before mouse down"), recovery)
                    While Not result.IsCompleted AndAlso Environment.TickCount64 < deadline
                        Application.DoEvents()
                        If Not LootHover.MouseIdle() Then observedBusy = True
                        Threading.Thread.Sleep(5)
                    End While
                    If Not result.IsCompleted Then Throw New TimeoutException("Drop replay timed out")
                    actual = result.GetAwaiter().GetResult()
                    If observedBusy Then Console.WriteLine($"Desktop button in use during {scenario}, result {actual}, ups {String.Join(", ", receiver.Ups)}")
                    If Not allowInput OrElse actual <> BagDropResult.Deferred OrElse receiver.Downs.Count <> 0 OrElse receiver.Ups.Count <> 0 OrElse
                        (scenario = "upgrade changed" AndAlso receiver.Hovers > 0) Then Exit For
                    Console.WriteLine($"Deferred {scenario} before input. Hovers {receiver.Hovers}, idle {LootHover.MouseIdle()}.")
                    If attempt < 3 Then
                        Dim nextTry = Environment.TickCount64 + 500
                        Do
                            Application.DoEvents()
                            Threading.Thread.Sleep(10)
                        Loop While Environment.TickCount64 < nextTry
                    End If
                Next
                ' Real desktop input can interrupt the mock drag. Verify that
                ' it returned to source, then use a NEW receiver for the
                ' untested dialog. Never repeat a drop on an existing window.
                If observedBusy AndAlso actual = BagDropResult.CheckGame AndAlso receiver.Downs.SequenceEqual({Source}) AndAlso
                    receiver.Ups.SequenceEqual({Source}) AndAlso interruptions.GetValueOrDefault(scenario) < 2 Then
                    check(Not recovery.CanCancel(options), $"Desktop input returned {scenario} to source without claiming a dialog")
                    interruptions(scenario) = interruptions.GetValueOrDefault(scenario) + 1
                    scenarios.Enqueue(scenario)
                    Continue While
                End If
                If scenario = "before mouse down" Then
                    check(Not allowInput AndAlso actual = BagDropResult.Deferred AndAlso receiver.Downs.Count = 0 AndAlso
                          receiver.Ups.Count = 0 AndAlso Not recovery.CanCancel(options),
                          "An interruption before mouse-down defers one slot without putting the entire game on hold")
                ElseIf scenario = "missed accept" Then
                    check(actual = BagDropResult.CheckGame AndAlso receiver.Downs.SequenceEqual({Source, New Point(493, 422)}),
                          "A missed Aceptar leaves one unconfirmed drag and no second acceptance")
                    Dim blocked = SecondBagDrop.CancelStalledAsync(recovery, options, Function() False)
                    check(blocked.IsCompletedSuccessfully AndAlso Not blocked.Result AndAlso recovery.CanCancel(options) AndAlso
                          receiver.Downs.Count = 2, "Interrupted recovery leaves the matching prompt untouched for the next safe poll")
                    ' As in PollLoot, wait for idle input, read first, then
                    ' allow another poll only if no cancellation was issued.
                    Dim cancelled = False, cleared = False
                    Dim recoveryDeadline = Environment.TickCount64 + 25000
                    Dim pollAt = Environment.TickCount64 + 1500
                    While Environment.TickCount64 < recoveryDeadline
                        Application.DoEvents()
                        If Environment.TickCount64 < pollAt OrElse Not LootHover.MouseIdle() Then
                            Threading.Thread.Sleep(10)
                            Continue While
                        End If
                        Dim read = SecondBagDrop.IsClearAsync(window, Owner, slot, Function() True)
                        While Not read.IsCompleted AndAlso Environment.TickCount64 < recoveryDeadline
                            Application.DoEvents()
                            Threading.Thread.Sleep(5)
                        End While
                        If Not read.IsCompleted Then Exit While
                        cleared = read.GetAwaiter().GetResult()
                        If cleared Then Exit While
                        pollAt = Environment.TickCount64 + 3000
                        If cancelled Then Continue While
                        If Not recovery.CanCancel(options) OrElse receiver.Downs.Count <> 2 Then Exit While
                        Dim cancel = SecondBagDrop.CancelStalledAsync(recovery, options, Function() True)
                        While Not cancel.IsCompleted AndAlso Environment.TickCount64 < recoveryDeadline
                            Application.DoEvents()
                            Threading.Thread.Sleep(5)
                        End While
                        If Not cancel.IsCompleted Then Exit While
                        cancelled = cancel.GetAwaiter().GetResult()
                        If cancelled Then pollAt = Environment.TickCount64 + 500
                    End While
                    check(cancelled AndAlso Not recovery.CanCancel(options) AndAlso
                          receiver.Downs.SequenceEqual({Source, New Point(493, 422), New Point(596, 422)}),
                          $"A matching stuck question gets exactly one Cancelar after two new checks (downs {String.Join(", ", receiver.Downs)})")
                    check(cleared AndAlso receiver.Downs.Count = 3,
                          "Two clear inventory readings release the hold without another item click")
                ElseIf scenario = "upgrade changed" Then
                    check(actual = BagDropResult.Deferred AndAlso receiver.Hovers > 0 AndAlso receiver.Downs.Count = 0 AndAlso receiver.Ups.Count = 0,
                          "Changed upgrade between hovers cancels the drag even with the same icon")
                ElseIf scenario = "valuable card" Then
                    check(actual = BagDropResult.Kept AndAlso receiver.Hovers > 0 AndAlso receiver.Downs.Count = 0 AndAlso receiver.Ups.Count = 0,
                          "Valioso first seen on the second ring inspection prevents all clicks and retry")
                ElseIf scenario = "other" OrElse scenario = "valuable prompt" Then
                    check(actual = BagDropResult.CheckGame AndAlso Not recovery.CanCancel(options) AndAlso receiver.Downs.SequenceEqual({Source}) AndAlso
                          receiver.Ups.SequenceEqual({New Point(512, 384)}), $"No acceptance for {scenario} ({actual})")
                    Dim pending = SecondBagDrop.IsClearAsync(window, Owner, slot, Function() True)
                    While Not pending.IsCompleted AndAlso Environment.TickCount64 < deadline
                        Application.DoEvents()
                        Threading.Thread.Sleep(5)
                    End While
                    check(pending.IsCompletedSuccessfully AndAlso Not pending.Result AndAlso receiver.Downs.Count = 1,
                          "An outstanding question cannot be cleared by read-only recovery")
                Else
                    check(actual = BagDropResult.Removed AndAlso receiver.Downs.SequenceEqual({Source, New Point(493, 422)}) AndAlso
                          receiver.Ups.SequenceEqual({New Point(512, 384), New Point(493, 422)}),
                          $"Visible bag II, matching {scenario} card, drag, exact Aceptar, and removal verified ({actual}, downs {String.Join(", ", receiver.Downs)}, ups {String.Join(", ", receiver.Ups)})")
                End If
            End Using
        End While
    End Sub
End Module
