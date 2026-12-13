Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class MapNavigator
    Private _transit As ShambalaTransit

    Private Shared ReadOnly PortalMapDock As Rectangle = ShambalaPortalReader.LeftDock

    Private Shared Sub InspectShambalaPortal(frame As GameTextReading, reading As NavigationReading, plan As RespawnPlan)
        reading.Portal = ShambalaPortalReader.Inspect(frame, reading.MapPanel)
        If reading.Portal = PortalView.None OrElse reading.MapLayoutAmbiguous OrElse reading.CompactMapVisible OrElse
            Not reading.MapPanelVisible OrElse reading.MapPanel.Size <> PortalMapDock.Size OrElse
            Not frame.CapturedArea.Contains(reading.MapPanel) OrElse
            Not reading.CoordinateStrip.IntersectsWith(ShambalaPortalReader.Bounds) Then Return

        ' The expanded toolbar still fixes the map origin while the menu
        ' hides X/Y. Only the landmark can authorize a drag, never a walk.
        Dim area As New Rectangle(reading.MapPanel.X, reading.MapPanel.Y + MapArea.Y, MapArea.Width, MapArea.Height)
        reading.ReadoutArea = Rectangle.Empty
        reading.MapName = IdentifyMap(frame, Crop(frame, area), plan)
    End Sub

    ' A pending landing is a menu operation, never a movement measurement.
    Private NotInheritable Class ShambalaTransit
        Friend ReadOnly Path As ReturnMap
        Friend ReadOnly Owner As String
        Friend Selected As Boolean
        Friend ClearPadSince As Long
        Friend DragAt As Long
        Friend LeftReadAt As Long
        Friend MenuOrigin As NavigationReading
        Friend HideRequestedAt As Long
        Friend ClearMenuAt As Long
        Private _lastRead As Long
        Private _candidate As MapPoint?
        Private _covered As Boolean

        Friend Sub New(path As ReturnMap, owner As String)
            Me.Path = path
            Me.Owner = owner
        End Sub

        Friend Function KeepLeft(target As MapPoint) As Boolean
            ' Start at the approach to 92/510, before the first portal trigger.
            Return Not Selected AndAlso (target = ShambalaRoute.Landing OrElse
                RespawnPlan.Distance(target, ShambalaRoute.Entry) <= 16)
        End Function

        ' A stride can consume a checkpoint and reach the portal during
        ' the same sample. Leave both ends of the jump to the menu handler.
        Friend Function HandlesWaypoint(current As MapPoint, target As MapPoint) As Boolean
            Return target = ShambalaRoute.Landing OrElse (RequiresExactPosition(target) AndAlso current = target)
        End Function

        Friend Function RequiresExactPosition(target As MapPoint) As Boolean
            Return target = ShambalaRoute.Entry
        End Function

        Friend Sub Invalidate()
            _candidate = Nothing
            ClearPadSince = 0
        End Sub

        Friend Sub WaitForMenu(now As Long)
            _candidate = Nothing
            If ClearPadSince = 0 Then ClearPadSince = now
        End Sub

        Friend Function Confirm(position As MapPoint, capturedAt As Long, Optional covered As Boolean = False) As Boolean
            If capturedAt <= _lastRead Then Return False
            Dim matched = _candidate.Equals(position) AndAlso _covered = covered AndAlso capturedAt - _lastRead <= 1500
            _lastRead = capturedAt
            _candidate = position
            _covered = covered
            Return matched
        End Function
    End Class

    Private Sub TransitNotice(message As String)
        _notice.Text = message
        If _returnState.Phase = RespawnPhase.Walking Then _returnState.Notice = message
    End Sub

    Private Function AwaitingShambalaLanding() As Boolean
        Return _transit IsNot Nothing AndAlso _targets IsNot Nothing AndAlso _targets.Count > 0 AndAlso
            _targets.Peek() = ShambalaRoute.Landing
    End Function

    Private Function ClearShambalaLanding(sample As NavigationReading) As Boolean
        Return AwaitingShambalaLanding() AndAlso sample.Portal = PortalView.None AndAlso Not sample.OtherPanelOpen AndAlso
            sample.MapPanelVisible AndAlso Not sample.MapLayoutAmbiguous AndAlso Not sample.CompactMapVisible AndAlso
            sample.MapName = ShambalaRoute.MapName AndAlso sample.Position.HasValue AndAlso ShambalaRoute.AtLanding(sample.Position.Value) AndAlso
            RecordingOwner(sample) = _transit.Owner AndAlso sample.Hp.GetValueOrDefault() > 0
    End Function

    Private Sub FinishShambalaLanding()
        ' Preserve the recorded leg for steering. The actual landing is
        ' the measured start of the next step, never a synthetic X/Y.
        _recordedLegOrigin = _targets.Dequeue()
        _stepFrom = Nothing
        CancelCoveredGroundStep()
        _roadSteering = FarmRoadSteering.ForRoute(_transit.Owner, ShambalaRoute.MapName, _transit.Path)
        _transit = Nothing
        TransitNotice("Shambala landing confirmed. Following the river to 132 / 325.")
    End Sub

    ' This must run before the ordinary missing-coordinate hold, including
    ' when a menu opened before the last ground step finished.
    Private Async Function DockShambalaMap(sample As NavigationReading, now As Long) As Task(Of Boolean)
        Dim gate = _transit
        If gate?.MenuOrigin IsNot Nothing Then Return Await ConfirmUncoveredPortal(gate, sample, now)
        If gate Is Nothing OrElse _targets Is Nothing OrElse _targets.Count = 0 OrElse Not gate.KeepLeft(_targets.Peek()) OrElse
            ClearShambalaLanding(sample) Then Return False
        If Not ReferenceEquals(sample, _latestReading) OrElse sample.MapName <> ShambalaRoute.MapName OrElse
            Not sample.InventoryInspected OrElse sample.MapLayoutAmbiguous OrElse sample.CompactMapVisible OrElse
            Not sample.MapPanelVisible OrElse sample.MapPanel.Size <> PortalMapDock.Size OrElse
            Not New Rectangle(MapPoint.Empty, GameSize).Contains(sample.MapPanel) OrElse
            sample.CapturedAt <= 0 OrElse now < sample.CapturedAt OrElse now - sample.CapturedAt > FreshFarmSampleMs OrElse
            sample.Prompt.GetValueOrDefault(True) OrElse sample.Hp.GetValueOrDefault() <= 0 OrElse RecordingOwner(sample) <> gate.Owner OrElse
            sample.OtherPanelOpen OrElse Not CanDragMap() Then
            gate.LeftReadAt = 0
            gate.Invalidate()
            Return False
        End If
        Dim automatic = (_returnState.Phase = RespawnPhase.Walking OrElse WaitingForWaypoint) AndAlso
            _returnState.ActiveMap = ShambalaRoute.MapName AndAlso ReturnPolling()
        If Not automatic AndAlso Not (_manualMap = ShambalaRoute.MapName AndAlso _manualWalkOwner = gate.Owner AndAlso _canWalk()) Then Return False
        If ShambalaPortalReader.AtLeftDock(sample.MapPanel) Then
            If gate.DragAt = 0 Then Return False
            If Not sample.Position.HasValue OrElse sample.CapturedAt <= gate.DragAt Then
                gate.LeftReadAt = 0
                Return True
            End If
            If gate.LeftReadAt = 0 OrElse sample.CapturedAt - gate.LeftReadAt > FreshFarmSampleMs Then
                gate.LeftReadAt = sample.CapturedAt
                TransitNotice("Confirming Shambala coordinates on the left.")
                Return True
            End If
            If sample.CapturedAt <= gate.LeftReadAt Then Return True
            gate.DragAt = 0
            gate.LeftReadAt = 0
            Return False
        End If

        gate.Invalidate()
        gate.LeftReadAt = 0
        If Not sample.Position.HasValue AndAlso sample.Portal = PortalView.None Then Return False
        If gate.DragAt > 0 AndAlso now - gate.DragAt < 1600 Then Return True
        Dim grip = sample.MapPanel.Location + New Size(92, 7)
        Dim finish As New MapPoint(92, 7)
        Dim landmark = RouteLandmarkArea(ShambalaRoute.MapName, _returnPlan, PortalMapDock)
        Dim strip As New Rectangle(6, 503, 80, 13)
        If landmark.IsEmpty OrElse sample.HudPanel.IntersectsWith(PortalMapDock) OrElse sample.HudPanel.Contains(grip) OrElse
            PanelCoversGround(sample, grip) OrElse PanelCoversGround(sample, finish) OrElse
            ShambalaPortalReader.Bounds.Contains(grip) OrElse
            sample.NoticePanels.Append(sample.Inventory).Any(Function(p) p.IntersectsWith(strip) OrElse p.IntersectsWith(landmark)) Then
            TransitNotice("Waiting for the left side of the Shambala map to clear.")
            Return True
        End If
        CancelCoveredGroundStep()
        gate.DragAt = now
        TransitNotice("Moving the map left to keep Shambala coordinates visible.")
        Await DragMapHeader(grip, finish)
        Return True
    End Function

    Private Function OnPortalApproach(gate As ShambalaTransit) As Boolean
        If _targets Is Nothing OrElse _targets.Count = 0 OrElse Not gate.KeepLeft(_targets.Peek()) Then Return False
        Return _targets.Contains(ShambalaRoute.Entry) OrElse
            (_targets.Peek() = ShambalaRoute.Landing AndAlso _recordedLegOrigin.Equals(ShambalaRoute.Entry))
    End Function

    Private Sub FinishTownApproach()
        If _targets.Peek() = ShambalaRoute.Landing Then Return
        Do
            _recordedLegOrigin = _targets.Dequeue()
        Loop Until _recordedLegOrigin.Value = ShambalaRoute.Entry
        _stepFrom = Nothing
        CancelCoveredGroundStep()
    End Sub

    Private Shared Function ClearPortalArea(sample As NavigationReading) As Boolean
        Dim menu = ShambalaPortalReader.Bounds
        Return Not sample.OtherPanelOpen AndAlso Not sample.HudPanel.IntersectsWith(menu) AndAlso
            Not sample.Inventory.IntersectsWith(menu) AndAlso Not sample.NoticePanels.Any(Function(p) p.IntersectsWith(menu))
    End Function

    ' A partial menu can authorize M only. The last full-map observation is
    ' valid for this short inspection, never for movement or landing.
    Private Async Function ConfirmUncoveredPortal(gate As ShambalaTransit, sample As NavigationReading, now As Long) As Task(Of Boolean)
        Dim origin = gate.MenuOrigin
        gate.MenuOrigin = Nothing
        If Not ReferenceEquals(sample, _latestReading) OrElse Not OnPortalApproach(gate) OrElse
            GroundRouteMap() <> ShambalaRoute.MapName OrElse Not If(_returnState.Phase = RespawnPhase.Walking, ReturnPolling(), _canWalk()) OrElse
            sample.CapturedAt < origin.CapturedAt OrElse sample.CapturedAt > now OrElse now - origin.CapturedAt > FreshFarmSampleMs OrElse
            RecordingOwner(sample) <> gate.Owner OrElse sample.Hp.GetValueOrDefault() <= 0 OrElse sample.Prompt.GetValueOrDefault(True) OrElse
            Not sample.InventoryInspected OrElse sample.MapLayoutAmbiguous OrElse sample.CompactMapVisible OrElse
            Not ClearPortalArea(sample) OrElse Not CanDragMap() Then Return False

        If sample.MapPanelVisible Then
            ' M can take several frames. A different position or a return
            ' of the map after it disappeared cancels this inspection.
            If gate.ClearMenuAt <> 0 OrElse sample.MapPanel <> origin.MapPanel OrElse
                sample.MapName <> origin.MapName OrElse Not origin.Position.Equals(sample.Position) OrElse
                (sample.Portal <> PortalView.MapOverlap AndAlso sample.Portal <> PortalView.Destination) Then Return False
            gate.MenuOrigin = origin
            Return True
        End If
        If Not sample.MapPanel.IsEmpty OrElse sample.Position.HasValue OrElse sample.DisplayPosition.HasValue OrElse
            sample.MapName <> "" OrElse sample.Portal <> PortalView.Destination Then
            TransitNotice("Restoring the map to check Ciudad Anu again.")
            Return True
        End If
        If sample.CapturedAt > gate.HideRequestedAt AndAlso gate.ClearMenuAt = 0 Then gate.ClearMenuAt = sample.CapturedAt
        If gate.ClearMenuAt > 0 AndAlso sample.CapturedAt > gate.ClearMenuAt Then
            FinishTownApproach()
            Await SelectShambalaPortal(gate)
            Return True
        End If
        gate.MenuOrigin = origin
        Return True
    End Function

    Private Async Function HandleShambalaPortal(sample As NavigationReading, current As MapPoint, now As Long) As Task(Of Boolean)
        Dim gate = _transit
        If Not ReadyForRoadStep(sample, current) OrElse RecordingOwner(sample) <> gate.Owner OrElse sample.OtherPanelOpen OrElse
            sample.Portal = PortalView.Blocked OrElse sample.OrdinaryDeathPrompt OrElse sample.Prompt.GetValueOrDefault(True) Then
            gate.Invalidate()
            TransitNotice($"Waiting for a clear view of {gate.Owner} and the Shambala route.")
            Return True
        End If

        ' A final stride can cross the short last town checkpoint as the
        ' menu opens. Never send a movement click through that dialog.
        Dim nearMenu = OnPortalApproach(gate) AndAlso ShambalaRoute.NearPortal(current) AndAlso ShambalaPortalReader.AtLeftDock(sample.MapPanel)
        If sample.Portal = PortalView.MapOverlap Then
            If Not nearMenu OrElse Not ClearPortalArea(sample) Then
                gate.Invalidate()
                TransitNotice("Waiting for a clear view of Ciudad Anu.")
                Return True
            End If
            _returnState.RenewWalkAfterPanel(now)
            TransitNotice("Checking the map over the Shambala portal.")
            If Not gate.Confirm(current, sample.CapturedAt, covered:=True) OrElse
                (gate.HideRequestedAt > 0 AndAlso now - gate.HideRequestedAt < 2500) Then Return True
            If SendGameMapRequest() Then
                ResetMapRequest()
                gate.Invalidate()
                gate.MenuOrigin = sample
                gate.HideRequestedAt = now
                gate.ClearMenuAt = 0
                TransitNotice("Hiding the map to verify Entrada a Shambala.")
            End If
            Return True
        End If
        Dim atMenu = nearMenu AndAlso sample.Portal = PortalView.Destination
        If atMenu OrElse (current = ShambalaRoute.Entry AndAlso _targets.Peek() = ShambalaRoute.Entry) Then
            FinishTownApproach()
        End If
        If _targets.Peek() <> ShambalaRoute.Landing Then
            If sample.Portal = PortalView.None Then Return False
            TransitNotice("Waiting for the Shambala portal at 78 / 513.")
            Return True
        End If

        _returnState.RenewWalkAfterPanel(now)
        If ClearShambalaLanding(sample) Then
            TransitNotice($"Confirming the Shambala landing at {current.X} / {current.Y}.")
            If gate.Confirm(current, sample.CapturedAt) Then FinishShambalaLanding()
            Return True
        End If

        If gate.Selected OrElse Not _recordedLegOrigin.Equals(ShambalaRoute.Entry) Then
            gate.Invalidate()
            TransitNotice($"Waiting for a Shambala landing within {ShambalaRoute.LandingRadius} units of 171 / 369. No further portal clicks.")
            Return True
        End If
        If current <> ShambalaRoute.Entry AndAlso Not atMenu Then
            gate.Invalidate()
            If sample.Portal = PortalView.None AndAlso Distance(current, ShambalaRoute.Entry) <= 10 Then
                ' The final stride can finish one tile past the pad. Only
                ' requeue the approach while no selection has been sent.
                RetryShambalaApproach(backUp:=False)
            Else
                TransitNotice("Waiting for the Shambala portal at 78 / 513.")
            End If
            Return True
        End If
        If sample.Portal = PortalView.None Then
            ' Give the pad time to open. If it stays clear, back up to the
            ' last town bend and approach it again, without clicking a menu.
            gate.WaitForMenu(now)
            TransitNotice("Waiting for Ciudad Anu to open at 78 / 513.")
            If now - gate.ClearPadSince >= 3500 Then
                gate.Invalidate()
                RetryShambalaApproach(backUp:=True)
            End If
            Return True
        End If

        gate.ClearPadSince = 0
        If Not atMenu OrElse sample.MapPanel.Contains(ShambalaPortalReader.Target) OrElse Not ClearPortalArea(sample) Then
            gate.Invalidate()
            TransitNotice("Waiting for an unobstructed Entrada a Shambala row.")
            Return True
        End If
        TransitNotice("Confirming Entrada a Shambala (0 oro).")
        If Not gate.Confirm(current, sample.CapturedAt) Then Return True
        If ReadyForRoadStep(sample, current) Then Await SelectShambalaPortal(gate)
        Return True
    End Function

    Private Async Function SelectShambalaPortal(gate As ShambalaTransit) As Task
        Dim location = PackClientPoint(ShambalaPortalReader.Target), generation = _generation
        If gate.Selected OrElse Not ReferenceEquals(gate, _transit) OrElse _latestReading Is Nothing OrElse
            RecordingOwner(_latestReading) <> gate.Owner OrElse Not CanDragMap() Then Return
        If Not NativeMethods.PostMessage(_window.Handle, &H200, IntPtr.Zero, location) Then Return
        If Not NativeMethods.PostMessage(_window.Handle, &H201, New IntPtr(1), location) Then Return
        gate.Selected = True
        gate.Invalidate()
        TransitNotice($"Waiting for a Shambala landing within {ShambalaRoute.LandingRadius} units of 171 / 369.")
        _heldGroundClick = location
        Dim released As Boolean
        Try
            Await Task.Delay(100)
        Finally
            released = ReleaseGroundClick()
        End Try
        If generation = _generation AndAlso Not released Then Halt("Game window changed during the portal selection.")
    End Function

    Private Sub RetryShambalaApproach(backUp As Boolean)
        Dim points = ShambalaRoute.Waypoints()
        Dim first = points.IndexOf(ShambalaRoute.Entry) - If(backUp, 1, 0)
        _recordedLegOrigin = points(first - 1)
        _targets = New Queue(Of MapPoint)(points.Skip(first))
        TransitNotice("Reapproaching the Shambala portal.")
    End Sub
End Class
