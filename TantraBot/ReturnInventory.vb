Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class MapNavigator
    Private _inventoryRequestedAt As Long?
    Private _inventoryClearReads As Integer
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

    Private Shared Sub InspectReturnPanels(frame As GameTextReading, sample As NavigationReading)
        sample.InventoryInspected = True
        sample.Inventory = FindReturnInventory(frame)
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

    Private Function HoldForInventory(sample As NavigationReading, now As Long, click As MapPoint?) As Boolean
        If _inventoryRequestedAt.HasValue Then
            If sample.Prompt.GetValueOrDefault() OrElse sample.OrdinaryDeathPrompt OrElse (sample.Hp.HasValue AndAlso sample.Hp.Value = 0) Then
                _inventoryRequestedAt = Nothing
                _inventoryClearReads = 0
                Return False
            End If
            If sample.InventoryInspected AndAlso sample.Inventory.IsEmpty Then
                _inventoryClearReads += 1
                If _inventoryClearReads >= 2 Then
                    _inventoryRequestedAt = Nothing
                    _inventoryClearReads = 0
                    RouteStatus("Inventory closed. Rechecking the route.")
                    Return False
                End If
            Else
                _inventoryClearReads = 0
            End If
            Dim remaining = 4000 - (now - _inventoryRequestedAt.Value)
            If remaining <= 0 Then
                HaltReturn("Inventory still blocks the saved return. Close Inventario and retry.")
            ElseIf _inventoryClearReads = 1 Then
                RouteStatus("Inventario closed (1/2). Waiting for a second clear view.")
            Else
                RouteStatus($"Sent I. Waiting for Inventario to close ({Math.Ceiling(remaining / 1000.0)}s left).")
            End If
            Return True
        End If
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
        If sample.Hp.GetValueOrDefault() <= 0 OrElse sample.Prompt.GetValueOrDefault(True) OrElse sample.OrdinaryDeathPrompt Then Return False
        Dim reason As String = Nothing
        Dim bounds As NativeMethods.RECT
        If _recordingCharacter Is Nothing OrElse Not KeyPresserSettings.IsCharacterName(sample.Character) OrElse
            Not String.Equals(sample.Character, _recordingCharacter(), StringComparison.Ordinal) OrElse
            Not KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) OrElse NativeMethods.IsIconic(_window.Handle) OrElse
            Not NativeMethods.GetClientRect(_window.Handle, bounds) OrElse New Size(bounds.Right, bounds.Bottom) <> GameSize OrElse
            KeyPresserInput.IsModifierPressed() OrElse
            Not KeyPresserInput.TryPressBackgroundKey(_window.Handle, _window.Pid, CUInt(Keys.I), reason, expectedReceiver:=_window.Handle) Then
            HaltReturn("Inventory covers the route. Close Inventario in this character's window and retry.")
            Return True
        End If
        _inventoryRequestedAt = now
        _blockedLandmarkAt = Nothing
        _inventoryClearReads = 0
        Dim covered = If(blocksCoordinates, "X/Y", If(blocksGround, "the next click", "the map label"))
        RouteStatus($"Inventario covers {covered}. Sent I to close it.")
        Return True
    End Function

    Private Function InventoryOverRouteLandmark(sample As NavigationReading, now As Long) As Rectangle
        If Not ReturnNeedsCoordinates OrElse Not LivingGroundSample(sample) OrElse sample.MapName <> "" OrElse
            Not sample.MapPanelVisible OrElse sample.MapLayoutAmbiguous OrElse sample.CompactMapVisible OrElse sample.MapPanel.Size <> New Size(514, 520) OrElse
            Not sample.DisplayPosition.HasValue OrElse sample.CapturedAt <= 0 OrElse now < sample.CapturedAt OrElse now - sample.CapturedAt > 1500 Then Return Rectangle.Empty
        Dim names As IEnumerable(Of String) = {_returnState.ActiveMap}
        If _returnState.ActiveMap = "" Then names = _returnPlan.OtherMaps.Keys.Append(RespawnPlan.BuiltInMap)
        For Each routeMapName In names
            If Not If(_returnPlan.ForMap(routeMapName)?.HasRoute(), False) Then Continue For
            Dim overlap = Rectangle.Intersect(sample.Inventory, RouteLandmarkArea(routeMapName, _returnPlan, sample.MapPanel))
            If overlap.Width > 0 AndAlso overlap.Height > 0 Then Return overlap
        Next
        Return Rectangle.Empty
    End Function
End Class
