Imports MapPoint = System.Drawing.Point

' Roads where every X has one Y and decreasing X moves toward the farm.
' Other geometries can inherit FarmRoadSteering directly.
Friend MustInherit Class WestboundSteering
    Inherits FarmRoadSteering

    Private ReadOnly _townTolerance As Integer
    Private ReadOnly _lateralLimit As Integer
    Private Const MaxPassDistance As Integer = 25
    Private _followSide As Boolean
    Private _bypassUntilX As Integer?
    Private _bypassOffset As Integer
    Private _passSide As Integer = -1

    Protected Sub New(character As String, mapName As String, path As ReturnMap, townTolerance As Integer, lateralLimit As Integer)
        MyBase.New(character, mapName, path)
        _townTolerance = townTolerance
        _lateralLimit = lateralLimit
    End Sub

    Protected Shared Function IsWestbound(path As ReturnMap) As Boolean
        If path.HasManualGaps Then Return False
        For i = 1 To path.Route.Count - 1
            If path.Route(i).X >= path.Route(i - 1).X Then Return False
        Next
        Return True
    End Function

    ' Keep the actual samples through town and bends, including those
    ' collapsed into a single navigation waypoint.
    Protected Function RoadY(x As Integer) As Integer
        If x >= Spawn.X Then Return Spawn.Y
        For i = 1 To Road.Length - 1
            Dim a = Road(i - 1), b = Road(i)
            If x >= b.X Then Return CInt(a.Y + (b.Y - a.Y) * (a.X - x) / (a.X - b.X))
        Next
        Return Farm.Y
    End Function

    Protected MustOverride Function TownProbe(deviation As Integer) As MapPoint?

    Friend Overrides Function Passed(current As MapPoint, target As MapPoint) As Boolean
        Return target <> Farm AndAlso current.X <= target.X AndAlso target.X - current.X <= MaxPassDistance AndAlso
            Math.Abs(current.Y - RoadY(current.X)) <= 6
    End Function

    Friend Overrides Function NearRoute(p As MapPoint) As Boolean
        Return p.X >= Farm.X - 16 AndAlso p.X <= Spawn.X + 16 AndAlso Math.Abs(p.Y - RoadY(p.X)) <= 24
    End Function

    Protected Overrides Function NeedsRejoin(p As MapPoint) As Boolean
        ' Start turning back before a single stride would leave the corridor.
        Return Not NearRoute(p) OrElse LegTarget.X - p.X > MaxPassDistance OrElse (Not InTownApproach(p) AndAlso
            (Math.Abs(p.Y - RoadY(p.X)) >= 18 OrElse p.X > Spawn.X + 10 OrElse p.X < Farm.X - 10))
    End Function

    Friend Overrides ReadOnly Property Recovering As Boolean
        Get
            Return MyBase.Recovering OrElse _bypassUntilX.HasValue
        End Get
    End Property

    Friend Overrides Function InTownApproach(p As MapPoint) As Boolean
        Return p.X >= Spawn.X - 24 AndAlso p.X <= Spawn.X + 7 AndAlso Math.Abs(p.Y - RoadY(p.X)) <= _townTolerance
    End Function

    Protected Overrides Function CanChain(previous As MapPoint, current As MapPoint) As Boolean
        If _followSide OrElse current.X < Farm.X + 16 Then Return False
        Dim progress = previous.X - current.X
        Return progress >= 5 AndAlso progress <= 11 AndAlso Math.Abs(current.Y - RoadY(current.X)) <= 2 AndAlso
            Math.Abs(previous.Y - RoadY(previous.X)) <= 2 AndAlso Math.Abs(previous.Y - current.Y) <= 2 AndAlso
            Math.Abs(RoadY(current.X - 8) - current.Y) <= 2
    End Function

    Protected Overrides Function Cost(p As MapPoint) As Double
        ' Walking parallel to the road behind a wall is not useful progress.
        Return RespawnPlan.Distance(p, Farm) + 2 * Math.Max(0, Math.Abs(p.Y - RoadY(p.X)) - 2)
    End Function

    Friend Overrides Sub Observe(previous As MapPoint, current As MapPoint, Optional moving As Boolean = False)
        If ReturningToRoad Then
            _followSide = False
            _bypassUntilX = Nothing
            MyBase.Observe(previous, current, moving)
            Return
        End If
        If current <> previous AndAlso Math.Abs(previous.Y - RoadY(previous.X)) <= 3 AndAlso _stalls = 0 Then _lastClear = previous
        If _bypassUntilX.HasValue Then
            If current.X <= _bypassUntilX.Value Then _bypassUntilX = Nothing
        ElseIf current.X >= previous.X + 2 AndAlso _stalls >= 2 AndAlso previous.X > Farm.X + 10 Then
            ' Remember which obstacle we backed away from. Stay in the other
            ' lane until we have actually passed it, even across several clicks.
            _bypassUntilX = previous.X - 5
            _bypassOffset = _passSide * Math.Min(4, RecoveryLaneWidth(previous.X))
            _passSide = -_passSide
        End If
        ' A sidestep must be followed by forward motion before turning back
        ' into the lane. Returning to the same obstruction is not progress.
        _followSide = _stalls > 0 AndAlso current <> previous AndAlso Not _followSide
        MyBase.Observe(previous, current, moving)
    End Sub

    Protected Overrides Sub NextSweep()
        MyBase.NextSweep()
        _followSide = False
        _bypassUntilX = Nothing
    End Sub

    Protected Overrides Function GroundChoices(current As MapPoint, mapPanel As Rectangle, hud As Rectangle) As List(Of (Click As MapPoint, Action As String))
        Dim remainingX = current.X - Farm.X
        Dim center = RoadY(current.X)
        Dim choices As New List(Of (Click As MapPoint, Action As String))
        If Not CameraMeasured AndAlso (InTownApproach(current) OrElse _round > 0) Then
            ' Start with a short click beside the character. Both known spawn
            ' camera views can use this strip beside the right-hand map.
            If _round > 0 Then
                Dim probes As MapPoint() = {New MapPoint(499, 293), New MapPoint(635, 387), New MapPoint(480, 531), New MapPoint(414, 429)}
                choices.Add((probes(_round - 1), CameraProbe))
            End If
            Dim initial = TownProbe(current.Y - center)
            If initial.HasValue Then choices.Add((initial.Value, CameraProbe))
            choices.Add((If(current.Y - center >= 6, New MapPoint(420, 365), New MapPoint(438, 441)), CameraProbe))
            choices.Add((New MapPoint(478, 466), CameraProbe))
            choices.Add((New MapPoint(499, 293), CameraProbe))
            choices.Add((New MapPoint(635, 387), CameraProbe))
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
        Dim lateral = If(_followSide AndAlso remainingX > 10 AndAlso Math.Abs(lane - current.Y) <= 4, 0, Math.Clamp(lane - current.Y, -_lateralLimit, _lateralLimit))
        Dim side = If(current.Y >= center, -1, 1) * If(_round Mod 2 = 0, 1, -1)
        Dim width = RecoveryLaneWidth(current.X)
        Dim rejoin = If(remainingX <= 10, Farm.Y, center) - current.Y
        ' Only extend through a clear, wide lane with room before the next bend.
        If CameraMeasured AndAlso Not _bypassUntilX.HasValue AndAlso Not InTownApproach(current) AndAlso
            (Not Recovering OrElse _shortStep) AndAlso _stalls <= 2 AndAlso remainingX >= 20 AndAlso
            Math.Abs(rejoin) <= 2 AndAlso width > 2 Then
            Dim limit = Math.Min(12, current.X - LegTarget.X - 2)
            For offset = 1 To limit
                Dim x = current.X - offset
                If RecoveryLaneWidth(x) <= 2 OrElse Math.Abs(RoadY(x) - center) > 1 OrElse Math.Abs(RoadY(x) - current.Y) > 2 Then
                    limit = offset - 1
                    Exit For
                End If
            Next
            For stride = limit To 10 Step -1
                choices.Add((Ground(stride, 0), StraightAhead))
            Next
            If limit >= 10 Then choices.Add((Ground(10, RoadY(current.X - 10) - current.Y), StraightAhead))
        End If
        If Math.Abs(rejoin) >= 5 AndAlso (Not _bypassUntilX.HasValue OrElse Math.Abs(rejoin) > 9) Then
            ' Return to the road before traveling farther along the wrong side
            ' of a building. Back up on a diagonal if the direct path is blocked.
            For Each advance In {0, -3, 3, -5, 5}
                choices.Add((Ground(advance, Math.Clamp(rejoin, -6, 6)), "Rejoining the road"))
            Next
        End If
        If _bypassUntilX.HasValue Then
            Dim across = Math.Clamp(center + _bypassOffset - current.Y, -6, 6)
            If Math.Abs(across) >= 2 AndAlso Not _followSide Then choices.Add((Ground(0, across), "Stepping aside"))
            For Each stride In {8, 6, 4}
                choices.Add((Ground(stride, Math.Clamp(RoadY(current.X - stride) + _bypassOffset - current.Y, -6, 6)), "Following the detour"))
            Next
        ElseIf _stalls >= 3 AndAlso remainingX > 10 Then
            If _lastClear.HasValue AndAlso _lastClear.Value.X > current.X AndAlso _lastClear.Value.X - current.X <= 12 Then
                choices.Add((Ground(Math.Max(-6, current.X - _lastClear.Value.X), Math.Clamp(_lastClear.Value.Y - current.Y, -4, 4)), "Returning to clear ground"))
            End If
            If current.X <= Spawn.X + 2 Then
                For Each offset In {0, side * 2, -side * 2}
                    choices.Add((Ground(-4, offset), "Backing up"))
                Next
            End If
        End If
        ' At a wall, shorter clicks down the same line still hit the wall.
        ' Try an angle, then step completely aside before continuing forward.
        If _stalls > 0 AndAlso Not _followSide AndAlso remainingX > 10 Then
            If Math.Abs(lateral) >= 3 Then
                choices.Add((Ground(8, 0), "Trying a straight step"))
                choices.Add((Ground(6, 0), "Trying a shorter step"))
            Else
                Dim shoulder = Math.Min(4, width)
                For Each stride In {6, 0}
                    For Each direction In {side, -side}
                        Dim shift = RoadY(current.X - stride) + shoulder * direction - current.Y
                        If shift <> 0 Then choices.Add((Ground(stride, shift), "Trying a sidestep"))
                    Next
                Next
            End If
        End If
        If Math.Abs(rejoin) >= 5 AndAlso InTownApproach(current) Then
            ' Recover sideways first. Continue even if the first correction
            ' is blocked by an NPC, with bounded alternatives toward the road.
            For Each advance In {5, 2, 0, -2}
                choices.Add((Ground(advance, lateral), "Rejoining the road"))
            Next
        End If
        If width <= 2 AndAlso CameraMeasured AndAlso west > 4 Then
            choices.Add((Ground(4, Math.Clamp(RoadY(current.X - 4) - current.Y, -2, 2)), "Taking a short bridge step"))
        End If
        choices.Add((Ground(west, lateral), If(remainingX <= 10, "Approaching the farm", "Following the road")))
        If remainingX > 10 Then choices.Add((Ground(6, lateral), "Trying another stride"))
        ' If the panel covers a short correction, approach again from the
        ' exposed side with enough room for a full stride to the farm.
        If remainingX <= 10 Then
            For Each offset In {0, -2, 2, -4, 4}
                Dim back = Math.Max(-8, remainingX - 8)
                Dim shift = Math.Clamp(Farm.Y + offset - current.Y, -4, 4)
                Dim finish = Ground(remainingX - back, Farm.Y - current.Y - shift)
                If Not mapPanel.Contains(finish) AndAlso Not hud.Contains(finish) Then choices.Add((Ground(back, shift), "Adjusting the farm approach"))
            Next
        End If
        ' Try both shoulders, then a short sideways or backing step to get
        ' out from behind a corner.
        For Each stride In {8, 0, -3}
            For Each offset In {2, 4}
                For Each direction In {side, -side}
                    Dim shift = direction * offset
                    If Math.Abs(current.Y + shift - RoadY(current.X - stride)) > width OrElse current.X - stride < Farm.X - 4 Then Continue For
                    choices.Add((Ground(stride, shift), If(stride < 0, "Backing up", "Trying a sidestep")))
                Next
            Next
        Next
        ' Diversify escape directions even when the character has been completely
        ' motionless, so there is no displacement from which to learn a camera.
        If Recovering Then
            For i = 0 To 7
                Dim angle = i * Math.PI / 4 + _round * Math.PI / 12
                choices.Add((New MapPoint(512 + CInt(100 * Math.Cos(angle)), 397 + CInt(100 * Math.Sin(angle))), "Trying a new direction"))
            Next
        End If
        Return choices
    End Function
End Class
