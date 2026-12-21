Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class MapNavigator
    Private _transit As ShambalaTransit

    Private Shared ReadOnly PortalMapDock As Rectangle = ShambalaPortalReader.LeftDock
    Private Const PortalDragRetryMs As Integer = 1600
    Private Const PortalHideRetryMs As Integer = 2500
    Private Const PortalOpenWaitMs As Integer = 3500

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
        Dim approach = _roadSteering
        _roadSteering = FarmRoadSteering.ForRoute(_transit.Owner, ShambalaRoute.MapName, _transit.Path)
        _roadSteering?.UseSharedDetours(IO.Path.GetDirectoryName(_file), approach)
        _roadSteering?.UseCameraHistory(New FarmCameraHistory(IO.Path.GetDirectoryName(_file), _transit.Owner, ShambalaRoute.MapName, _transit.Path))
        ResetFarmProgress()
        _transit = Nothing
        RouteStatus("Shambala landing confirmed. Following the river to 132 / 325.")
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
                RouteStatus("Map moved left. Waiting for fresh X/Y before approaching Ciudad Anu.")
                Return True
            End If
            If gate.LeftReadAt = 0 OrElse sample.CapturedAt - gate.LeftReadAt > FreshFarmSampleMs Then
                gate.LeftReadAt = sample.CapturedAt
                RouteStatus("Map moved left. Confirming X/Y (1/2) before approaching Ciudad Anu.")
                Return True
            End If
            If sample.CapturedAt <= gate.LeftReadAt Then
                RouteStatus("Map moved left. Waiting for a second fresh X/Y reading (1/2).")
                Return True
            End If
            gate.DragAt = 0
            gate.LeftReadAt = 0
            Return False
        End If

        gate.Invalidate()
        gate.LeftReadAt = 0
        If Not sample.Position.HasValue AndAlso sample.Portal = PortalView.None Then Return False
        Dim dragWait = PortalDragRetryMs - (now - gate.DragAt)
        If gate.DragAt > 0 AndAlso dragWait > 0 Then
            RouteStatus($"Map has not moved left yet. Retrying the drag in {Math.Ceiling(dragWait / 1000)}s.")
            Return True
        End If
        Dim grip = sample.MapPanel.Location + New Size(92, 7)
        Dim finish As New MapPoint(92, 7)
        Dim landmark = RouteLandmarkArea(ShambalaRoute.MapName, _returnPlan, PortalMapDock)
        Dim strip As New Rectangle(6, 503, 80, 13)
        If landmark.IsEmpty Then
            RouteStatus("Cannot locate the Shambala map label. Check the saved route.")
            Return True
        ElseIf sample.HudPanel.IntersectsWith(PortalMapDock) OrElse sample.HudPanel.Contains(grip) Then
            RouteStatus("Move the HP panel away from the map header and the top left corner.")
            Return True
        ElseIf ShambalaPortalReader.Bounds.Contains(grip) Then
            RouteStatus("Ciudad Anu covers the map header. Move the map to the top left corner.")
            Return True
        ElseIf PanelCoversGround(sample, grip) OrElse PanelCoversGround(sample, finish) OrElse
            sample.NoticePanels.Append(sample.Inventory).Any(Function(p) p.IntersectsWith(strip) OrElse p.IntersectsWith(landmark)) Then
            RouteStatus("Move the inventory or notice away from the map header, label and X/Y on the left.")
            Return True
        End If
        CancelCoveredGroundStep()
        gate.DragAt = now
        RouteStatus("Moving the map left to keep Shambala coordinates visible.")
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
            RouteStatus("Sent M. Waiting for the map to stop covering Ciudad Anu.")
            Return True
        End If
        If Not sample.MapPanel.IsEmpty OrElse sample.Position.HasValue OrElse sample.DisplayPosition.HasValue OrElse
            sample.MapName <> "" OrElse sample.Portal <> PortalView.Destination Then
            RouteStatus("Could not verify the free row with the map hidden. Restoring the map to check Ciudad Anu again.")
            Return True
        End If
        If sample.CapturedAt > gate.HideRequestedAt AndAlso gate.ClearMenuAt = 0 Then gate.ClearMenuAt = sample.CapturedAt
        If gate.ClearMenuAt > 0 AndAlso sample.CapturedAt > gate.ClearMenuAt Then
            FinishTownApproach()
            Await SelectShambalaPortal(gate)
            Return True
        End If
        gate.MenuOrigin = origin
        RouteStatus(If(gate.ClearMenuAt = 0, "Waiting for a fresh view of Ciudad Anu after hiding the map.",
                       "Map hidden. Waiting for a second clear view of Entrada a Shambala (1/2)."))
        Return True
    End Function

    Private Function PortalApproachWait(gate As ShambalaTransit, sample As NavigationReading, current As MapPoint) As String
        If gate.Selected Then Return "Portal click already sent. Waiting for Ciudad Anu to clear before checking the landing."
        If Not OnPortalApproach(gate) Then Return "Ciudad Anu is open outside the portal approach. Waiting for the menu to close."
        If Not ShambalaRoute.NearPortal(current) Then Return "Outside the portal area. Move closer to 78 / 513 to use Ciudad Anu."
        If Not ShambalaPortalReader.AtLeftDock(sample.MapPanel) Then Return "Waiting for the map in the top left corner to see Ciudad Anu."
        If sample.MapPanel.Contains(ShambalaPortalReader.Target) Then Return "Move the map off the Entrada a Shambala row."
        Return "A panel covers Ciudad Anu. Clear the portal menu so the free row can be verified."
    End Function

    Private Async Function HandleShambalaPortal(sample As NavigationReading, current As MapPoint, now As Long) As Task(Of Boolean)
        Dim gate = _transit
        If Not ReadyForRoadStep(sample, current) OrElse RecordingOwner(sample) <> gate.Owner OrElse sample.OtherPanelOpen OrElse
            sample.Portal = PortalView.Blocked OrElse sample.OrdinaryDeathPrompt OrElse sample.Prompt.GetValueOrDefault(True) Then
            gate.Invalidate()
            If sample IsNot Nothing AndAlso sample.OtherPanelOpen Then
                RouteStatus("Close the open game panel to continue the Shambala route.")
            ElseIf sample IsNot Nothing AndAlso sample.Portal = PortalView.Blocked Then
                RouteStatus(If(gate.Selected, "Portal click already sent. Waiting for the menu to clear before checking the landing.",
                               "Cannot verify the free Entrada a Shambala row. Keep the Ciudad Anu menu visible."))
            Else
                RouteStatus(RouteInputWait(sample))
            End If
            Return True
        End If

        ' A final stride can cross the short last town checkpoint as the
        ' menu opens. Never send a movement click through that dialog.
        Dim nearMenu = OnPortalApproach(gate) AndAlso ShambalaRoute.NearPortal(current) AndAlso ShambalaPortalReader.AtLeftDock(sample.MapPanel)
        If sample.Portal = PortalView.MapOverlap Then
            If Not nearMenu OrElse Not ClearPortalArea(sample) Then
                gate.Invalidate()
                RouteStatus(PortalApproachWait(gate, sample, current))
                Return True
            End If
            _returnState.RenewWalkAfterPanel(now)
            If Not gate.Confirm(current, sample.CapturedAt, covered:=True) Then
                RouteStatus("Map covers Ciudad Anu. Confirming the same position twice before sending M (1/2).")
                Return True
            End If
            Dim hideWait = PortalHideRetryMs - (now - gate.HideRequestedAt)
            If gate.HideRequestedAt > 0 AndAlso hideWait > 0 Then
                RouteStatus($"Map still covers Ciudad Anu. Retrying M in {Math.Ceiling(hideWait / 1000)}s.")
                Return True
            End If
            If SendGameMapRequest() Then
                ResetMapRequest()
                gate.Invalidate()
                gate.MenuOrigin = sample
                gate.HideRequestedAt = now
                gate.ClearMenuAt = 0
                RouteStatus("Hiding the map to verify Entrada a Shambala.")
            Else
                RouteStatus("Could not send M to uncover Ciudad Anu. Check the game window.")
            End If
            Return True
        End If
        Dim atMenu = nearMenu AndAlso sample.Portal = PortalView.Destination
        If atMenu OrElse (current = ShambalaRoute.Entry AndAlso _targets.Peek() = ShambalaRoute.Entry) Then
            FinishTownApproach()
        End If
        If _targets.Peek() <> ShambalaRoute.Landing Then
            If sample.Portal = PortalView.None Then Return False
            RouteStatus(PortalApproachWait(gate, sample, current))
            Return True
        End If

        _returnState.RenewWalkAfterPanel(now)
        If ClearShambalaLanding(sample) Then
            If gate.Confirm(current, sample.CapturedAt) Then
                FinishShambalaLanding()
            Else
                RouteStatus($"Shambala landing at {current.X} / {current.Y} (1/2). Waiting for the same X/Y again.")
            End If
            Return True
        End If

        If gate.Selected OrElse Not _recordedLegOrigin.Equals(ShambalaRoute.Entry) Then
            gate.Invalidate()
            If sample.Portal <> PortalView.None Then
                RouteStatus("Waiting for Ciudad Anu to close before verifying the landing. No further portal clicks.")
            ElseIf Not sample.MapPanelVisible OrElse sample.CompactMapVisible Then
                RouteStatus("Waiting for the expanded map to verify the Shambala landing. No further portal clicks.")
            Else
                RouteStatus($"Outside the Shambala landing area. Need X/Y within {ShambalaRoute.LandingRadius} units of 171 / 369. No further portal clicks.")
            End If
            Return True
        End If
        If current <> ShambalaRoute.Entry AndAlso Not atMenu Then
            gate.Invalidate()
            If sample.Portal = PortalView.None AndAlso Distance(current, ShambalaRoute.Entry) <= 10 Then
                ' The final stride can finish one tile past the pad. Only
                ' requeue the approach while no selection has been sent.
                RetryShambalaApproach(backUp:=False)
            Else
                RouteStatus(PortalApproachWait(gate, sample, current))
            End If
            Return True
        End If
        If sample.Portal = PortalView.None Then
            ' Give the pad time to open. If it stays clear, back up to the
            ' last town bend and approach it again, without clicking a menu.
            gate.WaitForMenu(now)
            Dim menuWait = PortalOpenWaitMs - (now - gate.ClearPadSince)
            If menuWait <= 0 Then
                gate.Invalidate()
                RetryShambalaApproach(backUp:=True)
            Else
                RouteStatus($"Waiting for Ciudad Anu to open at 78 / 513. Stepping back to retry in {menuWait / 1000:0.0}s.")
            End If
            Return True
        End If

        gate.ClearPadSince = 0
        If Not atMenu OrElse sample.MapPanel.Contains(ShambalaPortalReader.Target) OrElse Not ClearPortalArea(sample) Then
            gate.Invalidate()
            RouteStatus(PortalApproachWait(gate, sample, current))
            Return True
        End If
        If Not gate.Confirm(current, sample.CapturedAt) Then
            RouteStatus("Entrada a Shambala (0 oro) visible. Waiting for a second matching reading (1/2).")
        ElseIf ReadyForRoadStep(sample, current) Then
            Await SelectShambalaPortal(gate)
        Else
            RouteStatus(RouteInputWait(sample))
        End If
        Return True
    End Function

    Private Async Function SelectShambalaPortal(gate As ShambalaTransit) As Task
        Dim location = PackClientPoint(ShambalaPortalReader.Target), generation = _generation
        If Not ReferenceEquals(gate, _transit) Then Return
        If gate.Selected Then
            RouteStatus("Portal click already sent. Waiting for the Shambala landing.")
            Return
        End If
        If _latestReading Is Nothing OrElse RecordingOwner(_latestReading) <> gate.Owner OrElse Not CanDragMap() Then
            RouteStatus($"Waiting to verify {gate.Owner} and the game window before clicking Entrada a Shambala.")
            Return
        End If
        If Not NativeMethods.PostMessage(_window.Handle, &H200, IntPtr.Zero, location) OrElse
            Not NativeMethods.PostMessage(_window.Handle, &H201, New IntPtr(1), location) Then
            RouteStatus("Could not send the Entrada a Shambala click. Check the game window.")
            Return
        End If
        gate.Selected = True
        gate.Invalidate()
        RouteStatus($"Clicked Entrada a Shambala (0 oro). Waiting to land within {ShambalaRoute.LandingRadius} units of 171 / 369.")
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
        RouteStatus(If(backUp, $"Ciudad Anu did not open. Stepping back to {points(first).X} / {points(first).Y} before retrying.",
                       "Moved off the portal pad. Returning to 78 / 513 to open Ciudad Anu."))
    End Sub
End Class
