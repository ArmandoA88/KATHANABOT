Partial Friend NotInheritable Class MapNavigator
    ' Only the large map has a fixed landmark. A compact map can continue
    ' a confirmed walk, but its digits cannot identify a map on their own.
    Private _lastRouteFix As NavigationReading

    Private Sub TrackRoutePosition(sample As NavigationReading, now As Long)
        Dim previous = _lastRouteFix
        _lastRouteFix = Nothing
        If sample.CapturedAt <= 0 OrElse sample.CapturedAt > now OrElse now - sample.CapturedAt > FreshFarmSampleMs OrElse
            sample.MapLayoutAmbiguous OrElse sample.Portal <> PortalView.None OrElse
            (_interrupted IsNot Nothing AndAlso _interrupted()) OrElse RecordingOwner(sample) = "" Then Return

        If Not sample.CompactMapVisible AndAlso sample.MapPanelVisible Then
            If sample.MapName <> "" AndAlso sample.Position.HasValue AndAlso sample.ReadoutArea.Size = MapArea.Size Then
                _lastRouteFix = sample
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
        If _targets IsNot Nothing AndAlso current = _targets.Last() Then Return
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
