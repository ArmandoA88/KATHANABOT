Imports MapPoint = System.Drawing.Point

' Heading is expressed in the map's X/Y axes. A and D turn in opposite directions
' in that coordinate system. A forward step after each turn measures the new angle.
Friend NotInheritable Class MapKeyboardSteering
    Private Const TurnDegreesPerSecond As Double = 195
    Private Const StationaryLimit As Integer = 2
    Private Const NoProgressLimit As Integer = 4
    Private _heading As Double?
    Private _waypoint As MapPoint?
    Private _bestDistance As Double
    Private _withoutProgress As Integer
    Private _stationary As Integer
    Private _lastKey As Keys
    Private _millisecondsPerUnit As Double?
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
        If _stationary >= StationaryLimit OrElse _withoutProgress >= NoProgressLimit Then Return Keys.None
        _lastKey = Keys.W
        HoldMilliseconds = 440
        If distance <= 9 Then
            ' Shorten the final steps to the measured speed of this character.
            ' Give a short pulse a longer retry if it did not cross a coordinate.
            Dim perUnit = _millisecondsPerUnit.GetValueOrDefault(160)
            HoldMilliseconds = CInt(Math.Clamp(Math.Sqrt(distance) * perUnit + 70 * _stationary, 85, 440))
        End If
        If _heading.HasValue Then
            Dim desired = Math.Atan2(dy, dx)
            Dim angle = Math.IEEERemainder(desired - _heading.Value, 2 * Math.PI) * 180 / Math.PI
            If distance <= 9 AndAlso Math.Abs(angle) >= 148 Then
                _lastKey = Keys.S
            ElseIf Math.Abs(angle) > 32 Then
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

    Friend ReadOnly Property StepStatus As String
        Get
            If _stationary >= StationaryLimit Then Return $"No movement after {_stationary} steps"
            If _withoutProgress >= NoProgressLimit Then Return $"{_withoutProgress} steps without getting closer"
            Dim action As String
            If TurnInPlace Then
                action = "Turning toward the waypoint"
            ElseIf _lastKey = Keys.S Then
                action = "Backing up to the waypoint"
            Else
                action = If(_heading.HasValue, "Walking forward", "Checking facing direction")
            End If
            If _stationary > 0 Then Return $"No movement (retry {_stationary}). {action}"
            If _withoutProgress > 0 Then Return $"No progress (retry {_withoutProgress}). {action}"
            Return action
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
        Dim direction = If(_lastKey = Keys.S, -1, 1)
        ForwardDelta = New MapPoint((current.X - previous.X) * direction, (current.Y - previous.Y) * direction)
        Dim traveled = Math.Sqrt(CDbl(ForwardDelta.Value.X) ^ 2 + CDbl(ForwardDelta.Value.Y) ^ 2)
        _millisecondsPerUnit = HoldMilliseconds / traveled
        _heading = Math.Atan2(ForwardDelta.Value.Y, ForwardDelta.Value.X)
        Dim distance = CDbl(_waypoint.Value.X - current.X) ^ 2 + CDbl(_waypoint.Value.Y - current.Y) ^ 2
        If distance < _bestDistance Then
            _withoutProgress = 0
            _bestDistance = distance
        Else
            _withoutProgress += 1
        End If
    End Sub
End Class
