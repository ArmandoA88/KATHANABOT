Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class MapNavigator
    Private NotInheritable Class CoveredStep
        Public Origin As MapPoint
        Public Target As MapPoint
        Public Click As MapPoint
        Public Character As String
        Public Map As String
        Public LastSample As Long
        Public ClearSamples As Integer
        Public LastBounds As Rectangle
        Public DraggedFrom As Rectangle
        Public DraggedAt As Long
        Public ExecuteClick As Boolean
        Public MovedPosition As MapPoint?
    End Class

    Private _coveredStep As CoveredStep
    Private _mapDockChosen As Boolean
    Private _correctionTarget As MapPoint?
    Private _correctionFrom As MapPoint
    Private _restoreMainDock As Boolean
    Private _startingRoadOffset As Double
    Private _roadCrossed As Boolean
    Private _correctionAim As MapPoint?
    Private _dockProofPoint As MapPoint?
    Private _dockProofAt As Long
    Private _dockTarget As MapPoint?
    Private _dockHeading As Size
    Private _dockGround As MapPoint?
    Private _takeoffPending As Boolean
    Private _takeoffProbe As MapPoint?
    Private _groundAfterDrag As CoveredStep
    Private _adaptiveTarget As MapPoint?
    Private ReadOnly _adaptiveDrags As New HashSet(Of MapPoint)

    Private Sub CancelCoveredGroundStep()
        _coveredStep = Nothing
        _npcChatRead = Nothing
        _npcEscapeAt = Nothing
        _skillUnderMap = Rectangle.Empty
        _mapDockChosen = False
        _correctionTarget = Nothing
        _restoreMainDock = False
        _correctionAim = Nothing
        _dockProofPoint = Nothing
        _dockTarget = Nothing
        _dockHeading = Size.Empty
        _dockGround = Nothing
        _takeoffPending = False
        _takeoffProbe = Nothing
        _groundAfterDrag = Nothing
        _adaptiveTarget = Nothing
        _adaptiveDrags.Clear()
    End Sub

    Private Function GroundToKeepExposed(current As MapPoint, target As MapPoint, hud As Rectangle) As MapPoint?
        If _restoreMainDock AndAlso _correctionTarget.Value <> target Then RestoreRoadDock()
        If Not _dockTarget.HasValue OrElse _dockTarget.Value <> target Then
            _dockTarget = target
            Dim legStart = _recordedLegOrigin.GetValueOrDefault(current)
            Dim direction As New Size(target.X - legStart.X, target.Y - legStart.Y)
            Dim dot = _dockHeading.Width * direction.Width + _dockHeading.Height * direction.Height
            Dim previousLength = CDbl(_dockHeading.Width) ^ 2 + CDbl(_dockHeading.Height) ^ 2
            Dim length = CDbl(direction.Width) ^ 2 + CDbl(direction.Height) ^ 2
            ' Only a sustained reversal of at least 120 degrees can give up the current dock.
            If length >= 64 AndAlso previousLength >= 64 AndAlso dot < 0 AndAlso 4.0 * dot * dot >= previousLength * length Then _mapDockChosen = False
            If Not _mapDockChosen Then
                _dockHeading = direction
                _dockGround = _groundSteering.PreferredForLeg(legStart, target, Function(p) hud.Contains(p))
            End If
        End If
        Return If(_mapDockChosen, Nothing, _dockGround)
    End Function

    Private Sub RestoreRoadDock(Optional verifiedCrossing As Boolean = False)
        _restoreMainDock = False
        _mapDockChosen = False
        _correctionAim = Nothing
        _dockProofPoint = Nothing
        _takeoffPending = verifiedCrossing
        _groundSteering.GroundExposed()
    End Sub

    Private Function VerifyRoadCrossing(current As MapPoint, target As MapPoint, capturedAt As Long) As Boolean
        If Not _restoreMainDock OrElse _correctionTarget.Value <> target OrElse Not _groundSteering.Tracking(target) Then Return False
        Dim offset = _groundSteering.OffsetFromRoad(current)
        Dim reachedLine = Math.Abs(offset) <= 0.5 OrElse offset * _startingRoadOffset < 0
        Dim origin = _recordedLegOrigin.GetValueOrDefault(_correctionFrom), length = RespawnPlan.Distance(origin, target)
        If length = 0 OrElse current = _correctionFrom Then Return False
        Dim forward = ((current.X - _correctionFrom.X) * (target.X - origin.X) + (current.Y - _correctionFrom.Y) * (target.Y - origin.Y)) / length
        Dim cleared = forward >= 4 AndAlso Math.Abs(offset) <= 2.25
        Dim safeLanding = forward >= 0 AndAlso offset * _startingRoadOffset < 0 AndAlso _groundSteering.ProjectsOntoRoad(_dockGround, current, target)
        Dim probe = If(reachedLine, _groundSteering.CalibratedWestTakeoff(current, target), CType(Nothing, MapPoint?))
        If Not probe.HasValue AndAlso Not cleared AndAlso Not safeLanding AndAlso forward >= 0 AndAlso offset * _startingRoadOffset < 0 AndAlso
            (Math.Abs(offset) >= 1.5 OrElse (Math.Abs(offset) >= 0.75 AndAlso forward < 3)) Then
            probe = _groundSteering.NextWestProbe(current, target)
        End If
        Dim canRestore = (_roadCrossed OrElse reachedLine) AndAlso (cleared OrElse safeLanding OrElse probe.HasValue)
        If Not canRestore AndAlso (_roadCrossed OrElse Not reachedLine) Then
            _dockProofPoint = Nothing
            Return False
        End If
        If Not _dockProofPoint.HasValue OrElse _dockProofPoint.Value <> current OrElse capturedAt - _dockProofAt > 1500 Then
            _dockProofPoint = current
            _dockProofAt = capturedAt
            Return True
        End If
        If capturedAt <= _dockProofAt Then Return True
        _roadCrossed = _roadCrossed OrElse reachedLine
        _dockProofPoint = Nothing
        If canRestore Then
            RestoreRoadDock(verifiedCrossing:=True)
            If probe.HasValue Then
                _takeoffProbe = probe
                _dockGround = probe
            End If
        End If
        Return False
    End Function

    Private Shared Sub InspectGroundPanels(frame As GameTextReading, sample As NavigationReading)
        ' Movable in-game windows share this upper-left corner ornament. A window with unknown
        ' bounds cannot be proven clear of the pending ground click.
        Dim w = frame.CapturedArea.Width, pixels = frame.Pixels
        For y = 7 To frame.CapturedArea.Height - 2
            For x = 6 To w - 3
                Dim i = y * w + x
                If (pixels(i) And &HFFFFFF) <> &HC08B59 OrElse (pixels(i + w + 2) And &HFFFFFF) <> &H855320 Then Continue For
                Dim origin As New MapPoint(frame.CapturedArea.X + x - 6, frame.CapturedArea.Y + y - 7)
                If origin = ShambalaPortalReader.Bounds.Location AndAlso
                    (sample.Portal = PortalView.Destination OrElse sample.Portal = PortalView.MapOverlap) Then Continue For
                If (Not sample.MapPanel.IsEmpty AndAlso origin = sample.MapPanel.Location) OrElse
                    (Not sample.Inventory.IsEmpty AndAlso origin = sample.Inventory.Location) OrElse
                    (Not sample.ExtraInventory.IsEmpty AndAlso origin = sample.ExtraInventory.Location) Then Continue For
                Dim notice = GameNoticeBounds(frame, origin)
                If notice.IsEmpty Then
                    If IsParkedMapHeader(frame, sample, origin) Then Continue For
                    If sample.OtherPanelOpen Then
                        ' Escape would act on whichever panel was opened last.
                        sample.NpcChatOpen = False
                        sample.SkillPanel = Rectangle.Empty
                        Return
                    End If
                    sample.OtherPanelOpen = True
                    sample.NpcChatOpen = IsNpcChatPanel(frame, origin)
                    If Not sample.NpcChatOpen Then sample.SkillPanel = FindRouteSkillPanel(frame, origin)
                    If Not sample.NpcChatOpen AndAlso sample.SkillPanel.IsEmpty Then Return
                    Continue For
                End If
                sample.NoticePanels.Add(notice)
            Next
        Next
    End Sub

    Private Shared Function IsParkedMapHeader(frame As GameTextReading, sample As NavigationReading, origin As MapPoint) As Boolean
        ' The left-docked map can draw its ornament at x=32 or x=128 even though
        ' Buscar NPC, the right edge and the footer over chat stay anchored at 0/0.
        Dim panel = sample.MapPanel
        Dim railX = If(Math.Abs(origin.X - 32) <= 2, 32, 128)
        If Not New Rectangle(railX - 2, 0, 5, 8).Contains(origin) OrElse panel <> New Rectangle(0, 0, 514, 520) OrElse
            sample.CompactMapVisible OrElse sample.MapLayoutAmbiguous OrElse
            (sample.ReadoutArea.IsEmpty AndAlso Not sample.MapPanelVisible) OrElse
            (Not sample.ReadoutArea.IsEmpty AndAlso sample.ReadoutArea <> New Rectangle(0, MapArea.Y, MapArea.Width, MapArea.Height)) OrElse
            frame.CapturedArea <> New Rectangle(MapPoint.Empty, GameSize) Then Return False
        Dim px = frame.Pixels, w = frame.CapturedArea.Width
        If (px(22 * w + 55) And &HFFFFFF) <> &HE5DBBA OrElse (px(24 * w + 31) And &HFFFFFF) <> &HE5DBBA OrElse
            (px(20 * w + 196) And &HFFFFFF) <> &H563F22 OrElse
            (px(31 * w + railX) And &HFFFFFF) <> &H5B4726 OrElse (px(32 * w + railX) And &HFFFFFF) <> &HF0E0A Then Return False
        ' The top-right cap bounds the occupied area. An additional panel reaching into the
        ' exposed ground on the right must still block movement.
        Dim right = panel.Right - 1
        If (px(right - 2) And &HFFFFFF) <> &H8F7C75 OrElse (px(right) And &HFFFFFF) <> &HA0938D OrElse
            (px(4 * w + right) And &HFFFFFF) <> &H816F65 Then Return False
        For x = panel.Right + 2 To w - 1
            For y = 0 To origin.Y
                Dim i = y * w + x
                If (px(i - 2) And &HFFFFFF) = &H8F7C75 AndAlso (px(i) And &HFFFFFF) = &HA0938D AndAlso
                    (px(i + 4 * w) And &HFFFFFF) = &H816F65 Then Return False
            Next
        Next
        Return True
    End Function

    Private Shared Function PanelCoversGround(sample As NavigationReading, click As MapPoint) As Boolean
        Return sample.OtherPanelOpen OrElse sample.Inventory.Contains(click) OrElse
            sample.NoticePanels.Any(Function(panel) panel.Contains(click))
    End Function

    Private Function GroundRouteMap() As String
        Return If(_returnState.Phase = RespawnPhase.Walking, _returnState.ActiveMap, _manualMap)
    End Function

    Private Function LivingGroundSample(sample As NavigationReading) As Boolean
        Return _recordingCharacter IsNot Nothing AndAlso KeyPresserSettings.IsCharacterName(sample.Character) AndAlso
            sample.Character = _recordingCharacter() AndAlso Not sample.Prompt.GetValueOrDefault() AndAlso Not sample.OrdinaryDeathPrompt AndAlso
            (sample.Hp.GetValueOrDefault() > 0 OrElse (Not sample.Hp.HasValue AndAlso sample.CanRequestMap))
    End Function

    Private Function WaitForGround(sample As NavigationReading, current As MapPoint, click As MapPoint, now As Long) As CoveredStep
        If sample.CapturedAt <= 0 OrElse now < sample.CapturedAt OrElse now - sample.CapturedAt > 1500 OrElse
            Not sample.InventoryInspected OrElse Not sample.Position.HasValue OrElse sample.Position.Value <> current OrElse
            sample.CompactMapVisible OrElse sample.MapName <> GroundRouteMap() OrElse _targets Is Nothing OrElse _targets.Count = 0 OrElse
            Not LivingGroundSample(sample) Then
            Halt("Could not confirm the living character and expanded map before the ground step.")
            Return Nothing
        End If
        _coveredStep = New CoveredStep With {.Character = sample.Character, .Map = sample.MapName, .Origin = current,
            .Click = click, .Target = _targets.Peek(), .LastSample = sample.CapturedAt}
        Return _coveredStep
    End Function

    Private Function HoldForGroundPanel(sample As NavigationReading, click As MapPoint, current As MapPoint, now As Long) As Boolean
        If Not PanelCoversGround(sample, click) Then Return False
        If sample.CompactMapVisible Then
            _lastRouteFix = Nothing
            RouteStatus("A panel covers the next ground click. Waiting for the full map to recheck the step.")
            Return True
        End If
        If WaitForGround(sample, current, click, now) IsNot Nothing Then
            RouteStatus($"Clear the panel covering the next click and keep {sample.Character} still.")
        End If
        Return True
    End Function

    Private Function CanDragMap() As Boolean
        Dim bounds As NativeMethods.RECT
        Return (_interrupted Is Nothing OrElse Not _interrupted()) AndAlso Not NativeMethods.IsIconic(_window.Handle) AndAlso Not _modifierPressed() AndAlso
            KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) AndAlso
            KeyPresserInput.BackgroundReceiver(_window.Handle, _window.Pid) = _window.Handle AndAlso
            NativeMethods.GetClientRect(_window.Handle, bounds) AndAlso New Size(bounds.Right, bounds.Bottom) = GameSize
    End Function

    Private Shared Function PackClientPoint(p As MapPoint) As IntPtr
        Return New IntPtr((p.Y << 16) Or p.X)
    End Function

    Private Function FindMapDock(sample As NavigationReading, click As MapPoint, hud As Rectangle) As Rectangle
        If sample.CompactMapVisible Then Return Rectangle.Empty
        Dim size = sample.MapPanel.Size, client As New Rectangle(MapPoint.Empty, GameSize)
        Dim preferred As New MapPoint(If(click.X >= GameSize.Width \ 2, 0, GameSize.Width - size.Width), 0)
        Dim label = RouteLandmarkArea(sample.MapName, _returnPlan, New Rectangle(MapPoint.Empty, size))
        If label.IsEmpty Then Return Rectangle.Empty
        Dim origins As New List(Of MapPoint) From {preferred}
        ' Shift the dock just far enough to leave the map name visible alongside a fixed notice.
        For Each notice In sample.NoticePanels
            origins.Add(New MapPoint(notice.Right - label.Left, preferred.Y))
            origins.Add(New MapPoint(notice.Left - label.Right, preferred.Y))
            origins.Add(New MapPoint(preferred.X, notice.Bottom - label.Top))
        Next
        For Each origin In origins
            Dim dock As New Rectangle(origin, size), landmark = label
            landmark.Offset(origin)
            Dim footer As New Rectangle(origin.X + 6, origin.Y + 503, 80, 13)
            If client.Contains(dock) AndAlso Not dock.Contains(click) AndAlso Not dock.IntersectsWith(hud) AndAlso
                Not sample.NoticePanels.Any(Function(n) n.IntersectsWith(landmark) OrElse n.IntersectsWith(footer)) Then Return dock
        Next
        Return Rectangle.Empty
    End Function

    ' The expanded panel can cover every level westbound click on the Jina road.
    ' Move its title bar once, then require fresh evidence before selecting ground again.
    Private Async Function TryMoveExpandedMap(sample As NavigationReading, current As MapPoint, click As MapPoint, now As Long,
                                               Optional corrective As Boolean = False, Optional executeClick As Boolean = False) As Task(Of Boolean)
        Dim panel = sample.MapPanel
        If (_mapDockChosen AndAlso Not corrective AndAlso Not executeClick) OrElse panel.Size <> New Size(514, 520) OrElse Not panel.Contains(click) OrElse Not CanDragMap() Then Return False
        Dim grip As New MapPoint(panel.Left + 92, panel.Top + 7)
        Dim hud = If(Not sample.HudPanel.IsEmpty, sample.HudPanel, If(_hudLocation Is Nothing, Rectangle.Empty, _hudLocation()))
        If hud.Contains(grip) OrElse Not New Rectangle(MapPoint.Empty, GameSize).Contains(panel) OrElse PanelCoversGround(sample, grip) Then Return False
        Dim destination = FindMapDock(sample, click, hud)
        If destination.IsEmpty Then
            ' Resize only when the health panel rules out an otherwise usable
            ' dock. A click under both docks can still use nearby clear ground.
            If hud.IsEmpty OrElse Not executeClick OrElse _groundSteering.Camera Is Nothing OrElse _transit IsNot Nothing OrElse
                Not sample.Inventory.IsEmpty OrElse Not sample.Prompt.Equals(False) OrElse sample.OrdinaryDeathPrompt OrElse
                FindMapDock(sample, click, Rectangle.Empty).IsEmpty OrElse Not RequestCompactGroundView(sample) Then Return False
            RouteStatus("Checking the small map to uncover the next ground click.")
            Return True
        End If
        Dim landmark = RouteLandmarkArea(sample.MapName, _returnPlan, destination)
        Dim footer As New Rectangle(destination.X + 6, destination.Y + 503, 80, 13)
        If footer.IntersectsWith(ChatArea) AndAlso RequestCompactGroundView(sample) Then
            RouteStatus("Moving the map would put X/Y over chat. Checking whether to use the small map.")
            Return True
        End If
        For Each evidence In {landmark, footer}
            Dim overlap = Rectangle.Intersect(sample.Inventory, evidence)
            If overlap.Width > 0 AndAlso overlap.Height > 0 Then Return HoldForInventory(sample, now, overlap.Location)
        Next
        Dim pending = WaitForGround(sample, current, click, now)
        If pending Is Nothing Then Return True
        _mapDockChosen = True
        If executeClick Then
            _adaptiveDrags.Add(current)
            pending.ExecuteClick = True
            _restoreMainDock = False
            _correctionAim = Nothing
            _dockProofPoint = Nothing
            _takeoffPending = False
        End If
        If corrective Then
            _correctionTarget = _targets.Peek()
            _correctionFrom = current
            _restoreMainDock = _targets.Count > 1
            _startingRoadOffset = _groundSteering.OffsetFromRoad(current)
            _correctionAim = If(_restoreMainDock AndAlso Math.Abs(_startingRoadOffset) >= 1.5, _groundSteering.CorrectionAim(current), CType(Nothing, MapPoint?))
            _roadCrossed = Math.Abs(_startingRoadOffset) <= 0.5
            _dockProofPoint = Nothing
            _groundSteering.GroundExposed()
        End If
        pending.DraggedFrom = panel
        pending.DraggedAt = now
        Dim generation = _generation
        RouteStatus("Moving the map to uncover the next ground click.")
        Await DragMapHeader(grip, destination.Location + New Size(92, 7))
        If generation = _generation Then
            RouteStatus("Checking the new map position and exposed ground before walking.")
        End If
        Return True
    End Function

    ' Only move the title bar. The next frame must prove the resulting dock.
    Private Async Function DragMapHeader(grip As MapPoint, finish As MapPoint) As Task
        Dim generation = _generation, start = PackClientPoint(grip)
        If Not CanDragMap() OrElse Not NativeMethods.PostMessage(_window.Handle, &H200, IntPtr.Zero, start) Then Return
        Await Task.Delay(55)
        If generation <> _generation OrElse Not CanDragMap() OrElse Not NativeMethods.PostMessage(_window.Handle, &H201, New IntPtr(1), start) Then Return
        _heldGroundClick = start
        Try
            For part = 1 To 4
                Await Task.Delay(65)
                If generation <> _generation OrElse Not CanDragMap() Then Exit For
                Dim nextPoint As New MapPoint(grip.X + (finish.X - grip.X) * part \ 4, grip.Y + (finish.Y - grip.Y) * part \ 4)
                Dim nextPosition = PackClientPoint(nextPoint)
                If Not NativeMethods.PostMessage(_window.Handle, &H200, New IntPtr(1), nextPosition) Then Exit For
                _heldGroundClick = nextPosition
            Next
            Await Task.Delay(65)
        Finally
            ReleaseGroundClick()
        End Try
    End Function

    Private Function HandleCoveredGroundStep(sample As NavigationReading, now As Long) As Boolean
        Dim pending = _coveredStep
        If pending Is Nothing Then Return False
        If sample.Prompt.GetValueOrDefault() OrElse sample.OrdinaryDeathPrompt OrElse (sample.Hp.HasValue AndAlso sample.Hp.Value = 0) Then
            _coveredStep = Nothing
            If _returnState.Phase <> RespawnPhase.Walking Then Halt("Navigation stopped at the death notice.")
            Return False
        End If
        Dim owner = _recordingCharacter()
        Dim fresh = sample.CapturedAt > pending.LastSample AndAlso sample.CapturedAt <= now AndAlso now - sample.CapturedAt <= FreshFarmSampleMs
        If _targets Is Nothing OrElse _targets.Count = 0 OrElse _targets.Peek() <> pending.Target OrElse GroundRouteMap() <> pending.Map OrElse
            (owner <> "" AndAlso owner <> pending.Character) OrElse (fresh AndAlso ((sample.Character <> "" AndAlso sample.Character <> pending.Character) OrElse
            (sample.MapName <> "" AndAlso sample.MapName <> pending.Map))) Then
            Halt("The character, map or route changed while waiting for exposed ground.")
            Return True
        End If
        ' Let normal lost-map recovery take over if relocating the map obscured its coordinates.
        If Not pending.DraggedFrom.IsEmpty AndAlso now - pending.DraggedAt > MapReopenWaitMs AndAlso
                (sample.CapturedAt <= pending.LastSample OrElse Not sample.Position.HasValue OrElse sample.MapName = "") Then
            _coveredStep = Nothing
            Return False
        End If
        If sample.CapturedAt <= pending.LastSample Then
            RouteStatus("Waiting for a fresh view of the ground. " & If(sample.CapturedAt <= 0, RouteReadingWait(sample, now), "The frame has not changed."))
            Return True
        End If
        pending.LastSample = sample.CapturedAt
        Dim reason As String = Nothing
        If sample.CapturedAt > now OrElse now - sample.CapturedAt > 1500 OrElse Not sample.InventoryInspected Then
            reason = "Waiting for a fresh game frame to check for panels."
        ElseIf Not LivingGroundSample(sample) OrElse sample.Character <> pending.Character Then
            reason = $"Uncover {pending.Character}'s name and HP to verify the next ground click."
        ElseIf sample.MapName <> pending.Map OrElse Not sample.Position.HasValue OrElse sample.MapPanel.IsEmpty OrElse sample.CompactMapVisible Then
            reason = RouteReadingWait(sample, now)
        ElseIf PanelCoversGround(sample, pending.Click) Then
            reason = "Move the game panel covering the next ground click."
        End If
        If reason IsNot Nothing Then
            RouteStatus(reason)
            pending.ClearSamples = 0
            pending.MovedPosition = Nothing
            Return True
        End If
        If sample.Position.Value <> pending.Origin Then
            ' The character can finish its previous step while a panel moves. Discard
            ' the click planned from the old position once the new position is verified.
            pending.ClearSamples = 0
            If Not pending.MovedPosition.HasValue OrElse pending.MovedPosition.Value <> sample.Position.Value Then
                pending.MovedPosition = sample.Position
                RouteStatus("X/Y changed while waiting for clear ground. Confirming the new position (1/2).")
                Return True
            End If
            CancelCoveredGroundStep()
            _stepFrom = Nothing
            If Distance(sample.Position.Value, pending.Origin) > MaxFarmStep Then
                HoldBlockedWaypoint("The character moved away from the pending ground step. Check the saved waypoint.", now)
            Else
                RouteStatus("New position confirmed. Recalculating the ground click.")
            End If
            Return True
        End If
        pending.MovedPosition = Nothing
        ' A client can ignore a background drag. Fall back to visible ground using its actual panel bounds.
        If sample.MapPanel = pending.DraggedFrom AndAlso now - pending.DraggedAt < 1600 Then
            RouteStatus("Map has not moved yet. Waiting briefly before trying another direction.")
            Return True
        End If
        If sample.MapPanel <> pending.LastBounds Then pending.ClearSamples = 0
        pending.LastBounds = sample.MapPanel
        pending.ClearSamples += 1
        If pending.ClearSamples < 2 Then
            RouteStatus("Checking for a stable map and clear ground (1/2).")
            Return True
        End If
        _coveredStep = Nothing
        If pending.ExecuteClick AndAlso Not sample.MapPanel.Contains(pending.Click) Then _groundAfterDrag = pending
        _returnState.RenewWalkAfterPanel(now)
        RouteStatus("Map position confirmed. Choosing the next clear step.")
        Return False
    End Function
End Class
