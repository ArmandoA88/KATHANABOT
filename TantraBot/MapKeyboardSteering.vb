Imports MapPoint = System.Drawing.Point

' Heading is expressed in the map's X/Y axes. A and D turn in opposite directions
' in that coordinate system. A forward step after each turn measures the new angle.
Friend NotInheritable Class MapKeyboardSteering
    Private Const TurnDegreesPerSecond As Double = 195
    Private _heading As Double?
    Private _waypoint As MapPoint?
    Private _bestDistance As Double
    Private _withoutProgress As Integer
    Private _stationary As Integer
    Private _lastKey As Keys
    Public Property HoldMilliseconds As Integer
    Public Property ForwardDelta As MapPoint?

    Public Function Choose(current As MapPoint, target As MapPoint) As Keys
        Dim dx = target.X - current.X, dy = target.Y - current.Y
        Dim distance = CDbl(dx) ^ 2 + CDbl(dy) ^ 2
        If Not _waypoint.HasValue OrElse _waypoint.Value <> target Then
            _waypoint = target
            _bestDistance = distance
            _withoutProgress = 0
        End If
        If _stationary >= 2 OrElse _withoutProgress >= 4 Then Return Keys.None
        _lastKey = Keys.W
        HoldMilliseconds = If(distance <= 9, 320, 440)
        If _heading.HasValue Then
            Dim desired = Math.Atan2(dy, dx)
            Dim angle = Math.IEEERemainder(desired - _heading.Value, 2 * Math.PI) * 180 / Math.PI
            If Math.Abs(angle) > 32 Then
                _lastKey = If(angle < 0, Keys.A, Keys.D)
                HoldMilliseconds = CInt(Math.Clamp(Math.Abs(angle) * 1000 / TurnDegreesPerSecond, 120, 900))
            End If
        End If
        Return _lastKey
    End Function

    Public ReadOnly Property TurnInPlace As Boolean
        Get
            Return _lastKey = Keys.A OrElse _lastKey = Keys.D
        End Get
    End Property

    Public Sub Observe(previous As MapPoint, current As MapPoint)
        If TurnInPlace Then
            _heading = Nothing
            ForwardDelta = Nothing
            Return
        End If
        If current = previous Then
            _stationary += 1
            Return
        End If
        _stationary = 0
        ForwardDelta = New MapPoint(current.X - previous.X, current.Y - previous.Y)
        _heading = Math.Atan2(current.Y - previous.Y, current.X - previous.X)
        Dim distance = CDbl(_waypoint.Value.X - current.X) ^ 2 + CDbl(_waypoint.Value.Y - current.Y) ^ 2
        If distance < _bestDistance Then
            _withoutProgress = 0
            _bestDistance = distance
        Else
            _withoutProgress += 1
        End If
    End Sub
End Class
