Imports MapPoint = System.Drawing.Point

' Directed checkpoint pairs preserve the steep stretches and reversals.
' Only the active walking section can accept position and camera evidence.
Friend NotInheritable Class ShambalaSteering
    Inherits FarmRoadSteering

    Private ReadOnly _checkpoints As List(Of MapPoint) = ShambalaRoute.Waypoints()
    Private ReadOnly _spawnRadius As Integer
    Private _leg As Integer
    Private _crossingFrom As MapPoint?
    Private _townDetourY As Integer?

    Private Sub New(character As String, path As ReturnMap)
        MyBase.New(character, ShambalaRoute.MapName, path)
        _spawnRadius = path.SpawnRadius
        ConfigureScale(minimumScale:=0.75, probeLength:=4.5, probeTravel:=2.0)
    End Sub

    Friend Shared Function Create(character As String, path As ReturnMap) As FarmRoadSteering
        If Not ShambalaRoute.IsRecorded(path) Then Return Nothing
        Return New ShambalaSteering(character, path)
    End Function

    ' A repeated poll must keep the pending step and its detour history.
    ' The portal is never a walking leg, even if the caller supplies both ends.
    Friend Overrides Sub SetLeg(origin As MapPoint, target As MapPoint)
        Dim index = _checkpoints.IndexOf(target)
        If index <= 0 OrElse _checkpoints(index - 1) <> origin OrElse target = ShambalaRoute.Landing Then index = 0
        If index = _leg Then Return
        MyBase.SetLeg(origin, target)
        ResetLegProgress(resetCamera:=(index = 0 OrElse origin = ShambalaRoute.Landing))
        _leg = index
        _crossingFrom = Nothing
        _townDetourY = Nothing
    End Sub

    Private Function DistanceToLeg(p As MapPoint) As Double
        Dim a = _checkpoints(_leg - 1), b = _checkpoints(_leg)
        Dim dx = b.X - a.X, dy = b.Y - a.Y
        Dim t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / (dx * dx + dy * dy), 0.0, 1.0)
        Return Math.Sqrt((p.X - a.X - t * dx) ^ 2 + (p.Y - a.Y - t * dy) ^ 2)
    End Function

    Friend Overrides Function Passed(current As MapPoint, target As MapPoint) As Boolean
        ' An NPC can occupy a town checkpoint itself. Only accept the
        ' measured rejoin just beyond it on the same straight town road.
        If _townDetourY.HasValue AndAlso target = _checkpoints(_leg) AndAlso _crossingFrom.HasValue AndAlso
            current.X < target.X AndAlso Math.Abs(current.Y - target.Y) <= 2 AndAlso RespawnPlan.Distance(current, target) <= 3 Then Return True
        Return _leg > 0 AndAlso _checkpoints(_leg) = target AndAlso target <> Farm AndAlso
            target <> ShambalaRoute.Entry AndAlso _crossingFrom.HasValue AndAlso
            RespawnPlan.Distance(current, target) <= 3 AndAlso MapGroundSteering.PassedRoutePoint(
                _crossingFrom.Value, current, _checkpoints(_leg - 1), target, _checkpoints(_leg + 1), 1.5)
    End Function

    Friend Overrides Function NearRoute(p As MapPoint) As Boolean
        If _leg = 0 Then Return False
        ' Each walk starts with a fresh orientation probe. Its first step
        ' can take an already verified character farther from the road.
        Dim limit = If(_townDetourY.HasValue, 16, 12)
        If _leg = 1 Then limit = Math.Max(limit, _spawnRadius + 12)
        If _checkpoints(_leg - 1) = ShambalaRoute.Landing Then limit = ShambalaRoute.LandingRadius + 12
        Return DistanceToLeg(p) <= limit
    End Function

    Protected Overrides Function RejoinLimit() As Integer
        ' A portal gap or out-of-order checkpoint is never a walking leg.
        If _leg = 0 Then Return 0
        Return 18
    End Function

    Friend Overrides Function InTownApproach(p As MapPoint) As Boolean
        Return RespawnPlan.Distance(p, Spawn) <= _spawnRadius
    End Function

    Friend Overrides ReadOnly Property Recovering As Boolean
        Get
            Return _townDetourY.HasValue OrElse MyBase.Recovering
        End Get
    End Property

    ' The first two town segments run west. Stay alongside a blocking
    ' building until the checkpoint instead of immediately turning into it again.
    Private Sub WidenTownDetour(current As MapPoint)
        Dim side = If(_townDetourY.GetValueOrDefault(current.Y) < Spawn.Y, -1, 1)
        Dim offset = Math.Max(9, Math.Abs(current.Y - Spawn.Y))
        If _townDetourY.HasValue Then
            offset = Math.Abs(_townDetourY.Value - Spawn.Y)
            ' A wider step may land beyond the requested shoulder. A blocked
            ' crossing there needs a wider lane instead of another inward turn.
            If (current.Y - Spawn.Y) * side >= offset - 1 Then offset += 3
        ElseIf _round Mod 2 = 1 Then
            side = -side
        End If
        If offset > 10 Then
            side = -side
            offset = 9
        End If
        _townDetourY = Spawn.Y + side * offset
    End Sub

    Protected Overrides Sub NextSweep()
        MyBase.NextSweep()
        _townDetourY = Nothing
    End Sub

    Protected Overrides Function CanChain(previous As MapPoint, current As MapPoint) As Boolean
        If _leg = 0 OrElse _checkpoints(_leg) = ShambalaRoute.Entry OrElse _checkpoints(_leg) = Farm Then Return False
        Dim a = _checkpoints(_leg - 1), b = _checkpoints(_leg), c = _checkpoints(_leg + 1)
        Dim dot = (b.X - a.X) * (c.X - b.X) + (b.Y - a.Y) * (c.Y - b.Y)
        Return dot >= 0.96 * RespawnPlan.Distance(a, b) * RespawnPlan.Distance(b, c) AndAlso
            DistanceToLeg(previous) <= 2 AndAlso RespawnPlan.Distance(previous, current) >= 4 AndAlso
            RespawnPlan.Distance(current, b) <= 1.5
    End Function

    Protected Overrides Function Cost(p As MapPoint) As Double
        Return RespawnPlan.Distance(p, _checkpoints(_leg))
    End Function

    Friend Overrides Sub Observe(previous As MapPoint, current As MapPoint, Optional moving As Boolean = False)
        If ReturningToRoad Then
            _crossingFrom = Nothing
            _townDetourY = Nothing
            MyBase.Observe(previous, current, moving)
            Return
        End If
        If Not NearRoute(previous) OrElse Not NearRoute(current) Then Return
        _crossingFrom = previous
        If previous <> current AndAlso _stalls = 0 AndAlso DistanceToLeg(previous) <= 2 Then _lastClear = previous
        MyBase.Observe(previous, current, moving)
        If (_leg = 1 OrElse _leg = 2) AndAlso CameraMeasured AndAlso (previous = current OrElse RepeatingPositions) AndAlso
            current.X > _checkpoints(_leg).X Then WidenTownDetour(current)
    End Sub

    Protected Overrides Function ApproachTarget(current As MapPoint) As MapPoint?
        If _townDetourY.HasValue AndAlso current.X > LegTarget.X Then Return Nothing
        Return LegTarget
    End Function

    Protected Overrides Function GroundChoices(current As MapPoint, mapPanel As Rectangle, hud As Rectangle) As List(Of (Click As MapPoint, Action As String))
        If current = _checkpoints(_leg) Then Return Nothing
        Dim choices As New List(Of (Click As MapPoint, Action As String))
        If Not CameraMeasured Then
            ' A short fresh probe after each spawn or teleport. If it hits a
            ' wall, try a different bearing without assuming the camera yaw.
            For i = 0 To 7
                Dim angle = (i - 1) * Math.PI / 4 + _round * Math.PI / 12
                choices.Add((Ground(CInt(4 * Math.Cos(angle)), CInt(4 * Math.Sin(angle))), CameraProbe))
            Next
            Return choices
        End If

        Dim origin = _checkpoints(_leg - 1), target = _checkpoints(_leg)
        Dim stepToPoint As Action(Of MapPoint, Double, String) =
            Sub(p, limit, purpose)
                Dim distance = RespawnPlan.Distance(current, p)
                If distance = 0 Then Return
                Dim fraction = Math.Min(1.0, limit / distance)
                choices.Add((Ground(CInt((current.X - p.X) * fraction), CInt((p.Y - current.Y) * fraction)), purpose))
            End Sub

        If _townDetourY.HasValue Then
            Dim lane = _townDetourY.Value
            Dim joinX = target.X - 2
            If current.X <= target.X Then
                stepToPoint(target, 10, "Rejoining the town road")
            Else
                If (current.Y - Spawn.Y) * Math.Sign(lane - Spawn.Y) < 8 Then
                    stepToPoint(New MapPoint(current.X, lane), 8, "Stepping aside in town")
                    stepToPoint(New MapPoint(current.X + 3, lane), 5, "Backing up in town")
                    stepToPoint(New MapPoint(current.X - 3, lane), 5, "Trying a diagonal step")
                End If
                stepToPoint(New MapPoint(joinX, lane), 8, "Following the town detour")
                stepToPoint(New MapPoint(joinX, lane), 4, "Shortening the detour step")
            End If
        End If

        ' Join the start of the recorded road from the far side of the
        ' spawn area. The spawn tile itself can be occupied.
        If _leg = 1 AndAlso current.X >= Spawn.X + 3 Then stepToPoint(Spawn, 7, "Joining the road at spawn")

        ' Keep the aim on this segment. A blocked endpoint first gets a
        ' shorter stride, then approaches from both sides of the same road.
        stepToPoint(target, 8, If(target = Farm, "Approaching the farm", "Walking to the waypoint"))
        stepToPoint(target, 3, "Trying a shorter step")
        Dim length = RespawnPlan.Distance(origin, target)
        Dim ux = (target.X - origin.X) / length, uy = (target.Y - origin.Y) / length
        Dim side = If((current.Y - origin.Y) * ux - (current.X - origin.X) * uy >= 0, 1, -1)
        If _round Mod 2 = 1 Then side = -side
        If _stalls >= 6 Then
            stepToPoint(_lastClear.GetValueOrDefault(origin), 5, "Returning to clear ground")
            stepToPoint(origin, 5, "Retracing the last leg")
        End If
        For Each center In {current, target, origin}
            For Each offset In {side * 4, -side * 4}
                Dim shoulder As New MapPoint(center.X - CInt(uy * offset), center.Y + CInt(ux * offset))
                If DistanceToLeg(shoulder) <= 6 Then stepToPoint(shoulder, 8, "Trying a sidestep")
            Next
        Next
        Return choices
    End Function
End Class
