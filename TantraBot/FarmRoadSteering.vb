Imports MapPoint = System.Drawing.Point

' On these westbound paths X identifies one place on the recorded road.
' Measure the camera once per return and refine it from each verified displacement.
Friend NotInheritable Class FarmRoadSteering
    Private ReadOnly _route As MapPoint()
    Private ReadOnly Spawn As MapPoint
    Private ReadOnly Farm As MapPoint
    Private Const JinaRoadY As Integer = 818
    Private Shared ReadOnly MandaraApproach As New MapPoint(494, 190)
    Private Const AttemptsPerSweep As Integer = 10
    Private _best As Double = Double.PositiveInfinity
    Private _stalls As Integer
    Private _followSide As Boolean
    Private _selected As MapPoint?
    Private _cameraAngle As Double?
    Private _cameraScale As Double = 1
    Private _alternateAngle As Double?
    Private _lastClear As MapPoint?
    Private _round As Integer
    Private _bypassUntilX As Integer?
    Private _bypassOffset As Integer
    Private _passSide As Integer = -1
    Private ReadOnly _tried As New HashSet(Of (Origin As MapPoint, Click As MapPoint))
    Friend ReadOnly Property Owner As String
    Friend ReadOnly Property MapName As String

    Private Sub New(character As String, mapName As String, path As ReturnMap)
        Owner = character
        Me.MapName = mapName
        _route = path.Route.ToArray()
        Spawn = _route.First()
        Farm = _route.Last()
    End Sub

    Friend Shared Function ForRoute(character As String, mapName As String, path As ReturnMap) As FarmRoadSteering
        If path Is Nothing OrElse String.IsNullOrEmpty(character) OrElse character <> path.RoadOwner OrElse
            Not path.HasRoute() OrElse path.HasManualGaps Then Return Nothing
        Select Case mapName
            Case RespawnPlan.JinaMap
                If path.Route.First() <> New MapPoint(335, 821) OrElse path.Route.Last() <> New MapPoint(193, 819) OrElse
                    path.Route.Any(Function(p) Math.Abs(p.Y - JinaRoadY) > 3) Then Return Nothing
            Case RespawnPlan.BuiltInMap
                If path.Route.First() <> New MapPoint(507, 175) OrElse path.Route.Last() <> New MapPoint(331, 166) OrElse
                    path.Route.Any(Function(p) p.Y < 150 OrElse p.Y > 180) Then Return Nothing
            Case Else
                Return Nothing
        End Select
        For i = 1 To path.Route.Count - 1
            If path.Route(i).X >= path.Route(i - 1).X Then Return Nothing
        Next
        Return New FarmRoadSteering(character, mapName, path)
    End Function

    Private Function RoadY(x As Integer) As Integer
        If MapName = RespawnPlan.JinaMap Then Return JinaRoadY
        ' Keep every recorded sample through the bends, even when several
        ' of them have been collapsed into a single navigation waypoint.
        If x >= Spawn.X Then Return Spawn.Y
        For i = 1 To _route.Length - 1
            Dim a = _route(i - 1), b = _route(i)
            If x >= b.X Then Return CInt(a.Y + (b.Y - a.Y) * (a.X - x) / (a.X - b.X))
        Next
        Return Farm.Y
    End Function

    Private Function OnBridge(x As Integer) As Boolean
        Return MapName = RespawnPlan.JinaMap AndAlso x >= 221 AndAlso x <= 266
    End Function

    Friend Function Passed(current As MapPoint, target As MapPoint) As Boolean
        Return target <> Farm AndAlso current.X <= target.X AndAlso target.X - current.X <= 25 AndAlso
            Math.Abs(current.Y - RoadY(current.X)) <= 6
    End Function

    Friend Function NearRoute(p As MapPoint) As Boolean
        ' The first short probe can move up to six tiles away from an
        ' already confirmed start before the camera direction is known.
        If MapName = RespawnPlan.BuiltInMap AndAlso RespawnPlan.Distance(p, MandaraApproach) <= 10 Then Return True
        Return p.X >= Farm.X - 16 AndAlso p.X <= Spawn.X + 16 AndAlso Math.Abs(p.Y - RoadY(p.X)) <= 24
    End Function

    Friend ReadOnly Property Recovering As Boolean
        Get
            Return _stalls > 0 OrElse _round > 0 OrElse _bypassUntilX.HasValue
        End Get
    End Property

    ' A verified first leg can rejoin the road near the Memory Maiden.
    Friend Function InTownApproach(p As MapPoint) As Boolean
        If MapName = RespawnPlan.BuiltInMap AndAlso RespawnPlan.Distance(p, MandaraApproach) <= 4 Then Return True
        Return p.X >= Spawn.X - 24 AndAlso p.X <= Spawn.X + 7 AndAlso
            Math.Abs(p.Y - RoadY(p.X)) <= If(MapName = RespawnPlan.BuiltInMap, 20, 13)
    End Function

    ' A confirmed Mandara respawn can also be beside the Maiden, outside
    ' the original spawn circle. Limit this exception to the verified path.
    Friend Shared Function AtMandaraApproach(character As String, mapName As String, path As ReturnMap, p As MapPoint) As Boolean
        Return mapName = RespawnPlan.BuiltInMap AndAlso path.RoadOwner = character AndAlso
            RespawnPlan.Distance(p, MandaraApproach) <= Math.Min(4, path.SpawnRadius) AndAlso
            ForRoute(character, mapName, path) IsNot Nothing
    End Function

    ' Renew the destination before the previous click runs out. Only chain a
    ' confirmed straight run, never a calibration, a detour or the final approach.
    Friend Function CanContinueMoving(previous As MapPoint, current As MapPoint, elapsed As Long) As Boolean
        If Not _cameraAngle.HasValue OrElse Not _selected.HasValue OrElse Recovering OrElse _followSide OrElse
            elapsed < 450 OrElse elapsed > 2100 OrElse current.X < Farm.X + 16 Then Return False
        Dim progress = previous.X - current.X
        Return progress >= 5 AndAlso progress <= 11 AndAlso Math.Abs(current.Y - RoadY(current.X)) <= 2 AndAlso
            Math.Abs(previous.Y - RoadY(previous.X)) <= 2 AndAlso Math.Abs(previous.Y - current.Y) <= 2 AndAlso
            Math.Abs(RoadY(current.X - 8) - current.Y) <= 2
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
        Dim shortProbe = MapName = RespawnPlan.BuiltInMap AndAlso Not _cameraAngle.HasValue AndAlso expected <= 4
        If distance < If(shortProbe, 2.5, 3.0) OrElse distance < expected * 0.5 OrElse distance > expected * 1.65 Then Return
        Dim measured = Math.Atan2(aimWest * lateral - aimLateral * west, aimWest * west + aimLateral * lateral)
        ' The Mandara camera can travel seven tiles on a five-tile probe.
        ' A moving sample or a wall slide gives a direction, not a full stride.
        If MapName = RespawnPlan.BuiltInMap AndAlso Not moving AndAlso expected >= 3 AndAlso
            (Not _cameraAngle.HasValue OrElse Math.Abs(Math.IEEERemainder(measured - _cameraAngle.Value, 2 * Math.PI)) < 0.32) Then
            Dim scale = Math.Clamp(distance / expected, 1.0, 1.45)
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

    Private Function Cost(p As MapPoint) As Double
        ' Walking parallel to the road behind a wall is not useful progress.
        Return RespawnPlan.Distance(p, Farm) + 2 * Math.Max(0, Math.Abs(p.Y - RoadY(p.X)) - 2)
    End Function

    Friend Sub Observe(previous As MapPoint, current As MapPoint, Optional moving As Boolean = False)
        MeasureCamera(previous, current, moving)
        _best = Math.Min(_best, Cost(previous))
        Dim remaining = Cost(current)
        If current <> previous AndAlso Math.Abs(previous.Y - RoadY(previous.X)) <= 3 AndAlso _stalls = 0 Then _lastClear = previous
        If _bypassUntilX.HasValue Then
            If current.X <= _bypassUntilX.Value Then _bypassUntilX = Nothing
        ElseIf current.X >= previous.X + 2 AndAlso _stalls >= 2 AndAlso previous.X > Farm.X + 10 Then
            ' Remember which obstacle we backed away from. Stay in the other
            ' lane until we have actually passed it, even across several clicks.
            _bypassUntilX = previous.X - 5
            _bypassOffset = _passSide * If(OnBridge(previous.X), 2, 4)
            _passSide = -_passSide
        End If
        ' A sidestep must be followed by forward motion before turning back
        ' into the lane. Returning to the same obstruction is not progress.
        _followSide = _stalls > 0 AndAlso current <> previous AndAlso Not _followSide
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

    Private Sub NextSweep()
        _round = (_round Mod 4) + 1
        _stalls = 0
        _followSide = False
        _bypassUntilX = Nothing
        _tried.Clear()
        _cameraAngle = Nothing
        _cameraScale = 1
        _alternateAngle = Nothing
    End Sub

    ' Rotate the desired world displacement into this respawn's camera.
    Private Function Ground(west As Integer, lateral As Integer) As MapPoint
        Dim angle = _cameraAngle.GetValueOrDefault()
        Dim ahead = (west * Math.Cos(angle) + lateral * Math.Sin(angle)) / _cameraScale
        Dim across = (lateral * Math.Cos(angle) - west * Math.Sin(angle)) / _cameraScale
        Return New MapPoint(512 + CInt(2.125 * ahead + 19 * across), 397 + CInt(19.5 * ahead - 2 * across))
    End Function

    Friend Function Choose(current As MapPoint, mapPanel As Rectangle, Optional hud As Rectangle = Nothing,
                           Optional notices As IReadOnlyList(Of Rectangle) = Nothing, Optional canExpose As Boolean = False) As MapPoint?
        Dim remainingX = current.X - Farm.X
        If current = Farm OrElse Not NearRoute(current) Then Return Nothing
        If _stalls >= AttemptsPerSweep Then NextSweep()
        Dim center = RoadY(current.X)
        Dim choices As New List(Of MapPoint)
        If Not _cameraAngle.HasValue AndAlso (InTownApproach(current) OrElse _round > 0) Then
            ' Start with a short click beside the character. Both known spawn
            ' camera views can use this strip beside the right-hand map.
            If _round > 0 Then
                Dim probes As MapPoint() = {New MapPoint(499, 293), New MapPoint(635, 387), New MapPoint(480, 531), New MapPoint(414, 429)}
                choices.Add(probes(_round - 1))
            End If
            If MapName = RespawnPlan.BuiltInMap Then
                choices.Add(New MapPoint(502, 321))
            ElseIf current.Y - center >= 11 Then
                choices.Add(New MapPoint(499, 293))
            End If
            choices.Add(If(current.Y - center >= 6, New MapPoint(420, 365), New MapPoint(438, 441)))
            choices.Add(New MapPoint(478, 466))
            choices.Add(New MapPoint(499, 293))
            choices.Add(New MapPoint(635, 387))
        End If
        ' Leave room for the last click below the map instead of taking a
        ' full stride and ending up with only one or two units to travel.
        Dim west = If(remainingX > 10, 8, Math.Max(-8, remainingX))
        If remainingX >= 14 AndAlso remainingX <= 17 Then west = Math.Clamp(remainingX - 8, 7, 9)
        ' Shorten the stride around a bend. Cross-track error is measured
        ' here, not at the upcoming turn, so a steep section stays walkable.
        While west > 4 AndAlso Math.Abs(RoadY(current.X - west) - center) > 6
            west -= 1
        End While
        Dim lane = If(remainingX <= 10, Farm.Y, RoadY(current.X - west))
        Dim limit = If(MapName = RespawnPlan.JinaMap, 4, 6)
        Dim lateral = If(_followSide AndAlso remainingX > 10 AndAlso Math.Abs(lane - current.Y) <= 4, 0, Math.Clamp(lane - current.Y, -limit, limit))
        Dim side = If(current.Y >= center, -1, 1) * If(_round Mod 2 = 0, 1, -1)
        Dim width = If(OnBridge(current.X), 2, 5)
        Dim rejoin = If(remainingX <= 10, Farm.Y, center) - current.Y
        If Math.Abs(rejoin) >= 5 AndAlso (Not _bypassUntilX.HasValue OrElse Math.Abs(rejoin) > 9) Then
            ' Return to the road before traveling farther along the wrong side
            ' of a building. Back up on a diagonal if the direct path is blocked.
            For Each advance In {0, -3, 3, -5, 5}
                choices.Add(Ground(advance, Math.Clamp(rejoin, -6, 6)))
            Next
        End If
        If _bypassUntilX.HasValue Then
            Dim across = Math.Clamp(center + _bypassOffset - current.Y, -6, 6)
            If Math.Abs(across) >= 2 AndAlso Not _followSide Then choices.Add(Ground(0, across))
            For Each stride In {8, 6, 4}
                choices.Add(Ground(stride, Math.Clamp(RoadY(current.X - stride) + _bypassOffset - current.Y, -6, 6)))
            Next
        ElseIf _stalls >= 3 AndAlso remainingX > 10 Then
            If _lastClear.HasValue AndAlso _lastClear.Value.X > current.X AndAlso _lastClear.Value.X - current.X <= 12 Then
                choices.Add(Ground(Math.Max(-6, current.X - _lastClear.Value.X), Math.Clamp(_lastClear.Value.Y - current.Y, -4, 4)))
            End If
            If current.X <= Spawn.X + 2 Then
                For Each offset In {0, side * 2, -side * 2}
                    choices.Add(Ground(-4, offset))
                Next
            End If
        End If
        ' At a wall, shorter clicks down the same line still hit the wall.
        ' Try an angle, then step completely aside before continuing forward.
        If _stalls > 0 AndAlso Not _followSide AndAlso remainingX > 10 Then
            If Math.Abs(lateral) >= 3 Then
                choices.Add(Ground(8, 0))
                choices.Add(Ground(6, 0))
            Else
                Dim shoulder = Math.Min(4, width)
                For Each stride In {6, 0}
                    For Each direction In {side, -side}
                        Dim shift = RoadY(current.X - stride) + shoulder * direction - current.Y
                        If shift <> 0 Then choices.Add(Ground(stride, shift))
                    Next
                Next
            End If
        End If
        If Math.Abs(rejoin) >= 5 AndAlso InTownApproach(current) Then
            ' Recover sideways first. Continue even if the first correction
            ' is blocked by an NPC, with bounded alternatives toward the road.
            For Each advance In {5, 2, 0, -2}
                choices.Add(Ground(advance, lateral))
            Next
        End If
        choices.Add(Ground(west, lateral))
        If remainingX > 10 Then choices.Add(Ground(6, lateral))
        ' If the panel covers a short correction, approach again from the
        ' exposed side with enough room for a full stride to the farm.
        If remainingX <= 10 Then
            For Each offset In {0, -2, 2, -4, 4}
                Dim back = Math.Max(-8, remainingX - 8)
                Dim shift = Math.Clamp(Farm.Y + offset - current.Y, -4, 4)
                Dim finish = Ground(remainingX - back, Farm.Y - current.Y - shift)
                If Not mapPanel.Contains(finish) AndAlso Not hud.Contains(finish) Then choices.Add(Ground(back, shift))
            Next
        End If
        ' Try both shoulders, then a short sideways or backing step to get
        ' out from behind a corner. Keep detours narrow on the bridge.
        For Each stride In {8, 0, -3}
            For Each offset In {2, 4}
                For Each direction In {side, -side}
                    Dim shift = direction * offset
                    If Math.Abs(current.Y + shift - RoadY(current.X - stride)) > width OrElse current.X - stride < Farm.X - 4 Then Continue For
                    choices.Add(Ground(stride, shift))
                Next
            Next
        Next
        ' Diversify escape directions even when the character has been completely
        ' motionless, so there is no displacement from which to learn a camera.
        If Recovering Then
            For i = 0 To 7
                Dim angle = i * Math.PI / 4 + _round * Math.PI / 12
                choices.Add(New MapPoint(512 + CInt(100 * Math.Cos(angle)), 397 + CInt(100 * Math.Sin(angle))))
            Next
        End If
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
