Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class MapNavigator
    Private _inventoryRequestedAt As Long?
    Private _inventoryCandidate As NavigationReading
    Private _inventoryClearAt As Long?
    Private _blockedLandmarkAt As Long?
    Private _blockedLandmark As Rectangle

    ' Native Inventario tab lettering, read against its black backing even under a translucent notice.
    Private Shared ReadOnly InventoryTitle As ULong() = {
        &H8004000001UL, &H4000001UL, &H1CA9CCF3913DUL, &H229A25145145UL,
        &H228BC517CA45UL, &H228A25104A45UL, &H228B25144445UL, &H1C8ACD138445UL}

    Friend Shared Function FindReturnInventory(frame As GameTextReading) As Rectangle
        Dim w = frame.CapturedArea.Width, px = frame.Pixels
        For y = 0 To frame.CapturedArea.Height - InventoryTitle.Length
            For x = 1 To w - 47
                Dim p = y * w + x
                Dim ink = px(p) And &HFFFFFF
                If (ink And 255) <= 100 OrElse (px(p - 1) And &HFFFFFF) <> 0 OrElse
                    (px(p + 26) And &HFFFFFF) <> ink OrElse (px(p + 39) And &HFFFFFF) <> ink OrElse
                    (px(p + w) And &HFFFFFF) <> ink Then Continue For
                Dim matches = True
                For Each expected In InventoryTitle
                    Dim row As ULong = 0
                    For col = 0 To 46
                        If (px(p + col) And 255) > 100 Then row = row Or (1UL << col)
                    Next
                    If row <> expected Then
                        matches = False
                        Exit For
                    End If
                    p += w
                Next
                If matches Then Return New Rectangle(frame.CapturedArea.X + x - 60, frame.CapturedArea.Y + y - 37, 280, 466)
            Next
        Next
        Return Rectangle.Empty
    End Function

    ' During a drop question the docked minimap can move above the inventory,
    ' covering the last three columns of the tab. Only the confirmation reader
    ' uses this layout, after both grids and the source were seen unobstructed.
    Friend Shared Function InventoryBehindPromptMap(frame As GameTextReading) As Rectangle
        If Not BagDropDialog.HasFrame(frame) Then Return Rectangle.Empty
        Dim w = frame.ClientSize.Width, px = frame.Pixels
        Dim mapX = w - CompactMapSize.Width
        If Not HasCompactMapBorder(px, mapX, w) OrElse Not IsCompactMapToolbar(frame, mapX + 6, 7) Then Return Rectangle.Empty
        Dim panel As New Rectangle(w - 280, 0, 280, 466)
        Dim left = panel.X + 60
        For row = 0 To InventoryTitle.Length - 1
            Dim start = (panel.Y + 37 + row) * w + left
            For col = 0 To mapX - left - 1
                Dim expected = If((InventoryTitle(row) And (1UL << col)) <> 0, &HFFFFFF, 0)
                If (px(start + col) And &HFFFFFF) <> expected Then Return Rectangle.Empty
            Next
        Next
        Return panel
    End Function

    Private Shared Sub InspectReturnPanels(frame As GameTextReading, sample As NavigationReading)
        sample.InventoryInspected = True
        sample.Inventory = FindReturnInventory(frame)
        If Not sample.Inventory.IsEmpty Then
            sample.ExtraInventory = ManaSlotReader.ExpandedInventory(frame, sample.Inventory)
            If Not sample.ExtraInventory.IsEmpty Then
                ' Existing ground, camera and map checks must avoid both bags.
                sample.Inventory = Rectangle.Union(sample.Inventory, sample.ExtraInventory)
            End If
        End If
        Dim area = sample.ReadoutArea
        If area.IsEmpty AndAlso sample.MapPanelVisible Then
            If Not FindMapToolbar(frame, area) Then Return
        End If
        If area.IsEmpty Then Return
        If area.Size = CompactMapSize Then
            sample.MapPanel = area
            sample.CoordinateStrip = New Rectangle(area.X + 6, area.Y + 164, 68, 8)
        Else
            sample.MapPanel = New Rectangle(area.X, area.Y - MapArea.Y, 514, 520)
            sample.CoordinateStrip = New Rectangle(area.X + 6, area.Y + 273, 80, 13)
        End If
    End Sub

    Private Sub ResetInventoryClose()
        _inventoryCandidate = Nothing
        _inventoryRequestedAt = Nothing
        _inventoryClearAt = Nothing
    End Sub

    ' At respawn the map can be completely hidden. Resolve a positively
    ' identified inventory before trying M or looking for a map landmark.
    Private Function HoldForRespawnInventory(sample As NavigationReading, now As Long) As Boolean
        Dim previous = _inventoryCandidate
        _inventoryCandidate = Nothing
        If Not ReturnNeedsCoordinates OrElse _interrupted() Then Return False
        If _loginSpawn IsNot Nothing Then
            ' A capture can finish after login expired. Never toggle Inventario
            ' on that frame or reuse a pre-inventory position to start walking.
            ExpireLoginSpawn(now)
            If _loginSpawn Is Nothing Then Return True
            If Not sample.Inventory.IsEmpty Then _loginSpawn.First = Nothing
            If sample.Character <> "" AndAlso sample.Character <> _loginSpawn.Owner Then Return False
        End If
        If _inventoryRequestedAt.HasValue Then Return AwaitInventoryClose(sample, now)
        If _loginSpawn IsNot Nothing Then
            If _loginSpawn.InventoryRequested OrElse Not CanReadLoginMap(sample, now, allowInventory:=True) Then Return False
        ElseIf (Not CheckingSpawn AndAlso sample.MapPanelVisible) OrElse Not _returnState.MatchesInventoryOwner(sample.Character, sample.MapName) Then
            Return False
        End If
        If Not sample.InventoryInspected OrElse sample.Inventory.IsEmpty OrElse
            sample.CapturedAt <= 0 OrElse sample.CapturedAt > now OrElse now - sample.CapturedAt > 1500 OrElse
            Not sample.Prompt.Equals(False) OrElse sample.RespawnButton.HasValue OrElse sample.Hp.GetValueOrDefault() <= 0 OrElse
            RecordingOwner(sample) = "" OrElse
            sample.OtherPanelOpen OrElse sample.NpcChatOpen OrElse Not sample.SkillPanel.IsEmpty OrElse
            sample.MapLayoutAmbiguous OrElse sample.Portal <> PortalView.None OrElse _transit?.MenuOrigin IsNot Nothing OrElse
            AwaitingShambalaLanding() OrElse _coveredStep IsNot Nothing OrElse _modifierPressed() Then Return False

        ResetMapRequest()
        If previous Is Nothing OrElse previous.Character <> sample.Character OrElse previous.Inventory <> sample.Inventory OrElse
            previous.ExtraInventory <> sample.ExtraInventory OrElse sample.CapturedAt - previous.CapturedAt > 1500 OrElse
            (_loginSpawn IsNot Nothing AndAlso now - previous.CapturedAt > 1500) Then
            _inventoryCandidate = sample
            RouteStatus("Inventario open (1/2). Confirming before pressing I to check the map.")
            Return True
        End If
        If sample.CapturedAt <= previous.CapturedAt Then
            _inventoryCandidate = previous
            Return True
        End If
        Return CloseRouteInventory(sample, now, "Inventario open during return.")
    End Function

    Private Function AwaitInventoryClose(sample As NavigationReading, now As Long) As Boolean
        If sample.Prompt.GetValueOrDefault() OrElse sample.OrdinaryDeathPrompt OrElse (_loginSpawn Is Nothing AndAlso sample.Hp.Equals(0)) Then
            ResetInventoryClose()
            Return False
        End If
        If sample.InventoryInspected AndAlso sample.Inventory.IsEmpty AndAlso sample.ExtraInventory.IsEmpty AndAlso
            (_loginSpawn Is Nothing OrElse CanReadLoginMap(sample, now)) AndAlso
            Not sample.OtherPanelOpen AndAlso LivingGroundSample(sample) AndAlso sample.Prompt.Equals(False) AndAlso
            sample.CapturedAt > _inventoryRequestedAt.Value AndAlso sample.CapturedAt <= now AndAlso now - sample.CapturedAt <= 1500 Then
            ' Each capture must be fresh on receipt. A slow game may only
            ' deliver two separate clear views in the four-second window.
            If Not _inventoryClearAt.HasValue Then
                _inventoryClearAt = sample.CapturedAt
            ElseIf sample.CapturedAt > _inventoryClearAt.Value Then
                ResetInventoryClose()
                ResetMapRequest()
                _sentFromLayout = Nothing
                _mapPressesWithoutChange = 0
                RouteStatus("Inventory closed. Rechecking the route.")
                Return False
            End If
        Else
            _inventoryClearAt = Nothing
        End If
        Dim remaining = 4000 - (now - _inventoryRequestedAt.Value)
        If remaining <= 0 Then
            If _loginSpawn IsNot Nothing Then
                FinishLoginSpawn("Inventario still open after login. Continuing without a walk.")
            Else
                HaltReturn("Inventory still blocks the saved return. Close Inventario and retry.")
            End If
        ElseIf _inventoryClearAt.HasValue Then
            RouteStatus("Inventario closed (1/2). Waiting for a second clear view.")
        Else
            RouteStatus($"Sent I. Waiting for Inventario to close ({Math.Ceiling(remaining / 1000.0)}s left).")
        End If
        Return True
    End Function

    Private Function HoldForInventory(sample As NavigationReading, now As Long, click As MapPoint?) As Boolean
        If _inventoryRequestedAt.HasValue Then Return AwaitInventoryClose(sample, now)
        If Not sample.InventoryInspected OrElse sample.Inventory.IsEmpty Then
            _blockedLandmarkAt = Nothing
            Return False
        End If
        Dim blocksCoordinates = Not sample.Position.HasValue AndAlso Not sample.CoordinateStrip.IsEmpty AndAlso
            sample.Inventory.IntersectsWith(sample.CoordinateStrip)
        Dim blocksGround = click.HasValue AndAlso sample.Inventory.Contains(click.Value)
        If Not blocksCoordinates AndAlso Not blocksGround Then
            Dim hiddenLabel = InventoryOverRouteLandmark(sample, now)
            If hiddenLabel.IsEmpty Then
                _blockedLandmarkAt = Nothing
                Return False
            End If
            ' X/Y alone cannot identify the map. Confirm the same inventory obstruction before requesting I.
            If Not _blockedLandmarkAt.HasValue OrElse _blockedLandmark <> hiddenLabel OrElse
                    sample.CapturedAt - _blockedLandmarkAt.Value > 1500 Then
                _blockedLandmarkAt = sample.CapturedAt
                _blockedLandmark = hiddenLabel
                RouteStatus("Inventario covers the map label (1/2). Checking again before closing it.")
                Return True
            End If
            If sample.CapturedAt <= _blockedLandmarkAt.Value Then Return True
        End If
        Dim covered = If(blocksCoordinates, "X/Y", If(blocksGround, "the next click", "the map label"))
        Return CloseRouteInventory(sample, now, $"Inventario covers {covered}.")
    End Function

    Private Function CloseRouteInventory(sample As NavigationReading, now As Long, message As String) As Boolean
        If sample.Hp.GetValueOrDefault() <= 0 OrElse sample.Prompt.GetValueOrDefault(True) OrElse sample.OrdinaryDeathPrompt OrElse
            sample.RespawnButton.HasValue Then Return False
        If sample.OtherPanelOpen OrElse sample.NpcChatOpen OrElse Not sample.SkillPanel.IsEmpty OrElse
            sample.Portal <> PortalView.None OrElse _transit?.MenuOrigin IsNot Nothing OrElse
            sample.CapturedAt <= 0 OrElse sample.CapturedAt > now OrElse now - sample.CapturedAt > 1500 Then
            RouteStatus("Waiting for a clear view of Inventario before pressing I.")
            Return True
        End If
        Dim reason As String = Nothing
        Dim bounds As NativeMethods.RECT
        If _recordingCharacter Is Nothing OrElse Not KeyPresserSettings.IsCharacterName(sample.Character) OrElse
            Not String.Equals(sample.Character, _recordingCharacter(), StringComparison.Ordinal) OrElse
            Not KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) OrElse NativeMethods.IsIconic(_window.Handle) OrElse
            Not NativeMethods.GetClientRect(_window.Handle, bounds) OrElse New Size(bounds.Right, bounds.Bottom) <> GameSize OrElse
            KeyPresserInput.IsModifierPressed() OrElse
            Not KeyPresserInput.TryPressBackgroundKey(_window.Handle, _window.Pid, CUInt(Keys.I), reason, expectedReceiver:=_window.Handle) Then
            If _loginSpawn IsNot Nothing Then
                FinishLoginSpawn("Could not close Inventario after login. Continuing without a walk.")
            Else
                HaltReturn("Inventory covers the route. Close Inventario in this character's window and retry.")
            End If
            Return True
        End If
        If _loginSpawn IsNot Nothing Then _loginSpawn.InventoryRequested = True
        _inventoryRequestedAt = now
        _blockedLandmarkAt = Nothing
        _inventoryClearAt = Nothing
        RouteStatus(message & " Sent I to close it.")
        Return True
    End Function

    Private Function InventoryOverRouteLandmark(sample As NavigationReading, now As Long) As Rectangle
        If Not ReturnNeedsCoordinates OrElse Not LivingGroundSample(sample) OrElse sample.MapName <> "" OrElse
            Not sample.MapPanelVisible OrElse sample.MapLayoutAmbiguous OrElse sample.CompactMapVisible OrElse sample.MapPanel.Size <> New Size(514, 520) OrElse
            Not sample.DisplayPosition.HasValue OrElse sample.CapturedAt <= 0 OrElse now < sample.CapturedAt OrElse now - sample.CapturedAt > 1500 Then Return Rectangle.Empty
        Dim names As IEnumerable(Of String) = {_returnState.ActiveMap}
        If _returnState.ActiveMap = "" Then names = _returnPlan.OtherMaps.Keys.Append(RespawnPlan.BuiltInMap)
        For Each routeMapName In names
            If Not If(_returnPlan.ForMap(routeMapName)?.HasRoute(routeMapName), False) Then Continue For
            Dim overlap = Rectangle.Intersect(sample.Inventory, RouteLandmarkArea(routeMapName, _returnPlan, sample.MapPanel))
            If overlap.Width > 0 AndAlso overlap.Height > 0 Then Return overlap
        Next
        Return Rectangle.Empty
    End Function
End Class
