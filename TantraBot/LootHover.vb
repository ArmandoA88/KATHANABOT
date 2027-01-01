Imports System.Text.RegularExpressions
Imports GameWindow = TantraBot.LauncherWindowNumbering.NumberedLauncher

' This reader never takes focus, clicks, sends keys or changes the system cursor.
Friend Module LootHover
    Friend Function Ready(window As GameWindow, pointer As PreviewInput, allowed As Func(Of Boolean)) As Boolean
        Return WindowReady(window, pointer, allowed) AndAlso MouseIdle()
    End Function

    Friend Function WindowReady(window As GameWindow, pointer As PreviewInput, allowed As Func(Of Boolean)) As Boolean
        Return allowed() AndAlso pointer.Ready(MapNavigator.GameSize) AndAlso
            Not KeyPresserInput.IsTargetForeground(window.Handle, window.Pid) AndAlso
            KeyPresserInput.BackgroundReceiver(window.Handle, window.Pid) = window.Handle
    End Function

    Friend Function MouseIdle() As Boolean
        Return NativeMethods.GetAsyncKeyState(1) >= 0 AndAlso NativeMethods.GetAsyncKeyState(2) >= 0 AndAlso NativeMethods.GetAsyncKeyState(4) >= 0
    End Function

    Friend Function Owner(frame As GameTextReading) As String
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse frame.ClientSize <> MapNavigator.GameSize Then Return ""
        Dim hud = HudBarProposal.Find(frame)
        If hud Is Nothing Then Return ""
        Return CharacterNameReader.Decode(hud.Frame.Pixels, CharacterNameReader.FrameWidth, 0)
    End Function

    Friend Async Function InspectAsync(window As GameWindow, character As String, box As Rectangle, icon As LootIcon,
                                      allowed As Func(Of Boolean), Optional cleanup As Func(Of Boolean) = Nothing,
                                      Optional verifySecond As LootSlot = Nothing) As Task(Of GameTextReading)
        If window Is Nothing OrElse character = "" OrElse icon Is Nothing Then Return Nothing
        Dim size = MapNavigator.GameSize, bounds As New Rectangle(Drawing.Point.Empty, size)
        Using pointer As New PreviewInput(window), capture As New BackgroundPixelCapture(window.Handle, window.Pid)
            If Not Ready(window, pointer, allowed) Then Return Nothing
            Dim panel = Await Task.Run(Function()
                Dim frame = CharacterNameReader.CaptureRegion(capture, bounds, size)
                If Owner(frame) <> character OrElse Not LootInventory.Cells(frame).Contains(box) OrElse
                    Not icon.Matches(LootInventory.Crop(frame, box)) Then Return Rectangle.Empty
                If verifySecond IsNot Nothing AndAlso Not SecondBagDrop.ClearSource(frame, character, verifySecond) Then Return Rectangle.Empty
                Return MapNavigator.FindReturnInventory(frame)
            End Function)
            If panel.IsEmpty OrElse Not Ready(window, pointer, allowed) Then Return Nothing
            Dim center As New Drawing.Point(box.Left + box.Width \ 2, box.Top + box.Height \ 2)
            Dim point As New NativeMethods.POINT With {.X = center.X, .Y = center.Y}
            If KeyPresserInput.MouseReceiver(window.Handle, window.Pid, point) <> window.Handle Then Return Nothing
            If Not pointer.Pointer(PreviewInput.MouseMove, IntPtr.Zero, center) Then Return Nothing
            Try
                Await Task.Delay(420)
                If Not Ready(window, pointer, allowed) Then Return Nothing
                Await Task.Run(Function() capture.ReadRegion(New Rectangle(0, 0, 2, 2)))
                Await Task.Delay(100)
                Dim image = Await Task.Run(Function() CharacterNameReader.CaptureRegion(capture, bounds, size))
                If Not Ready(window, pointer, allowed) OrElse image Is Nothing Then Return Nothing
                Return image
            Finally
                If Ready(window, pointer, If(cleanup, allowed)) Then
                    pointer.Pointer(PreviewInput.MouseMove, IntPtr.Zero, New Drawing.Point(panel.X + 140, panel.Y + 18))
                End If
            End Try
        End Using
    End Function
End Module

' The header is drawn in the same white 11-pixel font as the nameplate.
' Ignore the lower grey bonus lines (for example "Poción de Mana +100").
Friend Module LootTooltip
    Private Const PlusSign As String = "0080008003E000800080"
    Private Const ValueStem As String = "valios"

    ' A warning can be embedded in another line, in any solid text color.
    ' Look for the native glyphs directly so punctuation or an unknown glyph
    ' elsewhere in the line cannot hide Valioso, Valiosa or their plurals.
    Friend Function HasValueMarker(frame As GameTextReading, area As Rectangle) As Boolean
        Dim w = frame.ClientSize.Width, pixels = frame.Pixels
        If Not frame.CapturedArea.Contains(area) Then Return True
        For y = area.Top + 3 To area.Bottom - 6
            For x = area.Left To area.Right - 2
                Dim pos = y * w + x, ink = pixels(pos) And &HFFFFFF
                ' Both V and v start with two pixels, then step down two.
                If ink = 0 OrElse (pixels(pos + w) And &HFFFFFF) <> ink OrElse
                    (pixels(pos - w) And &HFFFFFF) = ink OrElse (pixels(pos + 2 * w) And &HFFFFFF) = ink OrElse
                    (pixels(pos + 2 * w + 1) And &HFFFFFF) <> ink Then Continue For
                If MarkerAt(pixels, w, x, y - 3, area, ink) OrElse MarkerAt(pixels, w, x, y - 5, area, ink) Then Return True
            Next
        Next
        Return False
    End Function

    Private Function MarkerAt(pixels As Integer(), w As Integer, x As Integer, top As Integer, area As Rectangle, ink As Integer) As Boolean
        If top < area.Top OrElse top + 11 > area.Bottom Then Return False
        Dim glyphs = CharacterSelectionReader.LetterColumns.Value
        For Each ch In ValueStem
            Dim lower = glyphs(ch), upper = glyphs(Char.ToUpperInvariant(ch))
            Dim start = x
            While x < area.Right AndAlso MarkerColumn(pixels, w, x, top, ink) = 0
                x += 1
                If x - start > 4 Then Return False
            End While
            ' The lowercase l is the first column of L. Try the full L first.
            If MatchesGlyph(pixels, w, x, top, ink, area.Right, upper) Then
                x += upper.Length
            ElseIf MatchesGlyph(pixels, w, x, top, ink, area.Right, lower) Then
                x += lower.Length
            Else
                Return False
            End If
        Next
        Return True
    End Function

    Private Function MarkerColumn(pixels As Integer(), w As Integer, x As Integer, top As Integer, ink As Integer) As Integer
        Dim bits As Integer = 0
        For row = 3 To 10
            If (pixels((top + row) * w + x) And &HFFFFFF) = ink Then bits = bits Or (1 << row)
        Next
        Return bits
    End Function

    Private Function MatchesGlyph(pixels As Integer(), w As Integer, x As Integer, top As Integer, ink As Integer,
                                  right As Integer, glyph As Integer()) As Boolean
        If x + glyph.Length > right Then Return False
        For col = 0 To glyph.Length - 1
            If MarkerColumn(pixels, w, x + col, top, ink) <> glyph(col) Then Return False
        Next
        Return True
    End Function
    Private ReadOnly GoldItem As New Regex("^adquiri[óo06]\s+(.+?)\s*[+＋]\s*([\p{L}\d]{1,2})[.!]?\s*$",
                                             RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)

    Private Function Gold(pixel As Integer) As Integer
        Return Math.Min((pixel >> 16) And 255, (pixel >> 8) And 255) - (pixel And 255)
    End Function

    ' Windows OCR can read +1 as +l, +9 as +g and +10 as +lü. Only replace
    ' the suffix when the gold pixels confirm the full pickup and the same item.
    ' Leave the original text untouched for the user's other trigger rules.
    Friend Function CheckGoldUpgrades(frame As GameTextReading) As String
        Dim text = frame.Text
        If String.IsNullOrEmpty(text) OrElse (Not text.Contains("+"c) AndAlso Not text.Contains("＋"c)) Then Return text
        Dim w = frame.CapturedArea.Width, h = frame.CapturedArea.Height, pixels = frame.Pixels
        If pixels Is Nothing OrElse pixels.Length <> w * h OrElse w < 5 OrElse h < 13 Then Return text
        Dim lines = text.Split(ChrW(10))
        Dim hits = lines.Select(Function(line) GoldItem.Match(line.Trim())).ToArray()
        If Not hits.Any(Function(hit) hit.Success) Then Return text
        Dim peak = 0
        For Each pixel In pixels
            peak = Math.Max(peak, Gold(pixel))
            If peak >= 180 Then Exit For
        Next
        Dim cutoff = Math.Clamp(peak \ 2, 30, 90)
        Dim confirmed As New Dictionary(Of String, Queue(Of String))
        For y = 7 To h - 6
            For x = 2 To w - 3
                Dim i = y * w + x
                If Gold(pixels(i)) <= cutoff OrElse Gold(pixels(i - 2)) <= cutoff OrElse Gold(pixels(i + 2)) <= cutoff OrElse
                    Gold(pixels(i - 2 * w)) <= cutoff OrElse Gold(pixels(i + 2 * w)) <= cutoff OrElse
                    Gold(pixels(i - w - 1)) > cutoff OrElse Gold(pixels(i + w + 1)) > cutoff Then Continue For
                Dim exact = ReadLine(frame, x, y - 7, cutoff)
                Dim hit = GoldItem.Match(exact)
                If Not hit.Success OrElse LootMessages.Level(exact) = 0 Then Continue For
                Dim key = LootMessages.Canonical(hit.Groups(1).Value)
                If Not confirmed.ContainsKey(key) Then confirmed.Add(key, New Queue(Of String)())
                confirmed(key).Enqueue(exact)
                Exit For
            Next
        Next
        For Each pair In confirmed
            Dim indexes = Enumerable.Range(0, hits.Length).Where(Function(i) hits(i).Success AndAlso
                LootMessages.Canonical(hits(i).Groups(1).Value) = pair.Key).ToArray()
            If indexes.Length <> pair.Value.Count Then Continue For
            For Each index In indexes
                lines(index) = pair.Value.Dequeue()
            Next
        Next
        Return String.Join(vbLf, lines)
    End Function

    Friend Function Read(frame As GameTextReading, box As Rectangle) As String
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse frame.ClientSize <> MapNavigator.GameSize OrElse
            frame.CapturedArea <> New Rectangle(Drawing.Point.Empty, frame.ClientSize) OrElse Not frame.CapturedArea.Contains(box) Then Return ""
        Dim cx = box.X + box.Width \ 2, cy = box.Y + box.Height \ 2
        ' Tall equipment cards move up at the bottom edge. Require the next
        ' line's blue socket count before accepting a displaced title.
        If cy > 490 Then
            For top = cy + 4 To cy - 215 Step -1
                If Not SocketRow(frame, cx, top + 15) Then Continue For
                Dim title = ReadLine(frame, cx, top)
                If title.Length > 0 Then Return title
            Next
        End If
        ' The client rounds its two inventory grids one pixel apart.
        For Each offset In {6, 7, 5, 8}
            Dim title = ReadLine(frame, cx, cy + offset)
            If title.Length > 0 Then Return title
        Next
        Return ""
    End Function

    Private Function SocketRow(frame As GameTextReading, cx As Integer, top As Integer) As Boolean
        Dim blue = 0
        If top + 7 >= frame.ClientSize.Height Then Return False
        For x = Math.Max(0, cx - 160) To Math.Min(frame.ClientSize.Width - 1, cx + 164)
            If (frame.Pixels((top + 7) * frame.ClientSize.Width + x) And &HFFFFFF) = &H8ACFD9 Then blue += 1
        Next
        Return blue >= 3
    End Function

    Friend Function ReadLine(frame As GameTextReading, cx As Integer, top As Integer, Optional goldCutoff As Integer = 0,
                             Optional ink As Integer = &HFFFFFF, Optional radius As Integer = 150,
                             Optional ByRef middle As Integer = 0) As String
        Dim width = frame.CapturedArea.Width
        If top < 0 OrElse top + 13 > frame.CapturedArea.Height Then Return ""
        Dim last = Math.Min(width - 1, cx + 244), first = Math.Max(0, cx - 260)
        Dim caption As New Text.StringBuilder(), glyph As New Text.StringBuilder()
        Dim gap = 0, start = first, best = "", nearest = radius
        For x = first To last + 10
            Dim column = 0
            If x <= last Then
                For y = 0 To 12
                    Dim pixel = frame.Pixels((top + y) * width + x)
                    If If(goldCutoff > 0, Gold(pixel) > goldCutoff, (pixel And &HFFFFFF) = ink) Then column = column Or (1 << y)
                Next
            End If
            If column <> 0 Then
                If caption.Length = 0 AndAlso glyph.Length = 0 Then
                    start = x
                ElseIf gap >= 4 Then
                    caption.Append(" "c)
                End If
                gap = 0
                glyph.Append(column.ToString("X4"))
            Else
                If glyph.Length > 0 Then
                    Dim key = glyph.ToString(), letter As String = Nothing
                    If key = PlusSign Then
                        caption.Append("+"c)
                    ElseIf key = "07F80420" Then
                        caption.Append("t"c)
                    ElseIf key = "0FE8" Then
                        caption.Append("j"c)
                    ElseIf key = "060001E00018" Then
                        caption.Append("/"c)
                    ElseIf key = "1FF81008" Then
                        caption.Append("["c)
                    ElseIf key = "10081FF8" Then
                        caption.Append("]"c)
                    ElseIf key = "00100008058800480030" Then
                        caption.Append("?"c)
                    ElseIf CharacterNameReader.Glyphs.Value.TryGetValue(key, letter) Then
                        caption.Append(If(letter.Length > 1 AndAlso caption.Length > 0 AndAlso caption(caption.Length - 1) <> " "c, "l"c, letter(0)))
                    Else
                        caption.Append(ChrW(&HFFFD))
                    End If
                    glyph.Clear()
                End If
                gap += 1
                If gap <> 9 OrElse caption.Length = 0 Then Continue For
                Dim value = caption.ToString()
                Dim center = (start + x - gap) \ 2
                Dim distance = Math.Abs(center - cx)
                If distance < nearest AndAlso value.Length >= 2 AndAlso (ink = &H8ACFD9 OrElse value.Any(AddressOf Char.IsLetter)) AndAlso
                    Not value.Contains(ChrW(&HFFFD)) Then
                    nearest = distance
                    middle = center
                    best = value
                End If
                caption.Clear()
            End If
        Next
        Return best
    End Function
End Module

' Keep inspected slots across temporary obscuring, pause and watchlist edits.
' A newly occupied slot takes priority over the original bag contents.
Friend NotInheritable Class LootBagScan
    Private Class Inspection
        Friend Slot As LootSlot
        Friend Title As String
        Friend Reported As Boolean
        ' New arrivals rank above uninspected cells (zero). Retried cells
        ' use the negative attempt time, oldest first, to rotate through a full bag.
        Friend Priority As Long
        Friend Retry As Long
        Friend Failures As Integer
        Friend DropChecked As Boolean
    End Class
    Private _slots As New Dictionary(Of Integer, Inspection)
    Private _visible As Integer
    Private _readAt As Long

    Friend Sub Hide()
        _visible = 0
    End Sub

    Friend Sub RecheckSecondBag()
        For Each item In _slots.Values
            If item.Slot.Index < 24 Then Continue For
            item.DropChecked = False
            item.Retry = 0
            item.Failures = 0
        Next
    End Sub

    Friend Sub Refresh(sample As LootBagReading, now As Long, tracker As LootTracker)
        If sample Is Nothing Then
            Hide()
            Return
        End If
        Dim visible = sample.Bags * 24
        Dim nextSlots As New Dictionary(Of Integer, Inspection)
        ' Keep the second bag's cache while it is collapsed.
        For Each pair In _slots.Where(Function(p) p.Key >= visible)
            nextSlots(pair.Key) = pair.Value
        Next
        Dim changed As New List(Of LootSlot)
        For Each cell In sample.Slots
            Dim old = _slots.GetValueOrDefault(cell.Index)
            If old Is Nothing OrElse Not old.Slot.Icon.Matches(cell.Cell) Then
                changed.Add(cell)
            Else
                old.Slot = cell
                nextSlots.Add(cell.Index, old)
            End If
        Next
        ' Preserve the result if an existing item was simply moved within a bag.
        Dim removed = _slots.Values.Where(Function(s) Not nextSlots.ContainsKey(s.Slot.Index)).ToList()
        For Each cell In changed
            Dim moved = removed.FirstOrDefault(Function(s) s.Slot.Icon.Matches(cell.Cell))
            If moved IsNot Nothing Then
                removed.Remove(moved)
                moved.Slot = cell
                moved.DropChecked = False
                moved.Retry = 0
                moved.Failures = 0
                nextSlots.Add(cell.Index, moved)
            Else
                nextSlots.Add(cell.Index, New Inspection With {.Slot = cell, .Priority = If(cell.Index < _visible, now, 0L)})
            End If
        Next
        _slots = nextSlots
        _visible = visible
        _readAt = now
        For Each state In _slots.Values
            If state.Slot.Index >= _visible Then Continue For
            Dim key = state.Slot.MatchedName
            If key IsNot Nothing AndAlso sample.Counts.ContainsKey(key) Then
                ' The artwork alone cannot distinguish a plain item from a +2 or +9.
                If state.Title Is Nothing Then
                    sample.AwaitingTitle.Add(key)
                ElseIf LootMessages.Level(state.Title) > 0 Then
                    sample.Counts(key) -= 1
                End If
            End If
            Report(state, tracker, now)
        Next
    End Sub

    Private Shared Sub Report(state As Inspection, tracker As LootTracker, now As Long)
        If state.Reported OrElse state.Title Is Nothing Then Return
        If tracker.ObserveTitle(state.Title, now) Then state.Reported = True
    End Sub

    Friend Function NextSlot(now As Long, Optional checkSecond As Boolean = False, Optional secondOnly As Boolean = False) As LootSlot
        If _visible = 0 OrElse now - _readAt > 11000 Then Return Nothing
        Dim pending = _slots.Values.Where(Function(s) s.Slot.Index < _visible AndAlso (Not secondOnly OrElse s.Slot.Index >= 24) AndAlso
            Not (checkSecond AndAlso s.Slot.Potion AndAlso s.Slot.MatchedName Is Nothing) AndAlso
            (s.Title Is Nothing OrElse (checkSecond AndAlso s.Slot.Index >= 24 AndAlso Not s.DropChecked)) AndAlso now >= s.Retry)
        Return pending.OrderByDescending(Function(s) s.Priority).ThenBy(Function(s) s.Failures).
            ThenByDescending(Function(s) checkSecond AndAlso s.Slot.Index >= 24).
            ThenByDescending(Function(s) s.Slot.MatchedName IsNot Nothing).FirstOrDefault()?.Slot
    End Function

    Friend Function Complete(slot As LootSlot, title As String, now As Long, tracker As LootTracker,
                             Optional checkedDrop As Boolean = False, Optional incompleteCard As Boolean = False) As Boolean
        Dim state = _slots.GetValueOrDefault(slot.Index)
        If state Is Nothing OrElse slot.Index >= _visible OrElse state.Slot.Box <> slot.Box OrElse
            Not slot.Icon.Matches(state.Slot.Cell) Then Return False
        Dim readable = Not String.IsNullOrWhiteSpace(title)
        If readable Then
            If state.Title IsNot Nothing AndAlso state.Title <> title Then state.Reported = False
            state.Title = title
            Report(state, tracker, now)
        End If
        ' A generic title is useful for the pickup ledger, but cannot finish
        ' an equipment inspection. Retry behind fresh cells, even if the
        ' same artwork stays in a full bag for the rest of the session.
        If Not readable OrElse incompleteCard Then
            state.DropChecked = False
            state.Priority = -now
            state.Failures += 1
            Dim backoff = If(checkedDrop OrElse incompleteCard, 30000L, 120000L)
            state.Retry = now + If(state.Failures <= 2, 6000L, backoff)
            Return False
        End If
        state.Failures = 0
        state.Retry = 0
        state.DropChecked = checkedDrop
        Return True
    End Function

    Friend Sub FinishDrop(slot As LootSlot, result As BagDropResult, now As Long)
        Dim state = _slots.GetValueOrDefault(slot.Index)
        If state Is Nothing OrElse state.Slot.Box <> slot.Box OrElse Not slot.Icon.Matches(state.Slot.Cell) Then Return
        If result = BagDropResult.Removed Then
            _slots.Remove(slot.Index)
        ElseIf result = BagDropResult.Deferred OrElse result = BagDropResult.CheckGame Then
            state.DropChecked = False
            state.Priority = -now
            state.Retry = now + 6000
        End If
    End Sub
End Class
