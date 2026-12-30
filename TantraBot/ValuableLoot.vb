Imports System.Globalization
Imports System.Text
Imports System.Text.RegularExpressions

' The workspace publishes a fresh settings object after each edit. Readers never mutate it.
Friend NotInheritable Class LootOptions
    Public Property Track As Boolean = True
    Public Property VerifyInventory As Boolean = True
    Public Property ShowAlerts As Boolean = True
    Public Property MinimumUpgrade As Integer = 4
    Public Property CheckTooltips As Boolean = True
    Public Property DropSecondBagGear As Boolean
    Public Property Items As New List(Of LootItem)

    Friend ReadOnly Property DropEnabled As Boolean
        Get
            Return DropSecondBagGear AndAlso Track AndAlso VerifyInventory AndAlso CheckTooltips
        End Get
    End Property

    Friend Function Validate() As String
        If Items Is Nothing Then Return "The item list is missing."
        If MinimumUpgrade < 0 OrElse MinimumUpgrade > 15 Then Return "Choose Off or an upgrade from +1 to +15."
        Dim keys As New HashSet(Of String)
        For Each item In Items
            If item Is Nothing OrElse item.Name Is Nothing OrElse item.Name.Trim().Length = 0 OrElse
                item.Name.Length > 100 OrElse Not item.Name.Any(AddressOf Char.IsLetterOrDigit) OrElse item.Name.Any(AddressOf Char.IsControl) Then
                Return "Enter an item name of up to 100 characters."
            End If
            If Not keys.Add(LootMessages.Canonical(item.Name)) Then Return "This item is already on the watchlist."
            If item.Icon IsNot Nothing AndAlso Not item.Icon.Valid() Then Return "Invalid item image. Mark this item again."
        Next
        Return Nothing
    End Function

    Friend Function EnabledItems() As LootItem()
        Return If(Track, Items.Where(Function(item) item.Enabled).ToArray(), Array.Empty(Of LootItem)())
    End Function
End Class

Friend NotInheritable Class LootItem
    Public Property Name As String = ""
    Public Property Enabled As Boolean = True
    Public Property Sound As Boolean
    Public Property Icon As LootIcon

    Friend Function Copy() As LootItem
        Return DirectCast(MemberwiseClone(), LootItem)
    End Function
End Class

Friend NotInheritable Class LootEntry
    Public Property Id As Guid = Guid.NewGuid()
    Public Property Acquired As DateTimeOffset = DateTimeOffset.Now
    Public Property Slot As Long
    Public Property Character As String
    Public Property Item As String
    Public Property Quantity As Integer
    Public Property FromInventory As Boolean
    <System.Text.Json.Serialization.JsonIgnore(Condition:=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)>
    Public Property Dropped As Boolean
    Public Property Verified As Integer

    Friend ReadOnly Property Upgrade As Integer
        Get
            Return LootMessages.Level(Item)
        End Get
    End Property

    Friend ReadOnly Property Evidence As String
        Get
            If Dropped Then Return "Dropped"
            If FromInventory Then Return "Inventory"
            If Verified = 0 Then Return "Detected"
            Return If(Verified = Quantity, "Verified", $"Verified {Verified}/{Quantity}")
        End Get
    End Property

    Friend Function Snapshot() As LootEntry
        Return DirectCast(MemberwiseClone(), LootEntry)
    End Function
End Class

' Unlike a text-trigger action, each new line is a separate event. Keep the order
' of unrelated rewards as well, since those lines help align scrolling messages.
Friend NotInheritable Class LootMessages
    Private Shared ReadOnly Prefix As New Regex("^adquiri[óo06]\s+(.+)$", RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)
    Private Shared ReadOnly Units As New Regex("^(?:(\d{1,6})\s*[x×]\s+(.+)|(.+?)\s+(?:[x×]\s*(\d{1,6})|\((\d{1,6})\)))$", RegexOptions.IgnoreCase)
    Private Shared ReadOnly UpgradeSuffix As New Regex("^([\p{L}\p{N}][\p{L}\p{N} '.’_-]{0,94})\+([1-9]|1[0-5])$")
    Private _previous As String()
    Private _incomplete As Boolean

    Private Shared Function Clean(text As String) As String
        Dim words = Regex.Replace(If(text, ""), "\s+", " ").Trim().TrimEnd("."c, "!"c).Trim()
        Return Regex.Replace(words, "\s*[+＋]\s*(?=\d)", "+")
    End Function

    Friend Shared Function Canonical(text As String) As String
        Return Regex.Replace(Clean(text).Normalize(NormalizationForm.FormD), "\p{M}", "").ToLowerInvariant()
    End Function

    Friend Shared Function Level(name As String) As Integer
        Dim hit = UpgradeSuffix.Match(Clean(name))
        Return If(hit.Success, Integer.Parse(hit.Groups(2).Value), 0)
    End Function

    Friend Shared Function Resolve(name As String, watch As Dictionary(Of String, LootItem), minimum As Integer) As LootItem
        Dim label = Clean(name)
        Dim exact = watch.GetValueOrDefault(Canonical(label))
        Dim upgrade = UpgradeSuffix.Match(label)
        If Not upgrade.Success OrElse minimum = 0 Then Return If(exact IsNot Nothing AndAlso exact.Enabled, exact, Nothing)
        Dim number = Integer.Parse(upgrade.Groups(2).Value)
        If number < minimum Then Return Nothing
        Dim plain = upgrade.Groups(1).Value
        If Not plain.Any(AddressOf Char.IsLetter) OrElse Regex.IsMatch(Canonical(plain), "^(oro|exp|experiencia|pp|nivel)$") Then Return Nothing
        Dim original = watch.GetValueOrDefault(Canonical(plain))
        Dim settings = If(exact, original)
        If settings IsNot Nothing AndAlso Not settings.Enabled Then Return Nothing
        Return New LootItem With {.Name = If(original?.Name, plain) & "+" & number.ToString(), .Sound = If(settings?.Sound, False)}
    End Function

    Friend Shared Function Parse(line As String, watch As Dictionary(Of String, LootItem), Optional minimum As Integer = 0) As (Item As LootItem, Quantity As Integer)
        Dim hit = Prefix.Match(Clean(line))
        If Not hit.Success Then Return Nothing
        Dim name = hit.Groups(1).Value
        If watch.ContainsKey(Canonical(name)) Then
            Dim exact = Resolve(name, watch, minimum)
            Return If(exact Is Nothing, Nothing, (exact, 1))
        End If
        Dim stack = Units.Match(name)
        Dim qty = 1
        If stack.Success Then
            If Not Integer.TryParse(stack.Groups(1).Value & stack.Groups(4).Value & stack.Groups(5).Value, qty) OrElse qty < 1 Then Return Nothing
            name = (stack.Groups(2).Value & stack.Groups(3).Value).Trim()
        End If
        Dim item = Resolve(name, watch, minimum)
        If item Is Nothing Then Return Nothing
        Return (item, qty)
    End Function

    Friend Sub Reset()
        _previous = Nothing
        _incomplete = False
    End Sub

    Friend Function Added(text As String) As IEnumerable(Of String)
        If text Is Nothing Then Return Array.Empty(Of String)()
        Dim raw = text.Split(ChrW(10)).Where(Function(line) Not String.IsNullOrWhiteSpace(line)).ToArray()
        Dim lines = raw.Select(Function(line) Regex.Replace(Canonical(line), "^adquiri[o06] ", "adquirio ")).ToArray()
        ' An occasional incomplete OCR read must not replay the missing lines on recovery.
        Dim old = _previous
        If old IsNot Nothing AndAlso lines.Length < old.Length AndAlso Not _incomplete AndAlso
            lines.All(Function(line) old.Contains(line)) AndAlso
            (lines.Length = 0 OrElse Not old.Skip(old.Length - lines.Length).SequenceEqual(lines)) Then
            _incomplete = True
            Return Array.Empty(Of String)()
        End If
        _incomplete = False
        _previous = lines
        If old Is Nothing OrElse old.SequenceEqual(lines) Then Return Array.Empty(Of String)()
        For n = Math.Min(old.Length, lines.Length) To 1 Step -1
            If old.Skip(old.Length - n).SequenceEqual(lines.Take(n)) Then Return raw.Skip(n)
        Next
        ' If another reward is misread there may be no exact overlap. Subtract
        ' visible occurrences individually instead of replaying the entire box.
        Dim remaining = old.ToList()
        Dim fresh As New List(Of String)
        For i = 0 To lines.Length - 1
            If Not remaining.Remove(lines(i)) Then fresh.Add(raw(i))
        Next
        Return fresh
    End Function
End Class

' One instance per confirmed character and watchlist revision. Time for pairing
' two independent observations is monotonic, even if the local clock changes.
Friend NotInheritable Class LootTracker
    Private Const PairMs As Long = 30000
    Private ReadOnly _minimum As Integer
    Private ReadOnly _slot As Long
    Private ReadOnly _character As String
    Private ReadOnly _messages As New LootMessages()
    Private ReadOnly _watch As Dictionary(Of String, LootItem)
    Private ReadOnly _save As Action(Of LootEntry, Boolean, Boolean)
    Private ReadOnly _pending As New List(Of Pending)
    Private ReadOnly _stock As New Dictionary(Of String, Stock)
    Private _bags As Integer

    Private Class Pending
        Friend Entry As LootEntry
        Friend Time As Long
        Friend Remaining As Integer
    End Class

    Private Class Stock
        Friend Previous As Integer?
        Friend Baseline As Integer
    End Class

    Friend Sub New(slot As Long, character As String, items As LootItem(), save As Action(Of LootEntry, Boolean, Boolean), Optional minimum As Integer = 0)
        _slot = slot
        _character = character
        _save = save
        _minimum = minimum
        _watch = items.ToDictionary(Function(item) LootMessages.Canonical(item.Name))
    End Sub

    Friend Sub ObserveMessages(text As String, now As Long)
        For Each line In _messages.Added(text)
            Dim hit = LootMessages.Parse(line, _watch, _minimum)
            If hit.Item IsNot Nothing Then Register(hit.Item, hit.Quantity, False, now)
        Next
    End Sub

    Friend Function ObserveTitle(title As String, now As Long) As Boolean
        If _minimum < 1 OrElse LootMessages.Level(title) < _minimum Then Return False
        Dim item = LootMessages.Resolve(title, _watch, _minimum)
        If item Is Nothing Then Return False
        Register(item, 1, True, now)
        Return True
    End Function

    Friend Sub ObserveBags(sample As LootBagReading, now As Long)
        If sample Is Nothing OrElse sample.Bags <> _bags Then
            ' Never count a newly exposed page, a reopened bag, or starting stock as a pickup.
            _stock.Clear()
            _bags = If(sample Is Nothing, 0, sample.Bags)
        End If
        If sample Is Nothing Then Return
        For Each pair In _watch
            If Not pair.Value.Enabled OrElse pair.Value.Icon Is Nothing OrElse LootMessages.Level(pair.Value.Name) > 0 Then Continue For
            If sample.AwaitingTitle.Contains(pair.Key) Then Continue For
            Dim count As Integer
            If Not sample.Counts.TryGetValue(pair.Key, count) Then
                _stock.Remove(pair.Key)
                Continue For
            End If
            Dim state As Stock = Nothing
            If Not _stock.TryGetValue(pair.Key, state) Then
                state = New Stock With {.Baseline = count}
                _stock.Add(pair.Key, state)
            End If
            If state.Previous.HasValue Then
                Dim confirmed = Math.Min(count, state.Previous.Value)
                If confirmed > state.Baseline Then
                    Register(pair.Value, confirmed - state.Baseline, True, now)
                    state.Baseline = confirmed
                ElseIf count = state.Previous.Value AndAlso count < state.Baseline Then
                    state.Baseline = count
                End If
            End If
            state.Previous = count
        Next
    End Sub

    Private Sub Register(item As LootItem, qty As Integer, inventory As Boolean, now As Long)
        ' New upgrades may be found during the first pass over all nine bags.
        _pending.RemoveAll(Function(p) now - p.Time > If(p.Entry.Upgrade > 0, 240000L, PairMs) OrElse p.Remaining = 0)
        For Each p In _pending
            If LootMessages.Canonical(p.Entry.Item) <> LootMessages.Canonical(item.Name) OrElse inventory = p.Entry.FromInventory Then Continue For
            Dim take = Math.Min(qty, p.Remaining)
            p.Remaining -= take
            qty -= take
            If inventory Then
                p.Entry.Verified += take
            ElseIf p.Remaining = 0 Then
                p.Entry.FromInventory = False
                p.Entry.Verified = p.Entry.Quantity
            End If
            _save(p.Entry.Snapshot(), False, False)
            If qty = 0 Then Return
        Next
        Dim entry As New LootEntry With {.Slot = _slot, .Character = _character, .Item = item.Name,
            .Quantity = qty, .FromInventory = inventory}
        If item.Icon IsNot Nothing OrElse entry.Upgrade > 0 Then _pending.Add(New Pending With {.Entry = entry, .Time = now, .Remaining = qty})
        _save(entry.Snapshot(), True, item.Sound)
    End Sub
End Class
