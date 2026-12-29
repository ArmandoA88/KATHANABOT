' Owned by the workspace UI thread. A client may restart many times in one bot session.
Friend Enum SessionEvent
    Death
    ReturnStarted
    ReturnCompleted
    ReturnFailed
    Disconnected
    Crashed
    Potion
    Gains
    Loot
    Note
End Enum

Friend NotInheritable Class SessionStatistics
    Friend Const HistoryLimit As Integer = 500

    Friend NotInheritable Class Totals
        Friend ReadOnly Slot As Long
        Friend Name As String
        Friend Deaths, ReturnsStarted, ReturnsCompleted, ReturnsFailed, Disconnects, Crashes, Potions As Long
        Friend Experience As Long?
        Friend LootCount As Long
        Friend LastLoot As String = "—"
        Friend OroEarned As Decimal?
        Friend FarmingMs, RecoveringMs As Long
        Friend LastBalance As Long?
        Friend Client As (Pid As Integer, Started As Long)
        Friend Farming, Recovering As Boolean

        Friend Sub New(number As Long, character As String)
            Slot = number
            Name = character
        End Sub

        Public Overrides Function ToString() As String
            Return If(Name = "" OrElse Name = $"Game {Slot}", $"Game {Slot}", $"{Slot}  ·  {Name}")
        End Function
    End Class

    Friend NotInheritable Class HistoryEntry
        Friend Character As Totals
        Friend At As DateTime
        Friend Kind As SessionEvent
        Friend Detail As String
        Friend Count As Integer = 1
        Friend Experience As Long
        Friend Oro As Decimal
    End Class

    Private ReadOnly _rows As New Dictionary(Of (Slot As Long, Name As String), Totals)
    Private ReadOnly _confirmed As New HashSet(Of (Slot As Long, Name As String))
    Private ReadOnly _events As New List(Of HistoryEntry)
    Private _lastUpdate As Long?
    Friend StartedAt As DateTime = DateTime.Now
    Friend HistoryVersion, CharacterVersion As Long

    Friend ReadOnly Property Characters As IEnumerable(Of Totals)
        Get
            Return _rows.Values.OrderBy(Function(row) row.Slot).ThenBy(Function(row) row.Name, StringComparer.Ordinal)
        End Get
    End Property

    Friend ReadOnly Property History As IReadOnlyList(Of HistoryEntry)
        Get
            Return _events
        End Get
    End Property

    Private Function ForCharacter(slot As Long, name As String) As Totals
        Dim key = (slot, If(name, "").Trim())
        Dim row As Totals = Nothing
        If Not _rows.TryGetValue(key, row) Then
            row = New Totals(slot, key.Item2)
            _rows.Add(key, row)
            CharacterVersion += 1
        End If
        Return row
    End Function

    ' A tab can report events under its nickname before its first verified HUD.
    ' A name already seen on a verified HUD always owns its earlier history.
    Friend Sub ConfirmName(slot As Long, previous As String, character As String)
        If slot <= 0 OrElse Not KeyPresserSettings.IsCharacterName(character) Then Return
        _confirmed.Add((slot, character))
        Dim oldKey = (slot, If(previous, "").Trim())
        Dim provisional As Totals = Nothing
        If oldKey.Item2 = "" OrElse _confirmed.Contains(oldKey) OrElse Not _rows.Remove(oldKey, provisional) Then Return
        Dim target As Totals = Nothing
        provisional.Name = character
        If _rows.TryGetValue((slot, character), target) Then
            ' A returning character may already have an earlier connection in this session.
            ' EXP and Oro are only recorded for verified names and stay with that row.
            target.Deaths += provisional.Deaths
            target.ReturnsStarted += provisional.ReturnsStarted
            target.ReturnsCompleted += provisional.ReturnsCompleted
            target.ReturnsFailed += provisional.ReturnsFailed
            target.Disconnects += provisional.Disconnects
            target.Crashes += provisional.Crashes
            target.Potions += provisional.Potions
            target.FarmingMs += provisional.FarmingMs
            target.RecoveringMs += provisional.RecoveringMs
            target.Farming = provisional.Farming
            target.Recovering = provisional.Recovering
            target.Client = provisional.Client
            target.LastBalance = Nothing
            For Each entry In _events
                If entry.Character Is provisional Then entry.Character = target
            Next
        Else
            _rows.Add((slot, character), provisional)
        End If
        CharacterVersion += 1
        HistoryVersion += 1
    End Sub

    Friend Sub Observe(games As IEnumerable(Of GameOverview), Optional now As Long = -1)
        If now < 0 Then now = Environment.TickCount64
        If now < _lastUpdate.GetValueOrDefault() Then Return
        Dim elapsed = now - _lastUpdate.GetValueOrDefault(now)
        _lastUpdate = now
        ' Credit the interval to the previous state. An absent or stopped client earns no more time.
        For Each row In _rows.Values
            If row.Recovering Then
                row.RecoveringMs += elapsed
            ElseIf row.Farming Then
                row.FarmingMs += elapsed
            End If
            row.Farming = False
            row.Recovering = False
        Next
        Dim connected As New HashSet(Of Totals)
        For Each game In games
            If game.Slot <= 0 OrElse String.IsNullOrWhiteSpace(game.Name) OrElse
                (game.Window Is Nothing AndAlso Not game.Running AndAlso Not game.Recovering) Then Continue For
            ' A newly opened slot can briefly have only a placeholder before the HUD is recognized.
            If Not game.Running AndAlso Not game.Recovering AndAlso Not _rows.ContainsKey((game.Slot, game.Name)) Then Continue For
            Dim row = ForCharacter(game.Slot, game.Name)
            Dim client = (Pid:=If(game.Window?.Pid, 0), Started:=If(game.Window?.Started, 0L))
            If row.Client.Pid <> 0 AndAlso Not row.Client.Equals(client) Then row.LastBalance = Nothing
            row.Client = client
            row.Recovering = game.Recovering
            row.Farming = game.Running AndAlso Not game.Recovering
            connected.Add(row)
        Next
        For Each row In _rows.Values
            If Not connected.Contains(row) Then row.LastBalance = Nothing
        Next
    End Sub

    ' ExperienceProgress supplies the confirmed increment, including level rollover.
    Friend Sub AddExperience(slot As Long, name As String, gained As Long)
        If slot <= 0 OrElse String.IsNullOrWhiteSpace(name) OrElse gained < 0 Then Return
        Dim row = ForCharacter(slot, name)
        _confirmed.Add((slot, row.Name))
        row.Experience = row.Experience.GetValueOrDefault() + gained
        If gained > 0 Then RecordGains(row, gained, 0)
    End Sub

    Friend Sub ObserveOro(slot As Long, name As String, balance As Long?)
        If slot <= 0 OrElse String.IsNullOrWhiteSpace(name) OrElse Not balance.HasValue OrElse balance.Value < 0 Then Return
        Dim row = ForCharacter(slot, name)
        _confirmed.Add((slot, row.Name))
        Dim gain = Math.Max(0L, balance.Value - row.LastBalance.GetValueOrDefault(balance.Value))
        row.OroEarned = row.OroEarned.GetValueOrDefault() + gain
        row.LastBalance = balance
        If gain > 0 Then RecordGains(row, 0, gain)
    End Sub

    Private Sub RecordGains(row As Totals, experience As Long, oro As Long)
        ' Group rapid gains from one character without merging across a death or reconnect.
        Dim stamp = DateTime.Now
        Dim entry = _events.FirstOrDefault(Function(item) item.Character Is row)
        If entry Is Nothing OrElse entry.Kind <> SessionEvent.Gains OrElse stamp - entry.At >= TimeSpan.FromMinutes(1) Then
            Record(row.Slot, row.Name, SessionEvent.Gains)
            entry = _events(0)
        Else
            HistoryVersion += 1
        End If
        entry.Experience += experience
        entry.Oro += oro
        Dim detail As New List(Of String)
        If entry.Experience > 0 Then detail.Add($"+{entry.Experience:N0} pp EXP")
        If entry.Oro > 0 Then detail.Add($"+{entry.Oro:N0} Oro")
        entry.Detail = String.Join(" · ", detail)
    End Sub

    Friend Sub AddLoot(entry As LootEntry)
        Dim row = ForCharacter(entry.Slot, entry.Character)
        row.LootCount += entry.Quantity
        row.LastLoot = $"{entry.Item} ×{entry.Quantity}"
        Record(entry.Slot, entry.Character, SessionEvent.Loot, row.LastLoot)
    End Sub

    Friend Function LootFor(slot As Long, character As String) As Totals
        Return _rows.GetValueOrDefault((slot, character))
    End Function

    Friend Sub Record(slot As Long, name As String, kind As SessionEvent, Optional detail As String = "")
        If slot <= 0 Then Return
        Dim row = ForCharacter(slot, name)
        Select Case kind
            Case SessionEvent.Death
                row.Deaths += 1
            Case SessionEvent.ReturnStarted
                row.ReturnsStarted += 1
            Case SessionEvent.ReturnCompleted
                row.ReturnsCompleted += 1
            Case SessionEvent.ReturnFailed
                row.ReturnsFailed += 1
            Case SessionEvent.Disconnected
                row.Disconnects += 1
                row.LastBalance = Nothing
            Case SessionEvent.Crashed
                row.Crashes += 1
                row.LastBalance = Nothing
            Case SessionEvent.Potion
                row.Potions += 1
        End Select

        Dim stamp = DateTime.Now
        HistoryVersion += 1
        ' Fast key repeats should not push death and route events out of history.
        If kind = SessionEvent.Potion Then
            For Each recent In _events
                If stamp - recent.At >= TimeSpan.FromMinutes(1) Then Exit For
                If recent.Character IsNot row Then Continue For
                If recent.Kind <> kind OrElse recent.Detail <> detail Then Exit For
                recent.Count += 1
                Return
            Next
        End If
        _events.Insert(0, New HistoryEntry With {.Character = row, .At = stamp, .Kind = kind, .Detail = If(detail, "")})
        If _events.Count > HistoryLimit Then _events.RemoveAt(HistoryLimit)
    End Sub

    Friend Sub Reset()
        _rows.Clear()
        _events.Clear()
        ' Existing clients stay verified when the user only resets counters.
        CharacterVersion += 1
        HistoryVersion += 1
        _lastUpdate = Nothing
        StartedAt = DateTime.Now
    End Sub
End Class
