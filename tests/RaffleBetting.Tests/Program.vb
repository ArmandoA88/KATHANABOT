Imports System.Text.Json
Imports System.Reflection
Imports System.IO

Module Program
    <STAThread>
    Sub Main()
        SimpleRaffleTests.Run()
        CostTests()
        GeometryTests()
        LedgerTests()
        SessionStoreTests()
        GateTests()
        ImageTests()
        CalibrationMappingTests()
        EntryCostTests.Run()
        AdaptiveLayoutTests.Run()
        CalibratedAreaTests.Run()
        DynamicSearchRuntimeTests.Run()
        Console.WriteLine("PASS: strict in-game cost parsing, independent fixed-grid profiles, geometry/overflow guards, budget reservations, event latch and stable color confirmation.")
    End Sub

    Private Sub CostTests()
        For Each sample In {"free", "FREE", "gratis", "libre", "Walang bayad", "Cost: free", "Entry: 0 RP", "0",
            "Entry: Free.", "Pick a number 1-40. Entry: Free.", "Pick a number 1-40. Entry: 0 Rupiah.",
            "Pick a number 1-40. Entry: 0"}
            Check(RaffleBettingRules.ParseCost(sample).HasValue AndAlso RaffleBettingRules.ParseCost(sample).Value = 0, "Explicit free cost: " & sample)
        Next
        Dim priced = New Dictionary(Of String, Long) From {
            {"Cost: Rp 1,000", 1000}, {"1.000 Rupiahs", 1000}, {"Bet 123", 123},
            {"Entry cost: 10,000,000", 10000000}, {"Stake: 25 rp", 25},
            {"1,000,000 Rupiah.", 1000000}, {"Entry: 1,000,000 Rupiah.", 1000000},
            {"Pick a number 1-40. Entry: 1,000,000 Rupiah.", 1000000}, {"Pick a number 1-41. Entry: 100 Rupiah.", 100},
            {"  PICK a number 1 - 40.   Entry: 25 RP.  ", 25},
            {"Pick a number 1" & ChrW(&H2013) & "40. Entry: 1.000 Rupiahs.", 1000},
            {"Pick a number 1-40. Entry:" & ChrW(&HA0) & "100", 100},
            {Long.MaxValue.ToString(Globalization.CultureInfo.InvariantCulture), Long.MaxValue}}
        For Each sample In priced
            Check(RaffleBettingRules.ParseCost(sample.Key).HasValue AndAlso RaffleBettingRules.ParseCost(sample.Key).Value = sample.Value, "Integer cost: " & sample.Key)
        Next
        For Each sample In {"", " ", "?", "free 100", "Free (100 RP)", "-1", "−1", "+1", "1.00", "1,00", "1,000.00", "1.000,000", "1 20", "100 200", "100 / 200", "Entry 25 of 100", "1e3", "100 USD", "Rp100 Rupiahs", "Cost: O", "9223372036854775808"}
            Check(Not RaffleBettingRules.ParseCost(sample).HasValue, "Reject ambiguous/invalid cost: " & sample)
        Next
        For Each sample In {
            "Pick a number 1-40.", "Pick a number 1-40. Entry:",
            "Pick a number 0-40. Entry: 100 Rupiah.",
            "Pick a number 40-1. Entry: 100 Rupiah.", "Pick a number -1-40. Entry: 100 Rupiah.",
            "Pick a number 1.0-40. Entry: 100 Rupiah.", "Pick a number 1-40 Entry: 100 Rupiah.",
            "Pick a number 1-40. Entry: -100 Rupiah.", "Pick a number 1-40. Entry: +100 Rupiah.",
            "Pick a number 1-40. Entry: 1,000.00 Rupiah.", "Pick a number 1-40. Entry: 100 USD.",
            "Pick a number 1-40. Entry: 9223372036854775808 Rupiah.",
            "Pick a number 1-40. Entry: Entry: 100 Rupiah.", "Entry: 100 Rupiah. Entry: 200 Rupiah.",
            "Pick a number 1-40. Entry: Free. Entry: 100 Rupiah.",
            "Pick a number 1-40. Entry: 1,000,000 Rupiah. Prize: Veteran x1, Marut x1",
            "Pick a number 1-40. Entry: 1,000,000 Rupiah." & vbLf & "Prize: Veteran x1, Marut x1",
            "Prize: Veteran x1, Marut x1", "Choose a number then Place bet (81s to bet)",
            "Lucky Number Pick a number 1-40. Entry: 100 Rupiah.",
            "Entry: 100.", "Entry: 100 Rupiah..", "Entry: Rp 100.", "Entry: Free.."}
            Check(Not RaffleBettingRules.ParseCost(sample).HasValue, "Reject contaminated Lucky Number header/invalid punctuation: " & sample)
        Next
        Check(RaffleBettingRules.MatchesTrigger("A new RAFFLE! begins", "regular bet" & vbLf & "raffle"), "Any whole phrase, ignoring case/punctuation")
        Check(RaffleBettingRules.MatchesTrigger("Place" & vbLf & "BET", "place bet"), "Wrapped phrase")
        Check(Not RaffleBettingRules.MatchesTrigger("raffles and betting", "raffle" & vbLf & "bet"), "No partial word trigger")
        Check(Not RaffleBettingRules.MatchesTrigger("raffle", "---"), "Empty normalized trigger")
        Check(RaffleBettingRules.IsSelectedNumber(" 12 ", 12), "Selected number parsed")
        For Each sample In {"1 2", "12 13", "12 RP", "No 12", "12.", "-12", "1Z"}
            Check(Not RaffleBettingRules.IsSelectedNumber(sample, 12), "No guess for cell OCR: " & sample)
        Next
    End Sub

    Private Function ValidProfile() As RaffleBettingProfile
        Return New RaffleBettingProfile With {
            .AutomaticLayoutEnabled = False,
            .TriggerWords = "raffle", .ReferenceWidth = 320, .ReferenceHeight = 240,
            .Rows = 2, .Columns = 4, .SelectedNumber = 3, .MaximumEntryCost = 100, .SessionLimit = 500,
            .PanelRegion = New RectRegion(10, 10, 280, 180), .GridRegion = New RectRegion(20, 60, 160, 80),
            .CostRegion = New RectRegion(20, 20, 80, 25), .SubmitRegion = New RectRegion(200, 150, 70, 25)}
    End Function

    Private Sub GeometryTests()
        Dim profile = ValidProfile()
        Check(RaffleBettingRules.ValidateProfile(profile) = "", "Valid profile")
        Check(RaffleBettingRules.IsSameLayout(profile, 320, 240) AndAlso Not RaffleBettingRules.IsSameLayout(profile, 640, 480), "No scaling after client resize")
        Check(RaffleBettingRules.CellBounds(profile, 1) = New Rectangle(20, 60, 40, 40), "First cell")
        Check(RaffleBettingRules.CellBounds(profile, 8) = New Rectangle(140, 100, 40, 40), "Last cell")
        Check(RaffleBettingRules.CellBounds(profile, 0).IsEmpty AndAlso RaffleBettingRules.CellBounds(profile, 9).IsEmpty, "No out-of-grid selection")
        Dim clone = profile.Clone()
        clone.PanelRegion.X += 1
        Check(clone.PanelRegion.X <> profile.PanelRegion.X, "Profile clone must not share calibration rectangles")
        Dim settings = JsonSerializer.Deserialize(Of RaffleBettingSettings)(JsonSerializer.Serialize(New RaffleBettingSettings With {.Raffle = profile, .RegularBet = clone}))
        Check(settings.Raffle.TriggerWords = "raffle" AndAlso settings.RegularBet.PanelRegion.X = 11, "Independent settings roundtrip")
        For Each mutate In New Action(Of RaffleBettingProfile)() {
            Sub(p) p.Rows = 0, Sub(p) p.Columns = 11, Sub(p) p.SelectedNumber = 9,
            Sub(p) p.MaximumEntryCost = -1, Sub(p) p.SessionLimit = -1,
            Sub(p) p.TriggerWords = "---", Sub(p) p.SubmitWords = "", Sub(p) p.ReferenceWidth = 0,
            Sub(p) p.GridRegion.X = -1, Sub(p) p.GridRegion.X = Integer.MaxValue,
            Sub(p) p.CostRegion.W = Integer.MaxValue, Sub(p) p.CostRegion = Nothing,
            Sub(p) p.SubmitRegion = New RectRegion(p.GridRegion.X, p.GridRegion.Y, 70, 25),
            Sub(p) p.ConfirmationColorDelta = 0}
            Dim invalid = ValidProfile()
            mutate(invalid)
            Check(RaffleBettingRules.ValidateProfile(invalid).Length > 0, "Invalid profile must explain failure")
        Next
        Check(Not RaffleBettingRules.ContainsRegion(New RectRegion(0, 0, Integer.MaxValue, 1), New RectRegion(Integer.MaxValue - 1, 0, Integer.MaxValue, 1), Integer.MaxValue, 1), "Containment must not overflow")
        profile.GridRegion = New RectRegion(20, 60, 163, 83)
        For row = 0 To profile.Rows - 1
            Dim first = RaffleBettingRules.CellBounds(profile, row * profile.Columns + 1)
            Dim previous = first
            For column = 1 To profile.Columns - 1
                Dim current = RaffleBettingRules.CellBounds(profile, row * profile.Columns + column + 1)
                Check(previous.Right = current.Left, "Remainder pixels must not create grid gaps")
                previous = current
            Next
            Check(first.Left = profile.GridRegion.X AndAlso previous.Right = profile.GridRegion.X + profile.GridRegion.W, "Every grid row reaches both edges")
        Next
    End Sub

    Private Sub LedgerTests()
        Dim ledger As New RaffleBettingLedger()
        Check(ledger.TryReserve(100, 100, 200) AndAlso ledger.Spent = 100 AndAlso ledger.Entries = 1, "Charge before input")
        Check(Not ledger.TryReserve(101, 100, 1000) AndAlso ledger.Spent = 100, "Per-entry cap")
        Check(ledger.TryReserve(100, 100, 200), "At exact session boundary")
        Check(Not ledger.TryReserve(1, 100, 200), "Session cap")
        Check(ledger.TryReserve(0, 0, 0), "Free entry permitted after paid budget is spent")
        Check(ledger.Spent = 200 AndAlso ledger.Entries = 3, "Free entries never spend money")
        Dim restored = JsonSerializer.Deserialize(Of RaffleBettingLedger)(JsonSerializer.Serialize(ledger))
        Check(restored.Spent = 200 AndAlso Not restored.TryReserve(1, 1, 200), "Persisted reservations retain caps")
        restored.Reset()
        Check(restored.Spent = 0 AndAlso restored.Entries = 0 AndAlso restored.TryReserve(0, 0, 0), "Explicit reset")
        ledger.Spent = Long.MaxValue
        Check(Not ledger.TryReserve(1, Long.MaxValue, Long.MaxValue) AndAlso ledger.Spent = Long.MaxValue, "Reservation overflow")
        ledger.Spent = -1
        Check(Not ledger.TryReserve(0, 0, 0), "Invalid restored balance halts entries")
        ledger.Spent = 0
        ledger.Entries = Integer.MaxValue
        Check(Not ledger.TryReserve(0, 0, 0), "Entry count overflow")
    End Sub

    Private Sub GateTests()
        Dim gate As New RaffleBettingGate()
        Dim now = DateTimeOffset.UtcNow
        Check(Not gate.TryLatch(), "Cannot latch without a fresh successful observation")
        Check(gate.Observe(True, True, now) AndAlso gate.TryLatch(), "Recognized event latches once")
        Check(Not gate.TryLatch() AndAlso Not gate.Observe(True, True, now.AddSeconds(1)), "No repeat input while event visible")
        gate.Observe(False, True, now.AddSeconds(2))
        gate.Observe(False, True, now.AddSeconds(3))
        gate.Observe(False, False, now.AddSeconds(4))
        For elapsedSecond As Integer = 5 To 9
            gate.Observe(False, True, now.AddSeconds(elapsedSecond))
        Next
        Check(gate.IsLatched, "Capture failure cannot count toward five seconds of clear frames")
        gate.Observe(False, True, now.AddSeconds(10))
        Check(Not gate.IsLatched AndAlso gate.Observe(True, True, now.AddSeconds(11)) AndAlso gate.TryLatch(), "Five successful seconds of absence rearm next event")
        gate.Observe(False, True, now.AddSeconds(12))
        gate.Observe(False, True, now.AddHours(1))
        Check(gate.IsLatched, "Paused observations do not silently rearm")
        gate.Observe(False, True, now.AddSeconds(1))
        Check(gate.IsLatched, "Clock reversal cannot clear latch")
        Dim restored As New RaffleBettingGate(initiallyLatched:=True)
        Check(restored.IsLatched AndAlso Not restored.Observe(True, True, now), "Restored consumed opportunity cannot be retried at startup")
    End Sub

    Private Sub SessionStoreTests()
        Dim folder = Path.Combine(Path.GetTempPath(), "KathanaRaffleTest-" & Guid.NewGuid().ToString("N"))
        Dim ledgerPath = IO.Path.Combine(folder, "nested", "ledger.json")
        Try
            Dim empty = RaffleBettingSessionStore.Load(ledgerPath)
            Check(empty.Raffle.Ledger.Spent = 0 AndAlso empty.RegularBet.Ledger.Entries = 0, "First installation starts with empty independent budgets")
            Check(empty.Raffle.Ledger.TryReserve(100, 100, 500), "Prepare durable paid reservation")
            empty.Raffle.Latched = True
            Check(empty.RegularBet.Ledger.TryReserve(0, 0, 0), "Prepare durable free reservation")
            RaffleBettingSessionStore.Save(ledgerPath, empty)
            Check(File.Exists(ledgerPath) AndAlso Not File.Exists(ledgerPath & ".pending"), "Completed save leaves a single committed ledger")
            Dim restored = RaffleBettingSessionStore.Load(ledgerPath)
            Check(restored.Raffle.Latched AndAlso restored.Raffle.Ledger.Spent = 100 AndAlso restored.Raffle.Ledger.Entries = 1, "Unconfirmed paid attempt and consumption survive restart")
            Check(restored.RegularBet.Ledger.Spent = 0 AndAlso restored.RegularBet.Ledger.Entries = 1, "Free attempts also survive restart")
            restored.RegularBet.Latched = True
            RaffleBettingSessionStore.Save(ledgerPath, restored)
            Check(RaffleBettingSessionStore.Load(ledgerPath).RegularBet.Latched, "Atomic replacement retains latest consumed event")
            For Each invalid In {"null", "{", "{}", "{""Version"":1}", "{""Version"":2}", "{""Raffle"":null}", "{""RegularBet"":null}", "{""Raffle"":{""Ledger"":null}}", "{""Raffle"":{""Ledger"":{""Spent"":-1}}}", "{""RegularBet"":{""Ledger"":{""Entries"":-1}}}"}
                File.WriteAllText(ledgerPath, invalid)
                Dim rejected As Boolean
                Try
                    RaffleBettingSessionStore.Load(ledgerPath)
                Catch
                    rejected = True
                End Try
                Check(rejected, "Corrupt ledger must halt rather than silently restore an empty budget")
            Next
            Dim blocked = IO.Path.Combine(folder, "blocked")
            Directory.CreateDirectory(blocked)
            Dim saveRejected As Boolean
            Try
                RaffleBettingSessionStore.Save(blocked, restored)
            Catch
                saveRejected = True
            End Try
            Check(saveRejected AndAlso Not File.Exists(blocked & ".pending"), "Failed commit reports failure and cleans temporary data")
        Finally
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        End Try
    End Sub

    Private Sub ImageTests()
        Dim area As New Rectangle(0, 0, 80, 50)
        Using before As New Bitmap(80, 50), after As New Bitmap(80, 50), unstable As New Bitmap(80, 50), hover As New Bitmap(80, 50), repaint As New Bitmap(80, 50)
            PaintNumber(before, Color.White, Color.Black)
            PaintNumber(after, Color.LimeGreen, Color.Black)
            PaintNumber(unstable, Color.Red, Color.Black)
            PaintNumber(hover, Color.White, Color.FromArgb(20, 20, 20))
            Using g = Graphics.FromImage(repaint)
                g.Clear(Color.Blue)
            End Using
            Dim baseline = RaffleBettingImages.SampleCellColor(before, area)
            Dim changed = RaffleBettingImages.SampleCellColor(after, area)
            Check(RaffleBettingImages.ColorChanged(after, area, baseline), "Number color change confirms an observation")
            Check(RaffleBettingImages.SimilarColors(changed, RaffleBettingImages.SampleCellColor(after, area)), "Two unchanged post-submit frames are stable")
            Check(Not RaffleBettingImages.SimilarColors(changed, RaffleBettingImages.SampleCellColor(unstable, area)), "Animated color cannot confirm stable success")
            Check(Not RaffleBettingImages.ColorChanged(hover, area, baseline), "Brightness-only hover must not confirm a vote")
            Check(Not RaffleBettingImages.ColorChanged(repaint, area, baseline), "Whole panel repaint must not confirm a number")
            Check(Not RaffleBettingImages.ColorChanged(after, area, Nothing), "Missing baseline cannot confirm")
            Check(RaffleBettingImages.SampleCellColor(after, New Rectangle(Integer.MaxValue, 0, 20, 20)) Is Nothing, "Reject overflowing crop")
        End Using
        Dim profile = ValidProfile()
        Using client As New Bitmap(320, 240)
            Using crop = RaffleBettingImages.CropExact(client, profile, profile.CostRegion)
                Check(crop IsNot Nothing AndAlso crop.Width = 80 AndAlso crop.Height = 25, "Exact calibrated crop")
            End Using
            profile.ReferenceWidth = 321
            Check(RaffleBettingImages.CropExact(client, profile, profile.CostRegion) Is Nothing, "Resized client invalidates calibration")
        End Using
    End Sub

    Private Sub PaintNumber(frame As Bitmap, numberColor As Color, background As Color)
        Using g = Graphics.FromImage(frame), brush As New SolidBrush(numberColor)
            g.Clear(background)
            g.FillRectangle(brush, 33, 14, 14, 23)
        End Using
    End Sub

    Private Sub CalibrationMappingTests()
        Dim type = GetType(RaffleBettingProfile).Assembly.GetType("KathanaBotControlPanel.RaffleBettingCalibrationForm", True)
        Dim flags = BindingFlags.Static Or BindingFlags.Public Or BindingFlags.NonPublic
        Dim zoom = type.GetMethod("ZoomDisplayRectangle", flags)
        Dim point = type.GetMethod("ClientToImagePoint", flags)
        Dim imageSize As New Size(1000, 500)
        Dim viewport As New Size(500, 500)
        Check(DirectCast(zoom.Invoke(Nothing, {imageSize, viewport}), RectangleF) = New RectangleF(0, 125, 500, 250), "Zoom accounts for letterbox")
        Check(DirectCast(point.Invoke(Nothing, {New Point(250, 250), imageSize, viewport, False}), Point) = New Point(500, 250), "Center maps to image coordinates")
        Check(point.Invoke(Nothing, {New Point(250, 20), imageSize, viewport, False}) Is Nothing, "Letterbox click rejected")
        Check(DirectCast(point.Invoke(Nothing, {New Point(250, 20), imageSize, viewport, True}), Point).Y = 0, "Dragging clamps within image")
    End Sub

    Private Sub Check(condition As Boolean, message As String)
        If Not condition Then Throw New InvalidOperationException(message)
    End Sub
End Module
