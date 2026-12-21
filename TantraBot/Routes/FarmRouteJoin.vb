Imports MapPoint = System.Drawing.Point

' A join is an approach to a point on the route, never evidence that the
' character has reached that point. Only the ordinary arrival checks advance it.
Friend NotInheritable Class FarmRouteJoin
    Friend Const Radius As Integer = 60
    Friend ReadOnly Points As List(Of MapPoint)
    Friend ReadOnly Anchor As MapPoint
    Friend ReadOnly Index As Integer

    Private Sub New(points As List(Of MapPoint), anchor As MapPoint, index As Integer)
        Me.Points = points
        Me.Anchor = anchor
        Me.Index = index
    End Sub

    ' Keep the recorded order even if the route doubles back. A restart on an
    ' existing leg stays on its side of any portal or unrecorded crossing.
    Friend Shared Function Find(path As ReturnMap, position As MapPoint, Optional pending As Integer = -1) As FarmRouteJoin
        Dim source As New List(Of Integer)
        Dim points = path.WalkingWaypoints(source)
        If points.Count < 2 OrElse pending >= points.Count Then Return Nothing
        Dim first = 0, last = points.Count - 1
        If pending >= 0 Then
            For i = 1 To last
                If Not ReturnMap.IsManualGap(points(i - 1), points(i)) Then Continue For
                If i = pending Then Return Nothing
                If i > pending Then
                    last = i - 1
                    Exit For
                End If
                first = i
            Next
        End If

        Dim best As FarmRouteJoin = Nothing, distance As Double = Radius
        Dim raw = source(first), bestRaw = -1
        For i = first To last
            ' An inserted midpoint has no original index. Other waypoints
            ' terminate runs of one or more actual saved breadcrumbs.
            Dim generated = source(i) < 0
            For j = raw To If(generated, raw, source(i))
                Dim p = If(generated, points(i), path.Route(j))
                Dim d = RespawnPlan.Distance(position, p)
                If d > distance Then Continue For
                If d = distance AndAlso best IsNot Nothing AndAlso
                    (pending < 0 OrElse Math.Abs(i - pending) >= Math.Abs(best.Index - pending)) Then Continue For
                distance = d
                bestRaw = If(generated, -1, j)
                best = New FarmRouteJoin(points, p, i)
            Next
            If Not generated Then raw = source(i) + 1
        Next
        ' On a restart a compressed leg can have two almost equally close
        ' breadcrumbs on either side of the player. Prefer the one ahead,
        ' without leaving this leg, widening the join radius or skipping a turn.
        If pending >= 0 AndAlso bestRaw >= 0 AndAlso bestRaw < source(best.Index) AndAlso
            String.IsNullOrEmpty(path.RoadOwner) AndAlso distance > 1.5 Then
            Dim nextPoint = path.Route(bestRaw + 1)
            Dim dx = nextPoint.X - best.Anchor.X, dy = nextPoint.Y - best.Anchor.Y
            Dim along = (position.X - best.Anchor.X) * dx + (position.Y - best.Anchor.Y) * dy
            If along > 0 AndAlso along <= dx * dx + dy * dy AndAlso dx * dx + dy * dy <= 36 AndAlso
                RespawnPlan.Distance(position, nextPoint) <= Math.Min(Radius, distance + 2.5) Then
                Return New FarmRouteJoin(points, nextPoint, best.Index)
            End If
        End If
        Return best
    End Function
End Class

Partial Friend NotInheritable Class MapNavigator
    ' A raw breadcrumb may be between two generated waypoints. Only this
    ' approach may exceed the ordinary 30-unit leg limit.
    Private _joinTarget As MapPoint?
    Private _extraBreadcrumb As Boolean
    Private _retriedFrom As MapPoint?
    Private _retryReading As MapPoint?
    Private _retryReadAt As Long

    Private Sub RejoinAfterStall(current As MapPoint, sample As NavigationReading, now As Long, Optional reason As String = "")
        If reason = "" Then reason = _groundSteering.StepStatus(Nothing) & "."
        If sample Is Nothing OrElse _walkingFarm Is Nothing OrElse sample.MapName <> _playbackMap OrElse
            sample.Character <> _playbackOwner OrElse Not sample.RouteLayoutVerified OrElse Not sample.MapPanelVisible OrElse
            sample.OtherPanelOpen OrElse sample.Portal <> PortalView.None OrElse Not sample.InventoryInspected OrElse
            Not sample.Position.Equals(current) OrElse sample.Hp.GetValueOrDefault() <= 0 OrElse Not sample.Prompt.Equals(False) OrElse
            sample.OrdinaryDeathPrompt OrElse sample.CapturedAt <= 0 OrElse sample.CapturedAt > now OrElse now - sample.CapturedAt > FreshFarmSampleMs Then
            _retryReading = Nothing
            RouteStatus(reason & " Waiting for a clear map and character reading.")
            Return
        End If
        If Not _retryReading.Equals(current) OrElse sample.CapturedAt - _retryReadAt > FreshFarmSampleMs Then
            _retryReading = current
            _retryReadAt = sample.CapturedAt
            RouteStatus(reason & " Checking the nearest breadcrumb (1/2).")
            Return
        End If
        If sample.CapturedAt <= _retryReadAt Then Return
        _retryReading = Nothing
        Dim pending = PendingFarmIndex(_walkingFarm.WalkingWaypoints())
        Dim entry = If(pending >= 0, FarmRouteJoin.Find(_walkingFarm, current, pending), Nothing)
        If entry Is Nothing OrElse _retriedFrom.Equals(current) Then
            RouteStatus(reason & $" Waiting for a new position within {FarmRouteJoin.Radius} units of the route.")
            Return
        End If
        _retriedFrom = current
        CancelCoveredGroundStep()
        _groundSteering = New MapGroundSteering(farmRoute:=True) With {.Camera = _groundSteering.Camera}
        JoinFarmRoute(entry, current)
        _farmProgress.Retarget(_targets.Peek(), _targets.Count)
        RouteStatus(reason & $" Rejoining the nearest breadcrumb at {entry.Anchor.X} / {entry.Anchor.Y}.")
    End Sub

    Private Function JoinFarmRoute(join As FarmRouteJoin, current As MapPoint) As Boolean
        If join Is Nothing Then Return False
        Dim points = join.Points, index = join.Index
        Dim onAnchor = Distance(current, join.Anchor) <= ArrivalRadius
        Dim atWaypoint = join.Anchor = points(index)
        If index = 0 AndAlso ReturnMap.IsManualGap(points(0), points(1)) AndAlso Distance(current, join.Anchor) <= _walkingFarm.SpawnRadius Then onAnchor = True
        Dim afterGap = index > 0 AndAlso ReturnMap.IsManualGap(points(index - 1), points(index))
        Dim atEnd = _walkingFarm.AtFarm(current) AndAlso index = points.Count - 1
        _joinTarget = Nothing
        _extraBreadcrumb = False
        _recordedLegOrigin = Nothing
        If _transit IsNot Nothing AndAlso index >= points.IndexOf(ShambalaRoute.Landing) Then _transit = Nothing

        If _roadSteering IsNot Nothing Then
            If index = 0 Then
                index = 1
                _roadSteering.StartAtSpawn(current)
            Else
                If index < points.Count - 1 AndAlso atWaypoint AndAlso
                    (afterGap OrElse (onAnchor AndAlso Not ReturnMap.IsManualGap(points(index), points(index + 1)))) Then index += 1
                If Not atEnd AndAlso Not _roadSteering.StartAtBreadcrumb(current, join.Anchor, points(index - 1), points(index)) Then Return False
            End If
            _recordedLegOrigin = points(index - 1)
            _targets = New Queue(Of MapPoint)(points.Skip(index))
        Else
            If atEnd Then
                _targets = New Queue(Of MapPoint)({points.Last()})
            ElseIf onAnchor AndAlso (Not atWaypoint OrElse index < points.Count - 1) Then
                _recordedLegOrigin = join.Anchor
                If atWaypoint Then index += 1
                _targets = New Queue(Of MapPoint)(points.Skip(index))
            Else
                _joinTarget = join.Anchor
                _extraBreadcrumb = Not atWaypoint
                _targets = New Queue(Of MapPoint)()
                If _extraBreadcrumb Then _targets.Enqueue(join.Anchor)
                For i = index To points.Count - 1
                    _targets.Enqueue(points(i))
                Next
            End If
        End If
        Return True
    End Function

    Private Sub BeginJoinedTrail(mapName As String, character As String, join As FarmRouteJoin)
        BeginPlaybackTrail(mapName, _walkingFarm.Route, character)
        _waypointTotal = Math.Max(_targets.Count, join.Points.Count - 1)
    End Sub

    Private Function PendingFarmIndex(points As List(Of MapPoint)) As Integer
        Dim index = points.Count - _targets.Count + If(_extraBreadcrumb, 1, 0)
        If index < 0 OrElse index >= points.Count Then Return -1
        If points(index) <> _targets.ElementAt(If(_extraBreadcrumb, 1, 0)) Then Return -1
        Return index
    End Function
End Class
