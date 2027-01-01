Imports MapPoint = System.Drawing.Point

' Learn elapsed time per world unit from complete movements only. Capture
' cadence reflects slow frames and UI load without assuming a fixed FPS.
Friend NotInheritable Class FarmPace
    Private _last As Long
    Private _interval As Double = 200
    Private _perUnit As Double = 75
    Private _stride As Double = 5
    Private _measured As Boolean

    Friend Sub Frame(stamp As Long)
        If stamp <= _last Then Return
        Dim delta = stamp - _last
        If _last > 0 AndAlso delta <= 1000 Then _interval = 0.75 * _interval + 0.25 * delta
        _last = stamp
    End Sub

    Friend Sub Sent(stride As Double)
        _stride = Math.Clamp(stride, 3, 15)
    End Sub

    Friend Sub Landed(distance As Double, elapsed As Long)
        If distance <= 3 OrElse distance > 25 OrElse elapsed < 400 OrElse elapsed > 5000 Then Return
        Dim duration = Math.Clamp((elapsed - SettleMs - 180) / distance, 35, 180)
        _perUnit = If(_measured, 0.65 * _perUnit + 0.35 * duration, duration)
        _measured = True
    End Sub

    Friend ReadOnly Property SettleMs As Integer
        Get
            Return If(_measured, CInt(Math.Clamp(2 * _interval, 300, 650)), 500)
        End Get
    End Property

    Friend ReadOnly Property MinimumMs As Integer
        Get
            Return If(_measured, CInt(Math.Clamp(220 + _stride * _perUnit * 0.7 + _interval, 650, 1650)), 900)
        End Get
    End Property

    Friend ReadOnly Property NoMoveMs As Integer
        Get
            Return Math.Max(1800, MinimumMs + 450)
        End Get
    End Property
End Class

Partial Friend NotInheritable Class MapNavigator
    ' Recovery can aim a few units past a blocked point, but the queue
    ' advances only after a real, verified crossing of the straight section.
    Friend Shared Function BeyondObstruction(current As MapPoint, origin As MapPoint?, target As MapPoint,
                                             following As MapPoint?, mapName As String) As MapPoint?
        If Not following.HasValue OrElse Not origin.HasValue OrElse
            Not FarmCameraGuide.Straight(origin, target, following.Value) OrElse
            Distance(current, target) > 9 OrElse Not ReturnMap.OnWalkingLeg(origin.Value, target, current) Then Return Nothing
        Dim length = Distance(target, following.Value)
        If length < 5 Then Return Nothing
        Dim fraction = Math.Min(6 / length, 1.0)
        Dim aim As New MapPoint(CInt(target.X + fraction * (following.Value.X - target.X)),
                                CInt(target.Y + fraction * (following.Value.Y - target.Y)))
        If mapName = ShambalaRoute.MapName AndAlso {target, aim, following.Value}.Any(AddressOf ShambalaRoute.NearPortal) Then Return Nothing
        Return aim
    End Function

    Private Function RestartStalledFarm(current As MapPoint, sample As NavigationReading, now As Long) As Boolean
        Dim seconds = _farmProgress.StalledSeconds
        If seconds < 25 OrElse _transit IsNot Nothing OrElse now - _stillSince < 500 Then Return False
        Dim stage = If(seconds >= 60, 60, If(seconds >= 40, 40, 25))
        If stage <= _replannedAt Then Return False
        If Not ReadyForRoadStep(sample, current) OrElse sample.OtherPanelOpen OrElse Not sample.Inventory.IsEmpty OrElse
            Not sample.Prompt.Equals(False) OrElse sample.OrdinaryDeathPrompt Then Return False
        If stage < 60 Then
            _replannedAt = stage
            If _groundSteering.FarmAttemptsExhausted Then _groundSteering.ResetLeg()
            Return False
        End If
        ' Recheck two independent readings before rebuilding from here.
        ' Preserve the original timeout and the current side of any gap.
        _retriedFrom = Nothing
        RejoinAfterStall(current, sample, now, "Restarting from the current position.")
        If Not _retryReading.HasValue Then _replannedAt = stage
        Return True
    End Function

    Private Async Function AdvanceRecordedFarm(sample As NavigationReading, current As MapPoint,
                                               target As MapPoint, now As Long, hud As Rectangle) As Task
        If Not ReadyForRoadStep(sample, current) Then
            RouteStatus(RouteInputWait(sample))
            Return
        End If
        Dim guide = _groundSteering.Camera
        guide.StartLeg(_recordedLegOrigin, target)
        _obstacles.StartLeg(_recordedLegOrigin, target)
        Dim following As MapPoint? = Nothing, beyond As MapPoint? = Nothing
        If _targets.Count > 1 Then following = _targets.ElementAt(1)
        If _targets.Count > 2 Then beyond = _targets.ElementAt(2)
        _obstacles.CancelAim()
        guide.RecoveryAim = If(_transit Is Nothing AndAlso _playbackMap <> ShambalaRoute.MapName,
                               FarmCameraGuide.ForwardRejoin(current, _recordedLegOrigin, _targets, _obstacles.RejoinLead),
                               FarmCameraGuide.ForwardRejoin(current, _recordedLegOrigin, target, following, beyond))
        guide.RecoveryStatus = "Rejoining the road ahead"
        Dim seconds = _farmProgress.StalledSeconds
        If guide.Angle.HasValue AndAlso Not guide.RecoveryAim.HasValue AndAlso _obstacles.NeedsDetour Then
            If seconds >= 25 AndAlso seconds < 40 Then
                guide.RecoveryAim = BeyondObstruction(current, _recordedLegOrigin, target, following, _playbackMap)
                guide.RecoveryStatus = "Trying clear ground beyond the blocked waypoint"
            End If
            If Not guide.RecoveryAim.HasValue Then
                guide.RecoveryAim = _obstacles.Choose(current, seconds, following)
                guide.RecoveryStatus = _obstacles.Status
            End If
        End If
        ' Recompute on the verified frame after moving the map. A preview
        ' cannot authorize an old click or change the camera estimate.
        _groundAfterDrag = Nothing
        Dim panel As Func(Of MapPoint, Boolean) = Function(p) hud.Contains(p) OrElse PanelCoversGround(sample, p)
        Dim blocked As Func(Of MapPoint, Boolean) = Function(p) sample.MapPanel.Contains(p) OrElse panel(p)
        Dim selected As MapPoint? = Nothing
        ' A confirming click or a probe out of a dead end may be under the
        ' map. Uncover it instead of repeatedly choosing the exposed side.
        Dim needsBearing = guide.HasBearing OrElse guide.TryOppositeSide
        If Not needsBearing Then selected = guide.Choose(current, target, following, blocked)
        If Not selected.HasValue AndAlso Not sample.CompactMapVisible Then
            Dim ideal = guide.Choose(current, target, following, panel)
            If ideal.HasValue AndAlso sample.MapPanel.Contains(ideal.Value) Then
                If Not _adaptiveDrags.Contains(current) AndAlso
                    Await TryMoveExpandedMap(sample, current, ideal.Value, now, executeClick:=True) Then Return
                selected = guide.Choose(current, target, following, blocked)
                ' A sideways click just to avoid the map can put the player
                ' on the wrong side of a fence. Use the verified one-step
                ' map hide only when dragging and a close bearing both fail.
                If needsBearing AndAlso _capture IsNot Nothing AndAlso _transit Is Nothing AndAlso
                    sample.Inventory.IsEmpty AndAlso sample.Prompt.Equals(False) AndAlso Not sample.OrdinaryDeathPrompt AndAlso
                    Not FarmCameraGuide.SimilarBearing(ideal.Value, selected) Then
                    _adaptiveDrags.Add(current)
                    If Not Await ExposeRoadGround(sample, current, ideal.Value) Then Return
                    Await SendGroundStep(current, ideal.Value, Environment.TickCount64, sample)
                    Return
                End If
            Else
                selected = ideal
            End If
        End If
        If Not selected.HasValue Then selected = guide.Choose(current, target, following, blocked)
        If Not selected.HasValue Then
            selected = guide.Choose(current, target, following, Function(p) hud.Contains(p) OrElse sample.MapPanel.Contains(p))
        End If
        If Not selected.HasValue Then
            RouteStatus("Waiting for exposed ground. The map or a panel is blocking the next click.")
            Return
        End If
        If HoldForInventory(sample, now, selected) OrElse HoldForGroundPanel(sample, selected.Value, current, now) Then Return
        Await SendGroundStep(current, selected.Value, now, sample)
    End Function
End Class
