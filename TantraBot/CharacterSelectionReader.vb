Imports System.Text.RegularExpressions

' Read only the game client's rendered menus. Every returned point is in client pixels.
Friend Module CharacterSelectionReader
    Private ReadOnly LetterColumns As New Lazy(Of Dictionary(Of Char, Integer()))(AddressOf BuildLetterColumns)
    Friend Class Reading
        Public ServerRow As Drawing.Point?
        Public ServerSelected As Boolean
        Public ServerAccept As Drawing.Point?
        Public PickerVisible As Boolean
        Public CharacterButton As Drawing.Point?
        Public AcceptButton As Drawing.Point?
        Public BackToPicker As Drawing.Point?
    End Class

    Friend Function Inspect(frame As GameTextReading, expectedName As String) As Reading
        Dim result As New Reading()
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse
            frame.CapturedArea <> New Rectangle(Drawing.Point.Empty, frame.ClientSize) Then Return result
        Dim size = frame.ClientSize
        Dim cx = size.Width \ 2, cy = size.Height \ 2
        ' "Elegir personaje" remains visible when a character's details open.
        Dim footer As New Rectangle(size.Width - 230, size.Height - 101, 154, 26)
        If FindName(frame, "Elegir", footer).HasValue AndAlso FindName(frame, "personaje", footer).HasValue Then
            result.PickerVisible = True
            If String.IsNullOrWhiteSpace(expectedName) Then Return result
            Dim label = FindName(frame, "Nombre", New Rectangle(0, 0, cx, cy))
            If label.HasValue Then
                Dim p = label.Value
                Dim nameArea As New Rectangle(p.X - 86, p.Y + 15, 179, 20)
                Dim name = FindName(frame, expectedName, nameArea)
                ' V2 adds a fourth button between Aceptar and Borrar. Read the labels,
                ' keeping the destructive button strictly separate from either target.
                Dim actions As New Rectangle(p.X - 148, p.Y + 329, 296, 35)
                Dim accept = FindName(frame, "Aceptar", actions)
                Dim remove = FindName(frame, "Borrar", actions)
                Dim cancel = FindName(frame, "Cancelar", actions)
                If Not accept.HasValue OrElse Not remove.HasValue OrElse Not cancel.HasValue Then Return result
                If accept.Value.X >= p.X - 50 OrElse cancel.Value.X <= p.X + 50 OrElse
                    remove.Value.X - accept.Value.X < 50 OrElse cancel.Value.X - remove.Value.X < 50 Then Return result
                If name.HasValue Then
                    result.AcceptButton = accept
                Else
                    ' OCR proposes the other name. Verify it against the entire rendered label
                    ' before leaving the panel; uncertain names leave every button untouched.
                    Dim candidate = Regex.Match(ReadText(frame, nameArea), "^([\p{L}\p{N}_-]{1,32})(?:\s*\[\d+\])?$")
                    If candidate.Success AndAlso Not String.Equals(candidate.Groups(1).Value, expectedName, StringComparison.OrdinalIgnoreCase) AndAlso
                        FindName(frame, candidate.Groups(1).Value, nameArea).HasValue Then result.BackToPicker = cancel
                End If
                Return result
            End If
            ' In V2 the outer nameplates straddle the former 20% and 80% search limits.
            Dim margin = size.Width \ 12
            Dim area As New Rectangle(margin, size.Height \ 4, size.Width - 2 * margin, size.Height * 5 \ 12)
            Dim matchingName = FindName(frame, expectedName, area)
            If matchingName.HasValue Then
                ' Aim inside the torso. The new outer platforms put the label well above the model.
                Dim point = matchingName.Value
                result.CharacterButton = New Drawing.Point(point.X, point.Y + Math.Clamp(cy - point.Y, 30, 90))
            End If
            Return result
        End If
        Dim heading As New Rectangle(cx - 76, cy - 189, 152, 30)
        If FindName(frame, "Seleccionar", heading).HasValue AndAlso FindName(frame, "Servidor", heading).HasValue Then
            ' A V2 region menu must never fall back to the old "only online server" rule.
            Dim regional As New Reading()
            Dim hasRegions As Boolean
            For row = 0 To 4
                Dim y = cy - 115 + 44 * row
                Dim online As New Rectangle(cx + 56, y - 11, 60, 24)
                Dim region As New Rectangle(cx - 118, y - 11, 164, 24)
                Dim latin = ServerLabel(frame, "Latinoamerica", region)
                Dim available = ServerLabel(frame, "Online", online)
                If latin OrElse available OrElse ServerLabel(frame, "Global", region) Then
                    hasRegions = True
                    If latin Then
                        If Not available OrElse regional.ServerRow.HasValue Then Return New Reading()
                        regional.ServerRow = New Drawing.Point(cx - 36, y)
                        regional.ServerSelected = IsHighlighted(frame, y)
                    End If
                    Continue For
                End If
                If Not FindName(frame, "En", online).HasValue OrElse Not FindName(frame, "línea", online).HasValue Then Continue For
                If result.ServerRow.HasValue Then Return New Reading()
                Dim name = ReadText(frame, New Rectangle(cx - 110, y - 9, 145, 19), gold:=True)
                If String.IsNullOrWhiteSpace(name) Then Return New Reading()
                result.ServerRow = New Drawing.Point(cx - 36, y)
                result.ServerSelected = IsHighlighted(frame, y)
            Next
            If hasRegions Then result = regional
            If result.ServerSelected Then result.ServerAccept = FindName(frame, "Aceptar", New Rectangle(cx - 90, cy + 153, 66, 31))
            Return result
        End If
        Return result
    End Function

    Private Function ServerLabel(frame As GameTextReading, text As String, area As Rectangle) As Boolean
        Return FindName(frame, text, area, &HFFFF00).HasValue OrElse FindName(frame, text, area).HasValue
    End Function

    Private Function IsHighlighted(frame As GameTextReading, y As Integer) As Boolean
        ' The V2 label can already be yellow before selection. Check the button face separately.
        Dim width = frame.ClientSize.Width
        Return Enumerable.Range(0, 16).Count(Function(offset)
            Dim pixel = frame.Pixels(y * width + width \ 2 - 110 + offset)
            Return ((pixel >> 16) And 255) >= 175 AndAlso ((pixel >> 8) And 255) >= 120
        End Function) >= 12
    End Function

    Private Function BuildLetterColumns() As Dictionary(Of Char, Integer())
        Dim table As New Dictionary(Of Char, Integer())
        For Each glyph In CharacterNameReader.Glyphs.Value
            Dim columns = Enumerable.Range(0, glyph.Key.Length \ 4).
                Select(Function(i) Convert.ToInt32(glyph.Key.Substring(i * 4, 4), 16)).ToArray()
            For Each ch In glyph.Value
                table(ch) = columns
            Next
        Next
        Return table
    End Function

    ' Find an entire label at the native font baseline, with whitespace beyond both ends.
    ' Adjacent characters (including I/l) can share glyphs; two matching labels are ambiguous.
    Friend Function FindName(frame As GameTextReading, expected As String, area As Rectangle, Optional ink As Integer = &HFFFFFF) As Drawing.Point?
        If String.IsNullOrWhiteSpace(expected) OrElse Not frame.CapturedArea.Contains(area) OrElse area.Height < 13 Then Return Nothing
        Dim letters As New List(Of Integer())
        For Each ch In expected
            Dim glyph As Integer() = Nothing
            If Not LetterColumns.Value.TryGetValue(ch, glyph) Then Return Nothing
            letters.Add(glyph)
        Next
        Dim match As Drawing.Point? = Nothing
        Dim columns(area.Width - 1) As Integer
        For y = area.Top To area.Bottom - 13
            For x = 0 To columns.Length - 1
                Dim column As Integer
                If y = area.Top Then
                    column = 0
                    For row = 0 To 12
                        If (frame.Pixels((y + row) * frame.ClientSize.Width + area.X + x) And &HFFFFFF) = ink Then column = column Or (1 << row)
                    Next
                Else
                    column = columns(x) >> 1
                    If (frame.Pixels((y + 12) * frame.ClientSize.Width + area.X + x) And &HFFFFFF) = ink Then column = column Or (1 << 12)
                End If
                columns(x) = column
            Next
            For x = 3 To columns.Length - 4
                Dim clippedFirst = (expected(0) = "j"c OrElse expected(0) = "t"c) AndAlso columns(x) = letters(0)(1)
                If (columns(x) <> letters(0)(0) AndAlso Not clippedFirst) OrElse Not IsBoundary(columns, x - 1, -1) Then Continue For
                Dim pos = x, complete = True
                For i = 0 To letters.Count - 1
                    If i > 0 Then
                        Dim beforeGap = pos
                        While pos < columns.Length AndAlso columns(pos) = 0 AndAlso pos - beforeGap <= 3
                            pos += 1
                        End While
                        If pos - beforeGap > 3 Then
                            complete = False
                            Exit For
                        End If
                    End If
                    ' This renderer clips the left overhang of lowercase t and j in button captions.
                    Dim first = If((expected(i) = "j"c OrElse expected(i) = "t"c) AndAlso pos < columns.Length AndAlso
                                   columns(pos) = letters(i)(1), 1, 0)
                    For j = first To letters(i).Length - 1
                        Dim wanted = letters(i)(j)
                        If pos >= columns.Length OrElse columns(pos) <> wanted Then
                            complete = False
                            Exit For
                        End If
                        pos += 1
                    Next
                    If Not complete Then Exit For
                Next
                If Not complete OrElse Not IsBoundary(columns, pos, 1) Then Continue For
                If match.HasValue Then Return Nothing
                match = New Drawing.Point(area.X + (x + pos - 1) \ 2, y + 7)
            Next
        Next
        Return match
    End Function

    Private Function IsBoundary(columns As Integer(), at As Integer, direction As Integer) As Boolean
        For gap = 0 To 2
            If at < 0 OrElse at >= columns.Length Then Return False
            If columns(at) <> 0 Then
                If gap = 0 Then Return False
                ' Two avatars can have nearly touching captions at different heights. Only
                ' accept that short gap if the neighboring glyph has a different baseline.
                Dim neighbor As New List(Of Integer)
                While at >= 0 AndAlso at < columns.Length AndAlso columns(at) <> 0 AndAlso neighbor.Count < 15
                    neighbor.Add(columns(at))
                    at += direction
                End While
                If direction < 0 Then neighbor.Reverse()
                If LetterColumns.Value.Values.Any(Function(cols) cols.SequenceEqual(neighbor)) Then Return False
                For offset = 1 To 4
                    Dim shift = offset
                    If LetterColumns.Value.Values.Any(Function(cols) cols.Length = neighbor.Count AndAlso
                        (cols.Select(Function(v) (v << shift) And &H1FFF).SequenceEqual(neighbor) OrElse
                         cols.Select(Function(v) v >> shift).SequenceEqual(neighbor))) Then Return True
                Next
                Return False
            End If
            at += direction
        Next
        Return True
    End Function

    Private Function ReadText(frame As GameTextReading, area As Rectangle, Optional gold As Boolean = False) As String
        If Not frame.CapturedArea.Contains(area) Then Return ""
        Dim pixels(area.Width * area.Height - 1) As Integer
        For y = 0 To area.Height - 1
            Array.Copy(frame.Pixels, (area.Y + y) * frame.ClientSize.Width + area.X, pixels, y * area.Width, area.Width)
        Next
        Dim crop As New GameTextReading With {.CapturedArea = area, .Pixels = pixels}
        BackgroundPixelCapture.Recognize(crop, New TextRegion With {.GoldText = gold})
        Return If(crop.Text, "").Trim()
    End Function

End Module
