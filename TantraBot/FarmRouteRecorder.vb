Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class MapNavigator
    Private Const FreshFarmSampleMs As Integer = 1600
    Private Const MapReopenWaitMs As Integer = 8000
    Private Const MapTransitionRetryMs As Integer = 6500
    Private _awaitingRecordingRespawn As Boolean
    Private _confirmedDuringSpawnCheck As Boolean
    Private _replayDeclinedSpawn As Boolean
    Private _farmRecording As Boolean
    Private _farmStartedAt As Long
    Private _farmSampleAt As Long
    Private ReadOnly _farmGap As New RecordingReadGap()
    Private _farmOwner As String = ""
    Private Enum GameMapLayout
        Hidden
        Compact
        Expanded
    End Enum
    Private _sampledMapLayout As GameMapLayout?
    Private _sentFromLayout As GameMapLayout?
    Private _mapPressesWithoutChange As Integer
    Private _mapRequestSampleAt As Long?
    Private _mapRequestedAt As Long?
    Private _mapCleanupPending As Boolean
    Private _nextIdleMapCheck As Long
    Private _lastRouteReadout As Rectangle
    Private _firstSpawnMapRequestAt As Long?
    Private _farmMap As String = ""
    Private _spawnCandidate As MapPoint?
    Private _confirmSpawnManually As Boolean
    Private _manualFarmStart As Boolean
    Private _farmDraft As List(Of MapPoint)
    Private ReadOnly _farmTrail As New FarmBreadcrumbTrail()
    Private _playbackMap As String = ""
    Private _playbackOwner As String = ""
    Private _playbackRoute As IReadOnlyList(Of MapPoint)
    Private _traveled As New List(Of MapPoint?)
    Private ReadOnly _travelReadGap As New RecordingReadGap()
    Private _travelBreak As Boolean
    Private _travelReadAt As Long

    ' Both recorders skip bad readings. After a longer gap, two fresh local
    ' readings establish where recording continues, even if the player walked on.
    Private NotInheritable Class RecordingReadGap
        Private _pending As Boolean
        Private _needsConfirmation As Boolean
        Private _lastFrameAt As Long
        Private _candidate As MapPoint?
        Private _candidateAt As Long
        Private _candidateVelocity As SizeF?
        Public Property ConfirmedStart As MapPoint?

        Public ReadOnly Property Pending As Boolean
            Get
                Return _pending
            End Get
        End Property

        Public Sub Reset()
            _pending = False
            _needsConfirmation = False
            _lastFrameAt = 0
            _candidate = Nothing
            _candidateVelocity = Nothing
            ConfirmedStart = Nothing
        End Sub

        Public Sub Hold(Optional requireConfirmation As Boolean = False, Optional capturedAt As Long = 0)
            If capturedAt > 0 AndAlso capturedAt <= _lastFrameAt Then Return
            _lastFrameAt = Math.Max(_lastFrameAt, capturedAt)
            _pending = True
            _needsConfirmation = _needsConfirmation OrElse requireConfirmation
            _candidate = Nothing
            _candidateVelocity = Nothing
            ConfirmedStart = Nothing
        End Sub

        Private Function ConfirmsCandidate(position As MapPoint, capturedAt As Long) As Boolean
            If Not _candidate.HasValue Then Return False
            Dim elapsed = capturedAt - _candidateAt
            Dim dx = position.X - _candidate.Value.X, dy = position.Y - _candidate.Value.Y
            If elapsed > FreshFarmSampleMs OrElse Distance(_candidate.Value, position) > MaxFarmStep Then
                _candidateVelocity = Nothing
                Return False
            End If
            ' Confirm normal displacement against elapsed time, or a brisk walk against
            ' the speed and direction of the preceding pair of fresh readings.
            Dim allowance = 2 + elapsed / 100.0
            If CDbl(dx) ^ 2 + CDbl(dy) ^ 2 <= allowance ^ 2 Then Return True
            If _candidateVelocity.HasValue Then
                Dim v = _candidateVelocity.Value
                If (dx - v.Width * elapsed) ^ 2 + (dy - v.Height * elapsed) ^ 2 <= allowance ^ 2 Then Return True
            End If
            _candidateVelocity = New SizeF(CSng(dx / elapsed), CSng(dy / elapsed))
            Return False
        End Function

        Public Function Accept(anchor As MapPoint, anchorAt As Long, position As MapPoint, capturedAt As Long) As Boolean
            If capturedAt <= Math.Max(anchorAt, _lastFrameAt) Then Return False
            _lastFrameAt = capturedAt
            ConfirmedStart = Nothing
            Dim elapsed = capturedAt - anchorAt, stepLength = Distance(anchor, position)
            Dim ordinaryStep = Math.Min(MaxFarmStep, Math.Max(10, 2 + elapsed / 100.0))
            If Not _pending AndAlso elapsed <= FreshFarmSampleMs AndAlso stepLength <= ordinaryStep Then Return True
            If _needsConfirmation OrElse elapsed > 2000 OrElse stepLength > 4 Then
                Dim backNearAnchor = stepLength <= 4 AndAlso _candidate.HasValue AndAlso Distance(anchor, _candidate.Value) > 4
                If backNearAnchor Then _candidateVelocity = Nothing
                If backNearAnchor OrElse Not ConfirmsCandidate(position, capturedAt) Then
                    _candidate = position
                    _candidateAt = capturedAt
                    _pending = True
                    Return False
                End If
                ConfirmedStart = _candidate
            End If
            _pending = False
            _needsConfirmation = False
            _candidate = Nothing
            _candidateVelocity = Nothing
            Return True
        End Function
    End Class

    Private Function RecordingOwner(sample As NavigationReading) As String
        If Not sample.CanRequestMap OrElse sample.OrdinaryDeathPrompt OrElse sample.Prompt.GetValueOrDefault() OrElse
            (sample.Hp.HasValue AndAlso sample.Hp.Value <= 0) OrElse _recordingCharacter Is Nothing OrElse
            Not KeyPresserSettings.IsCharacterName(sample.Character) OrElse
            Not String.Equals(sample.Character, _recordingCharacter(), StringComparison.Ordinal) Then Return ""
        Return sample.Character
    End Function

    Private Shared Function RecordingNeedsConfirmation(sample As NavigationReading, expectedMap As String, expectedOwner As String) As Boolean
        If (sample.MapName <> "" AndAlso sample.MapName <> expectedMap) OrElse
            (sample.Character <> "" AndAlso sample.Character <> expectedOwner) OrElse sample.OrdinaryDeathPrompt OrElse
            sample.Prompt.GetValueOrDefault() OrElse (sample.Hp.HasValue AndAlso sample.Hp.Value <= 0) Then Return True
        Return Not sample.MapLayoutAmbiguous AndAlso sample.CanRequestMap AndAlso (sample.CompactMapVisible OrElse
            (Not sample.MapPanelVisible AndAlso Not sample.DisplayPosition.HasValue AndAlso Not sample.Position.HasValue AndAlso
             Not sample.OtherPanelOpen AndAlso sample.Inventory.IsEmpty AndAlso sample.NoticePanels.Count = 0))
    End Function

    Private ReadOnly _recordOnRespawn As New CheckBox With {.Text = "Record my walk after each respawn", .AutoSize = True}
    Private ReadOnly _farmNotice As Label = RouteStatusLabel("Farm recording status")
    Private _startFarm As ModernButton
    Private _saveFarm As ModernButton
    Private _cancelFarm As ModernButton
    Private _toggleGameMap As ModernButton
    Private _syncingFarm As Boolean

    Friend ReadOnly Property RecordingRespawnRoute As Boolean
        Get
            Return _farmRecording
        End Get
    End Property

    Private ReadOnly Property WantsFullMap As Boolean
        Get
            Return _farmRecording OrElse ReturnNeedsCoordinates OrElse _pendingMapAction IsNot Nothing OrElse
                _draft IsNot Nothing OrElse _targets IsNot Nothing
        End Get
    End Property

    Friend ReadOnly Property AwaitingRecordingRespawn As Boolean
        Get
            Return _awaitingRecordingRespawn AndAlso (RecordAfterRespawn OrElse ReturnRecoveryActive)
        End Get
    End Property

    Friend ReadOnly Property RespawnRecordingNotice As String
        Get
            Return _farmNotice.Text
        End Get
    End Property

    Friend ReadOnly Property CanFinishRespawnRoute As Boolean
        Get
            If Not _farmRecording OrElse _farmGap.Pending OrElse _farmDraft Is Nothing OrElse _farmDraft.Count < 2 OrElse
                Environment.TickCount64 - _farmSampleAt > FreshFarmSampleMs Then Return False
            If _recordingCharacter Is Nothing OrElse Not String.Equals(_farmOwner, _recordingCharacter(), StringComparison.Ordinal) Then Return False
            Dim map = _returnPlan.ForMap(_farmMap)
            ' Saving a shorter walk clamps the start area to fit, down to one unit.
            Return map IsNot Nothing AndAlso Distance(_farmDraft.First(), _farmDraft.Last()) > 1 + map.FarmRadius
        End Get
    End Property

    Friend ReadOnly Property BreadcrumbSummary As String
        Get
            If Not _farmRecording Then Return ""
            If _farmDraft Is Nothing Then Return "Waiting for map X/Y"
            Dim latest = _farmDraft.Last()
            If _farmGap.Pending Then Return $"Last breadcrumb on {_farmMap} at {latest.X}/{latest.Y}"
            Return $"X {latest.X}  Y {latest.Y}  ·  {_farmDraft.Count} {If(_farmDraft.Count = 1, "breadcrumb", "breadcrumbs")}"
        End Get
    End Property

    Private Sub BuildFarmRecorder(layout As FlowLayoutPanel)
        _startFarm = ActionButton("Record from here", AddressOf RecordFarmFromHere)
        _saveFarm = ActionButton("Save farming route", Sub() FinishRespawnRecording())
        _cancelFarm = ActionButton("Cancel recording", AddressOf CancelRespawnRecording)
        _toggleGameMap = ActionButton("Retry opening full map", Sub()
            If Not _farmRecording OrElse (MapPanelVisible AndAlso Not _compactMapVisible) Then Return
            _mapPressesWithoutChange = 0
            ResetMapRequest()
            _farmNotice.Text = "Waiting for a fresh view of this character's map."
        End Sub)
        Dim actions As New FlowLayoutPanel With {.AutoSize = True}
        actions.Controls.AddRange({_startFarm, _saveFarm, _cancelFarm, _toggleGameMap})
        Dim optionsRow As New FlowLayoutPanel With {.AutoSize = True}
        optionsRow.Controls.AddRange({_enableReturn, _recordOnRespawn})
        layout.Controls.AddRange({optionsRow, actions})
        If _sharedRoutes IsNot Nothing Then AddAlternativeActions(layout)
        layout.Controls.Add(_farmTrail)
        AddHandler _recordOnRespawn.CheckedChanged, Sub()
            If _syncingFarm Then Return
            If Not SetRecordAfterRespawn(_recordOnRespawn.Checked) Then
                _farmNotice.Text = _notice.Text
            ElseIf Not RecordAfterRespawn AndAlso Not _manualFarmStart Then
                CancelRespawnRecording()
            End If
            SyncFarmRecorder()
        End Sub
    End Sub

    Private Sub SyncFarmRecorder()
        _notice.Visible = Not _farmRecording
        _farmNotice.Visible = _farmRecording
        _syncingFarm = True
        _recordOnRespawn.Checked = RecordAfterRespawn
        _syncingFarm = False
        _startFarm.Enabled = Not _farmRecording OrElse (_farmDraft Is Nothing AndAlso _confirmSpawnManually)
        _cancelFarm.Enabled = _farmRecording
        _saveFarm.Enabled = CanFinishRespawnRoute
        If _saveAlternative IsNot Nothing Then
            _saveAlternative.Enabled = _saveFarm.Enabled
            _followAlternative.Enabled = Not _farmRecording
            _removeAlternative.Enabled = Not _farmRecording
        End If
        _toggleGameMap.Visible = _farmRecording AndAlso (Not MapPanelVisible OrElse
            (_compactMapVisible AndAlso Not If(_latestReading?.CompactRouteConfirmed, False)))
        _toggleGameMap.Enabled = _mapPressesWithoutChange >= 2
    End Sub

    Private Sub UpdateFarmTrail()
        If _farmRecording Then
            _farmTrail.SetTrail(_farmMap, _farmDraft, True)
        ElseIf _playbackRoute IsNot Nothing AndAlso (_targets IsNot Nothing OrElse ReturningToFarm OrElse WaitingForWaypoint OrElse
            (EditingMap = _playbackMap AndAlso (ReferenceEquals(_playbackRoute, _returnPlan.ForMap(_playbackMap)?.Route) OrElse
             ReferenceEquals(_playbackRoute, _saved.Waypoints)))) Then
            _farmTrail.SetTrail(_playbackMap, _playbackRoute, False, _traveled)
        Else
            _farmTrail.SetTrail(EditingMap, _returnPlan.ForMap(EditingMap)?.Route, False)
        End If
    End Sub

    Private Sub BeginPlaybackTrail(mapName As String, route As IReadOnlyList(Of MapPoint), character As String)
        ' New manual walks, respawns and restored routes all start here. A
        ' waypoint retry can rebuild the steering without restarting playback.
        _routeCameraPending = True
        _cameraReleasedAt = 0
        _zoomNotchesRemaining = 0
        ResetRouteResize()
        _playbackRoute = route
        _playbackMap = mapName
        _waypointTotal = If(_targets?.Count, 0)
        _statusRemaining = 0
        _lastMovement = ""
        _playbackOwner = If(KeyPresserSettings.IsCharacterName(character), character, _recordingCharacter?.Invoke())
        _alternativeCheckAt = 0
        _alternativePosition = Nothing
        _switchedAt = 0
        If _walkingFarm IsNot Nothing Then BeginFarmDiagnostics(mapName, route, _playbackOwner)
        _traveled = New List(Of MapPoint?)
        _travelReadGap.Reset()
        _travelBreak = False
        _travelReadAt = 0
        If route IsNot Nothing AndAlso _mapChoice.Items.Contains(mapName) Then _mapChoice.SelectedItem = mapName
        If _latestReading IsNot Nothing Then ObservePlaybackTrail(_latestReading, Environment.TickCount64)
        UpdateFarmTrail()
    End Sub

    Private Sub BreakPlaybackTrail()
        If _traveled.Count = 0 Then Return
        _travelBreak = True
        _travelReadGap.Hold()
    End Sub

    Private Sub ObservePlaybackTrail(sample As NavigationReading, now As Long)
        If _playbackRoute Is Nothing OrElse (_targets Is Nothing AndAlso Not ReturningToFarm AndAlso Not WaitingForWaypoint) Then Return
        If sample Is Nothing OrElse Not sample.Position.HasValue OrElse sample.MapName <> _playbackMap OrElse
            String.IsNullOrEmpty(_playbackOwner) OrElse RecordingOwner(sample) <> _playbackOwner OrElse
            sample.CapturedAt <= 0 OrElse sample.CapturedAt > now OrElse now - sample.CapturedAt > FreshFarmSampleMs Then
            BreakPlaybackTrail()
            Return
        End If
        If sample.CapturedAt <= _travelReadAt Then Return
        Dim p = sample.Position.Value
        If _traveled.Count > 0 Then
            If sample.CapturedAt - _travelReadAt > FreshFarmSampleMs Then _travelBreak = True
            If Not _travelReadGap.Accept(_traveled.Last().Value, _travelReadAt, p, sample.CapturedAt) Then Return
            If _travelReadGap.ConfirmedStart.HasValue Then AppendTraveledPoint(_travelReadGap.ConfirmedStart.Value)
        End If
        _travelReadAt = sample.CapturedAt
        AppendTraveledPoint(p)
        UpdateFarmTrail()
    End Sub

    Private Sub AppendTraveledPoint(p As MapPoint)
        If _traveled.Count > 0 Then
            Dim previous = _traveled.Last().Value
            If p = previous Then
                _travelBreak = False
                Return
            End If
            If _travelBreak OrElse ReturnMap.IsManualGap(previous, p) Then _traveled.Add(Nothing)
        End If
        _travelBreak = False
        _traveled.Add(p)
    End Sub

    Friend Sub PrepareRespawnRecording(characterAtDeath As String)
        If IsDisposed OrElse Disposing Then Return
        If _farmRecording Then EndFarmRecording("Character died. The unfinished walk was discarded.")
        If (Not CheckingSpawn OrElse WaitingForSavedSpawn OrElse _returnState.FollowingOrdinaryRespawn) AndAlso ReturnEnabledForSession() AndAlso _returnPlan.Ready() AndAlso Not _interrupted() Then
            Halt("Checking for a saved return route after death.")
            _returnState.AwaitOrdinaryRespawn(characterAtDeath, Environment.TickCount64)
            _timer.Start()
        ElseIf Not ReturnRecoveryActive AndAlso (_draft IsNot Nothing OrElse _targets IsNot Nothing) Then
            Halt("Navigation stopped after death.")
        End If
        _confirmedDuringSpawnCheck = False
        _replayDeclinedSpawn = False
        _awaitingRecordingRespawn = True
    End Sub

    Friend Sub BeginRespawnRecording(confirmedCharacter As String)
        If Not _awaitingRecordingRespawn OrElse IsDisposed OrElse Disposing Then Return
        _returnState.ConfirmOrdinaryIdentity(confirmedCharacter)
        _awaitingRecordingRespawn = False
        If Not RecordAfterRespawn Then Return
        If CheckingSpawn Then
            _confirmedDuringSpawnCheck = True
        ElseIf Not ReturnRecoveryActive AndAlso (_returnState.Phase <> RespawnPhase.Paused OrElse _replayDeclinedSpawn) Then
            ArmFarmRecording(False, _replayDeclinedSpawn)
        End If
    End Sub

    ' Replay and the HUD may confirm a living character in either order.
    Friend Sub OfferRecordingAfterSpawnCheck()
        If IsDisposed OrElse Disposing OrElse Not RecordAfterRespawn OrElse
            (Not _awaitingRecordingRespawn AndAlso Not _confirmedDuringSpawnCheck) Then Return
        _replayDeclinedSpawn = True
        If _confirmedDuringSpawnCheck Then ArmFarmRecording(False, True)
    End Sub

    Friend Sub RecordFarmFromHere()
        If IsDisposed OrElse Disposing OrElse (_farmRecording AndAlso _farmDraft IsNot Nothing) Then Return
        If ReturnRecoveryActive AndAlso Not WaitingForSavedSpawn Then
            _notice.Text = "Wait for the current return to finish before recording another route."
            Return
        End If
        ArmFarmRecording(True)
    End Sub

    Private Sub ArmFarmRecording(manual As Boolean, Optional confirmStart As Boolean = False)
        ' Invalidate any pending manual navigation input and any capture made before this respawn.
        Halt("")
        ' A canceled replacement must restore the pending spawn check or pause.
        If _returnState.Phase <> RespawnPhase.Paused AndAlso _returnState.Phase <> RespawnPhase.AwaitSavedSpawn Then _returnState = New RespawnState()
        _farmRecording = True
        _mapCleanupPending = True
        _manualFarmStart = manual
        _farmStartedAt = Environment.TickCount64
        _firstSpawnMapRequestAt = Nothing
        _farmSampleAt = 0
        _farmGap.Reset()
        _farmOwner = If(_recordingCharacter Is Nothing, "", _recordingCharacter())
        _farmMap = ""
        _spawnCandidate = Nothing
        _farmDraft = Nothing
        _replayDeclinedSpawn = confirmStart
        _confirmSpawnManually = confirmStart
        _farmNotice.Text = If(confirmStart, "Return could not verify this spawn. Stand at the respawn point and choose Record from here.",
                              $"Stand still at spawn. {BotName} is looking for the map coordinates.")
        UpdateFarmTrail()
        SyncFarmRecorder()
        _timer.Start()
    End Sub

    Friend Sub CancelRespawnRecording()
        _awaitingRecordingRespawn = False
        _confirmedDuringSpawnCheck = False
        _replayDeclinedSpawn = False
        If _farmRecording Then EndFarmRecording("Recording canceled.")
    End Sub

    Private Sub EndFarmRecording(message As String)
        _generation += 1
        _farmRecording = False
        _manualFarmStart = False
        _farmDraft = Nothing
        _spawnCandidate = Nothing
        _farmMap = ""
        _farmSampleAt = 0
        _farmGap.Reset()
        _farmOwner = ""
        ResetMapRequest()
        _farmNotice.Text = message
        _notice.Text = message
        UpdateFarmTrail()
        SyncFarmRecorder()
        If Not ShouldPoll() Then
            _timer.Stop()
            If Not _busy Then ReleaseCapture()
        End If
    End Sub

    Friend Function FinishRespawnRecording() As Boolean
        If Not CanFinishRespawnRoute Then Return False
        If Not SaveRecordedFarmRoute(_farmMap, _farmDraft) Then
            _farmNotice.Text = _notice.Text
            Return False
        End If
        Dim start = _farmDraft.First(), farm = _farmDraft.Last()
        If _returnState.Phase = RespawnPhase.Paused OrElse _returnState.Phase = RespawnPhase.AwaitSavedSpawn Then _returnState = New RespawnState()
        EndFarmRecording($"Saved {_farmMap} farming route from {start.X}/{start.Y} to {farm.X}/{farm.Y}.")
        RaiseEvent FarmingAreaReached()
        Return True
    End Function

    Private Sub ObserveFarmRecording(sample As NavigationReading, now As Long)
        If _interrupted IsNot Nothing AndAlso _interrupted() Then
            _farmGap.Hold(True)
            _spawnCandidate = Nothing
            _farmNotice.Text = "Recording paused during login, a freeze or a disconnect. Waiting for the game to recover."
            SyncFarmRecorder()
            Return
        End If
        Dim fresh = sample.CapturedAt >= _farmStartedAt AndAlso sample.CapturedAt <= now AndAlso now - sample.CapturedAt <= FreshFarmSampleMs
        Dim owner = RecordingOwner(sample)
        If _farmOwner = "" AndAlso fresh AndAlso owner <> "" Then _farmOwner = owner
        Dim readable = fresh AndAlso owner <> "" AndAlso owner = _farmOwner AndAlso sample.RouteLayoutVerified AndAlso
            sample.MapPanelVisible AndAlso sample.Position.HasValue AndAlso sample.MapName <> ""
        If sample.CapturedAt > 0 AndAlso sample.CapturedAt <= _farmSampleAt Then Return
        If _farmDraft Is Nothing Then
            ObserveFarmSpawn(sample, now, readable)
            Return
        End If
        Dim last = _farmDraft.Last()
        If Not readable OrElse sample.MapName <> _farmMap Then
            _farmGap.Hold(fresh AndAlso RecordingNeedsConfirmation(sample, _farmMap, _farmOwner), If(fresh, sample.CapturedAt, 0L))
            _farmNotice.Text = $"{RouteReadingWait(sample, now)} Recording is still active. Last {_farmMap} breadcrumb at {last.X}/{last.Y}."
            SyncFarmRecorder()
            Return
        End If
        Dim position = sample.Position.Value
        Dim resumed = _farmGap.Pending
        If Not _farmGap.Accept(last, _farmSampleAt, position, sample.CapturedAt) Then
            If _farmGap.Pending Then _farmNotice.Text = $"Checking the next coordinates on {_farmMap}. Keep walking. Last breadcrumb at {last.X}/{last.Y}."
            SyncFarmRecorder()
            Return
        End If
        _farmSampleAt = sample.CapturedAt
        Dim count = _farmDraft.Count
        If _farmGap.ConfirmedStart.HasValue AndAlso _farmGap.ConfirmedStart.Value <> last Then _farmDraft.Add(_farmGap.ConfirmedStart.Value)
        If position <> _farmDraft.Last() Then _farmDraft.Add(position)
        If count <> _farmDraft.Count Then UpdateFarmTrail()
        If resumed OrElse _farmDraft.Count > 1 Then
            _farmNotice.Text = $"Recording {_farmMap}, currently {position.X}/{position.Y}. Choose Save farming route when you reach the farming area."
        End If
        SyncFarmRecorder()
    End Sub

    Private Sub ResetMapRequest()
        _sampledMapLayout = Nothing
        _mapRequestSampleAt = Nothing
        _nextIdleMapCheck = 0
    End Sub

    Private Function SendGameMapRequest() As Boolean
        _mapRequestSampleAt = Nothing
        Dim rect As NativeMethods.RECT
        If (_interrupted IsNot Nothing AndAlso _interrupted()) OrElse Not KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) OrElse
            NativeMethods.IsIconic(_window.Handle) OrElse Not NativeMethods.GetClientRect(_window.Handle, rect) OrElse
            rect.Right <> GameSize.Width OrElse rect.Bottom <> GameSize.Height OrElse KeyPresserInput.IsModifierPressed() Then Return False
        Dim reason As String = Nothing
        If Not KeyPresserInput.TryPressBackgroundKey(_window.Handle, _window.Pid, CUInt(Keys.M), reason, expectedReceiver:=_window.Handle) Then Return False
        Return True
    End Function

    Private Sub RequestMapIfNeeded(sample As NavigationReading, now As Long)
        Dim priorResize = _resizeCandidate
        _resizeCandidate = Nothing
        ' Keep M from reopening the map between two portal-menu reads.
        If _transit?.MenuOrigin IsNot Nothing Then Return
        Dim open = WantsFullMap
        ' A paused return must leave the map available for inspection.
        ' In the route editor, only close a map after a navigation action.
        If Not open AndAlso (_returnState.Phase = RespawnPhase.Paused OrElse
                            (Visible AndAlso Not _mapCleanupPending)) Then
            _mapRequestSampleAt = Nothing
            _nextIdleMapCheck = now + If(Visible, 600, 3000)
            Return
        End If
        If open Then _mapCleanupPending = True
        If sample.MapLayoutAmbiguous OrElse Not sample.CanRequestMap OrElse _recordingCharacter Is Nothing OrElse Not KeyPresserSettings.IsCharacterName(sample.Character) OrElse
            Not String.Equals(sample.Character, _recordingCharacter(), StringComparison.Ordinal) OrElse
            (_farmRecording AndAlso _farmOwner <> "" AndAlso sample.Character <> _farmOwner) OrElse
            (_draft IsNot Nothing AndAlso sample.Character <> _manualRecordingOwner) OrElse
            (_targets IsNot Nothing AndAlso _manualWalkOwner <> "" AndAlso sample.Character <> _manualWalkOwner) OrElse
            ((ReturningToFarm OrElse WaitingForWaypoint) AndAlso Not String.IsNullOrEmpty(_playbackOwner) AndAlso sample.Character <> _playbackOwner) OrElse
            sample.CapturedAt <= 0 OrElse sample.CapturedAt > now OrElse now - sample.CapturedAt > FreshFarmSampleMs OrElse
            (_farmRecording AndAlso sample.CapturedAt < _farmStartedAt) Then
            _mapRequestSampleAt = Nothing
            If Not open Then _nextIdleMapCheck = now + 3000
            Return
        End If
        Dim layout = If(sample.CompactMapVisible, GameMapLayout.Compact,
                        If(sample.MapPanelVisible OrElse sample.DisplayPosition.HasValue, GameMapLayout.Expanded, GameMapLayout.Hidden))
        ' A return may start before this client has ever shown its map.
        ' Never race I with M while an inventory still needs verification.
        If open AndAlso ReturnNeedsCoordinates AndAlso layout = GameMapLayout.Hidden AndAlso
            (Not sample.Inventory.IsEmpty OrElse _inventoryRequestedAt.HasValue) Then
            _mapRequestSampleAt = Nothing
            sample.MapWait = "Waiting for a clear view of Inventario before opening the map."
            Return
        End If
        If open AndAlso sample.MapName <> "" AndAlso (sample.CompactRouteConfirmed OrElse sample.ReadoutArea.Size = MapArea.Size) Then
            _lastRouteReadout = sample.ReadoutArea
        ElseIf layout = GameMapLayout.Hidden AndAlso Not _lastRouteReadout.IsEmpty Then
            ' A dialog over the last map evidence can look just like a closed map. Wait for it to clear.
            Dim compact = _lastRouteReadout.Size = CompactMapSize
            Dim toolbar As New Rectangle(_lastRouteReadout.X, _lastRouteReadout.Y - If(compact, 0, MapArea.Y), If(compact, CompactMapSize.Width, 204), 41)
            Dim footer As New Rectangle(_lastRouteReadout.X, _lastRouteReadout.Bottom - 22, _lastRouteReadout.Width, 22)
            If sample.OtherPanelOpen OrElse {sample.Inventory}.Concat(sample.NoticePanels).Any(
                Function(panel) panel.IntersectsWith(toolbar) OrElse panel.IntersectsWith(footer)) Then
                _mapRequestSampleAt = Nothing
                sample.MapWait = "A panel covers the last map position. Move it away so the bot can check whether the map is open."
                Return
            End If
        End If
        If open Then
            sample.HoldForResize = HoldForRouteResize(sample, layout, now, priorResize)
            If sample.HoldForResize Then Return
        End If
        If Not _sampledMapLayout.HasValue OrElse _sampledMapLayout.Value <> layout OrElse Not _mapRequestSampleAt.HasValue OrElse
            sample.CapturedAt - _mapRequestSampleAt.Value > FreshFarmSampleMs Then
            _sampledMapLayout = layout
            _mapRequestSampleAt = sample.CapturedAt
            _nextIdleMapCheck = 0
            If open AndAlso layout <> GameMapLayout.Expanded AndAlso Not sample.CompactRouteConfirmed Then
                sample.MapWait = $"Checking the {layout.ToString().ToLowerInvariant()} map (1/2) before pressing M."
            End If
            Return
        End If
        If sample.CapturedAt <= _mapRequestSampleAt.Value Then Return
        _mapRequestSampleAt = sample.CapturedAt
        If _sentFromLayout.HasValue AndAlso _sentFromLayout.Value <> layout Then
            _sentFromLayout = Nothing
            _mapPressesWithoutChange = 0
        End If
        If layout = If(open, GameMapLayout.Expanded, GameMapLayout.Hidden) OrElse (open AndAlso sample.CompactRouteConfirmed) Then
            ' A canceled transition can leave its original layout on screen. Give the client time
            ' to finish painting, then release the request so the next route gets a fresh attempt.
            If _sentFromLayout.HasValue Then
                If now - _mapRequestedAt.GetValueOrDefault() < MapTransitionRetryMs Then Return
                _sentFromLayout = Nothing
                _mapPressesWithoutChange = 0
            End If
            If Not open Then
                _mapCleanupPending = False
                _lastRouteReadout = Rectangle.Empty
                _nextIdleMapCheck = now + 4000
            End If
            Return
        End If
        _mapCleanupPending = True
        ' A pending farm return needs the map back after an exposed step.
        ' Retry only the map key, at the existing delay, on a clear living HUD.
        Dim retryMs = MapTransitionRetryMs - (now - _mapRequestedAt.GetValueOrDefault())
        If _mapPressesWithoutChange > 0 AndAlso retryMs > 0 Then
            sample.MapWait = $"Sent M. Map still {layout.ToString().ToLowerInvariant()}. Rechecking in {Math.Ceiling(retryMs / 1000.0)}s."
            Return
        End If
        If _mapPressesWithoutChange >= 2 Then
            Dim owner = If(_roadSteering?.Owner, If(_groundSteering.Camera IsNot Nothing, _playbackOwner, ""))
            If Not open OrElse String.IsNullOrEmpty(owner) OrElse _returnState.Phase <> RespawnPhase.Walking OrElse
                RecordingOwner(sample) <> owner OrElse sample.Hp.GetValueOrDefault() <= 0 OrElse
                sample.OtherPanelOpen OrElse Not sample.Inventory.IsEmpty OrElse Not CanDragMap() OrElse
                sample.Portal <> PortalView.None OrElse sample.NoticePanels.Count > 0 Then
                sample.MapWait = "Map unchanged after two M presses. Close any panels and open the full map with M."
                Return
            End If
        End If
        If SendGameMapRequest() Then
            sample.MapWait = If(layout = GameMapLayout.Hidden, "Pressed M to open the map.", "Pressed M to expand the map and verify its name.")
            _sentFromLayout = layout
            _mapRequestedAt = now
            _mapPressesWithoutChange = Math.Min(2, _mapPressesWithoutChange + 1)
            If _farmRecording AndAlso _farmDraft Is Nothing AndAlso Not _firstSpawnMapRequestAt.HasValue Then _firstSpawnMapRequestAt = now
        ElseIf open Then
            Dim reason = If(_modifierPressed(), ReleaseModifiers, WindowWait())
            sample.MapWait = "Could not press M. " & If(reason <> "", reason, "Open the full map with M.")
        End If
    End Sub

    Private Sub ObserveFarmSpawn(sample As NavigationReading, now As Long, readable As Boolean)
        If Not readable Then
            _spawnCandidate = Nothing
            _farmNotice.Text = "Verifying spawn for recording. " & RouteReadingWait(sample, now)
            SyncFarmRecorder()
            Return
        End If
        _mapRequestSampleAt = Nothing
        Dim position = sample.Position.Value
        Dim plan = _returnPlan.ForMap(sample.MapName)
        Dim knownSpawn = plan IsNot Nothing AndAlso plan.HasRoute(sample.MapName)
        If _spawnCandidate.HasValue AndAlso (_farmMap <> sample.MapName OrElse _spawnCandidate.Value <> position OrElse
            sample.CapturedAt - _farmSampleAt > FreshFarmSampleMs) Then
            _spawnCandidate = Nothing
            If Not _manualFarmStart Then _confirmSpawnManually = True
        End If
        Dim startWindow = If(_firstSpawnMapRequestAt.HasValue AndAlso _firstSpawnMapRequestAt.Value - _farmStartedAt <= FreshFarmSampleMs,
                             3 * FreshFarmSampleMs, FreshFarmSampleMs)
        If Not _manualFarmStart AndAlso Not _spawnCandidate.HasValue AndAlso now - _farmStartedAt > startWindow Then _confirmSpawnManually = True
        If (knownSpawn AndAlso Not _manualFarmStart AndAlso Not plan.AtSpawn(_farmOwner, sample.MapName, position)) OrElse
            (_confirmSpawnManually AndAlso Not _manualFarmStart AndAlso (Not knownSpawn OrElse _replayDeclinedSpawn)) Then
            _confirmSpawnManually = True
            _spawnCandidate = Nothing
            _farmNotice.Text = "Confirm that the character is at the respawn point, then choose Record from here."
            SyncFarmRecorder()
            Return
        End If
        If _spawnCandidate.HasValue AndAlso _farmMap = sample.MapName AndAlso _spawnCandidate.Value = position Then
            _farmDraft = New List(Of MapPoint) From {position}
            _farmGap.Reset()
            UpdateFarmTrail()
            _farmNotice.Text = $"Recording from {sample.MapName} {position.X}/{position.Y}. Walk to the farming area with the map open, then choose Save farming route."
        Else
            _farmNotice.Text = $"Checking {sample.MapName} spawn at {position.X}/{position.Y} (1/2). Stand still for a second reading."
        End If
        _spawnCandidate = position
        _farmMap = sample.MapName
        _farmSampleAt = sample.CapturedAt
        SyncFarmRecorder()
    End Sub

End Class
