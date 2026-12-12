' Display history is independent of the live samples used to send recovery keys.
Friend NotInheritable Class DashboardBarActivity
    Friend Const LiveHoldMs As Long = 4000
    Friend Const IdleHudHoldMs As Long = 12000
    Friend Const AlertAfterMs As Long = 5 * 60 * 1000
    Private ReadOnly _values(2) As Integer?
    Private ReadOnly _seen(2) As Long
    Private _tracked As Integer
    Private _stillSince As Long
    Private _acknowledged As Boolean

    Public Sub Reset()
        Array.Clear(_values)
        _tracked = 0
        _acknowledged = False
    End Sub

    Public Function Display(index As Integer, now As Long, maxAge As Long) As Integer?
        Return If(now - _seen(index) <= maxAge, _values(index), Nothing)
    End Function

    Private Function AllRecent(now As Long) As Boolean
        If _tracked = 0 Then Return False
        For i = 0 To 2
            If (_tracked And (1 << i)) <> 0 AndAlso Not Display(i, now, LiveHoldMs).HasValue Then Return False
        Next
        Return True
    End Function

    Private Function Record(index As Integer, now As Long, reading As Integer?) As Boolean
        If Not reading.HasValue Then Return False
        Dim changed = Not _values(index).HasValue OrElse _values(index).Value <> reading.Value
        _values(index) = reading
        _seen(index) = now
        Return changed
    End Function

    Public Sub Observe(now As Long, health As Integer?, mana As Integer?, exp As Integer?, tracked As Integer)
        Dim restart = _tracked <> tracked OrElse Not AllRecent(now)
        _tracked = tracked
        ' Evaluate every Record call even when another bar has already changed.
        Dim healthChanged = Record(0, now, health)
        Dim manaChanged = Record(1, now, mana)
        Dim expChanged = Record(2, now, exp)
        If restart OrElse ((tracked And 1) <> 0 AndAlso healthChanged) OrElse
            ((tracked And 2) <> 0 AndAlso manaChanged) OrElse ((tracked And 4) <> 0 AndAlso expChanged) Then
            _stillSince = now
            _acknowledged = False
        End If
    End Sub

    Public Sub AcknowledgeAlert(now As Long)
        If AlertText(now) <> "" Then _acknowledged = True
    End Sub

    Public Function AlertText(now As Long) As String
        If _acknowledged OrElse Not AllRecent(now) OrElse now - _stillSince < AlertAfterMs Then Return ""
        Dim names = {"HP", "MP", "EXP"}
        Return String.Join("/", names.Where(Function(name, i) (_tracked And (1 << i)) <> 0)) &
            $" unchanged for {(now - _stillSince) \ 60000} min"
    End Function
End Class
