Imports MapPoint = System.Drawing.Point

' The movement controller counts individual attempts. This separate clock
' measures progress along the whole leg across angle changes and sweeps.
Friend NotInheritable Class FarmProgress
    ' One coordinate step toward a diagonal target can reduce distance by
    ' less than one unit. It still needs two fresh readings beyond the best.
    Private Const MinimumGain As Double = 0.5
    Private _remaining As Integer
    Private _target As MapPoint
    Private _since As Long
    Private _lastRead As Long
    Private _best As Double
    Private _candidate As Double?
    Private _candidateAt As Long
    Friend ReadOnly Property Stage As Integer
    Friend ReadOnly Property StalledSeconds As Integer

    Friend Sub Reset()
        _remaining = 0
        _Stage = 0
        _StalledSeconds = 0
    End Sub

    ' Choosing a new approach isn't progress. Preserve the original deadline
    ' until two actual observations establish a gain toward the new target.
    Friend Sub Retarget(goal As MapPoint, remaining As Integer)
        If _remaining = 0 OrElse (goal = _target AndAlso remaining = _remaining) Then Return
        _remaining = remaining
        _target = goal
        _best = Double.PositiveInfinity
        _candidate = Nothing
    End Sub

    ' Only pass a position for fresh, verified readings. A different X/Y
    ' alone is insufficient: walking back and forth must still time out.
    Friend Function Check(goal As MapPoint, remaining As Integer, now As Long,
                          Optional position As MapPoint? = Nothing, Optional captured As Long = 0) As Integer
        If remaining <> _remaining OrElse goal <> _target Then
            _remaining = remaining
            _target = goal
            _since = now
            _lastRead = 0
            _best = Double.PositiveInfinity
            _candidate = Nothing
        End If
        If position.HasValue AndAlso captured > _lastRead AndAlso captured <= now AndAlso now - captured <= 1500 Then
            _lastRead = captured
            Dim distance = RespawnPlan.Distance(position.Value, goal)
            If Double.IsPositiveInfinity(_best) Then
                _best = distance
            ElseIf distance > _best - MinimumGain Then
                _candidate = Nothing
            ElseIf Not _candidate.HasValue OrElse captured - _candidateAt > 1500 Then
                _candidate = distance
                _candidateAt = captured
            Else
                _best = Math.Max(distance, _candidate.Value)
                _candidate = Nothing
                _since = now
            End If
        End If
        _StalledSeconds = CInt(Math.Clamp((now - _since) \ 1000, 0L, 120L))
        Select Case StalledSeconds
            Case 0 To 4
                _Stage = 0
            Case 5 To 9
                _Stage = 5
            Case 10 To 19
                _Stage = 10
            Case 20 To 29
                _Stage = 20
            Case 30 To 59
                _Stage = 30
            Case 60 To 119
                _Stage = 60
            Case Else
                _Stage = 120
        End Select
        Return Stage
    End Function
End Class

Partial Friend NotInheritable Class MapNavigator
    Private ReadOnly _farmProgress As New FarmProgress()
    Private _appliedStage As Integer
    Private _arrivalSteering As FarmRoadSteering
    Private _arrivalCamera As FarmCameraGuide
    Private _arrivalObstacles, _obstacles As FarmObstacleRecovery
    Private _farmPace As New FarmPace()
    Private _stallLogged, _replannedAt As Integer

    Private Sub AwaitFarmArrival(now As Long)
        _arrivalSteering = _roadSteering
        _arrivalCamera = _groundSteering.Camera
        _arrivalObstacles = _obstacles
        _returnState.Arrived(now)
    End Sub

    Private Sub InitializeRecordedFarm(character As String, mapName As String, path As ReturnMap)
        Dim folder = IO.Path.GetDirectoryName(_file)
        _groundSteering = New MapGroundSteering(farmRoute:=True) With {
            .Camera = New FarmCameraGuide(New FarmCameraHistory(folder, character, mapName, path))}
        _obstacles = New FarmObstacleRecovery(folder, mapName, path)
        _farmPace = New FarmPace()
    End Sub

    Private Sub ResetFarmProgress()
        _farmProgress.Reset()
        _appliedStage = 0
        _stallLogged = 0
        _replannedAt = 0
    End Sub

    Private Function FarmWalkExpired(now As Long, Optional sample As NavigationReading = Nothing) As Boolean
        Dim automatic = _returnState.Phase = RespawnPhase.Walking
        If _walkingFarm Is Nothing OrElse _targets Is Nothing OrElse _targets.Count = 0 OrElse
            (Not automatic AndAlso (_returnState.Phase <> RespawnPhase.Monitoring OrElse _manualWalkOwner = "")) Then
            ResetFarmProgress()
            Return False
        End If
        Dim goal = _targets.Peek()
        ' The pad, its last bend and the landing make one crossing. Stepping
        ' off the pad to reopen Ciudad Anu must not buy another two minutes.
        Dim crossing = OnTimedPortalApproach(goal)
        Dim location As MapPoint? = Nothing
        If sample IsNot Nothing AndAlso sample.MapName = _playbackMap AndAlso _playbackOwner <> "" AndAlso
            sample.Character = _playbackOwner AndAlso sample.Hp.GetValueOrDefault() > 0 AndAlso
            sample.Prompt.Equals(False) AndAlso Not sample.OrdinaryDeathPrompt AndAlso sample.RouteLayoutVerified AndAlso
            sample.MapPanelVisible AndAlso sample.InventoryInspected AndAlso Not sample.OtherPanelOpen AndAlso
            sample.Portal = PortalView.None AndAlso Not AwaitingShambalaLanding() Then
            location = sample.Position
        End If
        Dim stage = _farmProgress.Check(If(crossing, ShambalaRoute.Entry, goal), If(crossing, -1, _targets.Count),
                                        now, location, If(sample?.CapturedAt, 0L))
        Dim seconds = _farmProgress.StalledSeconds
        If seconds < 3 Then
            _stallLogged = 0
            _replannedAt = 0
        ElseIf (seconds >= 15 AndAlso _stallLogged < 15) OrElse (seconds >= 40 AndAlso _stallLogged < 40) Then
            _stallLogged = seconds
            NoteFarmStall($"No confirmed progress for {seconds}s toward {goal.X} / {goal.Y}. {_lastStatus}")
        End If
        If stage < 120 Then Return False
        Dim reason = $"Return paused on {_playbackMap}. No confirmed progress toward {goal.X} / {goal.Y} for 120s."
        If _lastStatus <> "" Then reason &= " " & _lastStatus
        If automatic Then
            ClearReturnCheckpoint()
            HaltReturn(reason)
        Else
            Halt(reason)
        End If
        Return True
    End Function

    Private Function OnTimedPortalApproach(target As MapPoint) As Boolean
        Return _transit IsNot Nothing AndAlso
            (target = ShambalaRoute.Landing OrElse ShambalaRoute.NearPortal(target))
    End Function

    ' Recalibrate once per stall and only between steps. The usual camera,
    ' owner, panel, portal and fresh-frame gates still apply to every input.
    Private Sub AdjustFarmRecovery(current As MapPoint, sample As NavigationReading)
        Dim stage = _farmProgress.Stage
        Dim seconds = _farmProgress.StalledSeconds
        If seconds >= 15 AndAlso seconds < 20 Then stage = 15
        If seconds >= 3 AndAlso seconds < 5 Then stage = 3
        If seconds >= 6 AndAlso seconds < 10 Then stage = 6
        If seconds >= 25 AndAlso seconds < 30 Then stage = 25
        If seconds >= 40 AndAlso seconds < 60 Then stage = 40
        If _walkingFarm Is Nothing OrElse stage = _appliedStage OrElse sample Is Nothing OrElse
            sample.OtherPanelOpen OrElse sample.Portal <> PortalView.None OrElse AwaitingShambalaLanding() OrElse
            Not ReadyForRouteDrag(sample, current, _playbackOwner) Then Return
        If stage >= 15 AndAlso _appliedStage < 15 Then
            _routeCameraPending = True
            _zoomNotchesRemaining = 0
            _adaptiveDrags.Clear()
            _groundAfterDrag = Nothing
            If _roadSteering Is Nothing Then _groundSteering.RecalibrateFarm()
        End If
        _roadSteering?.ApplyRecoveryStage(stage, current)
        _appliedStage = stage
    End Sub
End Class
