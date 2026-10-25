Imports System.Text.Json

Module EntryCostTests
    Public Sub Run()
        EntryParsing()
        AutomaticProfileValidation()
        ItemReservations()
        ItemPersistence()
        Console.WriteLine("PASS: adaptive profile validation, strict Entry item/quantity parsing, explicit item permission and independent durable quantity caps.")
    End Sub

    Private Sub EntryParsing()
        For Each sampleText As String In {
            "Entry: Vantu x1", "Entry: Vantu x1.",
            "Entry: Vantu x1. Prizes are revealed when the timer ends.",
            "Pick a number 1-20 to enter." & vbLf & "Entry: Vantu x1. Prizes are revealed when the timer ends.",
            "Pick a number 1-100. Entry: Vantu x1."}
            Dim entry = RaffleBettingRules.ParseEntryCost(sampleText)
            Check(entry IsNot Nothing AndAlso entry.Kind = RaffleEntryCostKind.Item AndAlso entry.ItemName = "Vantu" AndAlso entry.ItemCount = 1 AndAlso entry.Rupiahs = 0, "Item price must remain an item: " & sampleText)
            Check(Not RaffleBettingRules.ParseCost(sampleText).HasValue, "An item entry must never be treated as free Rupiahs")
            Check(entry.Identity = "item:vantu:1", "Canonical cost identity")
        Next
        Dim bigItem = RaffleBettingRules.ParseEntryCost("Entry: Vantu x" & Long.MaxValue.ToString(Globalization.CultureInfo.InvariantCulture))
        Check(bigItem IsNot Nothing AndAlso bigItem.ItemCount = Long.MaxValue, "Integral quantity maximum is read without overflow")
        Dim multiple = RaffleBettingRules.ParseEntryCost("Entry: Ancient Vantu x12.")
        Check(multiple IsNot Nothing AndAlso multiple.ItemName = "Ancient Vantu" AndAlso multiple.ItemCount = 12, "Multiword item price")
        For Each sampleText As String In {"Entry: Free.", "Pick a number 1-20 to enter. Entry: 0 RP.", "Pick a number 1-41. Entry: Free.", "Pick a number 1-100. Entry: 0"}
            Dim entry = RaffleBettingRules.ParseEntryCost(sampleText)
            Check(entry IsNot Nothing AndAlso entry.Kind = RaffleEntryCostKind.Rupiahs AndAlso entry.Rupiahs = 0 AndAlso entry.Identity = "rupiahs:0", "Only explicit free/zero prices are free: " & sampleText)
        Next
        For Each sampleText As String In {
            "Entry: Vantu", "Vantu x1", "Prize: Vantu x1", "Entry Vantu x1", "Entry: Vantu x0", "Entry: Vantu x01",
            "Entry: Vantu x-1", "Entry: Vantu x+1", "Entry: Vantu x1.0", "Entry: Vantu x1,000", "Entry: Vantu x9223372036854775808",
            "Entry: Vantu x1 x2", "Entry: Vantu x1 and Marut x1", "Entry: Vantu x1, Marut x1", "Entry: Vantu x1 + 100 Rupiah",
            "Entry: 100 Rupiah + Vantu x1", "Entry: Rupiah x1", "Entry: Free x1", "Entry: Vantu 100 Rupiah x1",
            "Entry: Vantu x1. Entry: Free.", "Entry: Vantu x1. Prizes: Veteran x10,000", "Entry: Vantu x1. Prize: Free.",
            "Entry: Vantu x1. Prizes are revealed when the timer ends. Entry: 10 Rupiah.",
            "Pick a number 1-101. Entry: Vantu x1.", "Pick a number 1-1. Entry: Vantu x1.", "Pick a number 1-020. Entry: Vantu x1.",
            "Pick a number 2-20. Entry: Vantu x1.", "Pick a number 1-20 Entry: Vantu x1."}
            Check(RaffleBettingRules.ParseEntryCost(sampleText) Is Nothing, "Reject ambiguous price or item count: " & sampleText)
        Next
        Check(RaffleBettingRules.IsSelectedNumber("#1", 1) AndAlso RaffleBettingRules.IsSelectedNumber(" # 20 ", 20), "Raffle hash-prefixed labels")
        For Each sampleText As String In {"# 1 2", "##12", "#12.", "12.", "Number #12", "#12 RP"}
            Check(Not RaffleBettingRules.IsSelectedNumber(sampleText, 12), "Cell label must be exactly one number: " & sampleText)
        Next
    End Sub

    Private Function Profile() As RaffleBettingProfile
        Return New RaffleBettingProfile With {
            .AutomaticLayoutEnabled = True, .TriggerWords = "raffle", .SelectedNumber = 20,
            .ReferenceWidth = 720, .ReferenceHeight = 480, .PanelRegion = New RectRegion(0, 0, 710, 380),
            .Rows = 0, .Columns = 0, .GridRegion = Nothing, .CostRegion = Nothing, .SubmitRegion = Nothing,
            .MaximumEntryCost = 100, .SessionLimit = 500}
    End Function

    Private Sub AutomaticProfileValidation()
        Dim settings = Profile()
        Check(RaffleBettingRules.ValidateProfile(settings) = "", "Automatic detection only requires a search area, not stale fixed-grid rectangles")
        Check(settings.SubmitWords.Contains("enter raffle", StringComparison.Ordinal), "New profiles recognize Enter raffle")
        Dim clone = settings.Clone()
        Check(clone.AutomaticLayoutEnabled AndAlso clone.GridRegion Is Nothing, "Clone automatic profile without manual calibration")
        clone.AutomaticLayoutEnabled = False
        Check(RaffleBettingRules.ValidateProfile(clone).Length > 0, "Manual mode still needs valid grid geometry")
        For Each change In New Action(Of RaffleBettingProfile)() {
            Sub(p) p.SelectedNumber = 101, Sub(p) p.SelectedNumber = 0, Sub(p) p.PanelRegion = Nothing,
            Sub(p) p.ReferenceHeight = 0, Sub(p) p.TriggerWords = "", Sub(p) p.SubmitWords = "",
            Sub(p) p.MaximumItemEntryCount = -1, Sub(p) p.ItemSessionLimit = -1,
            Sub(p) p.AllowItemEntries = True}
            Dim invalid = Profile()
            change(invalid)
            Check(RaffleBettingRules.ValidateProfile(invalid).Length > 0, "Invalid automatic configuration must explain failure")
        Next
        settings.AllowItemEntries = True
        settings.AllowedEntryItem = "Vantu"
        settings.MaximumItemEntryCount = 1
        settings.ItemSessionLimit = 5
        Check(RaffleBettingRules.ValidateProfile(settings) = "", "Explicit named item and positive quantity caps")
        clone = settings.Clone()
        Check(clone.AllowItemEntries AndAlso clone.AllowedEntryItem = "Vantu" AndAlso clone.MaximumItemEntryCount = 1 AndAlso clone.ItemSessionLimit = 5, "Clone retains all independent item permissions")
    End Sub

    Private Sub ItemReservations()
        Dim settings = Profile()
        Dim cost = RaffleBettingRules.ParseEntryCost("Entry: Vantu x1.")
        Dim ledger As New RaffleBettingLedger()
        Check(Not ledger.TryReserveEntry(cost, settings), "Item entry is blocked by default, even with a Rupiah allowance")
        settings.AllowItemEntries = True
        settings.AllowedEntryItem = "vantu"
        settings.MaximumItemEntryCount = 1
        settings.ItemSessionLimit = 2
        Check(ledger.TryReserveEntry(cost, settings) AndAlso ledger.Spent = 0 AndAlso ledger.ItemSpent("vantu") = 1 AndAlso ledger.Entries = 1, "Item reservation charges quantity without charging Rupiahs")
        Check(Not ledger.TryReserveEntry(RaffleBettingRules.ParseEntryCost("Entry: Vantu x2."), settings), "Item per-entry cap")
        Check(Not ledger.TryReserveEntry(RaffleBettingRules.ParseEntryCost("Entry: Marut x1."), settings), "Unapproved item is blocked")
        Check(ledger.TryReserveEntry(cost, settings) AndAlso Not ledger.TryReserveEntry(cost, settings), "Exact item session boundary")
        Check(ledger.TryReserveEntry(RaffleBettingRules.ParseEntryCost("Entry: 100 RP"), settings) AndAlso ledger.Spent = 100 AndAlso ledger.ItemSpent("vantu") = 2, "Monetary allowance remains separate")
        Check(ledger.TryReserveEntry(RaffleBettingRules.ParseEntryCost("Entry: Free."), settings), "Explicit free entry uses no item allowance")
        settings.AllowedEntryItem = "Marut"
        Check(ledger.TryReserveEntry(RaffleBettingRules.ParseEntryCost("Entry: Marut x1."), settings), "Each permitted item keeps its own durable total")
        settings.AllowedEntryItem = "Vantu"
        Check(Not ledger.TryReserveEntry(cost, settings), "Changing allowed item does not erase previous item's spending")
        Dim before = ledger.Entries
        Check(Not ledger.TryReserveEntry(New RaffleEntryCost With {.Kind = RaffleEntryCostKind.Item, .ItemName = "Vantu", .ItemCount = 1, .Rupiahs = 1}, settings), "Hybrid prices cannot bypass caps")
        Check(Not ledger.TryReserveEntry(New RaffleEntryCost With {.Kind = RaffleEntryCostKind.Rupiahs, .ItemName = "Vantu", .ItemCount = 1}, settings) AndAlso ledger.Entries = before, "Rupiah prices cannot hide an item charge")
        ledger.ItemSpent("vantu") = Long.MaxValue
        settings.MaximumItemEntryCount = Long.MaxValue
        settings.ItemSessionLimit = Long.MaxValue
        Check(Not ledger.TryReserveEntry(cost, settings), "Item quantity addition never overflows")
        ledger.ItemSpent("vantu") = -1
        Check(Not ledger.TryReserveEntry(cost, settings) AndAlso Not ledger.TryReserve(0, 0, 0), "Corrupt item totals stop all entries")
        ledger.Reset()
        Check(ledger.ItemSpent.Count = 0 AndAlso ledger.Spent = 0 AndAlso ledger.Entries = 0, "Explicit reset clears both separate spending totals")
        ledger.Entries = Integer.MaxValue
        Check(Not ledger.TryReserveEntry(cost, settings), "Item entries cannot overflow common entry count")
    End Sub

    Private Sub ItemPersistence()
        Dim settings = Profile()
        settings.AllowItemEntries = True
        settings.AllowedEntryItem = "Vantu"
        settings.MaximumItemEntryCount = 1
        settings.ItemSessionLimit = 1
        Dim cost = RaffleBettingRules.ParseEntryCost("Entry: Vantu x1")
        Dim ledger As New RaffleBettingLedger()
        Check(ledger.TryReserveEntry(cost, settings), "Prepare durable item reservation")
        Dim clone = ledger.Clone()
        clone.ItemSpent("vantu") = 0
        Check(ledger.ItemSpent("vantu") = 1, "Ledger clone owns its own item dictionary")
        Dim restored = JsonSerializer.Deserialize(Of RaffleBettingLedger)(JsonSerializer.Serialize(ledger))
        Check(restored.ItemSpent("vantu") = 1 AndAlso Not restored.TryReserveEntry(cost, settings), "JSON round trip retains item session cap")
        Dim legacy = JsonSerializer.Deserialize(Of RaffleBettingLedger)("{""Spent"":5,""Entries"":1}")
        Check(legacy.ItemSpent IsNot Nothing AndAlso legacy.ItemSpent.Count = 0 AndAlso legacy.Spent = 5 AndAlso legacy.TryReserve(0, 0, 0), "Older Rupiah-only ledgers retain totals and initialize an empty item ledger")
        settings.AllowItemEntries = False
        Check(Not legacy.TryReserveEntry(cost, settings), "Missing old item fields cannot authorize consuming items")
    End Sub

    Private Sub Check(condition As Boolean, description As String)
        If Not condition Then Throw New InvalidOperationException(description)
    End Sub
End Module
