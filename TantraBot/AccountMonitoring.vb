' A fixed 3 by 3 signature inside a user-selected, active buff icon.
Public Class BuffIcon
    Public Const MaxBuffs As Integer = 7
    Public Property X As Integer
    Public Property Y As Integer
    Public Property Width As Integer
    Public Property Height As Integer
    Public Property Colors As Integer()

    Public Function Fits(size As Size) As Boolean
        Return Width >= 3 AndAlso Height >= 3 AndAlso X >= 0 AndAlso Y >= 0 AndAlso
            CLng(X) + Width <= size.Width AndAlso CLng(Y) + Height <= size.Height AndAlso Colors IsNot Nothing AndAlso Colors.Length = 9
    End Function

    Public Function SamplePoint(index As Integer) As Drawing.Point
        Return New Drawing.Point(X + ((index Mod 3) * 2 + 1) * Width \ 6, Y + ((index \ 3) * 2 + 1) * Height \ 6)
    End Function

    Public Function IsPresent(samples As Color?(), offset As Integer, tolerance As Integer) As Boolean?
        Dim matches As Integer
        For i = 0 To 8
            If Not samples(offset + i).HasValue Then Return Nothing
            If PixelTriggerState.ColorsMatch(samples(offset + i).Value, Color.FromArgb(Colors(i)), tolerance) Then matches += 1
        Next
        Return matches >= 7
    End Function

    Public Function Copy() As BuffIcon
        Dim result = DirectCast(MemberwiseClone(), BuffIcon)
        result.Colors = Colors?.ToArray()
        Return result
    End Function

    Public Shared Function RowAreas(row As Rectangle, count As Integer) As Rectangle()
        If count < 1 OrElse count > MaxBuffs OrElse row.Width < 3 * count OrElse row.Height < 3 Then
            Throw New ArgumentException("Drag across all selected icons, from the first left edge to the last right edge.")
        End If
        Dim areas(count - 1) As Rectangle
        For i = 0 To count - 1
            Dim left = row.Left + CInt(Math.Round(row.Width * i / count))
            Dim right = row.Left + CInt(Math.Round(row.Width * (i + 1) / count))
            areas(i) = Rectangle.FromLTRB(left, row.Top, right, row.Bottom)
        Next
        Return areas
    End Function

    Public Function PresentInRow(samples As Color?(), offsets As IEnumerable(Of Integer), tolerance As Integer) As Boolean?
        Dim unknown As Boolean
        For Each offset In offsets
            Dim present As Boolean? = If(offset < 0, Nothing, IsPresent(samples, offset, tolerance))
            If present.GetValueOrDefault() Then Return True
            If Not present.HasValue Then unknown = True
        Next
        If unknown Then Return Nothing
        Return False
    End Function
End Class

Public Class BuffRenewal
    Private _missingSince As Long?
    Private _lastRead As Long?
    Private _sentAt As Long?

    Public Function Due(present As Boolean?, now As Long, cooldownSeconds As Decimal) As Boolean
        If Not present.HasValue OrElse present.Value OrElse Not _lastRead.HasValue OrElse now - _lastRead.Value > 1500 Then _missingSince = Nothing
        _lastRead = now
        If Not present.HasValue OrElse present.Value Then Return False
        If Not _missingSince.HasValue Then _missingSince = now
        Return now - _missingSince.Value >= 1000 AndAlso (Not _sentAt.HasValue OrElse now - _sentAt.Value >= cooldownSeconds * 1000D)
    End Function

    Public Sub RecordSent(now As Long)
        _sentAt = now
        _missingSince = Nothing
    End Sub
End Class

Public Class OroProgress
    Public Const ReadingLifetimeMs As Long = 12000
    Private _character As String
    Private _previous As Long?
    Private _previousTime As Long
    Private _elapsed As Long
    Private _netChange As Decimal

    Public Sub Observe(character As String, balance As Long?, now As Long)
        If String.IsNullOrEmpty(character) Then
            _previous = Nothing
            Return
        End If
        If Not String.Equals(character, _character, StringComparison.Ordinal) Then
            _character = character
            _previous = Nothing
            _elapsed = 0
            _netChange = 0
        End If
        Dim interval = now - _previousTime
        If balance.HasValue AndAlso _previous.HasValue AndAlso interval > 0 AndAlso interval < ReadingLifetimeMs Then
            _netChange += CDec(balance.Value) - _previous.Value
            _elapsed += interval
        End If
        _previous = balance
        _previousTime = now
    End Sub

    Public ReadOnly Property Rate As Decimal?
        Get
            If Not _previous.HasValue OrElse _elapsed < 30000 Then Return Nothing
            Return _netChange / _elapsed * 3600000D
        End Get
    End Property
End Class

Public Class ExperienceProgress
    Private _previousTime As Long?
    Private _candidate As Integer?
    Private _confirmed As Integer?
    Private _peak As Integer
    Private _elapsed As Long
    Private _gained As Long
    Friend ReadOnly Property Gained As Long
        Get
            Return _gained
        End Get
    End Property
    Private _idle As Long
    Private _stallAcknowledged As Boolean
    Public Property Stalled As Boolean

    Friend ReadOnly Property StallAlertVisible As Boolean
        Get
            Return Stalled AndAlso Not _stallAcknowledged
        End Get
    End Property

    Friend Sub AcknowledgeStall()
        If Stalled Then _stallAcknowledged = True
    End Sub

    Public Sub Pause()
        _previousTime = Nothing
        _confirmed = Nothing
        _candidate = Nothing
        _idle = 0
        Stalled = False
        _stallAcknowledged = False
    End Sub

    Public Sub Observe(percent As Integer?, now As Long, repeating As Boolean, alertMinutes As Integer)
        If Not percent.HasValue Then
            Pause()
            Return
        End If
        If _previousTime.HasValue AndAlso now - _previousTime.Value > 1500 Then Pause()
        Dim delta = now - _previousTime.GetValueOrDefault(now)
        _previousTime = now
        _elapsed += delta
        _idle = If(repeating AndAlso alertMinutes > 0, _idle + delta, 0L)
        ' Two consecutive readings suppress a single bad frame near a level boundary.
        If _candidate.HasValue AndAlso _candidate.Value = percent.Value Then
            Dim value = percent.Value
            If Not _confirmed.HasValue Then
                _peak = value
            ElseIf _confirmed.Value >= 90 AndAlso value <= 10 Then
                _gained += 100 - _peak + value
                _peak = value
                _idle = 0
            ElseIf value > _peak Then
                _gained += value - _peak
                _peak = value
                _idle = 0
            End If
            _confirmed = value
        End If
        _candidate = percent
        Stalled = repeating AndAlso alertMinutes > 0 AndAlso _idle >= alertMinutes * 60000L
        If Not Stalled Then _stallAcknowledged = False
    End Sub

    Public ReadOnly Property Rate As Double?
        Get
            If Not _confirmed.HasValue OrElse _elapsed < 10000 Then Return Nothing
            Return _gained * 3600000.0 / _elapsed
        End Get
    End Property

    Public ReadOnly Property Eta As TimeSpan?
        Get
            Dim speed = Rate
            If Not speed.HasValue OrElse speed.Value <= 0 Then Return Nothing
            Return TimeSpan.FromHours((100 - _confirmed.Value) / speed.Value)
        End Get
    End Property
End Class
