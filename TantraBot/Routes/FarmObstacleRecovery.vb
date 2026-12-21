Imports MapPoint = System.Drawing.Point

' Operates on confirmed map positions. The camera controller still chooses a
' clear screen pixel, and the navigator still owns waypoint and timeout checks.
Friend NotInheritable Class FarmObstacleRecovery
    Private ReadOnly _walk As New List(Of MapPoint)
    Private ReadOnly _source As New List(Of Integer)
    Private ReadOnly _road As New List(Of MapPoint)
    Private ReadOnly _shambala As Boolean
    Private ReadOnly _folder, _map As String
    Private _store As FarmRouteStore.RoadDetourStore
    Private ReadOnly _recent As New Queue(Of MapPoint)
    Private ReadOnly _failed As New Queue(Of (Origin As MapPoint, Aim As MapPoint))
    Private ReadOnly _verified As New List(Of RoadDetour)
    Private _origin As MapPoint?
    Private _target As MapPoint
    Private _leg As Integer = -1
    Private _active As Boolean
    Private _attempts As Integer
    Private _backedUp As Boolean
    Private _otherSide As Integer
    Private _aim As MapPoint?
    Private _from As MapPoint
    Private _backSide As Integer
    Private _hint, _candidate As RoadDetour
    Private _blocked As MapPoint?

    Friend ReadOnly Property Cycling As Boolean
    Friend ReadOnly Property Status As String = ""
    Friend ReadOnly Property RecentCount As Integer
        Get
            Return _recent.Count
        End Get
    End Property

    Friend Sub New(gamesFolder As String, mapName As String, path As ReturnMap)
        If path Is Nothing OrElse Not path.HasRoute(mapName) OrElse String.IsNullOrWhiteSpace(mapName) OrElse mapName.Length > 50 Then Return
        _shambala = String.Equals(mapName, ShambalaRoute.MapName, StringComparison.OrdinalIgnoreCase)
        _road.AddRange(path.Route)
        _walk.AddRange(path.WalkingWaypoints(_source))
        If Not String.IsNullOrWhiteSpace(gamesFolder) Then
            _folder = gamesFolder
            _map = mapName
        End If
    End Sub

    ' Read once when a leg first needs a hint, so characters that started
    ' together can use a detour another character has since confirmed.
    Private Function SharedDetours() As FarmRouteStore.RoadDetourStore
        If _store Is Nothing Then _store = New FarmRouteStore.RoadDetourStore(_folder, _map, _road.ToArray())
        Return _store
    End Function

    Friend Sub StartLeg(origin As MapPoint?, target As MapPoint)
        If _active AndAlso Nullable.Equals(origin, _origin) AndAlso target = _target Then Return
        CancelAim()
        _origin = origin
        _target = target
        _leg = -1
        _active = False
        _store = Nothing
        _candidate = Nothing
        _blocked = Nothing
        _recent.Clear()
        _failed.Clear()
        _Cycling = False
        _attempts = 0
        _backedUp = False
        _otherSide = 0
        If Not SafePoint(target) OrElse _walk.Count < 2 Then Return
        If Not origin.HasValue Then
            ' Spawn and rejoin approaches have no known entrance bearing.
            ' They can use short alternate aims but never share a detour.
            _active = _walk.Contains(target) OrElse _road.Contains(target)
            Return
        End If
        If Not SafePoint(origin.Value) OrElse ReturnMap.IsManualGap(origin.Value, target) Then Return
        ' WalkingWaypoints preserves deliberate turns, reversals and gaps.
        ' Require a single unambiguous match for learned detours.
        For i = 1 To _walk.Count - 1
            If _walk(i) <> target Then Continue For
            If _walk(i - 1) <> origin.Value Then
                ' A rejoin may start on a real breadcrumb inside a compressed
                ' leg. Check its recorded order, not just proximity to a line.
                If _source(i - 1) < 0 OrElse _source(i) <= _source(i - 1) + 1 OrElse
                    _road.IndexOf(origin.Value, _source(i - 1) + 1, _source(i) - _source(i - 1) - 1) < 0 Then Continue For
            End If
            If _leg >= 0 Then Return
            _leg = i
        Next
        _active = _leg >= 1
    End Sub

    Friend Sub CancelAim()
        _aim = Nothing
        _hint = Nothing
        _backSide = 0
        _Status = ""
    End Sub

    Private Function SafePoint(p As MapPoint) As Boolean
        Return p.X >= 0 AndAlso p.Y >= 0 AndAlso p.X <= 8191 AndAlso p.Y <= 8191 AndAlso
            Not (_shambala AndAlso ShambalaRoute.NearPortal(p))
    End Function

    Private Function InLeg(p As MapPoint, width As Double) As Boolean
        If _leg < 1 Then Return False
        Dim a = _origin.Value, dx = _target.X - a.X, dy = _target.Y - a.Y
        Dim square = dx * dx + dy * dy
        Dim along = (p.X - a.X) * dx + (p.Y - a.Y) * dy
        Dim cross = (p.X - a.X) * dy - (p.Y - a.Y) * dx
        Return square > 0 AndAlso along >= 0 AndAlso along <= square AndAlso CDbl(cross) * cross <= width * width * square
    End Function

    Private Function SafeVia(start As MapPoint, via As MapPoint) As Boolean
        If Not SafePoint(start) OrElse Not SafePoint(via) OrElse Not InLeg(start, 2) OrElse
            Not InLeg(via, 5) OrElse InLeg(via, 1.5) Then Return False
        Dim stride = RespawnPlan.Distance(start, via)
        Return stride >= 2 AndAlso stride <= 8 AndAlso
            RespawnPlan.Distance(via, _target) + 0.5 < RespawnPlan.Distance(start, _target)
    End Function

    Private Function RecentlyFailed(current As MapPoint, goal As MapPoint) As Boolean
        Return _failed.Any(Function(f) RespawnPlan.Distance(f.Origin, current) <= 1.5 AndAlso
                                       RespawnPlan.Distance(f.Aim, goal) <= 1)
    End Function

    Friend Function Choose(current As MapPoint, stalledSeconds As Integer) As MapPoint?
        CancelAim()
        If Not _active OrElse Not SafePoint(current) Then Return Nothing
        Dim distance = RespawnPlan.Distance(current, _target)
        If distance <= 1.5 OrElse distance > ReturnMap.DefaultSpawnRadius Then Return Nothing
        If stalledSeconds < 3 AndAlso Not Cycling AndAlso _otherSide = 0 Then Return Nothing
        _from = current
        If stalledSeconds >= 40 AndAlso _folder IsNot Nothing AndAlso _leg > 0 Then
            For Each hint In SharedDetours().Known
                If hint.LegStart <> _leg - 1 OrElse hint.LegEnd <> _leg OrElse hint.Expires <= Date.UtcNow OrElse
                    RespawnPlan.Distance(current, hint.Origin) > 2 OrElse Not SafeVia(hint.Origin, hint.Via) OrElse
                    Not SafeVia(current, hint.Via) OrElse RecentlyFailed(current, hint.Via) Then Continue For
                _hint = hint
                _aim = hint.Via
                _Status = "Trying a verified detour"
                Return _aim
            Next
        End If
        Dim dx = (_target.X - current.X) / distance, dy = (_target.Y - current.Y) / distance
        Dim back = stalledSeconds >= 10 AndAlso Not _backedUp
        Dim diagonal = stalledSeconds >= 6 OrElse Cycling OrElse _otherSide <> 0
        Dim firstSide = If(_otherSide <> 0, _otherSide, If(_attempts Mod 2 = 0, 1, -1))
        ' Preview calls do not spend an attempt. Try both sides, then vary
        ' stride instead of repeating a bearing which just hit the obstacle.
        For i = 0 To 7
            Dim retreat = back AndAlso i < 2
            Dim side = If(i Mod 2 = 0, firstSide, -firstSide)
            Dim forward = If(retreat, -3.0, Math.Min(distance - 0.5, If(diagonal, 5, 7) - (i \ 2)))
            Dim lateral = side * If(retreat, 2, If(diagonal, 4, 2) - ((i \ 2) Mod 2))
            Dim goal As New MapPoint(CInt(current.X + forward * dx - lateral * dy),
                                     CInt(current.Y + forward * dy + lateral * dx))
            If Not SafePoint(goal) OrElse goal = current OrElse RecentlyFailed(current, goal) Then Continue For
            If _leg > 0 AndAlso Not InLeg(goal, 5) Then Continue For
            _aim = goal
            _backSide = If(retreat, side, 0)
            _Status = If(retreat, "Backing away from the obstacle",
                         If(_otherSide <> 0, "Trying the opposite side",
                            If(diagonal, "Trying a diagonal step", "Trying another forward angle")))
            If Cycling Then _Status = "Repeated positions. " & _Status
            Return _aim
        Next
        Return Nothing
    End Function

    Friend Sub Observe(previous As MapPoint, current As MapPoint)
        If Not _active OrElse Not SafePoint(previous) OrElse Not SafePoint(current) OrElse
            RespawnPlan.Distance(previous, current) > MapNavigator.MaxFarmStep Then
            CancelAim()
            _recent.Clear()
            _Cycling = False
            _candidate = Nothing
            _blocked = Nothing
            Return
        End If
        If _recent.Count = 0 OrElse _recent.Last() <> previous Then
            _recent.Clear()
            _recent.Enqueue(previous)
            _candidate = Nothing
            _blocked = Nothing
        End If
        _Cycling = previous <> current AndAlso _recent.Contains(current)
        _recent.Enqueue(current)
        If _recent.Count > 15 Then _recent.Dequeue()
        Dim stopped = previous = current OrElse Cycling
        If _candidate IsNot Nothing Then
            ' A lateral step by itself proves nothing. Require a second
            ' confirmed move back onto this leg beyond the obstruction.
            If Not stopped AndAlso previous = _candidate.Via AndAlso InLeg(current, 2) AndAlso
                RespawnPlan.Distance(current, _target) < RespawnPlan.Distance(previous, _target) AndAlso
                RespawnPlan.Distance(current, _target) + 2 <= RespawnPlan.Distance(_candidate.Origin, _target) Then
                _verified.RemoveAll(Function(e) e.SameArea(_candidate))
                _verified.Add(_candidate)
                If _verified.Count > 32 Then _verified.RemoveAt(0)
            End If
            _candidate = Nothing
        End If
        If _aim.HasValue AndAlso previous = _from Then
            _attempts += 1
            _otherSide = -_backSide
            If _backSide <> 0 Then _backedUp = True
            If stopped OrElse RespawnPlan.Distance(current, _aim.Value) > 2 Then
                _failed.Enqueue((previous, _aim.Value))
                If _failed.Count > 6 Then _failed.Dequeue()
                If _hint IsNot Nothing Then
                    _verified.RemoveAll(Function(e) e.SameArea(_hint))
                    _store.Update(Array.Empty(Of RoadDetour)(), _hint)
                End If
            ElseIf _folder IsNot Nothing AndAlso _blocked.HasValue AndAlso previous = _blocked.Value AndAlso SafeVia(previous, current) Then
                _candidate = New RoadDetour With {.LegStart = _leg - 1, .LegEnd = _leg, .Origin = previous, .Via = current}
            End If
        End If
        _blocked = If(stopped, CType(current, MapPoint?), Nothing)
        If Not stopped AndAlso RespawnPlan.Distance(current, _target) + 1 <= RespawnPlan.Distance(previous, _target) Then
            _backedUp = False
        End If
        CancelAim()
    End Sub

    Friend Sub ConfirmArrival()
        If _verified.Count = 0 Then Return
        SharedDetours().Update(_verified)
        _verified.Clear()
    End Sub
End Class
