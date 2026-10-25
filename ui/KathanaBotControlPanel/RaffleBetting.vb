Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Globalization
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Text.Json.Serialization

Public Enum RaffleBettingKind
    Raffle
    RegularBet
End Enum

' Arming is deliberately a runtime choice; automatic layouts are re-read each round.
Public Class RaffleBettingProfile
    Public Property Enabled As Boolean
    Public Property AutomaticLayoutEnabled As Boolean = True
    Public Property UseCalibratedAreas As Boolean
    Public Property TriggerWords As String = ""
    Public Property SubmitWords As String = "enter" & vbLf & "enter raffle" & vbLf & "place bet"
    Public Property Rows As Integer = 1
    Public Property Columns As Integer = 10
    Public Property SelectedNumber As Integer = 1
    Public Property RandomNumberEnabled As Boolean = True
    Public Property MaximumEntryCost As Long
    Public Property SessionLimit As Long
    Public Property AllowItemEntries As Boolean
    Public Property AllowedEntryItem As String = ""
    Public Property MaximumItemEntryCount As Long
    Public Property ItemSessionLimit As Long
    Public Property ReferenceWidth As Integer
    Public Property ReferenceHeight As Integer
    Public Property PanelRegion As New RectRegion()
    Public Property GridRegion As New RectRegion()
    Public Property CostRegion As New RectRegion()
    Public Property SubmitRegion As New RectRegion()
    Public Property ConfirmationColorDelta As Integer = 35

    Public Function Clone() As RaffleBettingProfile
        Return New RaffleBettingProfile With {
            .Enabled = Enabled, .AutomaticLayoutEnabled = AutomaticLayoutEnabled, .UseCalibratedAreas = UseCalibratedAreas,
            .TriggerWords = TriggerWords, .SubmitWords = SubmitWords,
            .Rows = Rows, .Columns = Columns, .SelectedNumber = SelectedNumber, .RandomNumberEnabled = RandomNumberEnabled,
            .MaximumEntryCost = MaximumEntryCost, .SessionLimit = SessionLimit,
            .AllowItemEntries = AllowItemEntries, .AllowedEntryItem = AllowedEntryItem,
            .MaximumItemEntryCount = MaximumItemEntryCount, .ItemSessionLimit = ItemSessionLimit,
            .ReferenceWidth = ReferenceWidth, .ReferenceHeight = ReferenceHeight,
            .PanelRegion = CopyRegion(PanelRegion), .GridRegion = CopyRegion(GridRegion),
            .CostRegion = CopyRegion(CostRegion), .SubmitRegion = CopyRegion(SubmitRegion),
            .ConfirmationColorDelta = ConfirmationColorDelta}
    End Function

    Private Shared Function CopyRegion(value As RectRegion) As RectRegion
        Return If(value Is Nothing, Nothing, New RectRegion(value.X, value.Y, value.W, value.H))
    End Function
End Class

Public Enum RaffleEntryCostKind
    Rupiahs
    Item
End Enum

' A required game item is a separate expense, never a free Rupiah entry.
Public Class RaffleEntryCost
    Public Property Kind As RaffleEntryCostKind
    Public Property Rupiahs As Long
    Public Property ItemName As String = ""
    Public Property ItemCount As Long

    <JsonIgnore>
    Public ReadOnly Property Identity As String
        Get
            If Kind = RaffleEntryCostKind.Item Then Return "item:" & RaffleBettingRules.NormalizeWords(ItemName) & ":" & ItemCount.ToString(CultureInfo.InvariantCulture)
            Return "rupiahs:" & Rupiahs.ToString(CultureInfo.InvariantCulture)
        End Get
    End Property
End Class

Public Class RaffleBettingSettings
    Public Property Raffle As New RaffleBettingProfile()
    Public Property RegularBet As New RaffleBettingProfile()
End Class

Public NotInheritable Class RaffleBettingRules
    Private Shared ReadOnly CostPattern As New Regex(
        "^(?:(?:(?:entry|ticket|bet|stake|raffle)(?:\s+(?:cost|price|fee|amount))?|cost|price|fee|amount)\s*[:=]?\s*)?(?:(?<prefix>rp|rupiahs?)\s*)?(?<amount>[0-9]+|[1-9][0-9]{0,2}(?:,[0-9]{3})+|[1-9][0-9]{0,2}(?:\.[0-9]{3})+)(?:\s*(?<suffix>rp|rupiahs?)\.?)?$",
        RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
    Private Shared ReadOnly FreePattern As New Regex(
        "^(?:(?:(?:entry|ticket|bet|stake|raffle)(?:\s+(?:cost|price|fee|amount))?|cost|price|fee|amount)\s*[:=]?\s*)?(?:free|gratis|libre|walang\s+bayad)\.?$",
        RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
    ' Recognize the complete instruction header, never its number range as a fee.
    Private Shared ReadOnly LuckyNumberEntryPattern As New Regex(
        "^pick\s+a\s+number\s+1\s*[-\u2013]\s*(?<count>[1-9][0-9]{0,2})(?:\s+to\s+enter)?\.\s*(?<entry>entry\s*:\s*.+)$",
        RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
    Private Shared ReadOnly ItemCostPattern As New Regex(
        "^(?<name>\p{L}[\p{L}\p{N} '\-]{0,79}?)\s+[x\u00d7]\s*(?<count>[1-9][0-9]*)\.?$",
        RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
    Private Shared ReadOnly EntryLabelPattern As New Regex("\bentry\b", RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
    Private Shared ReadOnly PrizeAnnouncementPattern As New Regex(
        "\.\s*prizes\s+are\s+revealed\s+when\s+the\s+timer\s+ends\.$",
        RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))

    Private Sub New()
    End Sub

    Public Shared Sub ApplySimpleDefaults(profile As RaffleBettingProfile, kind As RaffleBettingKind, Optional width As Integer = 0, Optional height As Integer = 0)
        If profile Is Nothing Then Throw New ArgumentNullException(NameOf(profile))
        profile.Enabled = False
        profile.AutomaticLayoutEnabled = True
        profile.TriggerWords = If(kind = RaffleBettingKind.Raffle, "raffle", "place bet")
        profile.SubmitWords = If(kind = RaffleBettingKind.Raffle, "enter" & vbLf & "enter raffle", "place bet")
        profile.SessionLimit = Long.MaxValue
        profile.ConfirmationColorDelta = 35
        profile.AllowItemEntries = kind = RaffleBettingKind.Raffle
        profile.AllowedEntryItem = If(profile.AllowItemEntries, "Vantu", "")
        profile.MaximumItemEntryCount = If(profile.AllowItemEntries, 1L, 0L)
        profile.ItemSessionLimit = If(profile.AllowItemEntries, Long.MaxValue, 0L)
        If width > 0 AndAlso height > 0 AndAlso Not profile.UseCalibratedAreas Then
            profile.ReferenceWidth = width
            profile.ReferenceHeight = height
            profile.PanelRegion = New RectRegion(0, 0, width, height)
        End If
    End Sub

    Public Shared Function ValidateProfile(profile As RaffleBettingProfile) As String
        If profile Is Nothing Then Return "Configure this raffle or betting profile first."
        If profile.AutomaticLayoutEnabled Then
            If profile.SelectedNumber < 1 OrElse profile.SelectedNumber > 100 Then Return "Choose a number from 1 to 100; entries are skipped when that number is absent."
        Else
            If profile.Rows < 1 OrElse profile.Rows > 10 OrElse profile.Columns < 1 OrElse profile.Columns > 10 Then Return "Grid rows and columns must each be between 1 and 10."
            If profile.SelectedNumber < 1 OrElse profile.SelectedNumber > profile.Rows * profile.Columns Then Return "Choose a number within the calibrated grid."
        End If
        If profile.MaximumEntryCost < 0 OrElse profile.SessionLimit < 0 Then Return "Limits cannot be negative; zero permits free entries only."
        If profile.MaximumItemEntryCount < 0 OrElse profile.ItemSessionLimit < 0 Then Return "Item quantity limits cannot be negative."
        If profile.AllowItemEntries AndAlso (Not IsItemName(profile.AllowedEntryItem) OrElse profile.MaximumItemEntryCount <= 0 OrElse profile.ItemSessionLimit <= 0) Then Return "Item entries require an exact item name and positive per-entry and total item quantity limits."
        If Not HasWords(profile.TriggerWords) Then Return "Add at least one panel trigger word or phrase."
        If Not HasWords(profile.SubmitWords) Then Return "Add the exact Enter or Place Bet button text."
        If profile.ConfirmationColorDelta < 10 OrElse profile.ConfirmationColorDelta > 255 Then Return "The confirmation color threshold must be between 10 and 255."
        If profile.ReferenceWidth <= 0 OrElse profile.ReferenceHeight <= 0 Then Return "Calibrate the game window before enabling automatic entries."
        Dim client As New RectRegion(0, 0, profile.ReferenceWidth, profile.ReferenceHeight)
        If Not ContainsRegion(client, profile.PanelRegion, profile.ReferenceWidth, profile.ReferenceHeight) Then Return "The announcement panel must be inside the calibrated game window."
        If profile.AutomaticLayoutEnabled Then
            ' Automatic profiles retain one broad search area. The detector finds
            ' fresh controls inside it; legacy inner rectangles are not click limits.
            Return ""
        End If
        For Each pair In New KeyValuePair(Of String, RectRegion)() {
            New KeyValuePair(Of String, RectRegion)("number grid", profile.GridRegion),
            New KeyValuePair(Of String, RectRegion)("entry cost", profile.CostRegion),
            New KeyValuePair(Of String, RectRegion)("Enter or Place Bet button", profile.SubmitRegion)}
            If Not ContainsRegion(profile.PanelRegion, pair.Value, profile.ReferenceWidth, profile.ReferenceHeight) Then Return "The " & pair.Key & " rectangle must be inside the announcement panel."
        Next
        If profile.GridRegion.W < profile.Columns * 4 OrElse profile.GridRegion.H < profile.Rows * 4 Then Return "Grid cells are too small; calibrate the grid around the entire numbered area."
        If Intersects(profile.GridRegion, profile.SubmitRegion) OrElse Intersects(profile.CostRegion, profile.SubmitRegion) OrElse Intersects(profile.CostRegion, profile.GridRegion) Then Return "The number grid, cost and submit rectangles must not overlap."
        Return ""
    End Function

    Public Shared Function MatchesCalibratedAreas(profile As RaffleBettingProfile, layout As RaffleBettingDetectedLayout) As Boolean
        If profile Is Nothing OrElse layout Is Nothing Then Return False
        If Not profile.AutomaticLayoutEnabled Then Return Not profile.UseCalibratedAreas
        If ValidateProfile(profile).Length > 0 OrElse layout.Buttons Is Nothing OrElse layout.Buttons.Count = 0 Then Return False
        Dim search = If(profile.UseCalibratedAreas, profile.PanelRegion, New RectRegion(0, 0, profile.ReferenceWidth, profile.ReferenceHeight))
        If Not ContainsRegion(search, RegionForLayout(layout.PanelRegion), profile.ReferenceWidth, profile.ReferenceHeight) OrElse
           Not ContainsRegion(search, RegionForLayout(layout.CostRegion), profile.ReferenceWidth, profile.ReferenceHeight) OrElse
           Not ContainsRegion(search, RegionForLayout(layout.GridRegion), profile.ReferenceWidth, profile.ReferenceHeight) OrElse
           Not ContainsRegion(search, RegionForLayout(layout.SubmitRegion), profile.ReferenceWidth, profile.ReferenceHeight) Then Return False
        Return layout.Buttons.Values.All(Function(button) ContainsRegion(search, RegionForLayout(button), profile.ReferenceWidth, profile.ReferenceHeight))
    End Function

    Private Shared Function RegionForLayout(area As Rectangle) As RectRegion
        Return New RectRegion(area.X, area.Y, area.Width, area.Height)
    End Function

    Public Shared Function NormalizeWords(value As String) As String
        If String.IsNullOrWhiteSpace(value) Then Return ""
        Dim decomposed = value.Normalize(NormalizationForm.FormD)
        Dim output As New StringBuilder()
        Dim needsSpace As Boolean = False
        For Each ch In decomposed
            If CharUnicodeInfo.GetUnicodeCategory(ch) = UnicodeCategory.NonSpacingMark Then Continue For
            If Char.IsLetterOrDigit(ch) Then
                If needsSpace AndAlso output.Length > 0 Then output.Append(" "c)
                output.Append(Char.ToLowerInvariant(ch))
                needsSpace = False
            Else
                needsSpace = True
            End If
        Next
        Return output.ToString()
    End Function

    Public Shared Function MatchesTrigger(text As String, words As String) As Boolean
        Dim normalizedText = NormalizeWords(text)
        If normalizedText.Length = 0 OrElse String.IsNullOrWhiteSpace(words) Then Return False
        Dim padded = " " & normalizedText & " "
        For Each line In words.Split({vbCrLf, vbLf, vbCr}, StringSplitOptions.RemoveEmptyEntries)
            Dim phrase = NormalizeWords(line)
            If phrase.Length > 0 AndAlso padded.Contains(" " & phrase & " ", StringComparison.Ordinal) Then Return True
        Next
        Return False
    End Function

    Public Shared Function ParseCost(text As String) As Long?
        Dim cost = ParseEntryCost(text)
        If cost Is Nothing OrElse cost.Kind <> RaffleEntryCostKind.Rupiahs Then Return Nothing
        Return cost.Rupiahs
    End Function

    Public Shared Function ParseEntryCost(text As String) As RaffleEntryCost
        If String.IsNullOrWhiteSpace(text) OrElse text.Length > 320 Then Return Nothing
        Dim cleaned = Regex.Replace(text.Replace(ChrW(&HA0), " "c).Trim(), "\s+", " ", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
        If EntryLabelPattern.Matches(cleaned).Count > 1 Then Return Nothing
        Dim luckyNumberEntry = LuckyNumberEntryPattern.Match(cleaned)
        If luckyNumberEntry.Success Then
            Dim count As Integer
            If Not Integer.TryParse(luckyNumberEntry.Groups("count").Value, NumberStyles.None, CultureInfo.InvariantCulture, count) OrElse count < 2 OrElse count > 100 Then Return Nothing
            cleaned = luckyNumberEntry.Groups("entry").Value
        End If
        ' This exact game prose is separate from the entry. Other trailing material,
        ' including prize quantities and extra prices, is deliberately not a cost.
        Dim announcement = PrizeAnnouncementPattern.Match(cleaned)
        If announcement.Success Then
            If Not cleaned.StartsWith("Entry:", StringComparison.OrdinalIgnoreCase) Then Return Nothing
            cleaned = cleaned.Substring(0, announcement.Index + 1).TrimEnd()
        End If
        If FreePattern.IsMatch(cleaned) Then Return New RaffleEntryCost With {.Kind = RaffleEntryCostKind.Rupiahs}
        Dim match = CostPattern.Match(cleaned)
        If match.Success Then
            If match.Groups("prefix").Success AndAlso match.Groups("suffix").Success Then Return Nothing
            Dim digits = match.Groups("amount").Value.Replace(",", "").Replace(".", "")
            Dim cost As Long
            If Not Long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, cost) Then Return Nothing
            Return New RaffleEntryCost With {.Kind = RaffleEntryCostKind.Rupiahs, .Rupiahs = cost}
        End If
        ' Item prices must have an explicit Entry label and multiplication count.
        Dim entryMatch = Regex.Match(cleaned, "^entry\s*:\s*(?<item>.+)$", RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
        If Not entryMatch.Success Then Return Nothing
        Dim itemMatch = ItemCostPattern.Match(entryMatch.Groups("item").Value)
        If Not itemMatch.Success Then Return Nothing
        Dim name = Regex.Replace(itemMatch.Groups("name").Value.Trim(), "\s+", " ", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
        Dim quantity As Long
        If Not IsItemName(name) OrElse Not Long.TryParse(itemMatch.Groups("count").Value, NumberStyles.None, CultureInfo.InvariantCulture, quantity) Then Return Nothing
        Return New RaffleEntryCost With {.Kind = RaffleEntryCostKind.Item, .ItemName = name, .ItemCount = quantity}
    End Function

    Public Shared Function IsItemName(value As String) As Boolean
        If String.IsNullOrWhiteSpace(value) OrElse value.Length > 80 OrElse Not Regex.IsMatch(value.Trim(), "^\p{L}[\p{L}\p{N} '\-]*$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)) Then Return False
        Dim normalized = NormalizeWords(value)
        If normalized.Length = 0 Then Return False
        If Regex.IsMatch(normalized, "(?:^| )x\s*[0-9]+(?: |$)", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)) Then Return False
        Return Not Regex.IsMatch(normalized, "(?:^| )(?:rp|rupiah|rupiahs|free|gratis|libre|entry|prize|prizes|usd|eur|dollars?|pesos?)(?: |$)", RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)) AndAlso normalized <> "walang bayad"
    End Function

    Public Shared Function IsSelectedNumber(text As String, number As Integer) As Boolean
        If number < 1 OrElse String.IsNullOrWhiteSpace(text) OrElse text.Length > 20 Then Return False
        Dim cleaned = text.Trim()
        If cleaned.StartsWith("#", StringComparison.Ordinal) Then cleaned = cleaned.Substring(1).TrimStart()
        If cleaned.Any(Function(ch) Not Char.IsAsciiDigit(ch)) Then Return False
        Dim parsed As Integer
        Return Integer.TryParse(cleaned, NumberStyles.None, CultureInfo.InvariantCulture, parsed) AndAlso parsed = number
    End Function

    Public Shared Function IsSameLayout(profile As RaffleBettingProfile, width As Integer, height As Integer) As Boolean
        Return profile IsNot Nothing AndAlso width > 0 AndAlso height > 0 AndAlso profile.ReferenceWidth = width AndAlso profile.ReferenceHeight = height
    End Function

    ' Call only on an owned runtime clone before reading a new frame. Click
    ' transactions keep using IsSameLayout so a mid-transaction resize cancels.
    Public Shared Function TryBindAutomaticFrame(profile As RaffleBettingProfile, width As Integer, height As Integer) As Boolean
        If profile Is Nothing Then Return False
        If Not profile.AutomaticLayoutEnabled Then Return IsSameLayout(profile, width, height)
        If width <= 0 OrElse height <= 0 OrElse ValidateProfile(profile).Length > 0 Then Return False

        Dim nextPanel As RectRegion
        If profile.UseCalibratedAreas Then
            Dim previous = profile.PanelRegion
            ' Long integer edge mapping avoids overflow and preserves every
            ' originally selected pixel without rounding the area out of bounds.
            Dim left = CLng(previous.X) * width \ profile.ReferenceWidth
            Dim top = CLng(previous.Y) * height \ profile.ReferenceHeight
            Dim rightNumerator = (CLng(previous.X) + previous.W) * width
            Dim bottomNumerator = (CLng(previous.Y) + previous.H) * height
            Dim right = rightNumerator \ profile.ReferenceWidth
            Dim bottom = bottomNumerator \ profile.ReferenceHeight
            If rightNumerator Mod profile.ReferenceWidth <> 0 Then right += 1
            If bottomNumerator Mod profile.ReferenceHeight <> 0 Then bottom += 1
            nextPanel = New RectRegion(CInt(left), CInt(top), CInt(right - left), CInt(bottom - top))
        Else
            nextPanel = New RectRegion(0, 0, width, height)
        End If
        If Not ContainsRegion(New RectRegion(0, 0, width, height), nextPanel, width, height) Then Return False

        profile.PanelRegion = nextPanel
        profile.ReferenceWidth = width
        profile.ReferenceHeight = height
        Return True
    End Function

    Public Shared Function ContainsRegion(parent As RectRegion, child As RectRegion, width As Integer, height As Integer) As Boolean
        If Not IsValidRegion(parent, width, height) OrElse Not IsValidRegion(child, width, height) Then Return False
        Return child.X >= parent.X AndAlso child.Y >= parent.Y AndAlso CLng(child.X) + child.W <= CLng(parent.X) + parent.W AndAlso CLng(child.Y) + child.H <= CLng(parent.Y) + parent.H
    End Function

    Public Shared Function CellBounds(profile As RaffleBettingProfile, number As Integer) As Rectangle
        If profile Is Nothing OrElse profile.Rows < 1 OrElse profile.Rows > 10 OrElse profile.Columns < 1 OrElse profile.Columns > 10 OrElse number < 1 OrElse number > profile.Rows * profile.Columns Then Return Rectangle.Empty
        Dim grid = profile.GridRegion
        If Not IsValidRegion(grid, profile.ReferenceWidth, profile.ReferenceHeight) OrElse grid.W < profile.Columns OrElse grid.H < profile.Rows Then Return Rectangle.Empty
        Dim column = (number - 1) Mod profile.Columns
        Dim row = (number - 1) \ profile.Columns
        Dim left = grid.X + CInt(CLng(grid.W) * column \ profile.Columns)
        Dim right = grid.X + CInt(CLng(grid.W) * (column + 1) \ profile.Columns)
        Dim top = grid.Y + CInt(CLng(grid.H) * row \ profile.Rows)
        Dim bottom = grid.Y + CInt(CLng(grid.H) * (row + 1) \ profile.Rows)
        Return Rectangle.FromLTRB(left, top, right, bottom)
    End Function

    Private Shared Function HasWords(value As String) As Boolean
        Return Not String.IsNullOrWhiteSpace(value) AndAlso value.Split({vbCrLf, vbLf, vbCr}, StringSplitOptions.RemoveEmptyEntries).Any(Function(line) NormalizeWords(line).Length > 0)
    End Function

    Private Shared Function IsValidRegion(value As RectRegion, width As Integer, height As Integer) As Boolean
        Return value IsNot Nothing AndAlso width > 0 AndAlso height > 0 AndAlso value.X >= 0 AndAlso value.Y >= 0 AndAlso value.W > 0 AndAlso value.H > 0 AndAlso CLng(value.X) + value.W <= width AndAlso CLng(value.Y) + value.H <= height
    End Function

    Private Shared Function Intersects(a As RectRegion, b As RectRegion) As Boolean
        Return CLng(a.X) < CLng(b.X) + b.W AndAlso CLng(b.X) < CLng(a.X) + a.W AndAlso CLng(a.Y) < CLng(b.Y) + b.H AndAlso CLng(b.Y) < CLng(a.Y) + a.H
    End Function
End Class

' Reserved costs count even when confirmation is missing: the game may have accepted input.
Public Class RaffleBettingLedger
    Private ReadOnly _sync As New Object()
    <JsonRequired>
    Public Property Spent As Long
    <JsonRequired>
    Public Property Entries As Integer
    ' Missing in older ledgers: their existing Rupiah balance remains authoritative.
    Public Property ItemSpent As New Dictionary(Of String, Long)(StringComparer.Ordinal)

    Public Function TryReserve(cost As Long, maximumEntry As Long, sessionLimit As Long) As Boolean
        SyncLock _sync
            If cost < 0 OrElse maximumEntry < 0 OrElse sessionLimit < 0 OrElse Not ValidTotals() OrElse Entries = Integer.MaxValue OrElse cost > maximumEntry Then Return False
            If cost > Long.MaxValue - Spent Then Return False
            If cost > 0 AndAlso (Spent > sessionLimit OrElse cost > sessionLimit - Spent) Then Return False
            Spent += cost
            Entries += 1
            Return True
        End SyncLock
    End Function

    Public Function TryReserveEntry(cost As RaffleEntryCost, profile As RaffleBettingProfile) As Boolean
        If cost Is Nothing OrElse profile Is Nothing Then Return False
        SyncLock _sync
            If cost.Kind = RaffleEntryCostKind.Rupiahs Then
                If cost.ItemCount <> 0 OrElse Not String.IsNullOrEmpty(cost.ItemName) Then Return False
                Return TryReserve(cost.Rupiahs, profile.MaximumEntryCost, profile.SessionLimit)
            End If
            If cost.Kind <> RaffleEntryCostKind.Item OrElse cost.Rupiahs <> 0 OrElse cost.ItemCount <= 0 OrElse Not RaffleBettingRules.IsItemName(cost.ItemName) OrElse Not profile.AllowItemEntries Then Return False
            If Not RaffleBettingRules.IsItemName(profile.AllowedEntryItem) OrElse RaffleBettingRules.NormalizeWords(cost.ItemName) <> RaffleBettingRules.NormalizeWords(profile.AllowedEntryItem) Then Return False
            If Not ValidTotals() OrElse Entries = Integer.MaxValue OrElse profile.MaximumItemEntryCount <= 0 OrElse profile.ItemSessionLimit <= 0 OrElse cost.ItemCount > profile.MaximumItemEntryCount Then Return False
            Dim key = RaffleBettingRules.NormalizeWords(cost.ItemName)
            Dim spent As Long
            ItemSpent.TryGetValue(key, spent)
            If cost.ItemCount > Long.MaxValue - spent OrElse spent > profile.ItemSessionLimit OrElse cost.ItemCount > profile.ItemSessionLimit - spent Then Return False
            ItemSpent(key) = spent + cost.ItemCount
            Entries += 1
            Return True
        End SyncLock
    End Function

    Public Function Clone() As RaffleBettingLedger
        SyncLock _sync
            Return New RaffleBettingLedger With {
                .Spent = Spent, .Entries = Entries,
                .ItemSpent = If(ItemSpent Is Nothing, Nothing, New Dictionary(Of String, Long)(ItemSpent, StringComparer.Ordinal))}
        End SyncLock
    End Function

    Private Function ValidTotals() As Boolean
        If Spent < 0 OrElse Entries < 0 OrElse ItemSpent Is Nothing Then Return False
        For Each item In ItemSpent
            If item.Value < 0 OrElse Not RaffleBettingRules.IsItemName(item.Key) OrElse item.Key <> RaffleBettingRules.NormalizeWords(item.Key) Then Return False
        Next
        Return True
    End Function

    Public Sub Reset()
        SyncLock _sync
            Spent = 0
            Entries = 0
            ItemSpent = New Dictionary(Of String, Long)(StringComparer.Ordinal)
        End SyncLock
    End Sub
End Class

' An uncertain capture never proves that the previous event disappeared.
Public Class RaffleBettingGate
    Private _latched As Boolean
    Private _canLatch As Boolean
    Private _clearSince As DateTimeOffset?
    Private _lastObservation As DateTimeOffset?
    Public Shared ReadOnly ClearPeriod As TimeSpan = TimeSpan.FromSeconds(5)
    Public Shared ReadOnly MaximumObservationGap As TimeSpan = TimeSpan.FromSeconds(3)

    Public Sub New(Optional initiallyLatched As Boolean = False)
        _latched = initiallyLatched
    End Sub

    Public ReadOnly Property IsLatched As Boolean
        Get
            Return _latched
        End Get
    End Property

    Public Function Observe(panelPresent As Boolean, observationSucceeded As Boolean, now As DateTimeOffset) As Boolean
        If _lastObservation.HasValue AndAlso (now < _lastObservation.Value OrElse now - _lastObservation.Value > MaximumObservationGap) Then _clearSince = Nothing
        _lastObservation = now
        If Not observationSucceeded Then
            _clearSince = Nothing
            _canLatch = False
            Return False
        End If
        If panelPresent Then
            _clearSince = Nothing
        ElseIf _latched Then
            If Not _clearSince.HasValue Then _clearSince = now
            If now - _clearSince.Value >= ClearPeriod Then
                _latched = False
                _clearSince = Nothing
            End If
        End If
        _canLatch = panelPresent AndAlso Not _latched
        Return _canLatch
    End Function

    Public Function TryLatch() As Boolean
        If _latched OrElse Not _canLatch Then Return False
        _latched = True
        _canLatch = False
        _clearSince = Nothing
        Return True
    End Function
End Class

Public NotInheritable Class RaffleBettingColorSignature
    Friend Sub New(width As Integer, height As Integer, colors As Color())
        Me.Width = width
        Me.Height = height
        Me.Colors = colors
    End Sub
    Public ReadOnly Property Width As Integer
    Public ReadOnly Property Height As Integer
    Friend ReadOnly Property Colors As Color()
End Class

Public NotInheritable Class RaffleBettingImages
    Private Sub New()
    End Sub

    Public Shared Function BuildOverlayPreview(frame As Bitmap, profile As RaffleBettingProfile, Optional layout As RaffleBettingDetectedLayout = Nothing) As Bitmap
        If frame Is Nothing OrElse profile Is Nothing Then Return Nothing
        Dim boundProfile = profile.Clone()
        If Not RaffleBettingRules.TryBindAutomaticFrame(boundProfile, frame.Width, frame.Height) Then Return New Bitmap(frame)
        Dim client As New Rectangle(0, 0, frame.Width, frame.Height)
        Dim clientRegion As New RectRegion(0, 0, frame.Width, frame.Height)
        Dim search = If(boundProfile.UseCalibratedAreas, boundProfile.PanelRegion, clientRegion)
        If Not RaffleBettingRules.ContainsRegion(clientRegion, search, frame.Width, frame.Height) Then Return New Bitmap(frame)

        ' Even a full-window preview only draws a complete current detection.
        ' Stale or clipped detected coordinates must not be shown as usable boxes.
        Dim currentLayout = layout
        If currentLayout IsNot Nothing Then
            Dim limits = boundProfile.Clone()
            limits.AutomaticLayoutEnabled = True
            limits.UseCalibratedAreas = True
            limits.PanelRegion = New RectRegion(search.X, search.Y, search.W, search.H)
            If Not RaffleBettingRules.MatchesCalibratedAreas(limits, currentLayout) Then currentLayout = Nothing
        End If
        Dim searchBounds As New Rectangle(search.X, search.Y, search.W, search.H)
        Dim crop = If(Not boundProfile.UseCalibratedAreas AndAlso currentLayout IsNot Nothing, currentLayout.PanelRegion, searchBounds)
        Dim image = frame.Clone(crop, PixelFormat.Format24bppRgb)
        Using drawing = Graphics.FromImage(image)
            If boundProfile.UseCalibratedAreas OrElse currentLayout Is Nothing Then DrawPreviewArea(drawing, searchBounds, crop.Location, Color.Gold, "SEARCH AREA")
            If currentLayout IsNot Nothing Then
                DrawPreviewArea(drawing, currentLayout.PanelRegion, crop.Location, Color.Orange, "DETECTED PANEL")
                DrawPreviewArea(drawing, currentLayout.GridRegion, crop.Location, Color.Lime, "NUMBERS")
                DrawPreviewArea(drawing, currentLayout.SubmitRegion, crop.Location, Color.Cyan, "SUBMIT")
                For Each pair In currentLayout.Buttons
                    DrawPreviewArea(drawing, pair.Value, crop.Location, If(pair.Key = boundProfile.SelectedNumber, Color.Gold, Color.Lime), pair.Key.ToString())
                Next
            End If
        End Using
        Return image
    End Function

    Private Shared Sub DrawPreviewArea(drawing As Graphics, area As Rectangle, origin As System.Drawing.Point, color As Color, label As String)
        If area.Width <= 0 OrElse area.Height <= 0 Then Return
        area.Offset(-origin.X, -origin.Y)
        Using pen As New Pen(color, 2), font As New Font("Segoe UI", 9, FontStyle.Bold), badge As New SolidBrush(Color.FromArgb(215, Color.Black))
            drawing.DrawRectangle(pen, area)
            Dim size = drawing.MeasureString(label, font)
            drawing.FillRectangle(badge, area.X + 2, area.Y + 2, size.Width + 4, size.Height)
            drawing.DrawString(label, font, Brushes.White, area.X + 3, area.Y + 2)
        End Using
    End Sub

    Public Shared Function CropExact(frame As Bitmap, profile As RaffleBettingProfile, region As RectRegion) As Bitmap
        If frame Is Nothing OrElse Not RaffleBettingRules.IsSameLayout(profile, frame.Width, frame.Height) OrElse Not RaffleBettingRules.ContainsRegion(New RectRegion(0, 0, frame.Width, frame.Height), region, frame.Width, frame.Height) Then Return Nothing
        Return frame.Clone(New Rectangle(region.X, region.Y, region.W, region.H), PixelFormat.Format24bppRgb)
    End Function

    Public Shared Function SampleCellColor(frame As Bitmap, area As Rectangle) As RaffleBettingColorSignature
        If frame Is Nothing OrElse area.Width < 4 OrElse area.Height < 4 OrElse area.X < 0 OrElse area.Y < 0 OrElse CLng(area.X) + area.Width > frame.Width OrElse CLng(area.Y) + area.Height > frame.Height Then Return Nothing
        Dim padX = Math.Max(1, area.Width \ 12)
        Dim padY = Math.Max(1, area.Height \ 12)
        Dim inside = Rectangle.Inflate(area, -padX, -padY)
        Dim columns = Math.Min(40, inside.Width)
        Dim rows = Math.Min(40, inside.Height)
        Dim colors(columns * rows - 1) As Color
        For y = 0 To rows - 1
            For x = 0 To columns - 1
                Dim px = inside.X + CInt(Math.Floor((x + 0.5R) * inside.Width / columns))
                Dim py = inside.Y + CInt(Math.Floor((y + 0.5R) * inside.Height / rows))
                colors(y * columns + x) = frame.GetPixel(px, py)
            Next
        Next
        Return New RaffleBettingColorSignature(area.Width, area.Height, colors)
    End Function

    Public Shared Function ColorChanged(frame As Bitmap, area As Rectangle, baseline As RaffleBettingColorSignature, Optional threshold As Integer = 35) As Boolean
        Return HasColorChange(baseline, SampleCellColor(frame, area), threshold)
    End Function

    Public Shared Function HasColorChange(before As RaffleBettingColorSignature, after As RaffleBettingColorSignature, Optional threshold As Integer = 35) As Boolean
        If threshold < 1 OrElse threshold > 255 OrElse Not Comparable(before, after) Then Return False
        Dim changed As Integer = 0
        For i = 0 To before.Colors.Length - 1
            Dim a = before.Colors(i)
            Dim b = after.Colors(i)
            Dim channelDelta = Math.Max(Math.Abs(CInt(a.R) - b.R), Math.Max(Math.Abs(CInt(a.G) - b.G), Math.Abs(CInt(a.B) - b.B)))
            Dim chromaDelta = Math.Max(Math.Abs((CInt(a.R) - a.G) - (CInt(b.R) - b.G)), Math.Max(Math.Abs((CInt(a.G) - a.B) - (CInt(b.G) - b.B)), Math.Abs((CInt(a.R) - a.B) - (CInt(b.R) - b.B))))
            If channelDelta >= threshold AndAlso chromaDelta >= threshold Then changed += 1
        Next
        ' A number can change color; a uniform repaint or brightness-only hover is not proof.
        Return changed >= Math.Max(3, CInt(Math.Ceiling(before.Colors.Length * 0.03R))) AndAlso changed <= before.Colors.Length * 0.65R
    End Function

    Public Shared Function SimilarColors(first As RaffleBettingColorSignature, second As RaffleBettingColorSignature, Optional tolerance As Integer = 12) As Boolean
        If tolerance < 0 OrElse tolerance > 255 OrElse Not Comparable(first, second) Then Return False
        Dim different As Integer = 0
        For i = 0 To first.Colors.Length - 1
            Dim a = first.Colors(i)
            Dim b = second.Colors(i)
            If Math.Abs(CInt(a.R) - b.R) > tolerance OrElse Math.Abs(CInt(a.G) - b.G) > tolerance OrElse Math.Abs(CInt(a.B) - b.B) > tolerance Then different += 1
        Next
        Return different <= first.Colors.Length * 0.01R
    End Function

    Private Shared Function Comparable(first As RaffleBettingColorSignature, second As RaffleBettingColorSignature) As Boolean
        Return first IsNot Nothing AndAlso second IsNot Nothing AndAlso first.Width = second.Width AndAlso first.Height = second.Height AndAlso first.Colors.Length > 0 AndAlso first.Colors.Length = second.Colors.Length
    End Function
End Class
