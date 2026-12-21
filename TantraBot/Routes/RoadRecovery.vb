Imports MapPoint = System.Drawing.Point

Partial Friend MustInherit Class FarmRoadSteering
    Private _recoveryStage As Integer
    Private _cycling As Boolean
    Private Const SharedDetourAction As String = "Taking a previously verified detour"
    Protected Const StraightAhead As String = "Aiming farther along the road"
    Private _usingDetour, _suggestion As RoadDetour
    Private _madeProgress As Boolean
    Private _bestDistance As Double = Double.PositiveInfinity
    Private _lastSafe As MapPoint?
    Private _stageOrigin As MapPoint
    Private ReadOnly _recent As New Queue(Of MapPoint)
    Private ReadOnly _failed As New Queue(Of (Origin As MapPoint, Click As MapPoint, Attempt As Long))
    Private _attempt As Long
    Private _obstruction As MapPoint?
    Private _detours As FarmRouteStore.RoadDetourStore
    Private _candidate As RoadDetour
    Private ReadOnly _verified As New List(Of RoadDetour)

    Friend ReadOnly Property MadeProgress As Boolean
        Get
            Return _madeProgress
        End Get
    End Property

    ' A character can disconnect partway through a lateral move, still inside
    ' the broad steering corridor but outside the narrow recorded line.
    Friend Function OnSavedDetour(position As MapPoint) As Boolean
        If Not TypeOf Me Is WestboundSteering Then Return False
        Dim ground = ClosestGround(position)
        If Not ground.HasValue Then Return False
        Dim distance = RespawnPlan.Distance(position, ground.Value)
        If distance <= 3 OrElse distance > RejoinLimit() Then Return False
        For i = 0 To Road.Length - 1
            If i >= _legStart AndAlso i <= _legEnd Then Continue For
            If RespawnPlan.Distance(position, Road(i)) <= distance Then Return False
        Next
        Return True
    End Function

    Friend Sub ApplyRecoveryStage(seconds As Integer, current As MapPoint)
        If seconds = _recoveryStage Then Return
        Dim recalibrate = seconds >= 15 AndAlso _recoveryStage < 15
        _recoveryStage = seconds
        _stageOrigin = current
        If seconds = 0 Then
            _cycling = False
        ElseIf recalibrate Then
            ' Invalidate the old camera transform once, keeping the obstruction
            ' and failed bearings until the new camera produces displacement.
            _cameraAngle = Nothing
            _confirmedSteps?.ResetView()
            _cameraScale = 1
            _alternateAngle = Nothing
            _backstep = Nothing
        End If
        If seconds >= 25 AndAlso ReturningToRoad Then
            Dim nearest = ClosestGround(current)
            If nearest.HasValue Then _rejoin = nearest
        End If
    End Sub

    Friend Sub UseSharedDetours(gamesFolder As String, Optional earlierWalk As FarmRoadSteering = Nothing)
        If String.IsNullOrWhiteSpace(gamesFolder) Then Return
        _detours = New FarmRouteStore.RoadDetourStore(gamesFolder, MapName, Road)
        ' The Shambala portal starts a new camera and movement history. Carry
        ' only completed observations for this same character and exact route.
        If earlierWalk IsNot Nothing AndAlso earlierWalk.Owner = Owner AndAlso earlierWalk.MapName = MapName AndAlso
            earlierWalk.Road.SequenceEqual(Road) Then _verified.AddRange(earlierWalk._verified)
    End Sub

    Friend Sub ConfirmArrival()
        _confirmedSteps?.ConfirmArrival()
        If _detours Is Nothing OrElse _verified.Count = 0 Then Return
        _detours.Update(_verified)
        _verified.Clear()
    End Sub

    Private Sub BeginRecoveryLeg()
        _recent.Clear()
        _failed.Clear()
        _candidate = Nothing
        _obstruction = Nothing
        _usingDetour = Nothing
        _lastSafe = Nothing
        _bestDistance = Double.PositiveInfinity
        _madeProgress = False
        _cycling = False
        _recoveryStage = 0
    End Sub

    Private Sub ObserveRecovery(previous As MapPoint, current As MapPoint, moving As Boolean, measuredBefore As Boolean)
        _cycling = previous <> current AndAlso _recent.Contains(current)
        If previous <> current Then
            _recent.Enqueue(previous)
            If _recent.Count > 15 Then _recent.Dequeue()
        End If
        Dim before = RespawnPlan.Distance(previous, LegTarget)
        Dim after = RespawnPlan.Distance(current, LegTarget)
        _bestDistance = Math.Min(_bestDistance, before)
        _madeProgress = Not _cycling AndAlso after <= _bestDistance - 1 AndAlso NearRoute(current)
        If _madeProgress Then _bestDistance = after
        If Not _selected.HasValue Then Return
        If previous = current OrElse _cycling Then
            _obstruction = previous
            _failed.Enqueue((previous, _selected.Value, _attempt))
            If _failed.Count > 12 Then _failed.Dequeue()
        ElseIf _madeProgress AndAlso Not moving AndAlso InLane(previous, 3) Then
            _lastSafe = previous
        End If
        If _detours Is Nothing Then Return
        If _usingDetour IsNot Nothing Then
            If previous = current OrElse _cycling OrElse RespawnPlan.Distance(current, _usingDetour.Via) > 3 Then
                _verified.RemoveAll(Function(e) e.SameArea(_usingDetour))
                _detours.Update(Array.Empty(Of RoadDetour)(), _usingDetour)
            End If
            _usingDetour = Nothing
        End If
        If previous = current OrElse _cycling OrElse ReturningToRoad OrElse Not measuredBefore Then
            _candidate = Nothing
            Return
        End If
        If _candidate IsNot Nothing Then
            ' Seeing the sidestep alone is insufficient. The following move
            ' must return to the same road beyond the previous obstruction.
            If previous = _candidate.Via AndAlso after + 2 <= RespawnPlan.Distance(_candidate.Origin, LegTarget) AndAlso
                after < before AndAlso InLane(current, 3) Then
                _verified.RemoveAll(Function(entry) entry.SameArea(_candidate))
                _verified.Add(_candidate)
                If _verified.Count > 32 Then _verified.RemoveAt(0)
            End If
            _candidate = Nothing
        End If
        If Not moving AndAlso _obstruction.HasValue AndAlso previous = _obstruction.Value AndAlso
            SafeDetour(previous, current) Then
            _candidate = New RoadDetour With {.LegStart = _legStart, .LegEnd = _legEnd, .Origin = previous, .Via = current}
        End If
        _obstruction = Nothing
    End Sub

    Private Function InLane(point As MapPoint, width As Integer) As Boolean
        Dim roadPoint = ClosestGround(point)
        Return roadPoint.HasValue AndAlso RespawnPlan.Distance(point, roadPoint.Value) <= width
    End Function

    Private Function SafeDetour(origin As MapPoint, via As MapPoint) As Boolean
        Dim distance = RespawnPlan.Distance(origin, via)
        If distance < 2 OrElse distance > 8 OrElse Not InLane(origin, 4) Then Return False
        If MapName = ShambalaRoute.MapName AndAlso (ShambalaRoute.NearPortal(origin) OrElse ShambalaRoute.NearPortal(via)) Then Return False
        Return InLane(via, RecoveryLaneWidth(via.X))
    End Function

    Protected Overridable Function RecoveryLaneWidth(x As Integer) As Integer
        Return 5
    End Function

    Protected ReadOnly Property RepeatingPositions As Boolean
        Get
            Return _cycling
        End Get
    End Property

    Private Function RecentlyBlocked(current As MapPoint, click As MapPoint) As Boolean
        If Not _cycling AndAlso _recoveryStage < 3 Then Return False
        ' The camera may have moved a few pixels. Reject that same short
        ' bearing near the same obstruction, even across a sweep reset.
        Return _failed.Any(Function(f) _attempt - f.Attempt <= 14 AndAlso RespawnPlan.Distance(current, f.Origin) <= 1.5 AndAlso
            RespawnPlan.Distance(click, f.Click) <= 15)
    End Function

    Private Sub AddRecoveryChoices(choices As List(Of (Click As MapPoint, Action As String)), current As MapPoint)
        _attempt += 1
        _suggestion = Nothing
        If Not _obstruction.HasValue AndAlso Not _cycling AndAlso _recoveryStage < 3 Then Return
        Dim closest = ClosestGround(current)
        If Not closest.HasValue OrElse RejoinLimit() <= 0 Then Return
        If Not CameraMeasured Then
            If _recoveryStage >= 15 Then
                For i = 0 To 7
                    Dim angle = i * Math.PI / 4 + _round * Math.PI / 12
                    choices.Insert(i, (Ground(CInt(4 * Math.Cos(angle)), CInt(4 * Math.Sin(angle))), CameraProbe))
                Next
            End If
            Return
        End If
        Dim extra As New List(Of (Click As MapPoint, Action As String))
        If _detours IsNot Nothing AndAlso Not ReturningToRoad AndAlso _obstruction.HasValue AndAlso _recoveryStage < 60 Then
            _suggestion = _detours.Known.FirstOrDefault(Function(e) e.LegStart = _legStart AndAlso e.LegEnd = _legEnd AndAlso
                e.Expires > Date.UtcNow AndAlso RespawnPlan.Distance(current, e.Origin) <= 2 AndAlso
                SafeDetour(e.Origin, e.Via) AndAlso SafeDetour(current, e.Via))
            If _suggestion IsNot Nothing Then
                extra.Add((Ground(current.X - _suggestion.Via.X, _suggestion.Via.Y - current.Y), SharedDetourAction))
            End If
        End If
        Dim straight = _shortStep AndAlso choices.Count > 0 AndAlso choices(0).Action = StraightAhead
        If (_cycling AndAlso Not straight) OrElse _recoveryStage >= 3 Then
            Dim side = If((_failed.Count + _round) Mod 2 = 0, 1, -1)
            Dim goal = If(ReturningToRoad, closest.Value, LegTarget)
            Dim aim = Math.Atan2(goal.Y - current.Y, current.X - goal.X)
            If _recoveryStage >= 60 AndAlso _lastSafe.HasValue AndAlso current <> _lastSafe.Value Then
                Dim safe = _lastSafe.Value, scale = Math.Min(1.0, 5 / RespawnPlan.Distance(current, safe))
                extra.Add((Ground(CInt((current.X - safe.X) * scale), CInt((safe.Y - current.Y) * scale)), "Returning to last safe ground"))
            End If
            If _recoveryStage >= 25 Then
                ' A nearby point on the pending continuous segment can be
                ' reachable even if the first projection was occupied.
                Dim remaining = RespawnPlan.Distance(current, LegTarget)
                For Each point In Road.Skip(_legStart).Take(_legEnd - _legStart + 1).
                        OrderBy(Function(p) _recent.Contains(p)).
                        ThenBy(Function(p) RespawnPlan.Distance(p, LegTarget) >= remaining).
                        ThenBy(Function(p) RespawnPlan.Distance(current, p))
                    Dim distance = RespawnPlan.Distance(current, point)
                    If distance < 3 OrElse distance > RejoinLimit() Then Continue For
                    Dim scale = Math.Min(1.0, 8 / distance)
                    extra.Add((Ground(CInt((current.X - point.X) * scale), CInt((point.Y - current.Y) * scale)), "Trying another point on this leg"))
                    If extra.Count >= 4 Then Exit For
                Next
            End If
            Dim back = _recoveryStage >= 10 AndAlso RespawnPlan.Distance(_stageOrigin, current) < 2
            Dim angles = If(_recoveryStage >= 3 AndAlso _recoveryStage < 6, {20, -20}, {45, -45, 25, -25, 70, -70})
            For Each degrees In If(back, {145, -145, 65, -65}, angles)
                Dim angle = aim + side * degrees * Math.PI / 180
                Dim west = CInt(4 * Math.Cos(angle)), lateral = CInt(4 * Math.Sin(angle))
                Dim nextPoint As New MapPoint(current.X - west, current.Y + lateral)
                If Not InLane(nextPoint, Math.Max(RecoveryLaneWidth(nextPoint.X), CInt(RespawnPlan.Distance(current, closest.Value)))) Then Continue For
                extra.Add((Ground(west, lateral), If(Math.Abs(degrees) > 90, "Backing away from obstruction", "Trying a different angle")))
            Next
        End If
        choices.InsertRange(0, extra)
    End Sub
End Class
