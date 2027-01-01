' Only the 32x32 interior of a single chosen inventory cell is stored.
Friend NotInheritable Class LootIcon
    Friend Const Side As Integer = 32
    Public Property Rgb As Byte()
    Public Property Digits As Rectangle

    Friend Shared Function Learn(cell As GameTextReading, stack As Rectangle) As LootIcon
        Dim icon As New LootIcon With {.Digits = stack, .Rgb = New Byte(Side * Side * 3 - 1) {}}
        For i = 0 To Side * Side - 1
            Dim p = cell.Pixels(i)
            For c = 0 To 2
                icon.Rgb(3 * i + c) = CByte((p >> (8 * c)) And 255)
            Next
        Next
        Return icon
    End Function

    Friend Function Valid(Optional interiorOnly As Boolean = False) As Boolean
        If Rgb Is Nothing OrElse Rgb.Length <> Side * Side * 3 Then Return False
        If Not Digits.IsEmpty AndAlso (Digits.Width < 3 OrElse Digits.Height < 3 OrElse
            Digits.X < 0 OrElse Digits.Y < 0 OrElse Digits.Width > Side OrElse Digits.Height > Side OrElse
            Digits.Right > Side OrElse Digits.Bottom > Side OrElse Digits.Width * Digits.Height > 480) Then Return False
        Dim bright = 0, dark = 0
        For i = 0 To Side * Side - 1
            ' An empty slot can have a bright gold grid edge.
            If interiorOnly AndAlso (i Mod Side < 3 OrElse i Mod Side >= Side - 3 OrElse i \ Side < 3 OrElse i \ Side >= Side - 3) Then Continue For
            If Digits.Contains(i Mod Side, i \ Side) Then Continue For
            Dim peak = Math.Max(Rgb(i * 3), Math.Max(Rgb(i * 3 + 1), Rgb(i * 3 + 2)))
            If peak > 90 Then bright += 1
            If peak < 70 Then dark += 1
        Next
        Return bright >= 12 AndAlso dark >= 12
    End Function

    Friend Function Matches(cell As GameTextReading) As Boolean
        ' Limit per-channel variation and reject partially covered cells.
        Dim errors = 0, total = 0
        Dim limit = (Side * Side - Digits.Width * Digits.Height) \ 24
        For i = 0 To Side * Side - 1
            If Digits.Contains(i Mod Side, i \ Side) Then Continue For
            Dim pixel = cell.Pixels(i)
            Dim delta = Math.Abs((pixel And 255) - Rgb(3 * i)) +
                Math.Abs(((pixel >> 8) And 255) - Rgb(3 * i + 1)) +
                Math.Abs(((pixel >> 16) And 255) - Rgb(3 * i + 2))
            total += delta
            If delta > 60 Then errors += 1
            If errors > limit OrElse total > (Side * Side - Digits.Width * Digits.Height) * 21 Then Return False
        Next
        Return True
    End Function

    Friend Function Units(cell As GameTextReading) As Integer?
        If Digits.IsEmpty Then Return 1
        Dim region = LootInventory.Crop(cell, Digits)
        BackgroundPixelCapture.Recognize(region, New TextRegion With {.GoldText = False}, inventory:=True)
        Dim count As Integer
        If Integer.TryParse(If(region.Text, "").Trim(), Globalization.NumberStyles.None, Nothing, count) AndAlso
            count >= 1 AndAlso count <= 999999 Then Return count
        Return Nothing
    End Function
End Class

Friend NotInheritable Class LootBagReading
    Friend Bags As Integer
    Friend Counts As New Dictionary(Of String, Integer)
    Friend ReadOnly Slots As New List(Of LootSlot)
    Friend ReadOnly AwaitingTitle As New HashSet(Of String)
End Class

Friend NotInheritable Class LootSlot
    Friend Index As Integer
    Friend Box As Rectangle
    Friend Icon As LootIcon
    Friend Cell As GameTextReading
    Friend MatchedName As String
    Friend Potion As Boolean
End Class

Friend Module LootInventory
    Friend Function Crop(frame As GameTextReading, box As Rectangle) As GameTextReading
        Dim data(box.Width * box.Height - 1) As Integer
        For y = 0 To box.Height - 1
            Array.Copy(frame.Pixels, (box.Top + y) * frame.CapturedArea.Width + box.Left, data, y * box.Width, box.Width)
        Next
        Return New GameTextReading With {.CapturedArea = New Rectangle(Drawing.Point.Empty, box.Size), .ClientSize = box.Size, .Pixels = data}
    End Function

    Friend Function Cells(frame As GameTextReading, Optional dropPrompt As Boolean = False) As List(Of Rectangle)
        Dim result As New List(Of Rectangle)
        If frame Is Nothing OrElse frame.ClientSize <> MapNavigator.GameSize OrElse
            frame.CapturedArea <> New Rectangle(Drawing.Point.Empty, MapNavigator.GameSize) OrElse
            frame.Pixels Is Nothing OrElse frame.Pixels.Length <> frame.ClientSize.Width * frame.ClientSize.Height Then Return result
        Dim panel = MapNavigator.FindReturnInventory(frame)
        If panel.IsEmpty AndAlso dropPrompt Then panel = MapNavigator.InventoryBehindPromptMap(frame)
        If panel.IsEmpty OrElse Not frame.CapturedArea.Contains(panel) OrElse Not ManaSlotReader.GridVisible(frame, panel, False) Then Return result
        Dim expanded = Not ManaSlotReader.ExpandedInventory(frame, panel).IsEmpty
        For bag = 0 To If(expanded, 1, 0)
            For row = 0 To 3
                For column = 0 To 5
                    result.Add(New Rectangle(panel.X + 26 + 35 * column, panel.Y + 287 + 200 * bag + 35 * row, LootIcon.Side, LootIcon.Side))
                Next
            Next
        Next
        Return result
    End Function

    Friend Function Read(frame As GameTextReading, items As LootItem(), Optional inspect As Boolean = False) As LootBagReading
        Dim boxes = Cells(frame)
        If boxes.Count = 0 Then Return Nothing
        Dim result As New LootBagReading With {.Bags = boxes.Count \ 24}
        Dim icons = items.Where(Function(item) item.Enabled AndAlso item.Icon IsNot Nothing AndAlso LootMessages.Level(item.Name) = 0).ToArray()
        For Each item In icons
            result.Counts(LootMessages.Canonical(item.Name)) = 0
        Next
        For index = 0 To boxes.Count - 1
            Dim box = boxes(index)
            Dim cell = Crop(frame, box)
            Dim candidates = icons.Where(Function(item) item.Icon.Matches(cell)).ToArray()
            If inspect AndAlso (candidates.Length <> 1 OrElse candidates(0).Icon.Digits.IsEmpty) Then
                Dim artwork = LootIcon.Learn(cell, Rectangle.Empty)
                If artwork.Valid(interiorOnly:=True) Then
                    result.Slots.Add(New LootSlot With {.Index = index, .Box = box, .Cell = cell, .Icon = artwork,
                        .Potion = index >= 24 AndAlso ManaSlotReader.IsBagPotion(frame, box),
                        .MatchedName = If(candidates.Length = 1, LootMessages.Canonical(candidates(0).Name), Nothing)})
                End If
            End If
            If candidates.Length = 0 Then Continue For
            For Each candidate In candidates
                Dim key = LootMessages.Canonical(candidate.Name)
                If Not result.Counts.ContainsKey(key) Then Continue For
                Dim count As Integer? = If(candidates.Length = 1, candidate.Icon.Units(cell), CType(Nothing, Integer?))
                If count.HasValue Then
                    result.Counts(key) += count.Value
                Else
                    ' Ambiguous icons or unreadable quantities must never become a false zero.
                    result.Counts.Remove(key)
                End If
            Next
        Next
        Return result
    End Function
End Module
