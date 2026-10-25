Imports System.Text.Json

Public NotInheritable Class SimpleRaffleTests
    Public Shared Sub Run()
        Dim profile As New RaffleBettingProfile With {.AutomaticLayoutEnabled = False, .TriggerWords = "old phrase", .SubmitWords = "old button", .SessionLimit = 1, .AllowItemEntries = False, .MaximumEntryCost = 1000000, .SelectedNumber = 17, .RandomNumberEnabled = False}
        RaffleBettingRules.ApplySimpleDefaults(profile, RaffleBettingKind.Raffle, 1280, 720)
        Check(RaffleBettingRules.ValidateProfile(profile) = "", "Simple raffle profile needs no calibration")
        Check(profile.AutomaticLayoutEnabled AndAlso profile.PanelRegion.X = 0 AndAlso profile.PanelRegion.Y = 0 AndAlso profile.PanelRegion.W = 1280 AndAlso profile.PanelRegion.H = 720, "Automatic detection searches the whole fresh client")
        Check(profile.SessionLimit = Long.MaxValue AndAlso profile.MaximumEntryCost = 1000000 AndAlso profile.SelectedNumber = 17 AndAlso Not profile.RandomNumberEnabled, "Normalize old hidden limits while preserving user number and per-entry cap")
        Dim ledger As New RaffleBettingLedger()
        Check(ledger.TryReserveEntry(RaffleBettingRules.ParseEntryCost("Entry: Vantu x1. Prizes are revealed when the timer ends."), profile), "Enabling raffle permits the visible known one-Vantu fee")
        Check(Not ledger.TryReserveEntry(RaffleBettingRules.ParseEntryCost("Entry: Vantu x2."), profile), "Other quantities are never silently authorized")
        Check(Not ledger.TryReserveEntry(RaffleBettingRules.ParseEntryCost("Entry: Marut x1."), profile), "Other item names are skipped")
        Check(ledger.TryReserveEntry(RaffleBettingRules.ParseEntryCost("Entry: 1,000,000 Rupiah."), profile) AndAlso ledger.TryReserveEntry(RaffleBettingRules.ParseEntryCost("Entry: 1,000,000 Rupiah."), profile), "Money maximum applies separately to each new entry, not a hidden total")
        Check(Not ledger.TryReserveEntry(RaffleBettingRules.ParseEntryCost("Entry: 1,000,001 Rupiah."), profile), "Per-entry money cap is enforced")
        RaffleBettingRules.ApplySimpleDefaults(profile, RaffleBettingKind.RegularBet)
        Check(Not profile.AllowItemEntries AndAlso profile.SubmitWords = "place bet" AndAlso profile.MaximumEntryCost = 1000000, "Regular betting uses only its own submit type and money cap")
        Check(Not ledger.TryReserveEntry(RaffleBettingRules.ParseEntryCost("Entry: Vantu x1."), profile), "Regular bets never spend items")
        profile.MaximumEntryCost = 0
        Check(ledger.TryReserveEntry(RaffleBettingRules.ParseEntryCost("Entry: free"), profile) AndAlso Not ledger.TryReserveEntry(RaffleBettingRules.ParseEntryCost("Entry: 1 Rupiah."), profile), "Zero money cap permits only explicitly free money entries")
        Dim clone = JsonSerializer.Deserialize(Of RaffleBettingProfile)(JsonSerializer.Serialize(profile.Clone()))
        Check(Not clone.RandomNumberEnabled AndAlso clone.SelectedNumber = 17 AndAlso Not clone.Enabled, "Fixed number choice persists without arming")
        Check(New RaffleBettingProfile().RandomNumberEnabled, "Random is the fresh-install and legacy-missing-field default")
        ChoiceTests()
        Console.WriteLine("PASS: simple per-entry caps, full-client defaults, explicit known Vantu raffle fee, no hidden cumulative cap and stable random-per-event/fixed-number choices.")
    End Sub

    Private Shared Sub ChoiceTests()
        Dim now = DateTimeOffset.UtcNow
        Dim choice As New RaffleBettingNumberChoice()
        Dim calls = 0
        Dim random As Func(Of Integer, Integer) = Function(count)
                                                     calls += 1
                                                     Return 2
                                                 End Function
        Check(choice.Choose(Enumerable.Range(1, 20), True, 17, now, random) = 3 AndAlso calls = 1, "Random chooses a real visible number")
        For second As Integer = 1 To 3
            choice.Observe(True, True, now.AddSeconds(second))
            Check(choice.Choose(Enumerable.Range(1, 40), True, 17, now.AddSeconds(second), random) = 3 AndAlso calls = 1, "Repeated observations, retries and changing grid sizes keep the event's first random number")
        Next
        Check(choice.Choose({1, 2}, True, 17, now.AddSeconds(3), random) = 3 AndAlso calls = 1, "An absent cached random number is skipped rather than rerolled")
        choice.Observe(False, True, now.AddSeconds(4))
        choice.Observe(False, False, now.AddSeconds(5))
        For second As Integer = 6 To 10
            choice.Observe(False, True, now.AddSeconds(second))
        Next
        Check(choice.CurrentNumber = 3, "Unreadability resets the clear timer and cannot immediately reroll")
        choice.Observe(False, True, now.AddSeconds(11))
        Check(choice.CurrentNumber = 0, "Five seconds of readable event absence permits a new choice")
        Check(choice.Choose(Enumerable.Range(1, 20), True, 17, now.AddSeconds(12), random) = 3 AndAlso calls = 2, "A new event makes exactly one new random draw")
        Check(choice.Choose(Enumerable.Range(1, 20), False, 42, now.AddSeconds(12), random) = 42 AndAlso calls = 2, "Fixed unavailable numbers remain fixed for downstream skip checks")
        Dim safeChoice As New RaffleBettingNumberChoice()
        Check(safeChoice.Choose({-1, 0, 2, 2, 7, 101}, True, 1, now, Function(count) count - 1) = 7, "Random candidates are distinct observed numbers in the supported range")
    End Sub

    Private Shared Sub Check(condition As Boolean, message As String)
        If Not condition Then Throw New InvalidOperationException(message)
    End Sub
End Class
