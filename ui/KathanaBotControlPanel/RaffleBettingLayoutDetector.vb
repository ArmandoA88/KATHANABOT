Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Globalization
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Text.RegularExpressions

' OCR coordinates passed to Detect are relative to the search crop. Every returned
' rectangle is relative to the full client frame. No fixed preset is used here.
Public NotInheritable Class RaffleBettingDetectedLayout
    Public Property PanelRegion As Rectangle
    Public Property GridRegion As Rectangle
    Public Property CostRegion As Rectangle
    Public Property SubmitRegion As Rectangle
    Public Property Buttons As New Dictionary(Of Integer, Rectangle)()
    Public Property EntryText As String = ""
    Public Property SubmitText As String = ""
    Public Property Rows As Integer
    Public Property Columns As Integer
    Public ReadOnly Property NumberCount As Integer
        Get
            Return Buttons.Count
        End Get
    End Property
    Public Property Identity As String = ""
End Class

Public NotInheritable Class RaffleBettingLayoutDetector
    Private Shared ReadOnly HeaderPattern As New Regex("^\s*pick\s+a\s+number\s+1\s*[-\u2013\u2014]\s*(?<count>[0-9]{1,3})(?=\s|[.,:]|$)", RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
    Private Shared ReadOnly NumberPattern As New Regex("^\s*#?\s*(?<number>[1-9][0-9]{0,2})\s*$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
    Private Shared ReadOnly EntryPattern As New Regex("\bentry\s*:", RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))

    Private Sub New()
    End Sub

    Public Shared Function Detect(frame As Bitmap, search As Rectangle, lines As IEnumerable(Of OcrReader.OcrTextRegion), submitWords As String) As RaffleBettingDetectedLayout
        Dim reason As String = ""
        Return Detect(frame, search, lines, submitWords, reason)
    End Function

    Public Shared Function Detect(frame As Bitmap, search As Rectangle, lines As IEnumerable(Of OcrReader.OcrTextRegion), submitWords As String, ByRef reason As String, Optional cellReader As Func(Of Bitmap, String) = Nothing) As RaffleBettingDetectedLayout
        reason = ""
        If frame Is Nothing OrElse search.Width < 40 OrElse search.Height < 40 OrElse Not AreaInside(New Rectangle(0, 0, frame.Width, frame.Height), search) Then Return Reject(reason, "The complete panel search area must be inside the current game frame.")
        If lines Is Nothing Then Return Reject(reason, "No panel text was read.")
        Dim localBounds As New Rectangle(0, 0, search.Width, search.Height)
        Dim textLines = lines.Where(Function(item) item IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(item.Text) AndAlso AreaInside(localBounds, item.Bounds)).ToList()
        Dim headers = textLines.Where(Function(item) HeaderPattern.IsMatch(item.Text)).ToList()
        If headers.Count <> 1 Then Return Reject(reason, "Read exactly one 'Pick a number 1-N' heading before detecting its buttons.")
        Dim count As Integer
        If Not Integer.TryParse(HeaderPattern.Match(headers(0).Text).Groups("count").Value, NumberStyles.None, CultureInfo.InvariantCulture, count) OrElse count < 2 OrElse count > 100 Then Return Reject(reason, "The number range must be between 1-2 and 1-100.")
        Dim allowed = AllowedSubmitWords(submitWords)
        If allowed.Count = 0 Then Return Reject(reason, "Configure the exact Enter, Enter raffle, or Place bet button text.")

        Dim candidates As List(Of Rectangle)
        Using cropped = frame.Clone(search, PixelFormat.Format24bppRgb)
            candidates = RemoveContainerFrames(FindGoldButtons(cropped))
        End Using
        If candidates.Count < count + 1 Then Return Reject(reason, "The gold number buttons and submit button are not all clearly visible.")
        Dim footerFrames = candidates.Where(Function(candidate) textLines.Any(Function(line) allowed.Contains(Normalize(line.Text)) AndAlso ContainsLabel(candidate, line.Bounds))).ToList()
        Dim eventGroups As New List(Of KeyValuePair(Of List(Of Rectangle), Rectangle))()
        For Each group In FindAlignedGroups(candidates.Where(Function(candidate) Not footerFrames.Contains(candidate)).ToList())
            If group.Count <> count Then Continue For
            Dim area = group.Aggregate(Function(a, b) Rectangle.Union(a, b))
            Dim cellHeight = group.Select(Function(cell) cell.Height).OrderBy(Function(value) value).ElementAt(group.Count \ 2)
            If headers(0).Bounds.Bottom > area.Top OrElse area.Top - headers(0).Bounds.Bottom > Math.Max(80, cellHeight * 4) OrElse
                Rectangle.Intersect(New Rectangle(area.Left, 0, area.Width, search.Height), headers(0).Bounds).Width <= 0 Then Continue For
            For Each footer In footerFrames
                If Not IsNearbyFooter(area, group, footer) Then Continue For
                eventGroups.Add(New KeyValuePair(Of List(Of Rectangle), Rectangle)(group, footer))
            Next
        Next
        If eventGroups.Count <> 1 Then Return Reject(reason, "Read one coherent numbered grid with a nearby centered submit button; unrelated or competing controls are skipped.")
        Dim numberFrames = eventGroups(0).Key
        Dim expectedFooter = eventGroups(0).Value
        Dim numeric = ReadNumberLabels(textLines)
        Dim selected As New Dictionary(Of Integer, Rectangle)()
        For Each label In numeric
            Dim matches = numberFrames.Where(Function(candidate) ContainsLabel(candidate, label.Value)).ToList()
            If matches.Count = 0 Then Continue For
            If label.Key < 1 OrElse label.Key > count Then Return Reject(reason, "A visible number button falls outside the heading's stated range.")
            If matches.Count <> 1 Then Return Reject(reason, "A number label overlaps more than one possible button.")
            If selected.ContainsKey(label.Key) Then Return Reject(reason, "A number label was read more than once; waiting for a clear frame.")
            selected.Add(label.Key, matches(0))
        Next
        If cellReader IsNot Nothing AndAlso selected.Count < count AndAlso selected.Count >= Math.Max(2, CInt(Math.Ceiling(count / 2.0R))) AndAlso count - selected.Count <= 6 Then
            Dim widths = selected.Values.Select(Function(area) area.Width).OrderBy(Function(value) value).ToArray()
            Dim heights = selected.Values.Select(Function(area) area.Height).OrderBy(Function(value) value).ToArray()
            Dim width = widths(widths.Length \ 2), height = heights(heights.Length \ 2)
            Dim submitLabels = textLines.Where(Function(line) allowed.Contains(Normalize(line.Text))).ToList()
            Dim unlabelled = numberFrames.Where(
                Function(candidate)
                    Return Not selected.Values.Contains(candidate) AndAlso candidate.Top >= headers(0).Bounds.Bottom AndAlso
                        candidate.Width >= width * 0.78R AndAlso candidate.Width <= width * 1.22R AndAlso
                        candidate.Height >= height * 0.78R AndAlso candidate.Height <= height * 1.22R AndAlso
                        Not submitLabels.Any(Function(label) ContainsLabel(candidate, label.Bounds))
                End Function).OrderBy(Function(area) area.Top).ThenBy(Function(area) area.Left).ToList()
            ' The visible frame count must itself account for every missing cell.
            ' No previous-frame label, neighboring number, or arithmetic fills gaps.
            If unlabelled.Count = count - selected.Count AndAlso unlabelled.Count <= 6 Then
                For Each candidate In unlabelled
                    Dim retryText As String
                    Try
                        Using cell = frame.Clone(TranslateRectangle(candidate, search.Location), PixelFormat.Format24bppRgb)
                            retryText = cellReader(cell)
                        End Using
                    Catch ex As OperationCanceledException
                        Throw
                    Catch ex As Exception
                        Return Reject(reason, "Isolated number reading did not finish; waiting for a clear frame.")
                    End Try
                    Dim match = NumberPattern.Match(If(retryText, ""))
                    Dim number As Integer
                    If Not match.Success OrElse Not Integer.TryParse(match.Groups("number").Value, NumberStyles.None, CultureInfo.InvariantCulture, number) OrElse number < 1 OrElse number > count Then Return Reject(reason, "An isolated number button is still unreadable or ambiguous.")
                    If selected.ContainsKey(number) Then Return Reject(reason, "An isolated number reading duplicates another button; waiting for a clear frame.")
                    selected.Add(number, candidate)
                Next
            End If
        End If
        If selected.Count <> count OrElse Enumerable.Range(1, count).Any(Function(number) Not selected.ContainsKey(number)) Then Return Reject(reason, "Every number from 1 through " & count.ToString(CultureInfo.InvariantCulture) & " must be read inside its own visible button.")
        If selected.Values.Distinct().Count() <> count Then Return Reject(reason, "Two number labels point to the same button.")
        If Not ValidateNumberOrder(selected) Then Return Reject(reason, "Number buttons must form aligned rows in ascending reading order, with consistent sizes and visible gaps.")
        Dim grid = selected.Values.Aggregate(Function(a, b) Rectangle.Union(a, b))
        If candidates.Any(Function(candidate) Not selected.Values.Contains(candidate) AndAlso candidate.Top >= grid.Top AndAlso candidate.Bottom <= grid.Bottom AndAlso Rectangle.Intersect(candidate, grid).Width > 0) Then Return Reject(reason, "An additional unrecognized gold control is inside the numbered grid.")
        If headers(0).Bounds.Bottom > grid.Top Then Return Reject(reason, "The range heading must be above the numbered buttons.")
        If textLines.Any(Function(line) (Normalize(line.Text) = "back" OrElse Normalize(line.Text) = "cancel") AndAlso
            candidates.Any(Function(candidate) ContainsLabel(candidate, line.Bounds) AndAlso IsBelowGrid(grid, numberFrames, candidate))) Then Return Reject(reason, "A Back or Cancel control competes with the event footer; no navigation button is clicked.")
        Dim submitCandidates As New List(Of Rectangle)()
        Dim submitText As String = ""
        For Each line In textLines
            If line.Bounds.Top < grid.Bottom OrElse Not allowed.Contains(Normalize(line.Text)) Then Continue For
            For Each candidate In candidates
                If candidate <> expectedFooter OrElse Not IsNearbyFooter(grid, numberFrames, candidate) OrElse Not ContainsLabel(candidate, line.Bounds) Then Continue For
                If Not submitCandidates.Contains(candidate) Then submitCandidates.Add(candidate)
                submitText = line.Text
            Next
        Next
        If submitCandidates.Count <> 1 Then Return Reject(reason, "Read one matching submit button below the number grid; ambiguous buttons are skipped.")
        Dim costLines = textLines.Where(Function(line) line.Bounds.Top >= headers(0).Bounds.Top - 3 AndAlso line.Bounds.Bottom <= grid.Top AndAlso
            Rectangle.Intersect(New Rectangle(grid.Left, 0, grid.Width, search.Height), line.Bounds).Width > 0 AndAlso EntryPattern.IsMatch(line.Text)).ToList()
        If costLines.Count <> 1 Then Return Reject(reason, "Read a single Entry: line above the grid; prize and countdown values are not entry prices.")
        Dim cost = costLines(0).Bounds
        cost.Inflate(3, 3)
        cost.Intersect(localBounds)
        Dim panel = Rectangle.Union(Rectangle.Union(headers(0).Bounds, cost), Rectangle.Union(grid, submitCandidates(0)))
        panel.Inflate(8, 8)
        panel.Intersect(localBounds)
        Dim result As New RaffleBettingDetectedLayout With {.PanelRegion = TranslateRectangle(panel, search.Location), .GridRegion = TranslateRectangle(grid, search.Location), .CostRegion = TranslateRectangle(cost, search.Location), .SubmitRegion = TranslateRectangle(submitCandidates(0), search.Location), .EntryText = costLines(0).Text, .SubmitText = submitText}
        For Each pair In selected
            result.Buttons.Add(pair.Key, TranslateRectangle(pair.Value, search.Location))
        Next
        Dim firstTop = selected(1).Top
        result.Columns = selected.Values.Where(Function(area) Math.Abs(area.Top - firstTop) <= Math.Max(3, selected(1).Height * 0.22R)).Count()
        result.Rows = CInt(Math.Ceiling(count / CDbl(result.Columns)))
        ' OCR glyph bounds can jitter by a pixel between identical frames. Only
        ' real control geometry defines identity; callers revalidate entry text.
        Dim identity As New StringBuilder("detected-v1|")
        identity.Append(count.ToString(CultureInfo.InvariantCulture)).Append("|"c)
        AppendRectangle(identity, result.SubmitRegion)
        For number = 1 To count
            identity.Append(number.ToString(CultureInfo.InvariantCulture)).Append(":"c)
            AppendRectangle(identity, result.Buttons(number))
        Next
        result.Identity = identity.ToString()
        Return result
    End Function

    ' Partial OCR or an unreadable number must never make an already-entered
    ' event look absent and permit another entry in that same event.
    Public Shared Function HasEventEvidence(frame As Bitmap, search As Rectangle, lines As IEnumerable(Of OcrReader.OcrTextRegion), submitWords As String) As Boolean
        If lines IsNot Nothing Then
            Dim content = String.Join(" ", lines.Where(Function(line) line IsNot Nothing).Select(Function(line) If(line.Text, "")))
            If Regex.IsMatch(content, "\b(?:pick|choose)\s+a\s+number\b", RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant) OrElse EntryPattern.IsMatch(content) Then Return True
            Dim normalized = " " & Normalize(content) & " "
            For Each term In If(submitWords, "").Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries)
                Dim word = Normalize(term)
                If word.Length > 0 AndAlso normalized.Contains(" " & word & " ", StringComparison.Ordinal) Then Return True
            Next
        End If
        If frame Is Nothing OrElse search.Width < 40 OrElse search.Height < 40 OrElse Not AreaInside(New Rectangle(0, 0, frame.Width, frame.Height), search) Then Return False
        Using cropped = frame.Clone(search, PixelFormat.Format24bppRgb)
            Return FindAlignedGroups(RemoveContainerFrames(FindGoldButtons(cropped))).Any(Function(group) group.Count >= 4)
        End Using
    End Function

    Private Shared Function RemoveContainerFrames(candidates As List(Of Rectangle)) As List(Of Rectangle)
        ' The outer event border is small relative to a full-game search. Its size
        ' alone cannot distinguish it from a button; nested child frames can.
        Return candidates.Where(Function(outer) candidates.Where(Function(inner) inner <> outer AndAlso AreaInside(outer, inner)).Count() < 2).ToList()
    End Function

    Private Shared Function FindAlignedGroups(candidates As List(Of Rectangle)) As List(Of List(Of Rectangle))
        Dim groups As New List(Of List(Of Rectangle))()
        Dim remaining As New HashSet(Of Rectangle)(candidates)
        While remaining.Count > 0
            Dim first = remaining.First()
            remaining.Remove(first)
            Dim group As New List(Of Rectangle) From {first}
            Dim nextIndex = 0
            While nextIndex < group.Count
                Dim current = group(nextIndex)
                nextIndex += 1
                For Each candidate In remaining.Where(Function(area) AdjacentCells(current, area)).ToArray()
                    remaining.Remove(candidate)
                    group.Add(candidate)
                Next
            End While
            groups.Add(group)
        End While
        Return groups
    End Function

    Private Shared Function AdjacentCells(first As Rectangle, second As Rectangle) As Boolean
        Dim width = Math.Min(first.Width, second.Width), height = Math.Min(first.Height, second.Height)
        If width < 1 OrElse height < 1 OrElse Math.Max(first.Width, second.Width) > width * 1.22R OrElse Math.Max(first.Height, second.Height) > height * 1.22R Then Return False
        If Math.Abs(first.Top - second.Top) <= Math.Max(3, height * 0.22R) Then
            Dim gap = If(first.Left < second.Left, second.Left - first.Right, first.Left - second.Right)
            If gap >= 1 AndAlso gap <= width * 0.8R Then Return True
        End If
        If Math.Abs(first.Left - second.Left) <= Math.Max(4, width * 0.15R) Then
            Dim gap = If(first.Top < second.Top, second.Top - first.Bottom, first.Top - second.Bottom)
            If gap >= 1 AndAlso gap <= height * 1.2R Then Return True
        End If
        Return False
    End Function

    Private Shared Function IsBelowGrid(grid As Rectangle, cells As List(Of Rectangle), candidate As Rectangle) As Boolean
        Dim height = cells.Select(Function(cell) cell.Height).OrderBy(Function(value) value).ElementAt(cells.Count \ 2)
        Return candidate.Top >= grid.Bottom AndAlso candidate.Top - grid.Bottom <= Math.Max(24, height * 2) AndAlso
            candidate.Right > grid.Left AndAlso candidate.Left < grid.Right
    End Function

    Private Shared Function IsNearbyFooter(grid As Rectangle, cells As List(Of Rectangle), candidate As Rectangle) As Boolean
        If Not IsBelowGrid(grid, cells, candidate) Then Return False
        Dim width = cells.Select(Function(cell) cell.Width).OrderBy(Function(value) value).ElementAt(cells.Count \ 2)
        Dim center = candidate.Left + candidate.Width / 2.0R
        Return center >= grid.Left AndAlso center <= grid.Right AndAlso Math.Abs(center - (grid.Left + grid.Width / 2.0R)) <= Math.Max(width * 0.75R, grid.Width * 0.2R)
    End Function

    Private Shared Function Reject(ByRef reason As String, explanation As String) As RaffleBettingDetectedLayout
        reason = explanation
        Return Nothing
    End Function

    Private Shared Sub AppendRectangle(builder As StringBuilder, area As Rectangle)
        builder.Append(area.X.ToString(CultureInfo.InvariantCulture)).Append(","c).Append(area.Y.ToString(CultureInfo.InvariantCulture)).Append(","c).Append(area.Width.ToString(CultureInfo.InvariantCulture)).Append(","c).Append(area.Height.ToString(CultureInfo.InvariantCulture)).Append("|"c)
    End Sub

    Private Shared Function TranslateRectangle(area As Rectangle, location As System.Drawing.Point) As Rectangle
        area.Offset(location)
        Return area
    End Function

    Private Shared Function AreaInside(outer As Rectangle, inner As Rectangle) As Boolean
        Return inner.Width > 0 AndAlso inner.Height > 0 AndAlso inner.X >= outer.X AndAlso inner.Y >= outer.Y AndAlso CLng(inner.X) + inner.Width <= CLng(outer.X) + outer.Width AndAlso CLng(inner.Y) + inner.Height <= CLng(outer.Y) + outer.Height
    End Function

    Private Shared Function Normalize(value As String) As String
        Return Regex.Replace(If(value, "").Trim().ToLowerInvariant(), "[^\p{L}\p{Nd}]+", " ").Trim()
    End Function

    Private Shared Function AllowedSubmitWords(submitWords As String) As List(Of String)
        Dim allowed = If(submitWords, "").Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries).Select(Function(word) Normalize(word)).Where(Function(word) word.Length > 0).Distinct().ToList()
        If allowed.Contains("enter") AndAlso Not allowed.Contains("enter raffle") Then allowed.Add("enter raffle")
        Return allowed
    End Function

    Private Shared Function ReadNumberLabels(lines As IEnumerable(Of OcrReader.OcrTextRegion)) As List(Of KeyValuePair(Of Integer, Rectangle))
        Dim result As New List(Of KeyValuePair(Of Integer, Rectangle))()
        For Each line In lines
            Dim words = If(line.Words IsNot Nothing AndAlso line.Words.Count > 0, line.Words, New List(Of OcrReader.OcrTextRegion) From {line})
            For index = 0 To words.Count - 1
                Dim word = words(index)
                If word Is Nothing OrElse word.Bounds.Width <= 0 OrElse word.Bounds.Height <= 0 Then Continue For
                Dim text = word.Text
                Dim area = word.Bounds
                If If(text, "").Trim() = "#" AndAlso index + 1 < words.Count AndAlso words(index + 1) IsNot Nothing Then
                    Dim nextWord = words(index + 1)
                    If NumberPattern.IsMatch(If(nextWord.Text, "")) AndAlso nextWord.Bounds.Left >= area.Left AndAlso nextWord.Bounds.Left - area.Right <= Math.Max(10, area.Height * 2) AndAlso Math.Abs(nextWord.Bounds.Top - area.Top) <= Math.Max(3, area.Height \ 2) Then
                        text &= nextWord.Text
                        area = Rectangle.Union(area, nextWord.Bounds)
                        index += 1
                    End If
                End If
                Dim match = NumberPattern.Match(If(text, ""))
                Dim number As Integer
                If match.Success AndAlso Integer.TryParse(match.Groups("number").Value, NumberStyles.None, CultureInfo.InvariantCulture, number) Then result.Add(New KeyValuePair(Of Integer, Rectangle)(number, area))
            Next
        Next
        Return result
    End Function

    Private Shared Function ContainsLabel(candidate As Rectangle, label As Rectangle) As Boolean
        If label.Width <= 0 OrElse label.Height <= 0 Then Return False
        Dim inside = candidate
        inside.Inflate(-1, -1)
        Return AreaInside(inside, label) AndAlso candidate.Width >= label.Width * 1.12R AndAlso candidate.Height >= label.Height * 1.12R
    End Function

    Private Shared Function ValidateNumberOrder(buttons As Dictionary(Of Integer, Rectangle)) As Boolean
        Dim widths = buttons.Values.Select(Function(area) area.Width).OrderBy(Function(value) value).ToArray()
        Dim heights = buttons.Values.Select(Function(area) area.Height).OrderBy(Function(value) value).ToArray()
        Dim width = widths(widths.Length \ 2)
        Dim height = heights(heights.Length \ 2)
        If buttons.Values.Any(Function(area) area.Width < width * 0.78R OrElse area.Width > width * 1.22R OrElse area.Height < height * 0.78R OrElse area.Height > height * 1.22R) Then Return False
        Dim rows As New List(Of List(Of KeyValuePair(Of Integer, Rectangle)))()
        For Each pair In buttons.OrderBy(Function(item) item.Value.Top).ThenBy(Function(item) item.Value.Left)
            Dim row = rows.LastOrDefault()
            If row Is Nothing OrElse Math.Abs(pair.Value.Top - row(0).Value.Top) > Math.Max(3, height * 0.22R) Then
                row = New List(Of KeyValuePair(Of Integer, Rectangle))()
                rows.Add(row)
            End If
            row.Add(pair)
        Next
        Dim expectedNumber As Integer = 1
        Dim columns = rows(0).Count
        Dim firstRow = rows(0).OrderBy(Function(pair) pair.Value.Left).ToList()
        For rowIndex = 0 To rows.Count - 1
            Dim row = rows(rowIndex).OrderBy(Function(pair) pair.Value.Left).ToList()
            If row.Count > columns OrElse (rowIndex < rows.Count - 1 AndAlso row.Count <> columns) Then Return False
            If rowIndex > 0 Then
                Dim gap = row(0).Value.Top - rows(rowIndex - 1).Max(Function(pair) pair.Value.Bottom)
                If gap < 1 OrElse gap > height * 1.2R Then Return False
            End If
            For column = 0 To row.Count - 1
                Dim pair = row(column)
                If pair.Key <> expectedNumber Then Return False
                expectedNumber += 1
                If Math.Abs(pair.Value.Left - firstRow(column).Value.Left) > Math.Max(4, width * 0.15R) Then Return False
                If column > 0 Then
                    Dim gap = pair.Value.Left - row(column - 1).Value.Right
                    If gap < 1 OrElse gap > width * 0.8R Then Return False
                End If
            Next
        Next
        Return True
    End Function

    Private Shared Function FindGoldButtons(image As Bitmap) As List(Of Rectangle)
        Dim width = image.Width, height = image.Height
        Dim mask(width * height - 1) As Boolean
        Dim data = image.LockBits(New Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb)
        Try
            Dim stride = Math.Abs(data.Stride)
            Dim bytes(stride * height - 1) As Byte
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length)
            For y = 0 To height - 1
                For x = 0 To width - 1
                    Dim offset = y * stride + x * 3
                    Dim blue As Integer = bytes(offset), green As Integer = bytes(offset + 1), red As Integer = bytes(offset + 2)
                    mask(y * width + x) = red >= 108 AndAlso green >= 82 AndAlso red >= blue + 9 AndAlso red + green - 2 * blue >= 25 AndAlso red >= green * 0.85R
                Next
            Next
        Finally
            image.UnlockBits(data)
        End Try

        ' A one-pixel expansion reconnects bevel highlights, retaining the dark gaps
        ' between adjacent buttons. The outer panel is rejected by its size.
        Dim connected = CType(mask.Clone(), Boolean())
        For y = 1 To height - 2
            For x = 1 To width - 2
                Dim index = y * width + x
                If Not mask(index) Then Continue For
                connected(index - 1) = True : connected(index + 1) = True
                connected(index - width) = True : connected(index + width) = True
            Next
        Next
        Dim seen(connected.Length - 1) As Boolean
        Dim queue(connected.Length - 1) As Integer
        Dim candidates As New List(Of Rectangle)()
        For seed = 0 To connected.Length - 1
            If Not connected(seed) OrElse seen(seed) Then Continue For
            Dim head = 0, tail = 1, minX = seed Mod width, maxX = minX, minY = seed \ width, maxY = minY
            queue(0) = seed : seen(seed) = True
            While head < tail
                Dim index = queue(head) : head += 1
                Dim x = index Mod width, y = index \ width
                minX = Math.Min(minX, x) : maxX = Math.Max(maxX, x) : minY = Math.Min(minY, y) : maxY = Math.Max(maxY, y)
                If x > 0 Then Enqueue(index - 1, connected, seen, queue, tail)
                If x + 1 < width Then Enqueue(index + 1, connected, seen, queue, tail)
                If y > 0 Then Enqueue(index - width, connected, seen, queue, tail)
                If y + 1 < height Then Enqueue(index + width, connected, seen, queue, tail)
            End While
            Dim area As New Rectangle(Math.Max(0, minX + 1), Math.Max(0, minY + 1), Math.Max(0, maxX - minX - 1), Math.Max(0, maxY - minY - 1))
            If area.Width < 17 OrElse area.Height < 10 OrElse area.Width > width * 0.8R OrElse area.Height > height * 0.48R OrElse area.Width / CDbl(Math.Max(1, area.Height)) < 0.8R Then Continue For
            If HasBorder(mask, width, height, area) Then candidates.Add(area)
        Next
        Return candidates
    End Function

    Private Shared Sub Enqueue(index As Integer, mask As Boolean(), seen As Boolean(), queue As Integer(), ByRef tail As Integer)
        If seen(index) OrElse Not mask(index) Then Return
        seen(index) = True : queue(tail) = index : tail += 1
    End Sub

    Private Shared Function HasBorder(mask As Boolean(), width As Integer, height As Integer, area As Rectangle) As Boolean
        Dim band = Math.Max(2, Math.Min(5, area.Height \ 5))
        Dim hits(3) As Integer
        For x = area.Left To area.Right - 1
            For offset = 0 To band - 1
                If mask((area.Top + offset) * width + x) Then hits(0) += 1 : Exit For
            Next
            For offset = 0 To band - 1
                If mask((area.Bottom - 1 - offset) * width + x) Then hits(1) += 1 : Exit For
            Next
        Next
        For y = area.Top To area.Bottom - 1
            For offset = 0 To band - 1
                If mask(y * width + area.Left + offset) Then hits(2) += 1 : Exit For
            Next
            For offset = 0 To band - 1
                If mask(y * width + area.Right - 1 - offset) Then hits(3) += 1 : Exit For
            Next
        Next
        Return hits(0) >= area.Width * 0.55R AndAlso hits(1) >= area.Width * 0.55R AndAlso hits(2) >= area.Height * 0.45R AndAlso hits(3) >= area.Height * 0.45R
    End Function
End Class
