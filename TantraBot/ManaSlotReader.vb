Imports Pixel = System.Drawing.Point

Friend Enum ManaSlotState
    Unclear
    Empty
    Bottle
    Occupied
End Enum

Friend Enum ManaBottleKind
    None
    Straight
    Teardrop
    Flask
End Enum

Friend NotInheritable Class ManaSlotReading
    Friend Slot As ManaSlotState
    Friend Inventory As Rectangle
    Friend ExtraInventory As Rectangle
    Friend ExtraTab As Pixel?
    Friend Bottle As Pixel?
    Friend BottleKind As ManaBottleKind
End Class

' Inventory and shortcut art are rendered at native size in the 1024x768 client.
' Coordinates below are client pixels, independent of the window's desktop position.
Friend Module ManaSlotReader
    Friend ReadOnly Destination As New Pixel(21, 385)
    Private ReadOnly GridLines As Integer() = {&H564D46, &H988055, &H856D45, &H5B4C33, &H484639, &H47524E, &H799692}
    Private ReadOnly ExtraLines As Integer() = {&H8D7E64, &HC5B67A, &HBDA268, &H84714E, &H606152, &H5D6C67, &H83A7A4}

    ' The number-row 0 shortcut is displayed as 10. HP uses only slots 1 through 9.
    Friend Function DestinationFor(hpSlot As Integer) As Pixel
        If hpSlot = 0 Then Return Destination
        If hpSlot < 1 OrElse hpSlot > 9 Then Return Pixel.Empty
        Return New Pixel(21, 34 + (hpSlot - 1) * 39)
    End Function

    ' White rows of digits 1 through 9, from X=14 (bit 4) to X=18 (bit 0).
    Private ReadOnly DigitRows As Integer(,) = {
        {4, 12, 20, 4, 4, 4, 4, 4},
        {14, 17, 1, 1, 2, 4, 8, 31},
        {14, 17, 1, 6, 1, 1, 17, 14},
        {2, 6, 10, 10, 18, 31, 2, 2},
        {15, 8, 16, 30, 1, 1, 17, 14},
        {14, 17, 16, 30, 17, 17, 17, 14},
        {31, 2, 2, 4, 4, 8, 8, 8},
        {14, 17, 17, 14, 17, 17, 17, 14},
        {14, 17, 17, 17, 15, 1, 17, 14}}

    ' Only the wider label on slot 10 obscures the neck. HP shortcuts and
    ' both inventory grids must match the stopper, neck and body together.
    Private Const NeckSamples As Integer = 4
    Private ReadOnly BottleMarks As (X As Integer, Y As Integer)() = {
        (-1, -12), (1, -10), (0, -6), (-1, -5),
        (-3, 0), (2, 0), (-4, 2), (4, 2), (0, 4), (-5, 6), (4, 6), (-4, 8), (0, 10), (4, 10)}
    Private ReadOnly BottlePatterns As (Kind As ManaBottleKind, Colors As Integer())() = {
        (ManaBottleKind.Straight, New Integer() {
            &HE9E6F6, &HB2351E, &HD8713E, &HF2E9DC,
            &HFDFDFD, &H9AEEFC, &HFDFDFD, &HC6F3FD, &H0091CC, &H00A0D6, &H00A1CD, &HAEEFFD, &H00669C, &H003655}),
        (ManaBottleKind.Teardrop, New Integer() {
            &H170E24, &HFDBEBA, &H01013D, &H010101,
            &H7AA0BC, &H0098D1, &H447399, &H31A7D3, &HA8CFE2, &H006BA6, &H5ACDF3, &H5CC8FD, &H45C9ED, &H00336A}),
        (ManaBottleKind.Flask, New Integer() {
            &H001165, &H32454B, &HFDFDFD, &H330200,
            &H000000, &HC34200, &H0063A0, &H16B4E1, &H9CDBF1, &H8BDCF2, &H03ABD7, &HA5E3F6, &H004A80, &H008FBF})}
    Private ReadOnly HealthPatterns As (Kind As ManaBottleKind, Colors As Integer())() = {
        (ManaBottleKind.Straight, New Integer() {
            &HF9F2D7, &H4BAFD4, &H4AA5EF, &HCBE1F4,
            &HFDFAFA, &HFD9597, &HFBEAEA, &HFDBABA, &HFD0000, &HFD191A, &HFD2126, &HFAA3A3, &HDA0000, &H320000}),
        (ManaBottleKind.Teardrop, New Integer() {
            &H38331D, &HB3F2FD, &H7D4C21, &H00051A,
            &HD97E7D, &HFB0707, &HA85B5B, &HD73A3A, &HF10000, &HE20000, &HFD726B, &HFD7F6A, &HFB5A5A, &HAB0909}),
        (ManaBottleKind.Flask, New Integer() {
            &H9E2401, &H935A7F, &HFDFDFD, &H0B3781,
            &H814540, &H249DE9, &HD80000, &HFD2626, &HF19A9A, &HF78485, &HFD1217, &HF39D9D, &HC30000, &HD40F15})}

    Private Function NearColor(value As Integer, expected As Integer, Optional tolerance As Integer = 5) As Boolean
        Return Math.Abs((value And 255) - (expected And 255)) <= tolerance AndAlso
            Math.Abs(((value >> 8) And 255) - ((expected >> 8) And 255)) <= tolerance AndAlso
            Math.Abs(((value >> 16) And 255) - ((expected >> 16) And 255)) <= tolerance
    End Function

    Private Function BottleAt(pixels As Integer(), center As Pixel, onBar As Boolean, health As Boolean) As ManaBottleKind
        Dim w = MapNavigator.GameSize.Width
        Dim i = center.Y * w + center.X
        Dim first = If(onBar AndAlso center = Destination, NeckSamples, 0)
        For Each pattern In If(health, HealthPatterns, BottlePatterns)
            Dim matches = True
            For n = first To BottleMarks.Length - 1
                Dim mark = BottleMarks(n)
                If Not NearColor(pixels(i + mark.Y * w + mark.X), pattern.Colors(n), 12) Then
                    matches = False
                    Exit For
                End If
            Next
            If matches OrElse MatchesShadedBottle(pixels, i, w, pattern.Colors, first, onBar) Then Return pattern.Kind
        Next
        Return ManaBottleKind.None
    End Function

    ' A shaded icon must still match every visible part of the same bottle.
    ' Fit one brightness multiplier to the RGB samples, never one per channel.
    ' Only the shortcut can be heavily dimmed by a cooldown.
    Private Function MatchesShadedBottle(pixels As Integer(), center As Integer, stride As Integer,
                                          colors As Integer(), first As Integer, onBar As Boolean) As Boolean
        Dim cross = 0, energy = 0
        For n = first To BottleMarks.Length - 1
            Dim mark = BottleMarks(n)
            Dim actual = pixels(center + mark.Y * stride + mark.X)
            For shift = 0 To 16 Step 8
                Dim expected = (colors(n) >> shift) And 255
                cross += expected * ((actual >> shift) And 255)
                energy += expected * expected
            Next
        Next
        Dim scale = cross / energy
        If scale < If(onBar, 0.36, 0.82) OrElse scale > 1.12 Then Return False
        For n = first To BottleMarks.Length - 1
            Dim mark = BottleMarks(n)
            Dim actual = pixels(center + mark.Y * stride + mark.X)
            For shift = 0 To 16 Step 8
                Dim expected = Math.Min(255, CInt(((colors(n) >> shift) And 255) * scale))
                If Math.Abs(((actual >> shift) And 255) - expected) > 10 Then Return False
            Next
        Next
        Return True
    End Function

    Private Function HasSlotNumber(pixels As Integer(), centerY As Integer, hpSlot As Integer) As Boolean
        Dim w = MapNavigator.GameSize.Width
        For row = 0 To 7
            Dim i = (centerY - 10 + row) * w
            If hpSlot = 0 Then
                If Not NearColor(pixels(i + 13), &HFFFFFF) OrElse Not NearColor(pixels(i + 14), 0) Then Return False
                If row = 0 OrElse row = 7 Then
                    If Not NearColor(pixels(i + 19), &HFFFFFF) Then Return False
                ElseIf Not NearColor(pixels(i + 17), &HFFFFFF) OrElse Not NearColor(pixels(i + 21), &HFFFFFF) OrElse
                    Not NearColor(pixels(i + 22), 0) Then
                    Return False
                End If
                Continue For
            End If
            ' Each stroke casts a black shadow to the right and below unless
            ' the adjacent pixel is part of the digit itself.
            Dim strokes = DigitRows(hpSlot - 1, row)
            For column = 0 To 4
                Dim bit = 16 >> column
                If (strokes And bit) = 0 Then Continue For
                Dim pos = i + 14 + column
                If Not NearColor(pixels(pos), &HFFFFFF) Then Return False
                If (strokes And (bit >> 1)) = 0 AndAlso Not NearColor(pixels(pos + 1), 0) Then Return False
                If (row = 7 OrElse (DigitRows(hpSlot - 1, row + 1) And bit) = 0) AndAlso Not NearColor(pixels(pos + w), 0) Then Return False
            Next
        Next
        Return True
    End Function

    Friend Function ReadSlot(pixels As Integer(), Optional hpSlot As Integer = 0) As ManaSlotState
        Dim w = MapNavigator.GameSize.Width
        Dim center = DestinationFor(hpSlot)
        If center.IsEmpty OrElse pixels Is Nothing OrElse pixels.Length <> w * MapNavigator.GameSize.Height Then Return ManaSlotState.Unclear
        ' Never infer an empty slot from a failed bottle match alone.
        Dim top = (center.Y - 19) * w, bottom = (center.Y + 18) * w
        If Not NearColor(pixels(top + 2), &HE2DFC5) OrElse Not NearColor(pixels(top + 28), &H4A3726) OrElse
            Not NearColor(pixels(bottom + 2), &HF7FFF0) OrElse Not NearColor(pixels(bottom + 37), &H504723) OrElse
            Not NearColor(pixels((center.Y - 3) * w + 38), &HC9AC85) OrElse
            Not HasSlotNumber(pixels, center.Y, hpSlot) Then Return ManaSlotState.Unclear
        If BottleAt(pixels, center, True, hpSlot <> 0) <> ManaBottleKind.None Then Return ManaSlotState.Bottle
        If BottleAt(pixels, center, True, hpSlot = 0) <> ManaBottleKind.None Then Return ManaSlotState.Occupied
        ' Native skill icons share a dark top rail even when their animation
        ' or cooldown changes. Other inventory items have an opaque black base.
        Dim rail = (center.Y - 16) * w
        If NearColor(pixels(rail + 6), &H151312) AndAlso NearColor(pixels(rail + 15), &H060707) AndAlso
            NearColor(pixels(rail + 37), &H24160B) Then Return ManaSlotState.Occupied
        If hpSlot <> 0 AndAlso NearColor(pixels(rail + 6), &H080807, 2) AndAlso NearColor(pixels(rail + 15), &H020303, 2) AndAlso
            NearColor(pixels(rail + 37), &H0E0904, 2) Then Return ManaSlotState.Occupied
        Dim dark = 0, edges = 0, bright = 0
        For y = center.Y + 13 To center.Y + 15
            For x = 6 To 37
                If NearColor(pixels(y * w + x), 0, 6) Then dark += 1
            Next
        Next
        If dark > 8 Then Return ManaSlotState.Occupied
        ' The middle and lower part of an empty slot show the terrain. Reject
        ' bright highlights and dense, high-contrast artwork as uncertain.
        For y = center.Y To center.Y + 12
            For x = 8 To 35
                Dim i = y * w + x
                If Not NearColor(pixels(i), 0, 215) Then bright += 1
                If Not NearColor(pixels(i), pixels(i - 1), 85) OrElse Not NearColor(pixels(i), pixels(i - w), 85) Then edges += 1
            Next
        Next
        ' Two diagonal paving seams can cross a transparent slot at once.
        Return If(bright = 0 AndAlso edges <= 48, ManaSlotState.Empty, ManaSlotState.Occupied)
    End Function

    Friend Function GridVisible(frame As GameTextReading, panel As Rectangle, extra As Boolean) As Boolean
        Dim top = panel.Y + If(extra, 485, 285)
        Dim colors = If(extra, ExtraLines, GridLines)
        If top + 140 >= frame.ClientSize.Height Then Return False
        For row = 0 To 4
            Dim offset = (top + 35 * row) * frame.ClientSize.Width + panel.X + 24
            For column = 0 To 6
                If Not NearColor(frame.Pixels(offset + 35 * column), colors(column)) Then Return False
            Next
        Next
        Return True
    End Function

    ' The second bag shares the first bag's lower border. Both the refill
    ' reader and the route reader need the same grid evidence to identify it.
    Friend Function ExpandedInventory(frame As GameTextReading, panel As Rectangle) As Rectangle
        If panel.IsEmpty OrElse frame.CapturedArea <> New Rectangle(Pixel.Empty, MapNavigator.GameSize) OrElse
            frame.ClientSize <> MapNavigator.GameSize OrElse Not frame.CapturedArea.Contains(panel) Then Return Rectangle.Empty
        Dim extra As New Rectangle(panel.X, panel.Bottom - 1, panel.Width, 180)
        If frame.CapturedArea.Contains(extra) AndAlso GridVisible(frame, panel, True) Then Return extra
        Return Rectangle.Empty
    End Function

    Private Sub FindBottle(frame As GameTextReading, result As ManaSlotReading, extra As Boolean, health As Boolean)
        Dim panel = result.Inventory
        For row = 0 To 3
            For column = 0 To 5
                Dim center As New Pixel(panel.X + 42 + column * 35, panel.Y + If(extra, 504, 303) + row * 35)
                Dim kind = BottleAt(frame.Pixels, center, False, health)
                If kind = ManaBottleKind.None Then Continue For
                result.Bottle = center
                result.BottleKind = kind
                Return
            Next
        Next
    End Sub

    ' V2 starts with the second grid collapsed every time Inventario opens.
    ' Verify the actual II control and the dated expansion label before offering a click.
    Private ReadOnly TabMarks As (X As Integer, Y As Integer, Normal As Integer, Highlight As Integer)() = {
        (240, 304, &H947972, &HF0CAC0), (246, 309, &HB6A59C, &HFFFFFC),
        (246, 312, &HAE9B92, &HFFFAED), (248, 312, &H23040A, &H4F232C),
        (250, 314, &HA18B84, &HFFE3D9), (253, 314, &H23040A, &H4F232C),
        (250, 318, &HDDD2CB, &HFFFFFF), (261, 313, &H978F8B, &HF5E9E3)}
    ' First two digits of the expansion year ("20") at native size.
    Private ReadOnly YearPrefix As Integer() = {910, 1105, 81, 81, 145, 273, 529, 1998}

    Friend Function ExtraTabAt(frame As GameTextReading, panel As Rectangle) As Pixel?
        Dim width = frame.ClientSize.Width
        Dim origin = panel.Y * width + panel.X
        Dim normal = True, highlighted = True
        For Each mark In TabMarks
            Dim pixelValue = frame.Pixels(origin + mark.Y * width + mark.X)
            normal = normal AndAlso NearColor(pixelValue, mark.Normal)
            highlighted = highlighted AndAlso NearColor(pixelValue, mark.Highlight)
            If Not normal AndAlso Not highlighted Then Return Nothing
        Next
        For row = 0 To YearPrefix.Length - 1
            Dim bits = 0
            For column = 0 To 10
                Dim ink = frame.Pixels(origin + (441 + row) * width + 136 + column)
                bits = (bits << 1) Or If((ink And &HFFFFFF) = &HFFFFFF, 1, 0)
            Next
            If bits <> YearPrefix(row) Then Return Nothing
        Next
        Dim footer As New Rectangle(panel.X + 20, panel.Y + 434, 207, 22)
        If Not CharacterSelectionReader.FindName(frame, "Expandir", footer).HasValue OrElse
            Not CharacterSelectionReader.FindName(frame, "inventario", footer).HasValue Then Return Nothing
        Return New Pixel(panel.X + 249, panel.Y + 313)
    End Function

    Friend Function IsBagPotion(frame As GameTextReading, box As Rectangle) As Boolean
        Dim center As New Pixel(box.X + 16, box.Y + 17)
        Return BottleAt(frame.Pixels, center, False, True) <> ManaBottleKind.None OrElse
            BottleAt(frame.Pixels, center, False, False) <> ManaBottleKind.None
    End Function

    Friend Function Inspect(frame As GameTextReading, owner As String, plan As RespawnPlan, Optional hpSlot As Integer = 0) As ManaSlotReading
        If frame Is Nothing OrElse frame.ClientSize <> MapNavigator.GameSize OrElse
            frame.CapturedArea <> New Rectangle(Pixel.Empty, MapNavigator.GameSize) OrElse frame.Pixels Is Nothing OrElse
            frame.Pixels.Length <> frame.ClientSize.Width * frame.ClientSize.Height OrElse String.IsNullOrEmpty(owner) Then Return Nothing
        Dim result As New ManaSlotReading With {.Slot = ReadSlot(frame.Pixels, hpSlot)}
        If result.Slot = ManaSlotState.Unclear Then Return Nothing
        Dim slotBounds As New Rectangle(2, DestinationFor(hpSlot).Y - 20, 39, 39)
        Dim hud As Rectangle
        If MapNavigator.MapRequestCharacter(frame, plan, mapPanelVisible:=False, hudPanel:=hud) <> owner OrElse
            hud.IntersectsWith(slotBounds) Then Return Nothing
        result.Inventory = MapNavigator.FindReturnInventory(frame)
        Dim panel = result.Inventory
        If Not panel.IsEmpty Then
            If Not frame.CapturedArea.Contains(panel) OrElse panel.IntersectsWith(slotBounds) OrElse
                Not GridVisible(frame, panel, False) Then Return Nothing
            ' The second inventory shares the bottom border of the first.
            Dim extra As New Rectangle(panel.X, panel.Bottom - 1, panel.Width, 180)
            If frame.CapturedArea.Contains(extra) Then
                result.ExtraInventory = ExpandedInventory(frame, panel)
                If Not hud.IntersectsWith(extra) AndAlso Not extra.IntersectsWith(slotBounds) Then
                    result.ExtraTab = ExtraTabAt(frame, panel)
                End If
            End If
            If hud.IntersectsWith(panel) OrElse (Not result.ExtraInventory.IsEmpty AndAlso
                (hud.IntersectsWith(extra) OrElse extra.IntersectsWith(slotBounds))) Then Return Nothing
            FindBottle(frame, result, False, hpSlot <> 0)
            If Not result.Bottle.HasValue AndAlso Not result.ExtraInventory.IsEmpty Then FindBottle(frame, result, True, hpSlot <> 0)
        End If
        If Not MapNavigator.ClearManaPanels(frame, result, slotBounds) Then Return Nothing
        Return result
    End Function
End Module

Partial Friend NotInheritable Class MapNavigator
    Friend Shared Function ClearManaPanels(frame As GameTextReading, slot As ManaSlotReading, hotbar As Rectangle) As Boolean
        Dim view As New NavigationReading With {.Inventory = slot.Inventory, .ExtraInventory = slot.ExtraInventory}
        Dim area = FindMapReadout(frame, view.MapPanelVisible, view.CompactMapVisible, view.MapLayoutAmbiguous)
        If view.MapLayoutAmbiguous Then Return False
        If view.MapPanelVisible Then
            If Not view.CompactMapVisible OrElse area.IsEmpty OrElse area.IntersectsWith(hotbar) OrElse
                area.IntersectsWith(slot.Inventory) OrElse area.IntersectsWith(slot.ExtraInventory) Then Return False
            view.MapPanel = area
        End If
        InspectGroundPanels(frame, view)
        Return Not view.OtherPanelOpen AndAlso view.NoticePanels.Count = 0
    End Function
End Class
