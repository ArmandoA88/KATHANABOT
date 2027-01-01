Imports MapPoint = System.Drawing.Point

' Invert the overhead projection before comparing a ground click with map X/Y.
Friend NotInheritable Class FarmProjection
    Private Sub New()
    End Sub

    Friend Shared Function Axes(click As MapPoint) As (West As Double, Side As Double)
        Dim x = click.X - FarmGround.Feet.X, y = click.Y - FarmGround.Feet.Y
        Return ((2 * x + 19 * y) / 374.75, (19.5 * x - 2.125 * y) / 374.75)
    End Function

    Friend Shared Function Ground(west As Double, side As Double, angle As Double, scale As Double) As MapPoint
        Dim ahead = (west * Math.Cos(angle) + side * Math.Sin(angle)) / scale
        Dim across = (side * Math.Cos(angle) - west * Math.Sin(angle)) / scale
        Return New MapPoint(FarmGround.Feet.X + CInt(2.125 * ahead + 19 * across),
                            FarmGround.Feet.Y + CInt(19.5 * ahead - 2 * across))
    End Function

    Friend Shared Function Landing(current As MapPoint, click As MapPoint, angle As Double?, scale As Double) As MapPoint?
        If Not angle.HasValue Then Return Nothing
        Dim aim = Axes(click), c = Math.Cos(angle.Value), s = Math.Sin(angle.Value)
        Return New MapPoint(current.X - CInt(scale * (aim.West * c - aim.Side * s)),
                            current.Y + CInt(scale * (aim.West * s + aim.Side * c)))
    End Function
End Class

' A fresh guide per walk. Planning a map drag never counts as a sample.
Friend NotInheritable Class FarmCameraGuide
    Friend Const MinimumScale As Double = 0.23
    Private Const Corridor As Double = 2.5
    Private Const CrossingWidth As Double = 6
    Private Const LookAhead As Double = 12
    Private Const MinStride As Double = 4.3
    Private Shared ReadOnly Bearings As Integer() = {0, 15, -15, 30, -30, 45, -45, 60, -60, 75, -75}
    Private ReadOnly _history As FarmCameraHistory
    Private ReadOnly _blocked As New HashSet(Of MapPoint)
    Private _samples, _retry As Integer
    Private _checkingTurn, _shortStep As Boolean
    Private _probeAngle, _turnCandidate As Double?
    Private _probeDistance, _probeExpected, _candidateScale As Double
    Private _probeEnd As MapPoint
    Private _origin, _target As MapPoint?
    Private _liveScale As Double
    Friend ReadOnly Property Angle As Double?
    Friend ReadOnly Property HasBearing As Boolean
        Get
            Return Angle.HasValue OrElse _probeAngle.HasValue
        End Get
    End Property
    Friend ReadOnly Property TryOppositeSide As Boolean
        Get
            ' At a wall the only exposed half of the screen can be impassable.
            Return Not HasBearing AndAlso _retry >= 2
        End Get
    End Property
    Friend ReadOnly Property Scale As Double = 1
    Friend ReadOnly Property PredictionError As Double?
    Friend Property RecoveryAim As MapPoint?
    Friend Property RecoveryStatus As String = ""

    Friend Sub New(Optional history As FarmCameraHistory = Nothing)
        _history = history
    End Sub

    Friend Sub StartLeg(origin As MapPoint?, target As MapPoint)
        If Not _target.Equals(target) Then
            _retry = 0
            _blocked.Clear()
        End If
        _origin = origin
        _target = target
    End Sub

    Friend Sub ResetView()
        _Angle = Nothing
        _Scale = 1
        _PredictionError = Nothing
        _samples = 0
        _checkingTurn = False
        _probeAngle = Nothing
        _turnCandidate = Nothing
        _shortStep = False
        _retry = 0
        _blocked.Clear()
        RecoveryAim = Nothing
    End Sub

    Friend ReadOnly Property Status As String
        Get
            If TryOppositeSide Then Return "Checking the opposite side for clear ground"
            If Not Angle.HasValue AndAlso _probeAngle.HasValue Then Return "Confirming camera direction toward the route"
            If Not Angle.HasValue Then Return "Measuring camera direction from a short ground click"
            If RecoveryAim.HasValue Then Return $"{RecoveryStatus} toward {RecoveryAim.Value.X} / {RecoveryAim.Value.Y}"
            If _checkingTurn Then Return "Checking the changed camera direction"
            If _shortStep Then Return "Short step detected. Aiming farther ahead"
            If _retry = 1 Then Return "Retrying the measured direction on nearby ground"
            If _retry > 1 Then Return "Trying another forward angle"
            Return "Following the route using the measured camera direction"
        End Get
    End Property

    Friend Function Predict(current As MapPoint, click As MapPoint) As MapPoint?
        Return FarmProjection.Landing(current, click, Angle, Scale)
    End Function

    Friend Shared Function SimilarBearing(ideal As MapPoint, exposed As MapPoint?) As Boolean
        If Not exposed.HasValue Then Return False
        Dim a = FarmProjection.Axes(ideal), b = FarmProjection.Axes(exposed.Value)
        Dim dot = a.West * b.West + a.Side * b.Side
        Dim cross = a.West * b.Side - a.Side * b.West
        Return dot > 0 AndAlso Math.Abs(cross) <= 0.36 * dot ' Within 20 degrees.
    End Function

    Friend Sub Observe(previous As MapPoint, current As MapPoint, click As MapPoint)
        Dim distance = RespawnPlan.Distance(previous, current), predicted = Predict(previous, click)
        _PredictionError = If(predicted.HasValue, RespawnPlan.Distance(predicted.Value, current), CType(Nothing, Double?))
        _shortStep = FarmGround.ShortMove(previous, current)
        ' The V2 client can travel just two units for a 100-pixel click.
        ' Only an actual stop should fan the next click out to another angle.
        If current = previous Then
            _blocked.Add(click)
            _retry += 1
            If _retry > 1 Then _probeAngle = Nothing
            _turnCandidate = Nothing
            Return
        End If
        _blocked.Clear()
        _retry = 0
        Dim aim = FarmProjection.Axes(click)
        Dim expected = Math.Sqrt(aim.West ^ 2 + aim.Side ^ 2)
        ' At very close zoom the first click can move only one unit on each
        ' axis. Keep that direction for a confirming click instead of repeating
        ' the same screen bearing farther away from the road.
        Dim shortProbe = Not Angle.HasValue AndAlso _shortStep
        If distance > MapNavigator.MaxFarmStep OrElse expected < 3 OrElse
            (Not shortProbe AndAlso distance < expected * MinimumScale) OrElse distance > expected * 1.65 Then
            _probeAngle = Nothing
            _turnCandidate = Nothing
            Return
        End If
        Dim west = previous.X - current.X, side = current.Y - previous.Y
        Dim observed = Math.Atan2(aim.West * side - aim.Side * west, aim.West * west + aim.Side * side)
        Dim ratio = distance / expected
        ' A single small slide cannot rotate an established view. During
        ' startup, measure farther along the tentative bearing. If space is
        ' tight, two consecutive agreeing short movements can confirm it.
        Dim paired = False
        If distance <= 3 Then
            If Angle.HasValue AndAlso (distance < 1.8 OrElse
                Math.Abs(Math.IEEERemainder(observed - Angle.Value, Math.Tau)) <= Math.PI / 4 OrElse
                Math.Abs(ratio / Scale - 1) > 0.4) Then
                _probeAngle = Nothing
                _turnCandidate = Nothing
                Return
            End If
            Dim offset = Math.IEEERemainder(observed - _probeAngle.GetValueOrDefault(), Math.Tau)
            If Not _probeAngle.HasValue OrElse previous <> _probeEnd OrElse distance + _probeDistance < 3 OrElse
                Math.Abs(offset) > Math.PI / 8 OrElse
                Math.Abs(ratio / (_probeDistance / _probeExpected) - 1) > 0.4 Then
                _probeAngle = observed
                _probeEnd = current
                _probeDistance = distance
                _probeExpected = expected
                Return
            End If
            observed = _probeAngle.Value + offset * distance / (distance + _probeDistance)
            ratio = (distance + _probeDistance) / (expected + _probeExpected)
            paired = True
        End If
        _probeAngle = Nothing
        Dim change = Math.IEEERemainder(observed - Angle.GetValueOrDefault(), Math.Tau)
        ' A deflection can appear to change both angle and zoom. Confirm a
        ' large scale jump even if the apparent turn is under 45 degrees.
        Dim scaleJump = _samples >= 2 AndAlso (ratio > Scale * 1.65 OrElse ratio < Scale / 1.65)
        If Angle.HasValue AndAlso Not paired AndAlso (Math.Abs(change) > Math.PI / 4 OrElse scaleJump) Then
            If Not _turnCandidate.HasValue OrElse Math.Abs(Math.IEEERemainder(observed - _turnCandidate.Value, Math.Tau)) > Math.PI / 7 OrElse
                (scaleJump AndAlso Math.Abs(ratio / _candidateScale - 1) > 0.35) Then
                _turnCandidate = observed
                _candidateScale = ratio
                _checkingTurn = True
                Return
            End If
        End If
        _turnCandidate = Nothing
        If Not Angle.HasValue OrElse Math.Abs(change) > Math.PI / 7 OrElse Math.Abs(ratio / Scale - 1) > 0.32 Then
            ' A changed view replaces the old angle. Check it on a shorter
            ' stride before trusting it for long clicks or saving history.
            _checkingTurn = Angle.HasValue
            _Angle = observed
            Dim known = _history?.VerifiedScale(observed, ratio)
            _Scale = If(known.HasValue, (ratio + known.GetValueOrDefault()) / 2, ratio)
            _liveScale = ratio
            _samples = 1
        Else
            Dim weight = If(distance < 6, 0.32, If(PredictionError.GetValueOrDefault() >= 2, 0.8, 0.55))
            _Angle = Math.IEEERemainder(Angle.Value + change * weight, Math.Tau)
            _Scale += weight * (ratio - Scale)
            _checkingTurn = False
            _samples += 1
            _liveScale += (ratio - _liveScale) / _samples
        End If
    End Sub

    Friend Sub ConfirmArrival()
        If _samples >= 2 Then _history?.RecordSuccess(Angle.Value, _liveScale, _samples)
        _samples = 0
    End Sub

    Friend Shared Function Straight(origin As MapPoint?, target As MapPoint, following As MapPoint) As Boolean
        If following = target OrElse ReturnMap.IsManualGap(target, following) Then Return False
        If Not origin.HasValue Then Return True
        If ReturnMap.IsManualGap(origin.Value, target) Then Return False
        Dim dx = target.X - origin.Value.X, dy = target.Y - origin.Value.Y
        Dim nx = following.X - target.X, ny = following.Y - target.Y
        Dim dot = dx * nx + dy * ny
        Return dot > 0 AndAlso dot * dot >= 0.97 * (dx * dx + dy * dy) * (nx * nx + ny * ny)
    End Function

    Friend Shared Function Passed(previous As MapPoint, current As MapPoint, origin As MapPoint?,
                                  target As MapPoint, following As MapPoint, Optional beyond As MapPoint? = Nothing) As Boolean
        If previous = current OrElse RespawnPlan.Distance(previous, current) > MapNavigator.MaxFarmStep OrElse
            Not Straight(origin, target, following) Then Return False
        Dim nx = following.X - target.X, ny = following.Y - target.Y
        Dim length = RespawnPlan.Distance(target, following)
        Dim along = ((current.X - target.X) * nx + (current.Y - target.Y) * ny) / length
        Dim offset = ((current.X - target.X) * ny - (current.Y - target.Y) * nx) / length
        If along < 0 OrElse Math.Abs(offset) > CrossingWidth Then Return False
        If along > length AndAlso (Not beyond.HasValue OrElse Not Straight(target, following, beyond.Value) OrElse
            along > length + RespawnPlan.Distance(following, beyond.Value)) Then Return False
        Dim forward = (current.X - previous.X) * nx + (current.Y - previous.Y) * ny
        Dim priorOffset = ((previous.X - target.X) * ny - (previous.Y - target.Y) * nx) / length
        Return forward > 0 OrElse (forward = 0 AndAlso Math.Abs(offset) < Math.Abs(priorOffset))
    End Function

    ' A player can travel parallel to a road outside the crossing width
    ' for several clicks. Search only the uninterrupted straight prefix.
    ' Do not extend a succession of gentle bends into a shortcut.
    Private Shared Iterator Function StraightLegs(origin As MapPoint?, pending As IEnumerable(Of MapPoint)) As IEnumerable(Of (Start As MapPoint, Finish As MapPoint))
        Dim anchor As MapPoint? = Nothing, target As MapPoint? = Nothing
        Dim ux As Double, uy As Double
        For Each finish In pending
            If Not target.HasValue Then
                target = finish
                Continue For
            End If
            If Not Straight(origin, target.Value, finish) Then Exit For
            If Not anchor.HasValue Then
                anchor = target
                Dim length = RespawnPlan.Distance(target.Value, finish)
                ux = (finish.X - target.Value.X) / length
                uy = (finish.Y - target.Value.Y) / length
            ElseIf Math.Abs((finish.X - anchor.Value.X) * uy - (finish.Y - anchor.Value.Y) * ux) > 1 OrElse
                (finish.X - target.Value.X) * ux + (finish.Y - target.Value.Y) * uy <= 0 Then
                Exit For
            End If
            Yield (target.Value, finish)
            origin = target
            target = finish
        Next
    End Function

    Friend Shared Function CrossedCount(previous As MapPoint, current As MapPoint, origin As MapPoint?,
                                        pending As IEnumerable(Of MapPoint)) As Integer
        Dim count = 0
        For Each leg In StraightLegs(origin, pending)
            count += 1
            If Passed(previous, current, origin, leg.Start, leg.Finish) Then Return count
            If (current.X - leg.Finish.X) * (leg.Finish.X - leg.Start.X) +
                (current.Y - leg.Finish.Y) * (leg.Finish.Y - leg.Start.Y) < 0 Then Exit For
            origin = leg.Start
        Next
        Return 0
    End Function

    ' Once past the target on a straight stretch, approach the road from
    ' the side. Never let recovery steer back to the obsolete waypoint.
    ' This is an aim only. Passing still needs a measured, near-road step.
    Friend Shared Function ForwardRejoin(current As MapPoint, origin As MapPoint?, target As MapPoint,
                                         following As MapPoint?, beyond As MapPoint?) As MapPoint?
        If Not following.HasValue Then Return Nothing
        Return ForwardRejoin(current, origin, If(beyond.HasValue, {target, following.Value, beyond.GetValueOrDefault()}, {target, following.Value}))
    End Function

    Friend Shared Function ForwardRejoin(current As MapPoint, origin As MapPoint?,
                                         pending As IEnumerable(Of MapPoint), Optional leadUnits As Integer = 8) As MapPoint?
        Dim last As MapPoint? = Nothing
        For Each leg In StraightLegs(origin, pending)
            Dim dx = leg.Finish.X - leg.Start.X, dy = leg.Finish.Y - leg.Start.Y
            Dim length = RespawnPlan.Distance(leg.Start, leg.Finish)
            Dim along = ((current.X - leg.Start.X) * dx + (current.Y - leg.Start.Y) * dy) / length
            If along < 0 Then Return last
            last = leg.Finish
            If along >= length Then Continue For
            Dim lead = Math.Min(length, along + leadUnits)
            Return New MapPoint(CInt(leg.Start.X + lead * dx / length), CInt(leg.Start.Y + lead * dy / length))
        Next
        Return last
    End Function

    Private Function Aim(current As MapPoint, target As MapPoint, following As MapPoint?) As (X As Double, Y As Double)
        If RecoveryAim.HasValue AndAlso RecoveryAim.Value <> current Then
            Return (RecoveryAim.Value.X - current.X, RecoveryAim.Value.Y - current.Y)
        End If
        Dim dx As Double = target.X - current.X, dy As Double = target.Y - current.Y
        Dim through = following.HasValue AndAlso Straight(_origin, target, following.Value)
        Dim leg = If(through, following.Value, target)
        Dim start = If(through, target, _origin.GetValueOrDefault(target))
        Dim length = RespawnPlan.Distance(start, leg)
        If length = 0 Then Return (dx, dy)
        Dim ux = (leg.X - start.X) / length, uy = (leg.Y - start.Y) / length
        Dim remaining = dx * ux + dy * uy, side = -dx * uy + dy * ux
        Dim ahead = If(_shortStep, 14.0, LookAhead)
        If through Then
            If Not _origin.HasValue AndAlso remaining > LookAhead Then Return (dx, dy)
            ahead = Math.Min(ahead, remaining + length)
            If ahead <= 0 Then Return (dx, dy)
        ElseIf remaining <= ahead Then
            Return (dx, dy)
        End If
        If Math.Abs(side) <= Corridor Then
            side = 0
        ElseIf through AndAlso Math.Abs(side) >= 4 Then
            ' Correct drift before a long forward step can carry us along a fence.
            ahead = Math.Min(ahead, 4)
        End If
        Return (ux * ahead - uy * side, uy * ahead + ux * side)
    End Function

    Friend Function Choose(current As MapPoint, target As MapPoint, following As MapPoint?,
                           covered As Func(Of MapPoint, Boolean)) As MapPoint?
        If current = target Then Return Nothing
        Dim direction = Aim(current, target, following)
        Dim distance = Math.Sqrt(direction.X ^ 2 + direction.Y ^ 2)
        Dim bearing = Math.Atan2(direction.Y, -direction.X)
        Dim probe = Not Angle.HasValue
        Dim stride = Math.Min(distance, If(_checkingTurn, 6.5, LookAhead))
        If probe Then
            bearing = If(direction.X > 0, -Math.PI / 2, Math.PI / 2)
            If _probeAngle.HasValue AndAlso current = _probeEnd Then
                bearing = Math.Atan2(direction.Y, -direction.X) - _probeAngle.Value
            ElseIf TryOppositeSide Then
                bearing += Math.PI
            End If
            stride = If(_shortStep OrElse TryOppositeSide, 12.0, 5.25)
        ElseIf distance < MinStride * Scale - 1 Then
            ' Two safe sides of a triangle instead of repeatedly overshooting.
            Const reach As Double = 5.25
            Dim offset = Math.Acos(distance / (2 * reach * Scale))
            For Each sign In {1, -1}
                Dim heading = bearing + sign * offset
                Dim pixel = FarmProjection.Ground(reach * Math.Cos(heading), reach * Math.Sin(heading), Angle.Value, 1)
                If FarmGround.Clear(pixel) AndAlso Not _blocked.Contains(pixel) AndAlso (covered Is Nothing OrElse Not covered(pixel)) Then Return pixel
            Next
        ElseIf _shortStep AndAlso distance >= 8 AndAlso Not _checkingTurn Then
            stride = Math.Min(distance, 14.0)
        ElseIf distance > stride + 1 AndAlso distance - stride < MinStride * Scale AndAlso Not _checkingTurn AndAlso
            RespawnPlan.Distance(current, target) <= distance + 0.5 Then
            stride = distance / 2
        End If
        Dim maximum = Math.Clamp(stride / Scale, MinStride, 15.0)
        ' A single ignored click is common in a busy client. Vary the stride
        ' first, preserving the measured heading before trying wider angles.
        Dim first = If(RecoveryAim.HasValue AndAlso Not probe, 0, Math.Max(0, _retry - If(HasBearing, 1, 0)))
        If TryOppositeSide Then first = _retry - 2
        Dim fallback As MapPoint?
        For i = 0 To Bearings.Length - 1
            Dim index = (i + first) Mod Bearings.Length
            Dim radians = bearing + Bearings(index) * Math.PI / If(probe, 90, 180)
            Dim length = maximum
            Do
                Dim pixel = FarmProjection.Ground(length * Math.Cos(radians), length * Math.Sin(radians), Angle.GetValueOrDefault(), 1)
                If FarmGround.Clear(pixel) AndAlso (covered Is Nothing OrElse Not covered(pixel)) Then
                    If Not _blocked.Contains(pixel) Then Return pixel
                    If Not fallback.HasValue Then fallback = pixel
                End If
                If length <= MinStride Then Exit Do
                length = Math.Max(MinStride, length - 1)
            Loop
        Next
        Return fallback
    End Function
End Class
