Imports MapPoint = System.Drawing.Point

' Each factory validates the recorded road and creates fresh state for one
' return. Register a new map here without changing camera or click handling.
Partial Friend MustInherit Class FarmRoadSteering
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
        If Not KeyPresserSettings.IsCharacterName(character) OrElse Not IsRoad(mapName, path) OrElse Not path.HasRoute(mapName) Then Return Nothing
        Return Factories(mapName).Invoke(character, path)
    End Function

    Friend Shared Function AtMandaraApproach(character As String, mapName As String, path As ReturnMap, p As MapPoint) As Boolean
        Return MandaraSteering.AtApproach(character, mapName, path, p)
    End Function

    Friend ReadOnly Property Owner As String
    Friend ReadOnly Property MapName As String
    Protected ReadOnly Spawn As MapPoint
    Protected ReadOnly Farm As MapPoint
    Protected ReadOnly Road As MapPoint()
    Private _legStart, _legEnd As Integer
    Private _rejoin As MapPoint?
    Private _backstep As MapPoint?
    Protected _stalls As Integer
    Protected _lastClear As MapPoint?
    Protected _round As Integer
    Private Const AttemptsPerSweep As Integer = 10
    Private _best As Double = Double.PositiveInfinity
    Private _stepsWithoutProgress As Long
    Private _lastStepMoved As Boolean
    Private _stepStatus As String = ""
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
        Road = path.Route.ToArray()
        _legEnd = Road.Length - 1
        Spawn = Road.First()
        Farm = Road.Last()
    End Sub

    ' Routes with variable zoom can also learn the length of a stride.
    Protected Sub ConfigureScale(minimumScale As Double, probeLength As Double, probeTravel As Double)
        _minimumScale = minimumScale
        _probeLength = probeLength
        _probeTravel = probeTravel
    End Sub

    Friend Overridable Sub SetLeg(origin As MapPoint, target As MapPoint)
        If _legStart >= 0 AndAlso _legEnd >= 0 AndAlso Road(_legStart) = origin AndAlso Road(_legEnd) = target Then Return
        _legStart = Array.IndexOf(Road, origin)
        _legEnd = Array.IndexOf(Road, target)
        If ReturningToRoad Then EndRejoin()
        BeginRecoveryLeg()
    End Sub

    Friend MustOverride Function Passed(current As MapPoint, target As MapPoint) As Boolean
    Friend MustOverride Function NearRoute(p As MapPoint) As Boolean
    Friend MustOverride Function InTownApproach(p As MapPoint) As Boolean
    Protected MustOverride Function CanChain(previous As MapPoint, current As MapPoint) As Boolean
    Protected MustOverride Function Cost(p As MapPoint) As Double
    Protected Const CameraProbe As String = "Measuring camera direction"
    Protected MustOverride Function GroundChoices(current As MapPoint, mapPanel As Rectangle, hud As Rectangle) As List(Of (Click As MapPoint, Action As String))

    ' Describe the actual choice after excluding blocked and repeated clicks.
    Friend ReadOnly Property StepStatus As String
        Get
            Return _stepStatus
        End Get
    End Property

    Friend Overridable ReadOnly Property Recovering As Boolean
        Get
            Return ReturningToRoad OrElse _stalls > 0 OrElse _round > 0 OrElse _recoveryStage > 0 OrElse _cycling
        End Get
    End Property

    Protected ReadOnly Property ReturningToRoad As Boolean
        Get
            Return _rejoin.HasValue
        End Get
    End Property

    Protected ReadOnly Property LegTarget As MapPoint
        Get
            Return If(_legEnd >= 0, Road(_legEnd), Farm)
        End Get
    End Property

    ' Use the saved ground between the two pending checkpoints. The next
    ' waypoint alone can be much farther away than the road behind us.
    Private Function ClosestGround(p As MapPoint) As MapPoint?
        If _legStart < 0 OrElse _legEnd <= _legStart Then Return Nothing
        Dim nearest As MapPoint?, best = Double.PositiveInfinity
        For i = _legStart + 1 To _legEnd
            Dim a = Road(i - 1), b = Road(i)
            If ReturnMap.IsManualGap(a, b) Then Return Nothing
            Dim dx = b.X - a.X, dy = b.Y - a.Y
            Dim lengthSquared = dx * dx + dy * dy
            If lengthSquared = 0 Then Continue For
            Dim t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lengthSquared, 0.0, 1.0)
            Dim projected As New MapPoint(a.X + CInt(t * dx), a.Y + CInt(t * dy))
            Dim distance = RespawnPlan.Distance(p, projected)
            If distance >= best Then Continue For
            nearest = projected
            best = distance
        Next
        Return nearest
    End Function

    Protected Overridable Function RejoinLimit() As Integer
        Return 28
    End Function

    Protected Overridable Function NeedsRejoin(p As MapPoint) As Boolean
        Return Not NearRoute(p)
    End Function

    ' A restart must already identify this exact position and pending leg.
    ' This never starts a new walk or changes a spawn/landing radius.
    Friend Function CanResumeDetour(p As MapPoint) As Boolean
        If Not NeedsRejoin(p) OrElse RejoinLimit() <= 0 Then Return False
        Dim point = ClosestGround(p)
        Return point.HasValue AndAlso RespawnPlan.Distance(p, point.Value) <= RejoinLimit()
    End Function

    Private Sub EndRejoin()
        _rejoin = Nothing
        _backstep = Nothing
        ResetLegProgress(resetCamera:=False)
    End Sub

    Private Function PrepareRejoin(current As MapPoint) As Boolean
        If Not ReturningToRoad AndAlso Not NeedsRejoin(current) Then Return True
        Dim point = ClosestGround(current)
        Dim limit = RejoinLimit()
        If limit <= 0 OrElse Not point.HasValue Then
            _stepStatus = "Cannot verify a continuous walking leg. Check the saved route"
            Return False
        End If
        Dim away = RespawnPlan.Distance(current, point.Value)
        ' A short camera probe may initially move the wrong way. Reserve one
        ' probe of extra space only after a nearby recovery has started.
        If away > limit + If(ReturningToRoad, 6, 0) Then
            _stepStatus = $"Too far off the saved road ({away:0.0} units). Move closer to {point.Value.X} / {point.Value.Y} to resume"
            Return False
        End If
        If away <= 4 AndAlso NearRoute(current) Then
            If ReturningToRoad Then EndRejoin()
        ElseIf Not ReturningToRoad Then
            ResetLegProgress(resetCamera:=False)
            _rejoin = point
        End If
        Return True
    End Function

    ' Stay in recovery until the character is actually back on the road.
    ' Try the direct return, then alternating diagonal backsteps and sidesteps.
    Private Function RejoinChoices(current As MapPoint) As List(Of (Click As MapPoint, Action As String))
        Dim aim = _rejoin.Value
        Dim bearing = Math.Atan2(aim.Y - current.Y, current.X - aim.X)
        Dim distance = RespawnPlan.Distance(current, aim)
        Dim stride = Math.Min(distance, If(CameraMeasured, 6.0, 4.0))
        Dim choices As New List(Of (Click As MapPoint, Action As String))
        Dim status = $"Off road. Returning to {aim.X} / {aim.Y} ({distance:0.0} away)"
        If _backstep.HasValue Then choices.Add((_backstep.Value, status & ", reversing the last step"))
        Dim side = If(_round Mod 2 = 0, 1, -1)
        For Each degrees In {0, 25, 45, 65, 85}
            For Each sign In {side, -side}
                Dim angle = bearing + sign * (degrees + 3 * _round) * Math.PI / 180
                Dim west = CInt(stride * Math.Cos(angle)), lateral = CInt(stride * Math.Sin(angle))
                Dim action = If(degrees = 0, "short step", If(west < 0, "backstep", "angled step"))
                choices.Add((Ground(west, lateral), status & ", " & action))
                If degrees = 0 Then Exit For
            Next
        Next
        Return choices
    End Function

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
        ' A four-unit recovery probe can round down to a 2-by-2 displacement
        ' at a closer zoom. Learn its direction before probing farther away.
        Dim minimum = If(ReturningToRoad AndAlso Not CameraMeasured, 2.0, If(shortProbe, _probeTravel, 3.0))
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
        Dim measuredBefore = CameraMeasured
        MeasureCamera(previous, current, moving)
        Dim before = If(ReturningToRoad, RespawnPlan.Distance(previous, _rejoin.Value), Cost(previous))
        Dim remaining = If(ReturningToRoad, RespawnPlan.Distance(current, _rejoin.Value), Cost(current))
        _best = Math.Min(_best, before)
        _backstep = Nothing
        If ReturningToRoad AndAlso _selected.HasValue AndAlso remaining > before + 1 Then
            ' The camera may have turned, or we may have slid along a wall.
            ' Reverse the actual short click once before testing other angles.
            _backstep = New MapPoint(2 * 512 - _selected.Value.X, 2 * 397 - _selected.Value.Y)
        End If
        ObserveRecovery(previous, current, moving, measuredBefore)
        If remaining < _best AndAlso Not _cycling Then
            _best = remaining
            _stepsWithoutProgress = 0
            _stalls = 0
            _round = 0
            _tried.Clear()
        Else
            ' Search directions cycle, but the retry count lasts until real progress.
            _stepsWithoutProgress += 1
            _lastStepMoved = previous <> current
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
        _stepsWithoutProgress = 0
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
        If current = Farm AndAlso LegTarget = Farm Then
            _stepStatus = "At the farm"
            Return Nothing
        End If
        If Not PrepareRejoin(current) Then Return Nothing
        If _stalls >= AttemptsPerSweep Then NextSweep()
        Dim choices = If(ReturningToRoad, RejoinChoices(current), GroundChoices(current, mapPanel, hud))
        If choices Is Nothing Then
            _stepStatus = "At the current waypoint"
            Return Nothing
        End If
        Dim behindHud, behindNotice, behindMap, tried As Boolean
        AddRecoveryChoices(choices, current)
        For Each candidate In choices
            Dim click = candidate.Click
            If Not New Rectangle(335, 158, 425, 459).Contains(click) OrElse click = New MapPoint(512, 397) OrElse
                (click.X < 412 AndAlso click.Y >= 502) Then Continue For
            If hud.Contains(click) Then
                behindHud = True
            ElseIf notices IsNot Nothing AndAlso notices.Any(Function(panel) panel.Contains(click)) Then
                behindNotice = True
            ElseIf Not canExpose AndAlso mapPanel.Contains(click) Then
                behindMap = True
            ElseIf _tried.Contains((current, click)) OrElse RecentlyBlocked(current, click) Then
                tried = True
            Else
                _selected = click
                _usingDetour = If(candidate.Action = SharedDetourAction, _suggestion, Nothing)
                _stepStatus = candidate.Action
                If _stepsWithoutProgress > 0 Then
                    Dim reason = If(_lastStepMoved, "Moved without progress", "No movement")
                    _stepStatus = $"{reason} (retry {_stepsWithoutProgress}). {candidate.Action}"
                End If
                If _cycling Then _stepStatus = "Repeated route positions. " & _stepStatus
                Return click
            End If
        Next
        Dim reasons As New List(Of String)
        If behindHud Then reasons.Add("HUD")
        If behindNotice Then reasons.Add("notice")
        If behindMap Then reasons.Add("map")
        If tried Then reasons.Add("directions already tried")
        Dim detail = If(reasons.Count > 0, $" ({String.Join(", ", reasons)})", "")
        _stepStatus = $"No clear step{detail}. Trying new angles"
        NextSweep()
        Return Nothing
    End Function
End Class
