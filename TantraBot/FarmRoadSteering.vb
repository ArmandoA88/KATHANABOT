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
    Private _approachDistance As Integer
    Private _joiningBreadcrumb As Boolean
    Private _probeDisplacement As Integer
    Private _rejoin As MapPoint?
    Private _backstep As MapPoint?
    Protected _stalls As Integer
    Protected _lastClear As MapPoint?
    Protected _round As Integer
    Private Const AttemptsPerSweep As Integer = 10
    Private _best As Double = Double.PositiveInfinity
    Private _stepsWithoutProgress As Long
    Private _lastStepMoved As Boolean
    Protected _shortStep As Boolean
    Private _stepStatus As String = ""
    Private _selected As MapPoint?
    Private _cameraAngle As Double?
    Private _cameraScale As Double = 1
    Private Const CloseScale As Double = 0.52
    Private _confirmedSteps As FarmCameraGuide

    Friend Sub UseCameraHistory(history As FarmCameraHistory)
        _confirmedSteps = New FarmCameraGuide(history)
    End Sub

    Friend ReadOnly Property LiveAngle As Double?
        Get
            Return _cameraAngle
        End Get
    End Property

    Friend ReadOnly Property LiveScale As Double?
        Get
            Return If(_cameraAngle.HasValue, _cameraScale, CType(Nothing, Double?))
        End Get
    End Property

    Friend Function Predict(current As MapPoint, click As MapPoint) As MapPoint?
        Return FarmProjection.Landing(current, click, _cameraAngle, _cameraScale)
    End Function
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

    ' Called only when a manual start or two fresh respawn readings have
    ' verified the spawn. A later detour does not inherit the wider area.
    Friend Sub StartAtSpawn(position As MapPoint)
        If ReturningToRoad Then EndRejoin()
        _approachDistance = CInt(Math.Ceiling(RespawnPlan.Distance(position, Spawn)))
    End Sub

    ' The navigator has verified the map and chosen a sample on this side
    ' of any portal. Keep that sample as the aim until we reach its road.
    Friend Function StartAtBreadcrumb(position As MapPoint, breadcrumb As MapPoint,
                                      origin As MapPoint, target As MapPoint) As Boolean
        Dim distance = RespawnPlan.Distance(position, breadcrumb)
        If distance > FarmRouteJoin.Radius OrElse ReturnMap.IsManualGap(origin, target) Then Return False
        Dim first = Array.IndexOf(Road, origin), last = Array.IndexOf(Road, target)
        If first < 0 OrElse last <= first OrElse Array.IndexOf(Road, breadcrumb, first, last - first + 1) < 0 Then Return False
        For i = first + 1 To last
            If ReturnMap.IsManualGap(Road(i - 1), Road(i)) Then Return False
        Next

        SetLeg(origin, target)
        If _legStart <> first OrElse _legEnd <> last OrElse RejoinLimit() <= 0 Then Return False
        If ReturningToRoad Then EndRejoin()
        If breadcrumb = Spawn Then
            StartAtSpawn(position)
        ElseIf distance > 4 Then
            ResetLegProgress(resetCamera:=False)
            _approachDistance = CInt(Math.Ceiling(distance))
            _joiningBreadcrumb = True
            _rejoin = breadcrumb
        End If
        Return True
    End Function

    Friend Overridable Sub SetLeg(origin As MapPoint, target As MapPoint)
        If _legStart >= 0 AndAlso _legEnd >= 0 AndAlso Road(_legStart) = origin AndAlso Road(_legEnd) = target Then Return
        _legStart = Array.IndexOf(Road, origin)
        _legEnd = Array.IndexOf(Road, target)
        If _legStart <> 0 Then _approachDistance = 0
        _probeDisplacement = 0
        _shortStep = False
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
        _joiningBreadcrumb = False
        _approachDistance = 0
        ResetLegProgress(resetCamera:=False)
    End Sub

    Private Function PrepareRejoin(current As MapPoint) As Boolean
        If Not ReturningToRoad AndAlso Not NeedsRejoin(current) Then
            _approachDistance = 0
            _probeDisplacement = 0
            Return True
        End If
        Dim point = If(_joiningBreadcrumb, _rejoin, ClosestGround(current))
        Dim limit = RejoinLimit()
        If limit <= 0 OrElse Not point.HasValue Then
            _stepStatus = "Cannot verify a continuous walking leg. Check the saved route"
            Return False
        End If
        Dim away = RespawnPlan.Distance(current, point.Value)
        If away <= limit Then _approachDistance = 0
        If _legStart = 0 OrElse _joiningBreadcrumb Then limit = Math.Max(limit, _approachDistance)
        ' A short camera probe may initially move the wrong way. Reserve one
        ' probe of extra space only after a nearby recovery has started.
        If away > limit + Math.Max(_probeDisplacement, If(ReturningToRoad, 12, 0)) Then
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
        ' Invert the reference projection in Ground. Comparing directions
        ' also works partway through a long stride, before its endpoint.
        Dim axes = FarmProjection.Axes(_selected.Value)
        Dim aimWest = axes.West, aimLateral = axes.Side
        Dim expected = Math.Sqrt(aimWest * aimWest + aimLateral * aimLateral)
        Dim shortProbe = _minimumScale.HasValue AndAlso Not CameraMeasured AndAlso expected <= _probeLength
        ' A four-unit recovery probe can round down to a 2-by-2 displacement
        ' at a closer zoom. Learn its direction before probing farther away.
        Dim minimum = If(ReturningToRoad AndAlso Not CameraMeasured, 2.0, If(shortProbe, _probeTravel, 3.0))
        If distance < minimum OrElse expected < 1 Then Return
        Dim ratio = distance / expected
        ' A settled, sufficiently long probe can still travel only a third of
        ' its projected distance at close zoom. Never infer this from a partial
        ' movement or replace a normal calibration on a single short slide.
        Dim closeView = If(CameraMeasured, _cameraScale <= CloseScale AndAlso ratio < 0.65, ratio <= CloseScale)
        If ratio > 1.65 OrElse ratio < FarmCameraGuide.MinimumScale OrElse
            (ratio < 0.45 AndAlso Not closeView) OrElse (closeView AndAlso (moving OrElse distance <= 3)) Then Return
        Dim measured = Math.Atan2(aimWest * lateral - aimLateral * west, aimWest * west + aimLateral * lateral)
        If Not moving AndAlso Not Recovering AndAlso distance > 3 AndAlso expected >= 4 AndAlso
            (closeView OrElse (ratio >= 0.75 AndAlso ratio <= 1.45)) Then
            _confirmedSteps?.Observe(previous, current, _selected.Value)
        End If
        ' A moving sample or a wall slide gives a direction, not a full stride.
        If (_minimumScale.HasValue OrElse closeView) AndAlso Not moving AndAlso expected >= 3 AndAlso
            (Not _cameraAngle.HasValue OrElse Math.Abs(Math.IEEERemainder(measured - _cameraAngle.Value, 2 * Math.PI)) < 0.32) Then
            Dim scale = If(closeView, Math.Min(ratio, CloseScale), Math.Clamp(ratio, _minimumScale.GetValueOrDefault(0.75), 1.45))
            _cameraScale = If(_cameraAngle.HasValue, (_cameraScale + scale) / 2, scale)
        End If
        If Not _cameraAngle.HasValue Then
            _cameraAngle = measured
            If _confirmedSteps IsNot Nothing AndAlso _confirmedSteps.Angle.HasValue Then
                _cameraScale = If(closeView, Math.Clamp(_confirmedSteps.Scale, FarmCameraGuide.MinimumScale, CloseScale),
                                  Math.Clamp(_confirmedSteps.Scale, _minimumScale.GetValueOrDefault(0.75), 1.45))
            End If
        Else
            ' Avoid learning a wall slide as a camera turn. Smooth tile rounding.
            Dim errorAngle = Math.IEEERemainder(measured - _cameraAngle.Value, 2 * Math.PI)
            If Math.Abs(errorAngle) <= Math.PI / 4 Then
                _cameraAngle = _cameraAngle.Value + 0.45 * errorAngle
                _alternateAngle = Nothing
            ElseIf _alternateAngle.HasValue AndAlso Math.Abs(Math.IEEERemainder(measured - _alternateAngle.Value, 2 * Math.PI)) < 0.32 Then
                ' Two independent displacements agree that the view has rotated.
                _cameraAngle = measured
                _cameraScale = If(closeView, Math.Min(ratio, CloseScale), 1.0)
                _confirmedSteps?.ResetView()
                _alternateAngle = Nothing
            Else
                _alternateAngle = measured
            End If
        End If
    End Sub

    Friend Overridable Sub Observe(previous As MapPoint, current As MapPoint, Optional moving As Boolean = False)
        Dim measuredBefore = CameraMeasured
        _shortStep = Not moving AndAlso FarmGround.ShortMove(previous, current)
        _probeDisplacement = If(Not measuredBefore AndAlso NearRoute(previous) AndAlso _selected.HasValue,
                                Math.Min(15, CInt(Math.Ceiling(RespawnPlan.Distance(previous, current)))), 0)
        MeasureCamera(previous, current, moving)
        Dim before = If(ReturningToRoad, RespawnPlan.Distance(previous, _rejoin.Value), Cost(previous))
        Dim remaining = If(ReturningToRoad, RespawnPlan.Distance(current, _rejoin.Value), Cost(current))
        _best = Math.Min(_best, before)
        _backstep = Nothing
        If ReturningToRoad AndAlso _selected.HasValue AndAlso remaining > before + 1 Then
            ' The camera may have turned, or we may have slid along a wall.
            ' Reverse the actual short click once before testing other angles.
            _backstep = New MapPoint(2 * FarmGround.Feet.X - _selected.Value.X, 2 * FarmGround.Feet.Y - _selected.Value.Y)
        End If
        ObserveRecovery(previous, current, moving, measuredBefore)
        ' A pair of close-view calibration probes may carry the character
        ' away from spawn. Judge the first steered move from the actual
        ' landing, without spending the obstacle budget on calibration.
        Dim calibrated = Not measuredBefore AndAlso CameraMeasured AndAlso _cameraScale <= CloseScale AndAlso
            _stepsWithoutProgress = 0 AndAlso Not ReturningToRoad
        If (remaining < _best OrElse calibrated) AndAlso Not _cycling Then
            _best = remaining
            _stepsWithoutProgress = 0
            _stalls = 0
            _round = 0
            _tried.Clear()
        Else
            ' Search directions cycle, but the retry count lasts until real progress.
            ' A short sidestep can change the next bearing without being a
            ' missed click. Keep obstacle history, including A-B-A reversals.
            _stepsWithoutProgress = If(_shortStep, 0L, _stepsWithoutProgress + 1)
            _lastStepMoved = previous <> current
            _stalls += 1
            If _selected.HasValue Then _tried.Add((previous, _selected.Value))
        End If
        _selected = Nothing
    End Sub

    Protected Sub ResetLegProgress(resetCamera As Boolean)
        _shortStep = False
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
        _confirmedSteps?.ResetView()
        _cameraScale = 1
        _alternateAngle = Nothing
    End Sub

    ' Rotate the desired world displacement into this respawn's camera.
    Protected Function Ground(west As Integer, lateral As Integer) As MapPoint
        Dim pixel = FarmProjection.Ground(west, lateral, _cameraAngle.GetValueOrDefault(), _cameraScale)
        If _cameraScale > CloseScale OrElse FarmGround.Clear(pixel) Then Return pixel
        ' Shorten an off-screen stride along the same bearing. Without this,
        ' a perfectly good forward choice is dropped in favor of a side step.
        Dim distance = RespawnPlan.Distance(pixel, FarmGround.Feet)
        For reach = 300 To FarmGround.MinimumClearance Step -10
            If reach >= distance Then Continue For
            Dim scale = _cameraScale * distance / reach
            Dim shorter = FarmProjection.Ground(west, lateral, _cameraAngle.GetValueOrDefault(), scale)
            If FarmGround.Clear(shorter) Then Return shorter
        Next
        Return pixel
    End Function

    Protected Overridable Function ApproachTarget(current As MapPoint) As MapPoint?
        Return Farm
    End Function

    ' A short final correction cannot just be stretched past the goal. Approach
    ' from a nearby point where both clicks clear the character. Only the first
    ' step is sent here. Fresh coordinates determine the actual next click.
    Private Sub AddApproach(choices As List(Of (Click As MapPoint, Action As String)), current As MapPoint,
                            mapPanel As Rectangle, hud As Rectangle, canExpose As Boolean)
        If Not CameraMeasured OrElse ReturningToRoad Then Return
        Dim target = ApproachTarget(current)
        If Not target.HasValue OrElse current = target.Value Then Return
        Dim west = current.X - target.Value.X, side = target.Value.Y - current.Y
        If west * west + side * side > 100 Then Return
        Dim direct = Ground(west, side)
        If RespawnPlan.Distance(direct, FarmGround.Feet) >= FarmGround.MinimumClearance AndAlso
            (canExpose OrElse Not mapPanel.Contains(direct)) Then Return
        Dim approaches As New List(Of (Click As MapPoint, Action As String))
        For Each stride In {8, 7, 6}
            For Each across In {0, 2, -2, 4, -4, 6, -6, 8, -8}
                If Math.Abs(across) > stride Then Continue For
                Dim along = CInt(Math.Sqrt(stride * stride - across * across))
                For Each offset In {along, -along}
                    Dim stepPoint = Ground(west - offset, side - across)
                    Dim finish = Ground(offset, across)
                    If Not FarmGround.Clear(stepPoint) OrElse Not FarmGround.Clear(finish) OrElse
                        hud.Contains(finish) OrElse (Not canExpose AndAlso mapPanel.Contains(finish)) Then Continue For
                    approaches.Add((stepPoint, "Making room for the next ground click"))
                Next
            Next
        Next
        choices.InsertRange(0, approaches)
    End Sub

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
        AddApproach(choices, current, mapPanel, hud, canExpose)
        AddRecoveryChoices(choices, current)
        If Not CameraMeasured AndAlso _shortStep Then
            ' A probe that moved only one to three tiles is inconclusive.
            ' Use wider ground once before trying the ordinary alternatives.
            choices.Insert(0, (New MapPoint(379, 397), CameraProbe))
            choices.Insert(1, (New MapPoint(645, 397), CameraProbe))
        End If
        For Each candidate In choices
            Dim click = candidate.Click
            If candidate.Action = CameraProbe OrElse RespawnPlan.Distance(click, FarmGround.Feet) < FarmGround.MinimumClearance Then
                click = FarmGround.DoubleOffset(click)
            End If
            If Not FarmGround.Clear(click) Then Continue For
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
                If _shortStep Then
                    _stepStatus = "Short step detected. " & candidate.Action
                ElseIf _stepsWithoutProgress > 0 Then
                    Dim reason = If(_lastStepMoved, "Moved without progress", "No movement")
                    _stepStatus = $"{reason} (retry {_stepsWithoutProgress}). {candidate.Action}"
                End If
                If _cycling AndAlso Not _shortStep Then _stepStatus = "Repeated route positions. " & _stepStatus
                If ReturningToRoad AndAlso Not candidate.Action.StartsWith("Off road", StringComparison.Ordinal) Then
                    _stepStatus = $"Off road. Returning to {_rejoin.Value.X} / {_rejoin.Value.Y}. " & _stepStatus
                End If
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
