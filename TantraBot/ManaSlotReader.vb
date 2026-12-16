Imports Pixel = System.Drawing.Point

Friend Enum ManaSlotState
    Unclear
    Empty
    Bottle
    Occupied
End Enum

Friend NotInheritable Class ManaSlotReading
    Friend Slot As ManaSlotState
    Friend Inventory As Rectangle
    Friend ExtraInventory As Rectangle
    Friend Bottle As Pixel?
End Class

' Inventory and shortcut art are rendered at native size in the 1024x768 client.
' Coordinates below are client pixels, independent of the window's desktop position.
Friend Module ManaSlotReader
    Friend ReadOnly Destination As New Pixel(21, 385)
    Private ReadOnly SlotBounds As New Rectangle(2, 365, 39, 39)
    Private ReadOnly GridLines As Integer() = {&H564D46, &H988055, &H856D45, &H5B4C33, &H484639, &H47524E, &H799692}
    Private ReadOnly ExtraLines As Integer() = {&H8D7E64, &HC5B67A, &HBDA268, &H84714E, &H606152, &H5D6C67, &H83A7A4}

    Private Function NearColor(value As Integer, expected As Integer, Optional tolerance As Integer = 5) As Boolean
        Return Math.Abs((value And 255) - (expected And 255)) <= tolerance AndAlso
            Math.Abs(((value >> 8) And 255) - ((expected >> 8) And 255)) <= tolerance AndAlso
            Math.Abs(((value >> 16) And 255) - ((expected >> 16) And 255)) <= tolerance
    End Function

    Private Function HasBottle(pixels As Integer(), center As Pixel, onBar As Boolean) As Boolean
        Dim w = MapNavigator.GameSize.Width
        Dim i = center.Y * w + center.X
        ' In inventory require the stopper and narrow neck too. The shortcut
        ' number covers part of the neck, leaving the body unobstructed.
        If Not onBar AndAlso Not (NearColor(pixels(i - 12 * w - 1), &HE9E6F6, 12) AndAlso
            NearColor(pixels(i - 10 * w + 1), &HB2351E, 12) AndAlso NearColor(pixels(i - 6 * w), &HD8713E, 12) AndAlso
            NearColor(pixels(i - 5 * w - 1), &HF2E9DC, 12)) Then Return False
        Return NearColor(pixels(i - 3), &HFDFDFD, 12) AndAlso NearColor(pixels(i + 2), &H9AEEFC, 12) AndAlso
            NearColor(pixels(i + 2 * w - 4), &HFDFDFD, 12) AndAlso NearColor(pixels(i + 2 * w + 4), &HC6F3FD, 12) AndAlso
            NearColor(pixels(i + 4 * w), &H0091CC, 12) AndAlso NearColor(pixels(i + 6 * w - 5), &H00A0D6, 12) AndAlso
            NearColor(pixels(i + 6 * w + 4), &H00A1CD, 12) AndAlso NearColor(pixels(i + 8 * w - 4), &HAEEFFD, 12) AndAlso
            NearColor(pixels(i + 10 * w), &H00669C, 12) AndAlso NearColor(pixels(i + 10 * w + 4), &H003655, 12)
    End Function

    Friend Function ReadSlot(pixels As Integer()) As ManaSlotState
        Dim w = MapNavigator.GameSize.Width
        ' Identify the metal surround, the white 10 and its black shadow.
        ' Never infer an empty slot from a failed bottle match alone.
        If Not NearColor(pixels(366 * w + 2), &HE2DFC5) OrElse Not NearColor(pixels(366 * w + 28), &H4A3726) OrElse
            Not NearColor(pixels(403 * w + 2), &HF7FFF0) OrElse Not NearColor(pixels(403 * w + 37), &H504723) OrElse
            Not NearColor(pixels(382 * w + 38), &HC9AC85) Then Return ManaSlotState.Unclear
        For y = 375 To 382
            Dim i = y * w
            If Not NearColor(pixels(i + 13), &HFFFFFF) OrElse Not NearColor(pixels(i + 14), 0) Then Return ManaSlotState.Unclear
            If y = 375 OrElse y = 382 Then
                If Not NearColor(pixels(i + 19), &HFFFFFF) Then Return ManaSlotState.Unclear
            ElseIf Not NearColor(pixels(i + 17), &HFFFFFF) OrElse Not NearColor(pixels(i + 21), &HFFFFFF) OrElse
                Not NearColor(pixels(i + 22), 0) Then
                Return ManaSlotState.Unclear
            End If
        Next
        If HasBottle(pixels, Destination, True) Then Return ManaSlotState.Bottle
        ' Native skill icons share a dark top rail even when their animation
        ' or cooldown changes. Other inventory items have an opaque black base.
        If NearColor(pixels(369 * w + 6), &H151312) AndAlso NearColor(pixels(369 * w + 15), &H060707) AndAlso
            NearColor(pixels(369 * w + 37), &H24160B) Then Return ManaSlotState.Occupied
        Dim dark = 0, edges = 0, bright = 0
        For y = 398 To 400
            For x = 6 To 37
                If NearColor(pixels(y * w + x), 0, 6) Then dark += 1
            Next
        Next
        If dark > 8 Then Return ManaSlotState.Occupied
        ' The middle and lower part of an empty slot show the terrain. Reject
        ' bright highlights and dense, high-contrast artwork as uncertain.
        For y = 385 To 397
            For x = 8 To 35
                Dim i = y * w + x
                If Not NearColor(pixels(i), 0, 215) Then bright += 1
                If Not NearColor(pixels(i), pixels(i - 1), 85) OrElse Not NearColor(pixels(i), pixels(i - w), 85) Then edges += 1
            Next
        Next
        ' Two diagonal paving seams can cross a transparent slot at once.
        Return If(bright = 0 AndAlso edges <= 48, ManaSlotState.Empty, ManaSlotState.Occupied)
    End Function

    Private Function GridVisible(frame As GameTextReading, panel As Rectangle, extra As Boolean) As Boolean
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

    Private Function FindBottle(frame As GameTextReading, panel As Rectangle, extra As Boolean) As Pixel?
        For row = 0 To 3
            For column = 0 To 5
                Dim center As New Pixel(panel.X + 42 + column * 35, panel.Y + If(extra, 504, 303) + row * 35)
                If HasBottle(frame.Pixels, center, False) Then Return center
            Next
        Next
        Return Nothing
    End Function

    Friend Function Inspect(frame As GameTextReading, owner As String, plan As RespawnPlan) As ManaSlotReading
        If frame Is Nothing OrElse frame.ClientSize <> MapNavigator.GameSize OrElse
            frame.CapturedArea <> New Rectangle(Pixel.Empty, MapNavigator.GameSize) OrElse frame.Pixels Is Nothing OrElse
            frame.Pixels.Length <> frame.ClientSize.Width * frame.ClientSize.Height OrElse String.IsNullOrEmpty(owner) Then Return Nothing
        Dim result As New ManaSlotReading With {.Slot = ReadSlot(frame.Pixels)}
        If result.Slot = ManaSlotState.Unclear Then Return Nothing
        Dim hud As Rectangle
        If MapNavigator.MapRequestCharacter(frame, plan, mapPanelVisible:=False, hudPanel:=hud) <> owner OrElse
            hud.IntersectsWith(SlotBounds) Then Return Nothing
        result.Inventory = MapNavigator.FindReturnInventory(frame)
        Dim panel = result.Inventory
        If Not panel.IsEmpty Then
            If Not frame.CapturedArea.Contains(panel) OrElse panel.IntersectsWith(SlotBounds) OrElse
                Not GridVisible(frame, panel, False) Then Return Nothing
            ' The second inventory shares the bottom border of the first.
            Dim extra As New Rectangle(panel.X, panel.Bottom - 1, panel.Width, 180)
            If frame.CapturedArea.Contains(extra) AndAlso GridVisible(frame, panel, True) Then result.ExtraInventory = extra
            If hud.IntersectsWith(panel) OrElse (Not result.ExtraInventory.IsEmpty AndAlso
                (hud.IntersectsWith(extra) OrElse extra.IntersectsWith(SlotBounds))) Then Return Nothing
            result.Bottle = FindBottle(frame, panel, False)
            If Not result.Bottle.HasValue AndAlso Not result.ExtraInventory.IsEmpty Then result.Bottle = FindBottle(frame, panel, True)
        End If
        If Not MapNavigator.ClearManaPanels(frame, result, SlotBounds) Then Return Nothing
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
