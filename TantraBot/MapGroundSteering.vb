Imports MapPoint = System.Drawing.Point

' Each game window measures its current camera from settled coordinate changes after its own ground clicks.
Friend NotInheritable Class MapGroundSteering
    Private Const NoProgressLimit As Integer = 8
    ' This uncovered point produced an eleven-unit level step on the Jina camera.
    Private Shared ReadOnly FarWestGround As New MapPoint(684, 399)
    Private Shared ReadOnly WestProbe As New MapPoint(590, 298)
    Private Shared ReadOnly ShortWestProbe As New MapPoint(561, 341)
    Private Shared ReadOnly Choices As (Click As MapPoint, Delta As MapPoint)() = {
        (New MapPoint(420, 405), New MapPoint(5, 0)),
        (New MapPoint(603, 405), New MapPoint(-5, 0)),
        (New MapPoint(641, 399), New MapPoint(-6, 0)),
        (New MapPoint(666, 399), New MapPoint(-7, 0)),
        (FarWestGround, New MapPoint(-11, 0)),
        (New MapPoint(573, 381), New MapPoint(-5, 4)),
        (New MapPoint(477, 374), New MapPoint(3, 5)),
        (New MapPoint(430, 375), New MapPoint(7, 6)),
        (New MapPoint(590, 375), New MapPoint(-6, 6)),
        (New MapPoint(496, 373), New MapPoint(2, 2)),
        (New MapPoint(495, 506), New MapPoint(-1, -1)),
        (New MapPoint(474, 438), New MapPoint(0, -1)),
        (New MapPoint(473, 376), New MapPoint(2, 1)),
        (New MapPoint(546, 449), New MapPoint(-1, 0)),
        (New MapPoint(548, 376), New MapPoint(0, 2)),
        (New MapPoint(650, 540), New MapPoint(-4, -7)),
        (New MapPoint(538, 535), New MapPoint(-1, -7)),
        (New MapPoint(458, 540), New MapPoint(0, -2)),
        (New MapPoint(535, 405), New MapPoint(-1, 0)),
        (New MapPoint(491, 405), New MapPoint(1, 0)),
        (New MapPoint(512, 388), New MapPoint(0, 2)),
        (New MapPoint(512, 420), New MapPoint(0, -2)),
        (WestProbe, New MapPoint(-4, 0)), (ShortWestProbe, New MapPoint(-2, 0))}

    Private ReadOnly _measured As New Dictionary(Of MapPoint, SizeF)
    Private ReadOnly _stalls As New Dictionary(Of MapPoint, MapPoint)
    Private ReadOnly _visited As New HashSet(Of MapPoint)
    Private _origin As MapPoint
    Private _waypoint As MapPoint?
    Private _correctionAim As MapPoint?
    Private _bestCost As Double
    Private _withoutProgress As Integer
    Private _lastStepMoved As Boolean
    Private _allCovered As Boolean
    Private _lastClick As MapPoint?
    Private ReadOnly _triedWestProbes As New HashSet(Of MapPoint)
    Friend Property NeedsSecondWestProbe As Boolean
    Private _cosScale As Single = 1
    Private _sinScale As Single

    Friend Sub ResetLeg()
        _waypoint = Nothing
        _correctionAim = Nothing
        _lastClick = Nothing
        NeedsSecondWestProbe = False
        _stalls.Clear()
        _visited.Clear()
    End Sub

    Friend Function Tracking(target As MapPoint) As Boolean
        Return _waypoint.HasValue AndAlso _waypoint.Value = target
    End Function

    ' Use the character's observed camera when parking the map. A hypothetical step along
    ' the recorded leg must not mark the real walker as having visited that position.
    Private Function CalibratedCopy() As MapGroundSteering
        Dim direction As New MapGroundSteering With {._cosScale = _cosScale, ._sinScale = _sinScale}
        For Each reading In _measured
            direction._measured.Add(reading.Key, reading.Value)
        Next
        Return direction
    End Function

    Friend Function PreferredForLeg(origin As MapPoint, target As MapPoint, covered As Func(Of MapPoint, Boolean)) As MapPoint?
        Return CalibratedCopy().Choose(origin, target, covered)
    End Function

    Private Function CopyForRoad(target As MapPoint) As MapGroundSteering
        Dim alternate = CalibratedCopy()
        alternate.StartLeg(_origin, target)
        For Each stall In _stalls
            alternate._stalls.Add(stall.Key, stall.Value)
        Next
        alternate._visited.UnionWith(_visited)
        Return alternate
    End Function

    Friend Function CorrectionBehindMap(current As MapPoint, target As MapPoint, canExpose As Func(Of MapPoint, Boolean)) As MapPoint?
        Dim alternate = CopyForRoad(target)
        Return alternate.Choose(current, target, Function(p) Not canExpose(p))
    End Function

    Friend Function MeasuredRoadStep(current As MapPoint, target As MapPoint, available As Func(Of MapPoint, Boolean)) As MapPoint?
        If _measured.Count < 2 OrElse Not Tracking(target) OrElse _withoutProgress >= NoProgressLimit Then Return Nothing
        Dim road = CopyForRoad(target)
        Return road.Choose(current, target, Function(p) Not _measured.ContainsKey(p) OrElse Not available(p))
    End Function

    Friend Function NeedsMeasuredCorrection(current As MapPoint, candidate As MapPoint?) As Boolean
        If Not candidate.HasValue OrElse Not _waypoint.HasValue Then Return True
        Dim offset = CrossTrack(current.X, current.Y)
        If offset < 1.5 Then Return False
        Dim delta As SizeF
        Return Not _measured.TryGetValue(candidate.Value, delta) OrElse CrossTrack(current.X + delta.Width, current.Y + delta.Height) > offset + 0.5
    End Function

    Friend Function NextWestProbe(current As MapPoint, target As MapPoint, Optional knownMapCamera As Boolean = False) As MapPoint?
        If target.X >= current.X - 2 OrElse Math.Abs(target.Y - current.Y) * 2 > current.X - target.X Then Return Nothing
        ' The projection came from a camera where the two upper-left clicks actually
        ' move north. A different character must supply compatible settled readings.
        Dim up As SizeF
        Dim knownNorth = (_measured.TryGetValue(New MapPoint(477, 374), up) OrElse _measured.TryGetValue(New MapPoint(496, 373), up)) AndAlso
            up.Height >= 0.75 AndAlso Math.Abs(up.Width) <= 1.5
        If Not knownNorth AndAlso Not knownMapCamera Then Return Nothing
        Dim candidates = If(current.X - target.X >= 6, {WestProbe, ShortWestProbe}, {ShortWestProbe, WestProbe})
        For Each probe In candidates
            If Not _triedWestProbes.Contains(probe) AndAlso Not _measured.ContainsKey(probe) Then Return probe
        Next
        Return Nothing
    End Function

    Friend Function NeedsLevelWestProbe(current As MapPoint, target As MapPoint) As Boolean
        If Not Tracking(target) OrElse current = _origin OrElse current.X - target.X < 6 OrElse CrossTrack(current.X, current.Y) > 1.05 Then Return False
        Return Not _measured.Values.Any(Function(d) d.Width < -1.5 AndAlso Math.Abs(d.Height) <= 0.75)
    End Function

    Friend Function OffsetFromRoad(current As MapPoint) As Double
        Return SignedCrossTrack(current.X, current.Y)
    End Function

    Friend Function CorrectionAim(current As MapPoint) As MapPoint
        Dim target = _waypoint.Value, length = RespawnPlan.Distance(_origin, target)
        If length = 0 Then Return target
        Dim dx = (target.X - _origin.X) / length, dy = (target.Y - _origin.Y) / length
        Dim offset = OffsetFromRoad(current)
        ' Verify the centerline before committing to the main lane again. A short target
        ' on its far side keeps a small correction from prematurely aiming down the road.
        Dim side = offset + Math.Sign(offset) * 2
        Return New MapPoint(CInt(current.X + 4 * dx + dy * side), CInt(current.Y + 4 * dy - dx * side))
    End Function

    Friend Function ProjectsOntoRoad(click As MapPoint?, current As MapPoint, target As MapPoint) As Boolean
        Dim delta As SizeF
        If Not click.HasValue OrElse Not _measured.TryGetValue(click.Value, delta) Then Return False
        Dim x = current.X + delta.Width, y = current.Y + delta.Height
        Return CrossTrack(x,y) <= 1.5 AndAlso Math.Sqrt((target.X - x) ^ 2 + (target.Y - y) ^ 2) < RespawnPlan.Distance(current,target) - 0.5
    End Function

    Friend Function CalibratedWestTakeoff(current As MapPoint, target As MapPoint) As MapPoint?
        If current.X - target.X < 3 OrElse Math.Abs(target.Y - current.Y) * 2 > current.X - target.X Then Return Nothing
        Dim best As MapPoint? = Nothing, bestDistance = RespawnPlan.Distance(current, target) - 0.5
        For Each click In {WestProbe, ShortWestProbe}
            Dim stall As MapPoint, delta As SizeF
            If _stalls.TryGetValue(click, stall) AndAlso RespawnPlan.Distance(current, stall) < 6 Then Continue For
            If Not _measured.TryGetValue(click, delta) OrElse delta.Width > -2 OrElse Math.Abs(delta.Height) > 0.75 Then Continue For
            Dim x = current.X + delta.Width, y = current.Y + delta.Height
            Dim remaining = Math.Sqrt((target.X - x) ^ 2 + (target.Y - y) ^ 2)
            If CrossTrack(x, y) <= 2.25 AndAlso remaining < bestDistance Then
                bestDistance = remaining
                best = click
            End If
        Next
        Return best
    End Function

    Friend Function RoadTakeoff(current As MapPoint, target As MapPoint, primary As MapPoint?, covered As Func(Of MapPoint, Boolean)) As MapPoint?
        ' Corrective clicks can rotate estimates for all unmeasured ground. Return to the
        ' established road using a verified forward pixel or one trial of the original lane.
        Dim selected As MapPoint? = Nothing, best = RespawnPlan.Distance(current, target) - 0.5
        For Each entry In _measured
            If covered(entry.Key) Then Continue For
            Dim stall As MapPoint
            If _stalls.TryGetValue(entry.Key, stall) AndAlso RespawnPlan.Distance(current, stall) < 6 Then Continue For
            Dim x = current.X + entry.Value.Width, y = current.Y + entry.Value.Height
            If CrossTrack(x, y) > 2.25 Then Continue For
            Dim remaining = Math.Sqrt((target.X - x) ^ 2 + (target.Y - y) ^ 2)
            If remaining < best Then
                best = remaining
                selected = entry.Key
            End If
        Next
        If selected.HasValue Then Return selected
        If primary.HasValue AndAlso Not covered(primary.Value) Then Return primary
        Return Nothing
    End Function

    Friend Sub GroundExposed()
        _withoutProgress = 0
        _bestCost = Double.PositiveInfinity
        _lastClick = Nothing
        ' Keep measured stalls and visited positions. Newly exposed pixels have their own history.
    End Sub

    Friend Sub StartLeg(origin As MapPoint, target As MapPoint)
        If Tracking(target) AndAlso _origin = origin Then Return
        ResetLeg()
        _origin = origin
        _waypoint = target
        _bestCost = Double.PositiveInfinity
        _withoutProgress = 0
    End Sub

    Private Function CrossTrack(x As Double, y As Double) As Double
        Return Math.Abs(SignedCrossTrack(x, y))
    End Function

    Private Function SignedCrossTrack(x As Double, y As Double) As Double
        Dim target = _waypoint.Value
        Dim dx = target.X - _origin.X, dy = target.Y - _origin.Y
        Dim length = Math.Sqrt(CDbl(dx) * dx + CDbl(dy) * dy)
        If length = 0 Then Return 0
        Return (dx * (y - _origin.Y) - dy * (x - _origin.X)) / length
    End Function

    Private Function PathCost(remaining As Double, lateral As Double) As Double
        If _correctionAim.HasValue Then Return remaining + 0.25 * lateral
        Return remaining + 0.5 * lateral + 3 * Math.Max(0, lateral - 1.5)
    End Function

    Friend Function Choose(current As MapPoint, target As MapPoint, covered As Func(Of MapPoint, Boolean), Optional correctionAim As MapPoint? = Nothing) As MapPoint?
        If Not Tracking(target) Then StartLeg(current, target)
        If Not Nullable.Equals(correctionAim, _correctionAim) Then
            GroundExposed()
            _correctionAim = correctionAim
        End If
        target = correctionAim.GetValueOrDefault(target)
        Dim distance = RespawnPlan.Distance(current, target)
        Dim lateral = CrossTrack(current.X, current.Y)
        Dim currentCost = PathCost(distance, lateral)
        _bestCost = Math.Min(_bestCost, currentCost)
        If _withoutProgress >= NoProgressLimit Then Return Nothing
        _visited.Add(current)
        Dim best As MapPoint? = Nothing, intermediate As MapPoint? = Nothing, probe As MapPoint? = Nothing
        Dim levelWest As MapPoint? = Nothing, levelWestCost = Double.PositiveInfinity
        Dim bestScore = Double.PositiveInfinity, intermediateScore = Double.PositiveInfinity, probeScore = Double.PositiveInfinity
        _allCovered = True
        For Each choice In Choices
            If covered IsNot Nothing AndAlso covered(choice.Click) Then Continue For
            _allCovered = False
            Dim stalled As MapPoint
            If _stalls.TryGetValue(choice.Click, stalled) AndAlso RespawnPlan.Distance(stalled, current) < 6 Then Continue For
            Dim delta As SizeF
            Dim measured = _measured.TryGetValue(choice.Click, delta)
            If Not measured AndAlso (choice.Click = WestProbe OrElse choice.Click = ShortWestProbe) Then Continue For
            If Not measured Then
                delta = New SizeF(choice.Delta.X * _cosScale - choice.Delta.Y * _sinScale,
                                  choice.Delta.X * _sinScale + choice.Delta.Y * _cosScale)
            End If
            Dim nextX = current.X + delta.Width, nextY = current.Y + delta.Height
            Dim remaining = Math.Sqrt((target.X - nextX) ^ 2 + (target.Y - nextY) ^ 2)
            Dim nextLateral = CrossTrack(nextX, nextY)
            ' Once outside the road, only try movements predicted to bring the character back.
            Dim rejoining = lateral > 2.5 AndAlso nextLateral < lateral - 0.25
            If lateral > 2.5 AndAlso Not rejoining Then
                ' A short calibrated pair can cross the centerline and rejoin it on the
                ' second step, as at 258/815 -> 261/821 -> 255/817 on the Jina road.
                If measured AndAlso nextLateral <= 3 AndAlso SignedCrossTrack(current.X, current.Y) * SignedCrossTrack(nextX, nextY) < 0 AndAlso
                        Not _visited.Contains(New MapPoint(CInt(nextX), CInt(nextY))) Then
                    Dim secondScore = FollowupCost(nextX, nextY, nextLateral, covered)
                    If secondScore < currentCost - 0.5 AndAlso secondScore < intermediateScore Then
                        intermediate = choice.Click
                        intermediateScore = secondScore
                    End If
                End If
                Continue For
            End If
            If nextLateral > Math.Max(3, lateral) Then Continue For
            Dim repeats = _visited.Contains(New MapPoint(CInt(nextX), CInt(nextY)))
            If repeats AndAlso Not rejoining Then Continue For
            Dim stepSize = Math.Sqrt(delta.Width ^ 2 + delta.Height ^ 2)
            Dim cost = PathCost(remaining, nextLateral)
            ' A verified level trial can serve consecutive westbound legs. A farther
            ' unmeasured screen point may slide south at the next wall on the same road.
            If measured AndAlso Not correctionAim.HasValue AndAlso (choice.Click = WestProbe OrElse choice.Click = ShortWestProbe) AndAlso
                current.X - target.X >= 3 AndAlso Math.Abs(target.Y - current.Y) * 2 <= current.X - target.X AndAlso delta.Width <= -2 AndAlso
                Math.Abs(delta.Height) <= 0.75 AndAlso nextLateral <= 2.25 AndAlso cost < currentCost - 0.5 AndAlso cost < levelWestCost Then
                levelWest = choice.Click
                levelWestCost = cost
            End If
            ' Prefer confirmed movement and test nearby ground before more distant, unmeasured clicks.
            Dim longProbe = choice.Click <> FarWestGround OrElse distance < 11
            Dim score = cost + If(measured, 0, 0.75 + If(longProbe, 1.15 * Math.Max(0, stepSize - 5), 0))
            If (cost < currentCost - 0.1 OrElse rejoining) AndAlso score < bestScore Then
                bestScore = score
                best = choice.Click
            ElseIf measured AndAlso Not best.HasValue AndAlso stepSize <= 6 AndAlso cost <= currentCost + 6 Then
                Dim secondScore = FollowupCost(nextX, nextY, nextLateral, covered)
                If secondScore < currentCost - 0.5 AndAlso secondScore < intermediateScore Then
                    intermediateScore = secondScore
                    intermediate = choice.Click
                End If
            ElseIf Not measured AndAlso score < probeScore AndAlso stepSize <= Math.Min(6, Math.Max(4, distance)) Then
                probeScore = score
                probe = choice.Click
            End If
        Next
        If levelWest.HasValue AndAlso (Not best.HasValue OrElse Not _measured.ContainsKey(best.Value)) Then Return levelWest
        If best.HasValue Then Return best
        If intermediate.HasValue Then Return intermediate
        ' A short probe may reveal a rotated camera, but keep such probes local to the last good position.
        Return If(currentCost <= _bestCost + 5 OrElse lateral > 2.5, probe, Nothing)
    End Function

    ' The navigator can substitute a measured step after moving a panel.
    ' Describe that final click, not an earlier candidate.
    Friend Function StepStatus(click As MapPoint?) As String
        If Not click.HasValue Then
            If _withoutProgress >= NoProgressLimit Then Return $"No progress after {_withoutProgress} ground clicks"
            If _allCovered Then Return "The map or a panel covers all ground clicks"
            If _withoutProgress > 0 Then Return $"No clear direction left after {_withoutProgress} unsuccessful " & If(_withoutProgress = 1, "click", "clicks")
            Return "No clear direction toward the waypoint"
        End If
        Dim action As String
        If _correctionAim.HasValue Then
            action = "Rejoining the road"
        ElseIf _measured.ContainsKey(click.Value) Then
            action = "Following a measured direction"
        Else
            action = "Testing a new direction"
        End If
        If _withoutProgress = 0 Then Return action
        Dim reason = If(_lastStepMoved, "Moved without progress", "No movement")
        Return $"{reason} (retry {_withoutProgress}). {action}"
    End Function

    ' Two calibrated diagonals can follow a narrow road even when neither first step alone improves its cost.
    Private Function FollowupCost(x As Single, y As Single, lateral As Double, covered As Func(Of MapPoint, Boolean)) As Double
        Dim best = Double.PositiveInfinity, target = _correctionAim.GetValueOrDefault(_waypoint.Value)
        For Each movement In _measured
            If covered IsNot Nothing AndAlso covered(movement.Key) Then Continue For
            Dim priorStall As MapPoint
            If _stalls.TryGetValue(movement.Key, priorStall) AndAlso RespawnPlan.Distance(priorStall, New MapPoint(CInt(x), CInt(y))) < 6 Then Continue For
            Dim endX = x + movement.Value.Width, endY = y + movement.Value.Height
            Dim cross = CrossTrack(endX, endY)
            If cross > 3 OrElse (lateral > 2.5 AndAlso cross >= lateral - 0.25) Then Continue For
            If _visited.Contains(New MapPoint(CInt(endX), CInt(endY))) Then Continue For
            Dim distance = Math.Sqrt((target.X - endX) ^ 2 + (target.Y - endY) ^ 2)
            best = Math.Min(best, PathCost(distance, cross))
        Next
        Return best
    End Function

    Friend Sub Sent(click As MapPoint)
        _lastClick = click
        If click = WestProbe OrElse click = ShortWestProbe Then _triedWestProbes.Add(click)
    End Sub

    Friend Sub Observe(previous As MapPoint, current As MapPoint)
        If Not _lastClick.HasValue OrElse Not _waypoint.HasValue Then Return
        Dim click = _lastClick.Value, target = _correctionAim.GetValueOrDefault(_waypoint.Value)
        _lastClick = Nothing
        Dim westTrial = click = WestProbe OrElse click = ShortWestProbe
        NeedsSecondWestProbe = westTrial AndAlso (previous.X <= current.X OrElse CrossTrack(current.X, current.Y) > Math.Max(2.5, CrossTrack(previous.X, previous.Y) + 0.5))
        Dim after = PathCost(RespawnPlan.Distance(current, target), CrossTrack(current.X, current.Y))
        _lastStepMoved = current <> previous
        If current <> previous Then
            Dim actual As New SizeF(current.X - previous.X, current.Y - previous.Y)
            Dim prior As SizeF
            If _measured.TryGetValue(click, prior) AndAlso Math.Abs(prior.Width - actual.Width) <= 1 AndAlso Math.Abs(prior.Height - actual.Height) <= 1 Then
                actual = New SizeF((prior.Width + actual.Width) / 2, (prior.Height + actual.Height) / 2)
            End If
            _measured(click) = actual
            ' Other points are still estimates. Rotate their initial directions toward the observed camera axes.
            Dim original = Choices.First(Function(choice) choice.Click = click).Delta
            Dim square = original.X * original.X + original.Y * original.Y
            Dim actualSquare = actual.Width * actual.Width + actual.Height * actual.Height
            ' A one-unit slide against a wall calibrates only that pixel. It cannot
            ' distinguish the camera direction from coordinate rounding or collision.
            If Not westTrial AndAlso actualSquare >= 4 AndAlso actualSquare >= 0.12 * square Then
                Dim cosScale = (actual.Width * original.X + actual.Height * original.Y) / square
                Dim sinScale = (actual.Height * original.X - actual.Width * original.Y) / square
                Dim scale = Math.Sqrt(cosScale * cosScale + sinScale * sinScale)
                Dim limit = CSng(Math.Clamp(scale, 0.5, 3) / scale)
                _cosScale = cosScale * limit
                _sinScale = sinScale * limit
            End If
        Else
            _stalls(click) = previous
        End If
        If after < _bestCost - 0.1 Then
            _bestCost = after
            _withoutProgress = 0
        Else
            _withoutProgress += 1
        End If
    End Sub

    Friend Shared Function PassedWaypoint(previous As MapPoint, current As MapPoint, target As MapPoint, radius As Double) As Boolean
        Dim dx = current.X - previous.X, dy = current.Y - previous.Y
        Dim square = CDbl(dx) * dx + CDbl(dy) * dy
        ' Match the largest settled ground step accepted by navigation. The caller consumes this
        ' crossing once, and only for an intermediate waypoint.
        If square = 0 OrElse square > MapNavigator.MaxFarmStep * MapNavigator.MaxFarmStep Then Return False
        Dim t = ((target.X - previous.X) * dx + (target.Y - previous.Y) * dy) / square
        Return t > 0 AndAlso t < 1 AndAlso (previous.X + t * dx - target.X) ^ 2 + (previous.Y + t * dy - target.Y) ^ 2 <= radius ^ 2
    End Function

    Friend Shared Function PassedRoutePoint(previous As MapPoint, current As MapPoint, legStart As MapPoint?,
                                            target As MapPoint, following As MapPoint, radius As Double) As Boolean
        If PassedWaypoint(previous, current, target, radius) Then Return True
        If Not legStart.HasValue Then Return False
        Dim dx = target.X - legStart.Value.X, dy = target.Y - legStart.Value.Y
        Dim nextX = following.X - target.X, nextY = following.Y - target.Y
        Dim dot = CDbl(dx) * nextX + CDbl(dy) * nextY
        Dim lengths = (CDbl(dx) * dx + CDbl(dy) * dy) * (CDbl(nextX) * nextX + CDbl(nextY) * nextY)
        ' Integer X/Y samples can pass two units alongside a straight road. Keep turns and
        ' reversals exact. Only a forward step crossing within the same narrow corridor counts.
        Return dot > 0 AndAlso dot * dot >= 0.94 * lengths AndAlso dx * (current.X - previous.X) + dy * (current.Y - previous.Y) > 0 AndAlso
            (RespawnPlan.Distance(current, target) <= radius + 0.75 OrElse PassedWaypoint(previous, current, target, radius + 0.75))
    End Function
End Class
