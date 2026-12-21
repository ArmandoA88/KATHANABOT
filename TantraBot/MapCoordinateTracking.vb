Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class MapNavigator
    ' Only the large map has a fixed landmark. A compact map can continue
    ' a confirmed walk, but its digits cannot identify a map on their own.
    Private _lastRouteFix As NavigationReading
    Private Shared ReadOnly ChatArea As New Rectangle(0, 502, 412, 266)

    Private Enum ResizePhase
        Ready
        Closing
        Reopening
        Finished
    End Enum
    Private _resizePhase As ResizePhase
    Private _resizeCandidate As NavigationReading

    Private Sub ResetRouteResize()
        _resizePhase = ResizePhase.Ready
        _resizeCandidate = Nothing
    End Sub

    Private Shared Function ClearExpandedPanel(sample As NavigationReading) As Boolean
        Return sample.MapPanelVisible AndAlso Not sample.CompactMapVisible AndAlso Not sample.MapLayoutAmbiguous AndAlso
            sample.MapPanel.Size = New Size(514, 520) AndAlso New Rectangle(MapPoint.Empty, GameSize).Contains(sample.MapPanel) AndAlso
            Not sample.CoordinateStrip.IsEmpty AndAlso sample.InventoryInspected AndAlso
            Not sample.Inventory.IntersectsWith(sample.CoordinateStrip) AndAlso Not sample.OtherPanelOpen AndAlso
            sample.NoticePanels.Count = 0 AndAlso sample.Portal = PortalView.None
    End Function

    Private Function PreferCompactBeforeDrag(sample As NavigationReading, footer As Rectangle) As Boolean
        If _resizePhase <> ResizePhase.Ready OrElse Not footer.IntersectsWith(ChatArea) OrElse
            Not ReferenceEquals(sample, _lastRouteFix) OrElse Not ClearExpandedPanel(sample) OrElse
            Not CanContinueMap(sample) OrElse AtWalkDestination(sample.Position.Value) Then Return False
        ' The next poll must verify this panel again before sending M.
        _resizeCandidate = sample
        Return True
    End Function

    ' Only a confirmed, unobstructed toolbar can authorize an automatic
    ' resize. Ambiguous frames, open panels and portals stay on hold.
    Private Function UnreadableFarmMap(sample As NavigationReading) As Boolean
        Return _walkingFarm IsNot Nothing AndAlso _farmProgress.StalledSeconds >= 3 AndAlso
            _targets IsNot Nothing AndAlso _targets.Count > 0 AndAlso Not WaitingForWaypoint AndAlso
            Not sample.Position.HasValue AndAlso Not sample.DisplayPosition.HasValue AndAlso
            sample.Character = _playbackOwner AndAlso sample.CanRequestMap AndAlso sample.Prompt.Equals(False) AndAlso
            Not sample.OrdinaryDeathPrompt AndAlso sample.Hp.GetValueOrDefault() > 0 AndAlso
            sample.Inventory.IsEmpty AndAlso sample.ExtraInventory.IsEmpty AndAlso sample.SkillPanel.IsEmpty AndAlso
            ClearExpandedPanel(sample) AndAlso Not OnTimedPortalApproach(_targets.Peek()) AndAlso
            (sample.MapName = "" OrElse sample.MapName = _playbackMap)
    End Function

    ' An expanded panel over chat can lose X/Y mid-step. M cycles expanded ->
    ' hidden -> compact. The normal layout checks handle the second M and
    ' restore the expanded map if the compact reading cannot be verified.
    Private Function HoldForRouteResize(sample As NavigationReading, layout As GameMapLayout, now As Long,
                                        previous As NavigationReading) As Boolean
        If layout <> GameMapLayout.Expanded Then
            If _resizePhase = ResizePhase.Closing Then _resizePhase = ResizePhase.Reopening
            Return False
        End If
        If _resizePhase = ResizePhase.Closing Then
            ' A delayed or ignored M must not cause a second toggle on the same image.
            If now - _mapRequestedAt.GetValueOrDefault() < MapTransitionRetryMs Then
                RouteStatus("Sent M. Waiting for the large map to close before reopening above chat.")
                Return True
            End If
            _resizePhase = ResizePhase.Reopening
        End If
        If _resizePhase = ResizePhase.Finished OrElse Not ClearExpandedPanel(sample) OrElse
            RecordingOwner(sample) = "" OrElse sample.Hp.GetValueOrDefault() <= 0 OrElse
            _inventoryRequestedAt.HasValue OrElse _coveredStep IsNot Nothing OrElse _modifierPressed() Then Return False

        Dim overChat = sample.CoordinateStrip.IntersectsWith(ChatArea)
        If Not overChat AndAlso Not UnreadableFarmMap(sample) AndAlso (previous Is Nothing OrElse previous.MapPanel <> sample.MapPanel OrElse
            Not sample.Position.HasValue OrElse Not sample.Position.Equals(previous.Position)) Then Return False
        Dim walking = _targets IsNot Nothing AndAlso _targets.Count > 0 AndAlso Not WaitingForWaypoint
        If walking Then
            If _transit IsNot Nothing AndAlso (_transit.Selected OrElse _transit.KeepLeft(_targets.Peek())) Then Return False
            If sample.Position.HasValue Then
                If Not CanContinueMap(sample) OrElse AtWalkDestination(sample.Position.Value) Then Return False
            ElseIf sample.DisplayPosition.HasValue OrElse (sample.MapName <> "" AndAlso sample.MapName <> GroundRouteMap()) Then
                Return False
            End If
        ElseIf Not (_pendingWalk OrElse ReturnNeedsCoordinates) OrElse sample.DisplayPosition.HasValue Then
            Return False
        End If

        If _resizePhase = ResizePhase.Reopening AndAlso sample.Position.HasValue Then
            _resizePhase = ResizePhase.Finished
            Return False
        End If
        _resizeCandidate = sample
        If previous Is Nothing OrElse previous.MapPanel <> sample.MapPanel OrElse previous.Character <> sample.Character OrElse
            previous.Position.HasValue <> sample.Position.HasValue OrElse sample.CapturedAt <= previous.CapturedAt OrElse
            sample.CapturedAt - previous.CapturedAt > FreshFarmSampleMs Then
            RouteStatus("Checking the map position (1/2) before resizing.")
            Return True
        End If

        _resizeCandidate = Nothing
        If _resizePhase = ResizePhase.Reopening Then
            ' We needed full-map evidence and the same unreadable panel came back.
            ' Move only its title bar once, then wait for a fresh, readable frame.
            _resizePhase = ResizePhase.Finished
            sample.MoveMapOffChat = True
            Return True
        End If
        If Not CanDragMap() OrElse Not SendGameMapRequest() Then
            RouteStatus("Cannot resize the map with M. " & RouteInputWait(sample))
            Return True
        End If
        _resizePhase = ResizePhase.Closing
        _mapRequestedAt = now
        _sentFromLayout = GameMapLayout.Expanded
        _mapPressesWithoutChange = 1
        RouteStatus("Resizing the map with M to recover the coordinates.")
        Return True
    End Function

    Private Async Function MoveMapOffChat(sample As NavigationReading) As Task
        Dim grip As New MapPoint(sample.MapPanel.Left + 92, sample.MapPanel.Top + 7)
        Dim dock As New Rectangle(GameSize.Width - sample.MapPanel.Width, 0, sample.MapPanel.Width, sample.MapPanel.Height)
        If dock.Location = sample.MapPanel.Location Then dock.X -= 80
        Dim finish As New MapPoint(dock.Left + 92, 7)
        If Not ReferenceEquals(sample, _latestReading) OrElse Not ClearExpandedPanel(sample) OrElse
            (Not sample.CoordinateStrip.IntersectsWith(ChatArea) AndAlso Not UnreadableFarmMap(sample)) OrElse
            sample.HudPanel.Contains(grip) OrElse PanelCoversGround(sample, grip) OrElse
            sample.HudPanel.IntersectsWith(dock) OrElse sample.Inventory.Contains(finish) OrElse
            Environment.TickCount64 - sample.CapturedAt > FreshFarmSampleMs OrElse Not CanDragMap() Then
            RouteStatus("Cannot move the map safely. Move the X/Y readout away from chat and other panels.")
            Return
        End If
        RouteStatus("Moving the map to verify X/Y.")
        Await DragMapHeader(grip, finish)
    End Function

    Private Sub TrackRoutePosition(sample As NavigationReading, now As Long)
        Dim previous = _lastRouteFix
        _lastRouteFix = Nothing
        If sample.CapturedAt <= 0 OrElse sample.CapturedAt > now OrElse now - sample.CapturedAt > FreshFarmSampleMs OrElse
            sample.MapLayoutAmbiguous OrElse sample.Portal <> PortalView.None OrElse
            (_interrupted IsNot Nothing AndAlso _interrupted()) OrElse RecordingOwner(sample) = "" Then Return

        If Not sample.CompactMapVisible AndAlso sample.MapPanelVisible Then
            If sample.MapName <> "" AndAlso sample.Position.HasValue AndAlso sample.ReadoutArea.Size = MapArea.Size Then
                _lastRouteFix = sample
            ElseIf previous IsNot Nothing AndAlso _targets IsNot Nothing AndAlso ClearExpandedPanel(sample) AndAlso
                sample.CoordinateStrip.IntersectsWith(ChatArea) AndAlso
                Not sample.DisplayPosition.HasValue AndAlso previous.Character = sample.Character AndAlso
                (sample.MapName = "" OrElse sample.MapName = previous.MapName) AndAlso CanContinueMap(previous) AndAlso
                sample.CapturedAt >= previous.CapturedAt AndAlso sample.CapturedAt - previous.CapturedAt <= FreshFarmSampleMs Then
                ' Keep only the original timestamp and anchor for the compact map.
                ' An obscured frame never supplies a position for walking.
                _lastRouteFix = previous
            End If
            Return
        End If
        If previous Is Nothing OrElse previous.Character <> sample.Character OrElse previous.MapName = "" OrElse
            Not previous.Position.HasValue OrElse Not CanContinueMap(previous) Then Return
        Dim elapsed = sample.CapturedAt - previous.CapturedAt
        If elapsed <= 0 OrElse elapsed > FreshFarmSampleMs Then Return

        ' M cycles through hidden between expanded and compact. Keep the time
        ' of the last actual reading. Hidden frames never supply coordinates.
        If Not sample.MapPanelVisible AndAlso Not sample.DisplayPosition.HasValue AndAlso Not sample.OtherPanelOpen Then
            _lastRouteFix = previous
            Return
        End If
        If Not sample.CompactMapVisible OrElse Not sample.MapPanelVisible OrElse Not sample.DisplayPosition.HasValue OrElse
            sample.MapPanel.Size <> CompactMapSize OrElse sample.MapPanel <> sample.ReadoutArea OrElse
            Not New Rectangle(System.Drawing.Point.Empty, GameSize).Contains(sample.MapPanel) OrElse sample.OtherPanelOpen OrElse
            sample.Inventory.IntersectsWith(sample.CoordinateStrip) OrElse
            sample.NoticePanels.Any(Function(panel) panel.IntersectsWith(sample.CoordinateStrip)) Then Return

        ' Bound travel in world coordinates, independently of how far the
        ' player moved the on-screen panel. Recheck the landmark after a jump.
        Dim current = sample.DisplayPosition.Value
        If Distance(previous.Position.Value, current) > Math.Min(MaxFarmStep, Math.Max(10, 2 + elapsed / 100.0)) Then Return
        ' The first compact fix in the destination area requests the full map.
        ' Wait for its landmark before completing a route or releasing combat.
        If AtWalkDestination(current) Then Return
        sample.MapName = previous.MapName
        sample.Position = current
        sample.CompactRouteConfirmed = True
        _lastRouteFix = sample
    End Sub

    Private Function CanContinueMap(previous As NavigationReading) As Boolean
        If _pendingMapAction IsNot Nothing OrElse _coveredStep IsNot Nothing OrElse WaitingForWaypoint Then Return False
        If _farmDraft IsNot Nothing Then Return previous.MapName = _farmMap AndAlso previous.Character = _farmOwner
        If _draft IsNot Nothing Then Return previous.MapName = _manualMap AndAlso previous.Character = _manualRecordingOwner
        If _targets Is Nothing OrElse _targets.Count = 0 OrElse previous.MapName <> GroundRouteMap() OrElse
            previous.Character <> If(_returnState.Phase = RespawnPhase.Walking, _playbackOwner, _manualWalkOwner) Then Return False
        Dim target = _targets.Peek()
        If _transit IsNot Nothing AndAlso (_transit.Selected OrElse _transit.KeepLeft(target) OrElse _transit.MenuOrigin IsNot Nothing) Then Return False
        Return Not _recordedLegOrigin.HasValue OrElse Not ReturnMap.IsManualGap(_recordedLegOrigin.Value, target)
    End Function
End Class
