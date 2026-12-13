Imports MapPoint = System.Drawing.Point

' Each factory validates the recorded road and creates fresh state for one
' return. Register a new map here without changing camera or click handling.
Friend MustInherit Class FarmRoadSteering
    ' Older files store the recorder's name in RoadOwner. It marks a
    ' specialized road, while Owner always identifies this live walk.
    Friend Const SharedRoad As String = "*"
    Private Shared ReadOnly Factories As New Dictionary(Of String, Func(Of String, ReturnMap, FarmRoadSteering))(StringComparer.Ordinal) From {
        {RespawnPlan.JinaMap, AddressOf JinaSteering.Create},
        {RespawnPlan.BuiltInMap, AddressOf MandaraSteering.Create},
        {ShambalaRoute.MapName, AddressOf ShambalaSteering.Create}}

    Friend Shared Function IsRoad(mapName As String, path As ReturnMap) As Boolean
        Return Not String.IsNullOrEmpty(mapName) AndAlso Factories.ContainsKey(mapName) AndAlso
            Not String.IsNullOrWhiteSpace(path?.RoadOwner)
    End Function

    Friend Shared Function ForRoute(character As String, mapName As String, path As ReturnMap) As FarmRoadSteering
        If Not KeyPresserSettings.IsCharacterName(character) OrElse Not IsRoad(mapName, path) OrElse Not path.HasRoute() Then Return Nothing
        Return Factories(mapName).Invoke(character, path)
    End Function

    Friend Shared Function AtMandaraApproach(character As String, mapName As String, path As ReturnMap, p As MapPoint) As Boolean
        Return MandaraSteering.AtApproach(character, mapName, path, p)
    End Function

    Friend ReadOnly Property Owner As String
    Friend ReadOnly Property MapName As String
    Protected ReadOnly Spawn As MapPoint
    Protected ReadOnly Farm As MapPoint
    Protected _stalls As Integer
    Protected _lastClear As MapPoint?
    Protected _round As Integer
    Private Const AttemptsPerSweep As Integer = 10
    Private _best As Double = Double.PositiveInfinity
    Private _selected As MapPoint?
    Private _cameraAngle As Double?
    Private _cameraScale As Double = 1
    Private _alternateAngle As Double?
    Private _minimumScale As Double?
    Private _probeLength As Double
    Private _probeTravel As Double
    Private ReadOnly _tried As New HashSet(Of (Origin As MapPoint, Click As MapPoint))

    Protected Sub New(character As String, mapName As String, path As ReturnMap)
        Owner = character
        Me.MapName = mapName
        Spawn = path.Route.First()
        Farm = path.Route.Last()
    End Sub

    ' Routes with variable zoom can also learn the length of a stride.
    Protected Sub ConfigureScale(minimumScale As Double, probeLength As Double, probeTravel As Double)
        _minimumScale = minimumScale
        _probeLength = probeLength
        _probeTravel = probeTravel
    End Sub

    Friend Overridable Sub SetLeg(origin As MapPoint, target As MapPoint)
    End Sub

    Friend MustOverride Function Passed(current As MapPoint, target As MapPoint) As Boolean
    Friend MustOverride Function NearRoute(p As MapPoint) As Boolean
    Friend MustOverride Function InTownApproach(p As MapPoint) As Boolean
    Protected MustOverride Function CanChain(previous As MapPoint, current As MapPoint) As Boolean
    Protected MustOverride Function Cost(p As MapPoint) As Double
    Protected MustOverride Function GroundChoices(current As MapPoint, mapPanel As Rectangle, hud As Rectangle) As List(Of MapPoint)

    Friend Overridable ReadOnly Property Recovering As Boolean
        Get
            Return _stalls > 0 OrElse _round > 0
        End Get
    End Property

    Protected ReadOnly Property CameraMeasured As Boolean
        Get
            Return _cameraAngle.HasValue
        End Get
    End Property

    Friend Function CanContinueMoving(previous As MapPoint, current As MapPoint, elapsed As Long) As Boolean
        Return CameraMeasured AndAlso _selected.HasValue AndAlso Not Recovering AndAlso
            elapsed >= 450 AndAlso elapsed <= 2100 AndAlso CanChain(previous, current)
    End Function

    Private Sub MeasureCamera(previous As MapPoint, current As MapPoint, moving As Boolean)
        If Not _selected.HasValue Then Return
        Dim west = previous.X - current.X, lateral = current.Y - previous.Y
        Dim distance = Math.Sqrt(west * west + lateral * lateral)
        Dim dx = _selected.Value.X - 512, dy = _selected.Value.Y - 397
        ' Invert the reference projection in Ground. Comparing directions
        ' also works partway through a long stride, before its endpoint.
        Dim aimWest = (2 * dx + 19 * dy) / 374.75
        Dim aimLateral = (19.5 * dx - 2.125 * dy) / 374.75
        Dim expected = Math.Sqrt(aimWest * aimWest + aimLateral * aimLateral)
        Dim shortProbe = _minimumScale.HasValue AndAlso Not CameraMeasured AndAlso expected <= _probeLength
        Dim minimum = If(shortProbe, _probeTravel, 3.0)
        If distance < minimum OrElse distance < expected * 0.5 OrElse distance > expected * 1.65 Then Return
        Dim measured = Math.Atan2(aimWest * lateral - aimLateral * west, aimWest * west + aimLateral * lateral)
        ' A moving sample or a wall slide gives a direction, not a full stride.
        If _minimumScale.HasValue AndAlso Not moving AndAlso expected >= 3 AndAlso
            (Not _cameraAngle.HasValue OrElse Math.Abs(Math.IEEERemainder(measured - _cameraAngle.Value, 2 * Math.PI)) < 0.32) Then
            Dim scale = Math.Clamp(distance / expected, _minimumScale.Value, 1.45)
            _cameraScale = If(_cameraAngle.HasValue, (_cameraScale + scale) / 2, scale)
        End If
        If Not _cameraAngle.HasValue Then
            _cameraAngle = measured
        Else
            ' Avoid learning a wall slide as a camera turn. Smooth tile rounding.
            Dim errorAngle = Math.IEEERemainder(measured - _cameraAngle.Value, 2 * Math.PI)
            If Math.Abs(errorAngle) <= Math.PI / 4 Then
                _cameraAngle = _cameraAngle.Value + 0.45 * errorAngle
                _alternateAngle = Nothing
            ElseIf _alternateAngle.HasValue AndAlso Math.Abs(Math.IEEERemainder(measured - _alternateAngle.Value, 2 * Math.PI)) < 0.32 Then
                ' Two independent displacements agree that the view has rotated.
                _cameraAngle = measured
                _alternateAngle = Nothing
            Else
                _alternateAngle = measured
            End If
        End If
    End Sub

    Friend Overridable Sub Observe(previous As MapPoint, current As MapPoint, Optional moving As Boolean = False)
        MeasureCamera(previous, current, moving)
        _best = Math.Min(_best, Cost(previous))
        Dim remaining = Cost(current)
        If remaining < _best Then
            _best = remaining
            _stalls = 0
            _round = 0
            _tried.Clear()
        Else
            _stalls += 1
            If _selected.HasValue Then _tried.Add((previous, _selected.Value))
        End If
        _selected = Nothing
    End Sub

    Protected Sub ResetLegProgress(resetCamera As Boolean)
        If resetCamera Then NextSweep()
        _selected = Nothing
        _lastClear = Nothing
        _best = Double.PositiveInfinity
        _stalls = 0
        _round = 0
        _tried.Clear()
    End Sub

    Protected Overridable Sub NextSweep()
        _round = (_round Mod 4) + 1
        _stalls = 0
        _tried.Clear()
        _cameraAngle = Nothing
        _cameraScale = 1
        _alternateAngle = Nothing
    End Sub

    ' Rotate the desired world displacement into this respawn's camera.
    Protected Function Ground(west As Integer, lateral As Integer) As MapPoint
        Dim angle = _cameraAngle.GetValueOrDefault()
        Dim ahead = (west * Math.Cos(angle) + lateral * Math.Sin(angle)) / _cameraScale
        Dim across = (lateral * Math.Cos(angle) - west * Math.Sin(angle)) / _cameraScale
        Return New MapPoint(512 + CInt(2.125 * ahead + 19 * across), 397 + CInt(19.5 * ahead - 2 * across))
    End Function

    Friend Function Choose(current As MapPoint, mapPanel As Rectangle, Optional hud As Rectangle = Nothing,
                           Optional notices As IReadOnlyList(Of Rectangle) = Nothing, Optional canExpose As Boolean = False) As MapPoint?
        If current = Farm OrElse Not NearRoute(current) Then Return Nothing
        If _stalls >= AttemptsPerSweep Then NextSweep()
        Dim choices = GroundChoices(current, mapPanel, hud)
        If choices Is Nothing Then Return Nothing
        For Each click In choices
            If Not New Rectangle(335, 158, 425, 459).Contains(click) OrElse click = New MapPoint(512, 397) OrElse
                (click.X < 412 AndAlso click.Y >= 502) OrElse hud.Contains(click) OrElse
                (notices IsNot Nothing AndAlso notices.Any(Function(panel) panel.Contains(click))) Then Continue For
            If (canExpose OrElse Not mapPanel.Contains(click)) AndAlso Not _tried.Contains((current, click)) Then
                _selected = click
                Return click
            End If
        Next
        NextSweep()
        Return Nothing
    End Function
End Class
