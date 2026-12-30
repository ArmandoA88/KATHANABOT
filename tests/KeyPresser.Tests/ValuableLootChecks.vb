Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms
Imports TantraBot

Friend Module ValuableLootChecks
    Friend Sub Run(check As Action(Of Boolean, String))
        CheckMessages(check)
        CheckUpgrades(check)
        SecondBagChecks.Run(check)
        Dim item = CheckInventory(check)
        CheckPairing(check, item)
        Dim folder = Directory.CreateTempSubdirectory("LootChecks-")
        Try
            Dim store As New LootStore(Path.Combine(folder.FullName, "test.json"))
            CheckStore(check, store, folder.FullName, item)
            CheckDrops(check, store, folder.FullName)
            CheckView(check, store)
            CheckWorkspace(check, folder.FullName)
            CheckClear(check, store, folder.FullName)
        Finally
            folder.Delete(True)
        End Try
    End Sub

    Private Sub CheckMessages(check As Action(Of Boolean, String))
        Dim item As New LootItem With {.Name = "Spara Amrita"}
        Dim other As New LootItem With {.Name = "Claw"}
        Dim watch = {item, other}.ToDictionary(Function(i) LootMessages.Canonical(i.Name))
        check({"Adquirió Spara Amrita", "ADQUIRIÓ  Spara  Amrita.", "Adquiri6 Spara Amrita", "Adquiri0 spara amrita!"}.
              All(Function(line) LootMessages.Parse(line, watch).Item Is item), "Gold pickup prefix handles the live OCR and folded accents")
        check({"Gano 37 Oro", "Adquirió 500 Oro", "Experiencia 20", "Claw", "Adquirió Claw +1", "Buy Adquirió Claw", "Adquirió Claw x0"}.
              All(Function(line) LootMessages.Parse(line, watch).Item Is Nothing), "Unrelated, incomplete and similarly named rewards are ignored")
        check({"Adquirió 3x Claw", "Adquirió Claw ×3", "Adquirió Claw (3)"}.
              All(Function(line) LootMessages.Parse(line, watch).Quantity = 3), "Explicit quantities work on both sides of item names")
        Dim messages As New LootMessages()
        Dim a = "Adquirió Claw", b = "Adquiri6 Spara Amrita"
        check(Not messages.Added(a).Any() AndAlso Not messages.Added("Adquiri6 Claw").Any(), "Existing chat and repeated readings are not acquisitions")
        check(messages.Added(a & vbLf & a).Count() = 1 AndAlso messages.Added(a & vbLf & b).Count() = 1 AndAlso
              Not messages.Added(a & vbLf & b).Any(), "Appending an identical line and scrolling each contribute one new entry")
        check(Not messages.Added(Nothing).Any() AndAlso Not messages.Added("").Any() AndAlso Not messages.Added(a & vbLf & b).Any() AndAlso
              Not messages.Added(a).Any() AndAlso Not messages.Added(a & vbLf & b).Any(), "An unavailable frame, blank read or missing line cannot replay old items")
        messages.Added("")
        messages.Added("")
        check(messages.Added(a).Count() = 1, "An identical pickup can return after the old messages disappear")
        messages.Added(a & vbLf & "Gano 30 oro")
        check(Not messages.Added(a & vbLf & "Gano 3o oro").Any(Function(line) LootMessages.Parse(line, watch).Item IsNot Nothing),
              "Changing an unrelated OCR line cannot duplicate a pickup")
        Dim cfg As New LootOptions With {.Items = New List(Of LootItem) From {item, other}}
        other.Enabled = False
        check(cfg.EnabledItems().SequenceEqual({item}), "A disabled valuable remains saved without participating")
        cfg.Track = False
        check(cfg.EnabledItems().Length = 0, "The shared tracking switch disables all readers")
        cfg.Items.Add(New LootItem With {.Name = "cláw"})
        check(cfg.Validate() IsNot Nothing, "Duplicate normalized watchlist entries are rejected")
        cfg.Items.RemoveAt(2)
        cfg.MinimumUpgrade = 16
        check(cfg.Validate() IsNot Nothing, "Upgrade thresholds above +15 are rejected")
    End Sub

    Private Sub CheckUpgrades(check As Action(Of Boolean, String))
        Dim watch As New Dictionary(Of String, LootItem)()
        Dim cfg As New LootOptions()
        check(cfg.MinimumUpgrade = 4 AndAlso cfg.CheckTooltips, "Automatic upgrades default to +4 including background tooltips")
        For minimum = 1 To 15
            Dim threshold = minimum
            check(Enumerable.Range(1, 15).All(Function(n) (LootMessages.Parse($"Adquirió Katar+{n}", watch, threshold).Item IsNot Nothing) =
                    (n >= threshold)), $"The +{minimum} minimum accepts exactly the specified levels through +15")
        Next
        check({"Adquiri6 Katar + 5", "Adquiri0 Katar+5", "Adquirió Katar＋5."}.
              All(Function(line) LootMessages.Parse(line, watch, 4).Item?.Name = "Katar+5"),
              "Spaces, accents and OCR variants preserve the exact upgrade tag")
        check({"Adquirió Katar+0", "Adquirió Katar +16", "Adquirió Oro +5", "Adquirió EXP +8", "Adquirió +5",
                "Adquirió Katar+4.5", "Adquirió Katar", "Katar+5", "Ataque +7", "Adquirió Katar+9 extra"}.
              All(Function(line) LootMessages.Parse(line, watch, 4).Item Is Nothing), "Unsupported upgrades, currency, stats and unrelated lines are ignored")
        Dim stack = LootMessages.Parse("Adquirió 3x Arma Sagrada+12", watch, 4)
        check(stack.Quantity = 3 AndAlso stack.Item.Name = "Arma Sagrada+12", "Upgrade digits and stack quantities remain separate")
        watch("katar") = New LootItem With {.Name = "Katar", .Sound = True}
        check(LootMessages.Parse("Adquirió Katar", watch, 4).Item IsNot Nothing AndAlso
              LootMessages.Parse("Adquirió Katar+3", watch, 4).Item Is Nothing AndAlso LootMessages.Parse("Adquirió Katar+4", watch, 4).Item.Sound,
              "Watching the base name preserves plain items and sound without accepting below-threshold upgrades")
        watch("katar").Enabled = False
        check(LootMessages.Parse("Adquirió Katar+7", watch, 4).Item Is Nothing, "A disabled name stays disabled for upgrades")
        Dim rows As New Dictionary(Of Guid, LootEntry)()
        Dim tracker As New LootTracker(1, "Archer", {}, Sub(row, isNew, sound) rows(row.Id) = row, 4)
        tracker.ObserveMessages("", 0)
        tracker.ObserveMessages("Adquirió Katar +5", 10)
        tracker.ObserveMessages("Adquiri6 Katar+5", 20)
        check(rows.Count = 1 AndAlso Not tracker.ObserveTitle("Katar+2", 30), "The same pickup spelling variant counts once and low inventory items are skipped")
        check(tracker.ObserveTitle("Katar+5", 65000) AndAlso rows.Values.Single().Evidence = "Verified",
              "The first inventory scan can verify an older chat pickup without counting it twice")
        tracker.ObserveTitle("Katar+9", 66000)
        tracker.ObserveMessages("Adquirió Katar+5" & vbLf & "Adquirió Katar+9", 67000)
        check(rows.Count = 2 AndAlso rows.Values.All(Function(row) row.Evidence = "Verified"), "Different upgrades are paired independently in either observation order")

        Dim box As New Rectangle(750, 285, 32, 32)
        For number = 1 To 15
            Dim frame = TooltipFrame(box, $"Katar+{number}", 6)
            check(LootTooltip.Read(frame, box) = $"Katar+{number}", $"White tooltip title decodes Katar+{number}")
            Dim gold = GoldFrame($"Adquirió Katar+{number}")
            gold.Text = "Adquiri6 Katar+g"
            check(LootTooltip.CheckGoldUpgrades(gold) = $"Adquirió Katar+{number}" AndAlso gold.Text = "Adquiri6 Katar+g",
                  $"Pickup pixels confirm +{number} without modifying the user's text trigger")
        Next
        Dim repeated = GoldFrame("Adquirió Katar+9", "Adquirió Katar+11")
        repeated.Text = "Adquiri6 Katar+g" & vbLf & "Adquiri6 Katar+ll"
        check(LootTooltip.CheckGoldUpgrades(repeated) = "Adquirió Katar+9" & vbLf & "Adquirió Katar+11",
              "Two upgrade suffixes for the same item are repaired in order")
        repeated.Text = "Adquiri6 Katar+g"
        check(LootTooltip.CheckGoldUpgrades(repeated) = repeated.Text, "An incomplete OCR result cannot borrow another item's upgrade")
        Dim unrelated = GoldFrame("Adquirió Claw+9")
        unrelated.Text = "Adquiri6 Katar+g"
        check(LootTooltip.CheckGoldUpgrades(unrelated) = unrelated.Text, "Other item names cannot donate a level")
        check(LootTooltip.Read(TooltipFrame(box, "Katar+5", 36), box) = "", "The description cannot donate an upgrade to the item title")
        Dim moved As New Rectangle(750, 592, 32, 32)
        Dim shifted = TooltipFrame(moved, "Katar+12", -28)
        For x = 758 To 780
            shifted.Pixels((608 - 28 + 22) * 1024 + x) = &H8ACFD9
        Next
        check(LootTooltip.Read(shifted, moved) = "Katar+12", "A bottom-clamped expanded bag tooltip requires its socket line")

        Dim scanner As New LootBagScan()
        Dim cell As New GameTextReading With {.Pixels = New Integer(1023) {}}
        Array.Fill(cell.Pixels, &HAAFFEE, 140, 192)
        Dim slot As New LootSlot With {.Index = 0, .Box = box, .Icon = LootIcon.Learn(cell, Rectangle.Empty), .Cell = cell}
        Dim reading As New LootBagReading With {.Bags = 1}
        reading.Slots.Add(slot)
        scanner.Refresh(reading, 70000, tracker)
        check(scanner.NextSlot(70001) Is slot, "New stock is eligible for background inspection")
        scanner.Complete(slot, "Katar+7", 70002, tracker)
        scanner.Refresh(Nothing, 70003, tracker)
        scanner.Refresh(reading, 70004, tracker)
        check(scanner.NextSlot(70005) Is Nothing AndAlso rows.Count = 3 AndAlso rows.Values.Last().Evidence = "Inventory",
              "An inventory-only upgrade is stored once even after reopening the bag")
        reading.Slots.Clear()
        reading.Slots.Add(New LootSlot With {.Index = 7, .Box = moved, .Cell = cell, .Icon = slot.Icon})
        scanner.Refresh(reading, 71000, tracker)
        check(rows.Count = 3 AndAlso scanner.NextSlot(71001) Is Nothing, "Moving an existing tagged item does not create another pickup")
    End Sub

    Private Function TooltipFrame(box As Rectangle, title As String, offset As Integer) As GameTextReading
        Dim size = MapNavigator.GameSize, x = box.X, top = box.Y + 16 + offset
        Dim frame As New GameTextReading With {.ClientSize = size, .CapturedArea = New Rectangle(Point.Empty, size),
            .Pixels = New Integer(size.Width * size.Height - 1) {}}
        DrawGameText(frame, title, x, top, &HFFFFFF)
        Return frame
    End Function

    Private Function GoldFrame(ParamArray lines As String()) As GameTextReading
        Dim frame As New GameTextReading With {.ClientSize = MapNavigator.GameSize, .CapturedArea = New Rectangle(8, 505, 301, 95),
            .Pixels = New Integer(301 * 95 - 1) {}}
        For i = 0 To lines.Length - 1
            DrawGameText(frame, lines(i), 10, 5 + 15 * i, &HFFCC00)
        Next
        Return frame
    End Function

    Friend Sub DrawGameText(frame As GameTextReading, title As String, x As Integer, top As Integer, ink As Integer)
        For Each c In title
            If c = " "c Then
                x += 4
                Continue For
            End If
            Dim key As String
            Select Case c
                Case "+"c
                    key = "0080008003E000800080"
                Case "t"c
                    key = "07F80420"
                Case "?"c
                    key = "00100008058800480030"
                Case "["c
                    key = "1FF81008"
                Case "]"c
                    key = "10081FF8"
                Case "/"c
                    key = "060001E00018"
                Case Else
                    key = CharacterNameReader.Glyphs.Value.First(Function(pair) pair.Value.Contains(c)).Key
            End Select
            For pos = 0 To key.Length - 1 Step 4
                Dim bits = Convert.ToInt32(key.Substring(pos, 4), 16)
                For y = 0 To 12
                    If (bits And (1 << y)) <> 0 Then frame.Pixels((top + y) * frame.CapturedArea.Width + x) = ink
                Next
                x += 1
            Next
            x += 1
        Next
    End Sub

    Private Sub CheckClear(check As Action(Of Boolean, String), store As LootStore, root As String)
        Dim folder = Path.Combine(root, "ValuableLoot")
        Dim other = Path.Combine(folder, "unrelated.jsonl")
        File.WriteAllText(other, "untouched")
        Dim pending As New LootEntry With {.Slot = 1, .Character = "Test", .Item = "Dagger+10", .Quantity = 1}
        store.Record(pending)
        Dim damaged As Integer
        Dim yesterday = Date.Today.AddDays(-1)
        store.ClearHistory(Date.Today, dropped:=True)
        check(store.ReadDay(Date.Today, damaged, dropped:=True).Length = 0 AndAlso
              store.ReadDay(yesterday, damaged, dropped:=True).Length = 1 AndAlso store.ReadDay(Date.Today, damaged).Length > 0,
              "Clear day in Dropped items preserves older drops and same-day Valiosos")
        store.ClearHistory(Nothing, dropped:=True)
        pending.Verified = 1
        store.Record(pending, False)
        check(store.ReadDay(yesterday, damaged, dropped:=True).Length = 0 AndAlso
              store.ReadDay(Date.Today, damaged).Single(Function(r) r.Id = pending.Id).Verified = 1,
              "Clear all drops keeps valuables and their pending inventory confirmations")
        store.RecordDrop(4, "Star", "Trizika", BagDropResult.Removed)
        store.ClearHistory(Date.Today)
        store.Record(pending, False)
        store.Flush()
        check(store.ReadDay(Date.Today, damaged).Length = 0 AndAlso store.ReadDay(Date.Today.AddDays(-1), damaged).Length = 1,
              "Clear day removes all characters and revisions without erasing other dates or reappearing on late verification")
        check(store.ReadDay(Date.Today, damaged, dropped:=True).Single().Item = "Trizika", "Clearing a day of Valiosos preserves new drops")
        store.Record(New LootEntry With {.Slot = 2, .Character = "Mage", .Item = "Katar+4", .Quantity = 1})
        check(store.ReadDay(Date.Today, damaged).Length = 1, "Clearing a day keeps tracking later items")
        store.ClearHistory(Nothing)
        check(store.ReadDay(Date.Today, damaged, dropped:=True).Single().Item = "Trizika", "Clearing all Valiosos preserves dropped items")
        check(store.ReadDay(Date.Today, damaged).Length = 0 AndAlso store.ReadDay(Date.Today.AddDays(-1), damaged).Length = 0 AndAlso
            store.Load().Items.Count = 2 AndAlso File.ReadAllText(other) = "untouched", "Clear all deletes only dated history and preserves the shared watchlist")
        Dim pathName = Path.Combine(folder, "watchlist.json")
        File.WriteAllText(pathName, "{""Items"":[{""Name"":""Agni Rucaka"",""UnitPrice"":50}]}")
        Dim old = store.Load()
        store.Save(old)
        check(old.Items.Single().Name = "Agni Rucaka" AndAlso old.MinimumUpgrade = 4 AndAlso Not File.ReadAllText(pathName).Contains("UnitPrice"),
            "Old watchlists retain items, discard unused prices and inherit the +4 default")
    End Sub

    Private Function CheckInventory(check As Action(Of Boolean, String)) As LootItem
        Dim size As New Size(1024, 768), origin As New Point(64, 35)
        Dim frame As New GameTextReading With {.CapturedArea = New Rectangle(Point.Empty, size), .ClientSize = size, .Pixels = New Integer(size.Width * size.Height - 1) {}}
        check(LootInventory.Cells(frame).Count = 0, "A hidden inventory cannot be counted as zero items")
        ManaRefillChecks.Stamp(frame, "InventoryTitleSamples.png", origin + New Size(58, 35), 12)
        ManaRefillChecks.PutGrid(frame.Pixels, origin, False)
        Dim cells = LootInventory.Cells(frame)
        check(cells.Count = 24, "A visible first grid supplies 24 slots")
        ManaRefillChecks.PutGrid(frame.Pixels, origin, True)
        cells = LootInventory.Cells(frame)
        check(cells.Count = 48 AndAlso cells.All(Function(box) frame.CapturedArea.Contains(box)), "Both verified grids supply 48 bounded slots")
        Dim first = cells.First(), last = cells.Last()
        check(Not LootIcon.Learn(LootInventory.Crop(frame, first), Rectangle.Empty).Valid(), "A blank icon cannot be marked")
        For Each box In {first, last}
            For y = 4 To 22
                For x = 6 To 18
                    frame.Pixels((box.Y + y) * size.Width + box.X + x) = &H2FC2F5
                Next
            Next
        Next
        Dim cell = LootInventory.Crop(frame, first)
        Dim icon = LootIcon.Learn(cell, Rectangle.Empty)
        Dim item As New LootItem With {.Name = "Claw", .Icon = icon, .Sound = True}
        Dim sample = LootInventory.Read(frame, {item})
        check(icon.Valid() AndAlso sample.Bags = 2 AndAlso sample.Counts("claw") = 2, "The learned artwork matches the first and last slots across both bags")
        Dim similar As New LootItem With {.Name = "Other", .Icon = icon}
        check(LootInventory.Read(frame, {item, similar}).Counts.Count = 0, "Ambiguous artwork cannot verify an item")
        Dim stack = LootIcon.Learn(cell, New Rectangle(0, 23, 26, 9))
        Array.Fill(cell.Pixels, &HFFFFFF, 32 * 23, 32 * 8)
        check(stack.Valid() AndAlso stack.Matches(cell) = False, "Visible changes outside the digit mask invalidate an icon")
        cell = LootInventory.Crop(frame, first)
        For y = 23 To 31
            Array.Fill(cell.Pixels, &HFFFFFF, 32 * y, 26)
        Next
        check(stack.Matches(cell) AndAlso Not icon.Matches(cell), "Digit changes alone are ignored when a stack region is marked")
        check(Not LootIcon.Learn(cell, New Rectangle(30, 0, 4, 10)).Valid(), "Digit regions must fit inside the marked icon")
        Return item
    End Function

    Private Sub CheckPairing(check As Action(Of Boolean, String), item As LootItem)
        Dim saved As New Dictionary(Of Guid, LootEntry), sounds = 0
        Dim stats As New SessionStatistics()
        Dim tracker As New LootTracker(8, "Archer", {item}, Sub(entry, isNew, sound)
            saved(entry.Id) = entry
            If isNew Then stats.AddLoot(entry)
            If sound Then sounds += 1
        End Sub)
        Dim bag As New LootBagReading With {.Bags = 1}
        Dim stock As Action(Of Integer, Long) = Sub(count, now)
            bag.Counts("claw") = count
            tracker.ObserveBags(bag, now)
        End Sub
        Dim line = "Adquiri6 Claw x3"
        tracker.ObserveMessages("", 0)
        stock(50, 1)
        stock(50, 2)
        stock(51, 3)
        stock(50, 4)
        check(saved.Count = 0, "Starting stock and one-frame spikes are excluded")
        tracker.ObserveMessages(line, 5)
        tracker.ObserveMessages(line, 6)
        check(saved.Values.Single().Evidence = "Detected" AndAlso saved.Values.Single().Quantity = 3 AndAlso sounds = 1, "New pickups alert once while awaiting verification")
        stock(52, 100)
        stock(53, 200)
        check(saved.Values.Single().Evidence = "Verified 2/3", "Only units supported by both inventory readings are verified")
        stock(53, 300)
        check(saved.Values.Single().Evidence = "Verified" AndAlso sounds = 1 AndAlso saved.Values.Single().Quantity = 3,
              "Full verification updates one entry without changing quantity or repeating alerts")
        stock(54, 500)
        stock(54, 600)
        check(saved.Count = 2 AndAlso saved.Values.Last().Evidence = "Inventory", "An inventory-only gain is recorded after two reads")
        tracker.ObserveMessages(line & vbLf & "Adquirió Claw", 700)
        check(saved.Count = 2 AndAlso saved.Values.All(Function(e) e.Evidence = "Verified") AndAlso sounds = 2,
              "A later message pairs with an earlier inventory pickup")
        bag.Bags = 2
        stock(74, 800)
        stock(74, 900)
        tracker.ObserveBags(Nothing, 950)
        stock(98, 1000)
        stock(98, 1100)
        bag.Counts.Clear()
        tracker.ObserveBags(bag, 1200)
        stock(100, 1300)
        stock(100, 1400)
        check(saved.Count = 2, "Opening another page, reopening inventory and recovering uncertain digits rebaseline stock")
        Dim row = stats.LootFor(8, "Archer")
        row.FarmingMs = 1800000
        check(row.LootCount = 4 AndAlso
              row.LastLoot = "Claw ×1" AndAlso stats.History.Count = 2 AndAlso Not row.OroEarned.HasValue,
              "Session loot totals exclude revisions and leave actual Oro separate")
        stats.AddLoot(New LootEntry With {.Slot = 8, .Character = "Mage", .Item = "New", .Quantity = 1})
        check(stats.LootFor(8, "Mage").LootCount = 1 AndAlso stats.LootFor(8, "Archer").LootCount = 4,
              "Another character in the same slot keeps separate loot")
        tracker.ObserveMessages("Adquirió Claw" & vbLf & "Adquirió Claw", 2000)
        stock(101, 35000)
        stock(101, 36000)
        check(saved.Count = 4, "An unrelated increase outside the pairing interval remains a separate event")
        tracker.ObserveBags(Nothing, 37000)
        stock(101, 38000)
        stock(102, 39000)
        stock(102, 40000)
        check(saved.Count = 5, "The first pickup after a fresh inventory baseline can be confirmed")
    End Sub

    Private Sub CheckStore(check As Action(Of Boolean, String), store As LootStore, root As String, item As LootItem)
        Dim config = store.Load()
        check(config.Items.Count = 0 AndAlso config.EnabledItems().Length = 0 AndAlso Not Directory.Exists(Path.Combine(root, "ValuableLoot")),
              "A fresh installation starts empty without creating sample data")
        config.Items.Add(item.Copy())
        config.Items(0).Icon = New LootIcon With {.Rgb = item.Icon.Rgb, .Digits = New Rectangle(0, 23, 26, 9)}
        config.Items.Add(New LootItem With {.Name = "Agni Rucaka"})
        config.MinimumUpgrade = 9
        store.Save(config)
        store.Save(config)
        Dim loaded = store.Load()
        check(loaded.Items.Count = 2 AndAlso loaded.Items(0).Icon.Valid() AndAlso loaded.Items(0).Icon.Digits = config.Items(0).Icon.Digits AndAlso
              loaded.MinimumUpgrade = 9 AndAlso loaded.Items(1).Name = "Agni Rucaka",
              "The shared watchlist, masked artwork and upgrade minimum survive a restart")
        Dim stats As New SessionStatistics()
        Dim row As New LootEntry With {.Slot = 8, .Character = "Bow", .Item = "Claw+5", .Quantity = 2}
        store.Record(row)
        stats.AddLoot(row)
        row.Verified = 2
        store.Record(row)
        Dim earlier As New LootEntry With {.Slot = 4, .Character = "Star", .Item = "Claw", .Quantity = 1,
            .Acquired = DateTimeOffset.Now.AddDays(-1)}
        store.Record(earlier)
        stats.Reset()
        store.Flush()
        Dim damaged As Integer
        Dim today = store.ReadDay(DateTime.Today, damaged)
        check(store.Failure = "" AndAlso damaged = 0 AndAlso today.Single().Evidence = "Verified" AndAlso today.Single().Upgrade = 5 AndAlso
              Not stats.History.Any(), "The daily ledger survives session reset and merges verification by event ID")
        check(store.ReadDay(DateTime.Today.AddDays(-1), damaged).Single().Id = earlier.Id, "History separates local calendar days")
        Dim fileName = Path.Combine(root, "ValuableLoot", DateTime.Today.ToString("yyyy-MM-dd") & ".jsonl")
        File.AppendAllText(fileName, "{")
        Dim special As New LootEntry With {.Slot = 2, .Character = "Mage", .Item = "=Rare, ""Á""", .Quantity = 1}
        store.Record(special)
        store.Flush()
        today = store.ReadDay(DateTime.Today, damaged)
        check(today.Length = 2 AndAlso damaged = 1, "A truncated final line cannot consume the next good pickup")
        Dim csv = Path.Combine(root, "test.csv")
        LootStore.Export(csv, today)
        Dim data = File.ReadAllText(csv)
        check(File.ReadAllBytes(csv).Take(3).SequenceEqual(New Byte() {239, 187, 191}) AndAlso File.ReadAllLines(csv).Length = 3 AndAlso
              data.Contains("'=Rare, """"Á""""") AndAlso data.Contains(",2,5,") AndAlso Not data.Contains("Oro"),
              "Excel CSV exports Unicode, upgrades, quotes and formula-safe item names without prices")
    End Sub

    Private Sub CheckDrops(check As Action(Of Boolean, String), store As LootStore, root As String)
        Dim damaged As Integer
        Dim pickups = store.Version(False)
        For Each result In {BagDropResult.Deferred, BagDropResult.Kept, BagDropResult.CheckGame}
            store.RecordDrop(4, "Star", "Trizika", result)
        Next
        check(store.ReadDay(Date.Today, damaged, dropped:=True).Length = 0 AndAlso damaged = 0,
              "Skipped, protected and uncertain attempts create no drop records")
        Dim before = DateTimeOffset.Now
        store.RecordDrop(4, "Star", "Trizika+3", BagDropResult.Removed)
        Dim first = store.ReadDay(Date.Today, damaged, dropped:=True).Single()
        check(first.Acquired >= before AndAlso first.Acquired <= DateTimeOffset.Now AndAlso first.Slot = 4 AndAlso first.Character = "Star" AndAlso
              first.Item = "Trizika+3" AndAlso first.Upgrade = 3 AndAlso first.Quantity = 1 AndAlso first.Evidence = "Dropped",
              "A confirmed drop is immediately readable with local time, game, owner and full upgrade")
        store.RecordDrop(2, "Mage", "Anillo", BagDropResult.Removed)
        store.RecordDrop(2, "Mage", "Anillo", BagDropResult.Removed)
        store.Record(New LootEntry With {.Dropped = True, .Slot = 2, .Character = "Mage", .Item = "Katar", .Quantity = 1,
                                        .Verified = 1, .Acquired = DateTimeOffset.Now.AddDays(-1)})
        check(store.ReadDay(Date.Today, damaged).Length = 2 AndAlso store.Version(False) = pickups AndAlso store.Version(True) = 4,
              "Pending drops stay out of the valuable pickup history and only refresh the dropped view")
        store.Flush()
        Dim reopened As New LootStore(Path.Combine(root, "test.json"))
        Dim today = reopened.ReadDay(Date.Today, damaged, dropped:=True)
        check(damaged = 0 AndAlso today.Length = 3 AndAlso today.Count(Function(r) r.Item = "Anillo") = 2 AndAlso
              today.Any(Function(r) r.Id = first.Id) AndAlso reopened.ReadDay(Date.Today.AddDays(-1), damaged, dropped:=True).Single().Item = "Katar",
              "Repeated drops remain separate across days and restarts without sharing pickup file errors")
        Dim csv = Path.Combine(root, "drops.csv")
        LootStore.Export(csv, today)
        check(File.ReadAllLines(csv).Length = 4 AndAlso File.ReadAllLines(csv).Skip(1).All(Function(line) line.Contains("""Dropped""")) AndAlso
              File.ReadAllText(csv).Contains("""Trizika+3"",1,3,"), "Drop CSV contains only confirmed drops with the correct upgrade")
    End Sub

    Private Iterator Function Children(parent As Control) As IEnumerable(Of Control)
        For Each child As Control In parent.Controls
            Yield child
            For Each nested In Children(child)
                Yield nested
            Next
        Next
    End Function

    Private Sub Render(view As Control, file As String)
        Dim folder = Environment.GetEnvironmentVariable("NEOBOT_RENDER_CHECKS")
        If Not Directory.Exists(folder) Then Return
        Using bitmap As New Bitmap(view.Width, view.Height)
            view.DrawToBitmap(bitmap, New Rectangle(Point.Empty, view.Size))
            bitmap.Save(Path.Combine(folder, file & ".png"), Imaging.ImageFormat.Png)
        End Using
    End Sub

    Private Sub WaitForRows(events As DataGridView, count As Integer)
        Dim stopAt = Environment.TickCount64 + 2500
        Dim clearAll = Children(events.Parent).OfType(Of Button)().Single(Function(b) b.Text.StartsWith("Clear all"))
        While (events.RowCount <> count OrElse Not clearAll.Enabled) AndAlso Environment.TickCount64 < stopAt
            Application.DoEvents()
            Threading.Thread.Sleep(5)
        End While
    End Sub

    Private Sub CheckView(check As Action(Of Boolean, String), store As LootStore)
        Using font As New Font("Segoe UI", 10), host As New UserControl With {.Size = New Size(735, 305), .Font = font},
              tabs As New ModernTabControl With {.Dock = DockStyle.Fill},
              page As New LootPage(Function() Array.Empty(Of LauncherWindowNumbering.NumberedLauncher)(), Sub(config) GC.KeepAlive(config))
            tabs.TabPages.Add(page)
            host.Controls.Add(tabs)
            UiTheme.Apply(host)
            page.Initialize(store, New LootOptions())
            host.CreateControl()
            host.PerformLayout()
            Dim views = page.Controls.OfType(Of TabControl)().Single()
            Dim watch = views.TabPages(0), history = views.TabPages(1)
            Dim grid = watch.Controls.OfType(Of DataGridView)().Single()
            Dim buttons = Children(watch).OfType(Of Button)().ToArray()
            Dim cleanup = Children(watch).OfType(Of CheckBox)().Single(Function(c) c.Text.StartsWith("Auto-drop"))
            check(Not cleanup.Checked AndAlso cleanup.Enabled AndAlso cleanup.Right <= watch.Width, "Bag II cleanup starts off on the shared watchlist")
            check(grid.RowCount = 0 AndAlso buttons.Single(Function(btn) btn.Enabled).Text.StartsWith("Add item"),
                  "Only Add is available on an empty watchlist")
            Render(host, "loot-empty")
            page.Initialize(store, store.Load())
            check(grid.RowCount = 2 AndAlso grid.Height >= 72 AndAlso buttons.All(Function(btn) btn.Enabled),
                  "The first watched item can be edited or marked immediately")
            Render(host, "loot-watch")
            Dim enabled = store.Load()
            enabled.DropSecondBagGear = True
            store.Save(enabled)
            page.Initialize(store, store.Load())
            check(cleanup.Checked AndAlso store.Load().DropEnabled, "Global bag II opt-in survives a restart")
            page.ShowDrop(4, "Archer", "Trizika", BagDropResult.Removed)
            page.ShowDrop(2, "Mage", "Subadi", BagDropResult.CheckGame)
            page.ShowDrop(9, "Monk", "Pataka", BagDropResult.CheckGame)
            Dim status = Children(watch).OfType(Of Label)().Single(Function(l) l.Text.StartsWith("Dropped 1"))
            page.ForgetDropWarning(2)
            check(status.Text.Contains("Check game 9 ") AndAlso Not status.Text.Contains("game 2"),
                  "Removing a disconnected game clears only its own drop warning")
            page.ForgetDropWarning(9)
            check(status.Text.StartsWith("Dropped 1 ") AndAlso Not status.Text.Contains("Check game"),
                  "Clearing the last stale drop warning preserves the session count")
            cleanup.Checked = False
            check(Not store.Load().DropEnabled AndAlso store.Load().Items.Count = 2, "Turning off cleanup preserves the shared watchlist")
            views.SelectedIndex = 1
            page.RefreshHistory()
            Dim events = history.Controls.OfType(Of DataGridView)().Single()
            WaitForRows(events, 2)
            check(events.RowCount = 2 AndAlso events.Height >= 72, "Saved history loads asynchronously into the compact view")
            Render(host, "loot-history")
            Dim search = Children(history).OfType(Of TextBox)().Single()
            search.Text = "claw"
            check(events.RowCount = 1 AndAlso CStr(events.Rows(0).Cells(2).Value) = "Claw+5" AndAlso
                CStr(events.Rows(0).Cells(4).Value) = "+5", "Daily search finds a base name and displays the upgrade")
            search.Clear()
            Dim filter = Children(history).OfType(Of ComboBox)().Single()
            filter.SelectedIndex = 1
            check(events.RowCount = 1 AndAlso CStr(events.Rows(0).Cells(1).Value) = filter.Text, "Daily character selection limits results to one owner")
            filter.SelectedIndex = 0
            Dim choices = Children(history).OfType(Of RadioButton)().ToArray()
            Dim valuables = choices.Single(Function(c) c.Text = "Valiosos"), drops = choices.Single(Function(c) c.Text = "Dropped items")
            check(valuables.Checked AndAlso Not drops.Checked AndAlso choices.All(Function(c) c.Parent.ClientRectangle.Contains(c.Bounds)),
                  "Daily history opens on Valiosos with both options visible")
            drops.Checked = True
            valuables.Checked = True
            drops.Checked = True
            WaitForRows(events, 3)
            check(events.RowCount = 3 AndAlso events.Height >= 72 AndAlso events.Rows.Cast(Of DataGridViewRow)().All(Function(r) CStr(r.Cells(5).Value) = "Dropped") AndAlso
                  Not cleanup.Checked, "Rapid switching shows only the latest history and never enables automatic drops")
            Render(host, "loot-drops")
            filter.SelectedIndex = 1
            check(events.RowCount = 2 AndAlso filter.Text = "2 · Mage", "Dropped items can be filtered by character")
            filter.SelectedIndex = 0
            search.Text = "trizika"
            check(events.RowCount = 1 AndAlso CStr(events.Rows(0).Cells(4).Value) = "+3", "Dropped item search preserves upgrades")
            search.Clear()
            Dim picker = Children(history).OfType(Of DateTimePicker)().Single()
            picker.Value = Date.Today.AddDays(-1)
            WaitForRows(events, 1)
            check(events.RowCount = 1 AndAlso CStr(events.Rows(0).Cells(2).Value) = "Katar", "Earlier dates show the selected day's drops")
            valuables.Checked = True
            WaitForRows(events, 1)
            check(events.RowCount = 1 AndAlso CStr(events.Rows(0).Cells(2).Value) = "Claw" AndAlso picker.Value.Date = Date.Today.AddDays(-1),
                  "Switching back to Valiosos keeps the selected date")
            picker.Value = Date.Today.AddDays(-2)
            drops.Checked = True
            WaitForRows(events, 0)
            check(Not Children(history).OfType(Of Button)().Single(Function(b) b.Text.StartsWith("Export")).Enabled AndAlso
                  Children(history).OfType(Of Label)().Any(Function(l) l.Text = "No confirmed drops"),
                  "Empty days show no confirmed drops and cannot export the previous view")
            Using editor As New LootItemEditor(store.Load().Items(0), Array.Empty(Of LauncherWindowNumbering.NumberedLauncher)(), False)
                editor.ShowInTaskbar = False
                editor.Opacity = 0
                editor.Show()
                editor.PerformLayout()
                Render(editor, "loot-editor")
                check(Children(editor).OfType(Of TextBox)().Count() = 1 AndAlso Children(editor).OfType(Of PictureBox)().Single().Image IsNot Nothing,
                      "The editor restores the saved preview with a single name field")
            End Using
            Using paged As New SessionPage.SessionGrid(Of LootEntry)("Page test")
                paged.AddField("Qty", 80, Function(row) row.Quantity)
                paged.SetSort(0, SortOrder.Descending)
                Dim items = Enumerable.Range(1, 175).Select(Function(n) New LootEntry With {.Quantity = n})
                Dim last = paged.SetRows(items, 150, 150)
                check(last.Length = 25 AndAlso last.First().Quantity = 25 AndAlso last.Last().Quantity = 1, "History sorts before dividing the day into pages")
            End Using
        End Using
    End Sub

    Friend Sub CheckRunningGame(check As Action(Of Boolean, String), root As SimpleKeyPresserForm, game As SimpleKeyPresserForm)
        Const flags As Reflection.BindingFlags = Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic
        Dim t = root.GetType()
        Dim settings = DirectCast(t.GetField("_settings", flags).GetValue(game), KeyPresserSettings)
        Dim oldWatch = settings.TextWatch
        Dim stamp = t.GetField("_hudReadAt", flags), name = t.GetField("_characterName", flags)
        Dim before = stamp.GetValue(game), oldName = name.GetValue(game)
        Dim tracker = t.GetField("_valuableLootTracker", flags)
        Dim poll = t.GetMethod("PollLoot", flags)
        Dim config = t.GetMethod("ApplyLootSettings", flags)
        Dim setup = t.GetMethod("ConfigureTextRun", flags)
        t.GetMethod("LoadLoot", flags).Invoke(root, Nothing)
        Try
            settings.TextWatch = New TextWatchSettings With {.Area = New Rectangle(8, 505, 301, 95)}
            settings.TextWatch.Rules.Add(New GameTextRule With {.Enabled = True, .Phrase = "test", .Action = GameTextRule.Sound})
            setup.Invoke(game, Nothing)
            name.SetValue(game, "Alpha")
            stamp.SetValue(game, Environment.TickCount64)
            poll.Invoke(game, Nothing)
            check(tracker.GetValue(game) IsNot Nothing, "Automatic upgrades work with an empty named watchlist")
            config.Invoke(root, {New LootOptions With {.MinimumUpgrade = 0}})
            poll.Invoke(game, Nothing)
            check(tracker.GetValue(game) Is Nothing, "An empty watchlist with upgrades off leaves the live game loop idle")
            Dim list As New LootOptions With {.MinimumUpgrade = 0}
            list.Items.Add(New LootItem With {.Name = "Claw"})
            config.Invoke(root, {list})
            poll.Invoke(game, Nothing)
            check(tracker.GetValue(game) IsNot Nothing, "A new shared item takes effect on an already running character")
            Dim frame As New GameTextReading With {.Pixels = {0}, .CapturedArea = settings.TextWatch.Area, .Text = ""}
            Dim submit = t.GetMethod("OfferLootText", flags)
            t.GetField("_textStarted", flags).SetValue(game, Long.MaxValue)
            submit.Invoke(game, New Object() {frame, settings.TextWatch})
            frame.Text = "Adquiri6 Claw"
            submit.Invoke(game, New Object() {frame, settings.TextWatch})
            submit.Invoke(game, New Object() {frame, settings.TextWatch})
            Dim stats = DirectCast(t.GetField("_statistics", flags).GetValue(root), SessionStatistics)
            check(If(stats.LootFor(1, "Alpha")?.LootCount, 0L) = 1 AndAlso If(stats.LootFor(2, "Beta")?.LootCount, 0L) = 0 AndAlso
                  settings.TextWatch.Rules.Single().Phrase = "test", "Text-trigger frames credit only the confirmed owner without modifying the action")
            config.Invoke(root, {New LootOptions()})
            poll.Invoke(game, Nothing)
            frame.Text = ""
            submit.Invoke(game, New Object() {frame, settings.TextWatch})
            Dim gold = GoldFrame("Adquirió Katar+9")
            gold.Text = "Adquiri6 Katar+g"
            submit.Invoke(game, New Object() {gold, settings.TextWatch})
            Dim repair = TryCast(t.GetField("_lootTask", flags).GetValue(game), Task(Of String))
            If repair IsNot Nothing Then repair.Wait(3000)
            poll.Invoke(game, Nothing)
            check(If(stats.LootFor(1, "Alpha")?.LootCount, 0L) = 2 AndAlso If(stats.LootFor(2, "Beta")?.LootCount, 0L) = 0 AndAlso
                  gold.Text = "Adquiri6 Katar+g", "A corrected gold upgrade is credited to the same owner without changing the trigger")
            name.SetValue(game, "Beta")
            poll.Invoke(game, Nothing)
            check(tracker.GetValue(game) Is Nothing, "A character mismatch discards pending loot reads")
        Finally
            config.Invoke(root, {New LootOptions()})
            name.SetValue(game, oldName)
            stamp.SetValue(game, before)
            settings.TextWatch = oldWatch
            setup.Invoke(game, Nothing)
        End Try
    End Sub

    Private Sub CheckWorkspace(check As Action(Of Boolean, String), folder As String)
        Const flags As Reflection.BindingFlags = Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic
        Using root As New SimpleKeyPresserForm(), host As New UserControl With {.Size = New Size(744, 601), .Font = root.Font}
            Dim t = root.GetType()
            t.GetField("_settingsPath", flags).SetValue(root, Path.Combine(folder, "test.json"))
            t.GetMethod("InitializeGameTabs", flags).Invoke(root, Nothing)
            t.GetMethod("LoadLoot", flags).Invoke(root, Nothing)
            Dim page = DirectCast(t.GetField("_lootPage", flags).GetValue(root), LootPage)
            Dim main = DirectCast(t.GetField("_gameTabs", flags).GetValue(root), TabControl)
            Dim features = DirectCast(page.Parent, TabControl)
            host.Controls.Add(main)
            host.CreateControl()
            features.SelectedTab = page
            host.PerformLayout()
            Render(host, "loot-general")
            Dim list = Children(page).OfType(Of DataGridView)().Single(Function(grid) grid.Visible)
            check(list.Height >= 62 AndAlso list.RowCount = 2 AndAlso Children(page).OfType(Of Button)().Where(Function(b) b.Visible).
                  All(Function(b) b.Parent.ClientRectangle.Contains(b.Bounds)), "General exposes the shared list and controls at the minimum window size")
            Dim record = t.GetMethod("RecordLoot", flags)
            Dim item As New LootEntry With {.Slot = 1, .Character = "Archer", .Item = "Katar+5", .Quantity = 3}
            record.Invoke(root, New Object() {item, True, False})
            item.Verified = 3
            record.Invoke(root, New Object() {item, False, False})
            Dim stats = DirectCast(t.GetField("_statistics", flags).GetValue(root), SessionStatistics)
            Dim banner = DirectCast(t.GetField("_lootAlert", flags).GetValue(root), Label)
            check(stats.LootFor(1, "Archer").LootCount = 3 AndAlso banner.Text.Contains("Katar+5") AndAlso Not banner.Text.Contains("Oro"),
                  "A verification update does not double-count a workspace alert or the session")
            root.Controls.Add(main)
        End Using
    End Sub
End Module
