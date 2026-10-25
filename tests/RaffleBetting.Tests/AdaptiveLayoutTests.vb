Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging

Public NotInheritable Class AdaptiveLayoutTests
    Public Shared Sub Run()
        For Each sample In New (Rows As Integer, Columns As Integer, CellWidth As Integer, CellHeight As Integer, Gap As Integer, Offset As Point, HashLabels As Boolean)() {
            (4, 10, 40, 22, 5, New Point(0, 0), False),
            (4, 5, 130, 49, 8, New Point(23, 41), True),
            (3, 4, 75, 31, 6, New Point(112, 77), True),
            (2, 7, 54, 28, 7, New Point(41, 19), False),
            (3, 3, 44, 44, 6, New Point(65, 19), True)}
            Using fixture = MakeFixture(sample.Rows, sample.Columns, sample.CellWidth, sample.CellHeight, sample.Gap, sample.Offset, sample.HashLabels)
                Dim reason As String = ""
                Dim found = RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "enter" & vbLf & "enter raffle" & vbLf & "place bet", reason)
                Check(found IsNot Nothing, "Detect variable live grid: " & sample.Rows & "x" & sample.Columns & ": " & reason)
                Check(found.NumberCount = sample.Rows * sample.Columns AndAlso found.Rows = sample.Rows AndAlso found.Columns = sample.Columns, "Number count and row/column geometry come from the live panel")
                For number = 1 To found.NumberCount
                    Dim expected = fixture.Buttons(number)
                    Check(expected.Contains(New Point(found.Buttons(number).Left + found.Buttons(number).Width \ 2, found.Buttons(number).Top + found.Buttons(number).Height \ 2)), "Each detected click center lies inside its actual bevelled button")
                    Check(Math.Abs(found.Buttons(number).Left - expected.Left) <= 2 AndAlso Math.Abs(found.Buttons(number).Top - expected.Top) <= 2 AndAlso Math.Abs(found.Buttons(number).Width - expected.Width) <= 4 AndAlso Math.Abs(found.Buttons(number).Height - expected.Height) <= 4, "Detect actual button bounds, not an evenly divided union including gaps")
                Next
                Check(fixture.Search.Contains(found.PanelRegion) AndAlso found.PanelRegion.Contains(found.CostRegion) AndAlso found.PanelRegion.Contains(found.GridRegion) AndAlso found.PanelRegion.Contains(found.SubmitRegion), "Return tight full-client panel rectangles within the calibrated search area")
                Check(found.EntryText.Contains("Entry:", StringComparison.Ordinal) AndAlso found.SubmitText = If(sample.HashLabels, "Enter raffle", "Place bet"), "Preserve the exact OCR fee and submit text for downstream strict validation")
                Dim second = RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter raffle" & vbLf & "Place bet")
                Check(second IsNot Nothing AndAlso second.Identity = found.Identity, "Identical layout has stable identity")
                Dim originalHeader = fixture.Lines(0).Bounds
                fixture.Lines(0).Bounds = New Rectangle(originalHeader.X + 1, originalHeader.Y + 1, originalHeader.Width - 1, originalHeader.Height)
                Dim jittered = RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter raffle" & vbLf & "Place bet")
                Check(jittered IsNot Nothing AndAlso jittered.Identity = found.Identity, "OCR glyph bound jitter does not change real control identity")
                fixture.Lines(0).Bounds = originalHeader
                Check(RaffleBettingLayoutDetector.HasEventEvidence(fixture.Frame, fixture.Search, Nothing, "Enter raffle"), "Unreadable OCR still recognizes the visible gold button array")

                Dim firstWords = fixture.Lines(2).Words
                Dim saved = firstWords(0).Text
                firstWords(0).Text = "unreadable"
                If sample.HashLabels Then firstWords(1).Text = "unreadable"
                Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter raffle" & vbLf & "Place bet") Is Nothing, "Missing numeric glyph prevents clicking")
                firstWords(0).Text = saved
                If sample.HashLabels Then firstWords(1).Text = "1"
            End Using
        Next
        FailureCases()
        IsolatedCellReadingTests()
        BroadSearchCases()
        Using empty As New Bitmap(320, 240)
            Check(Not RaffleBettingLayoutDetector.HasEventEvidence(empty, New Rectangle(0, 0, 320, 240), New List(Of OcrReader.OcrTextRegion) From {New OcrReader.OcrTextRegion With {.Text = "Normal game chat"}}, "Enter raffle"), "Readable non-event text and no gold grid supply no event evidence")
            Check(RaffleBettingLayoutDetector.HasEventEvidence(empty, New Rectangle(0, 0, 320, 240), New List(Of OcrReader.OcrTextRegion) From {New OcrReader.OcrTextRegion With {.Text = "Pick a number"}}, "Enter raffle"), "A partial heading keeps the existing event latched")
        End Using
        Console.WriteLine("PASS: adaptive gold-frame detection, broad search with outer borders/HUD controls, nearby event footer association, # labels, changing geometry and ambiguous/missing/reordered label guards.")
    End Sub

    Private Shared Sub BroadSearchCases()
        Using fixture = MakeFixture(4, 5, 130, 49, 8, New Point(180, 120), True)
            ExpandSearch(fixture, New Size(1500, 1050), True)
            Using drawing = Graphics.FromImage(fixture.Frame)
                AddTextButton(fixture, drawing, New Rectangle(20, 40, 72, 28), "99")
                AddTextButton(fixture, drawing, New Rectangle(20, 82, 72, 28), "1")
            End Using
            Dim reason As String = ""
            Dim layout = RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter", reason)
            Check(layout IsNot Nothing AndAlso layout.NumberCount = 20 AndAlso fixture.Buttons(1).Contains(New Point(layout.Buttons(1).Left + layout.Buttons(1).Width \ 2, layout.Buttons(1).Top + layout.Buttons(1).Height \ 2)),
                  "A full-game search must ignore outer borders and unrelated HUD 99/duplicate1 buttons: " & reason)
            Check(layout.SubmitText = "Enter raffle", "The actual nearby footer remains bound to its number grid")
            Dim footer = fixture.Lines(6)
            Dim originalFooter = footer.Text
            Dim gridBottom = fixture.Buttons.Values.Max(Function(area) area.Bottom)
            Dim center = (fixture.Buttons(1).Left + fixture.Buttons(5).Right) \ 2
            Using drawing = Graphics.FromImage(fixture.Frame)
                AddTextButton(fixture, drawing, New Rectangle(center - 77, gridBottom + 65, 154, 28), "Enter")
            End Using
            For Each navigationLabel In {"Back", "Cancel"}
                footer.Text = navigationLabel
                Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter") Is Nothing,
                      "An unrelated Enter must not replace the event's visible " & navigationLabel & " control")
            Next
            footer.Text = originalFooter
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter") Is Nothing,
                  "Two nearby matching footers must remain ambiguous instead of choosing one")
        End Using
        Using fixture = MakeFixture(4, 5, 130, 49, 8, New Point(180, 120), True)
            ExpandSearch(fixture, New Size(1500, 1050), True)
            fixture.Lines(6).Text = "Back"
            Using drawing = Graphics.FromImage(fixture.Frame)
                AddTextButton(fixture, drawing, New Rectangle(1200, 460, 154, 28), "Enter")
            End Using
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter") Is Nothing,
                  "A distant HUD Enter cannot be unioned into an event panel")
        End Using
        Using hudOnly As New Bitmap(1500, 1050, PixelFormat.Format24bppRgb)
            Using drawing = Graphics.FromImage(hudOnly)
                drawing.Clear(Color.Black)
                DrawButton(drawing, New Rectangle(20, 40, 72, 28))
                DrawButton(drawing, New Rectangle(100, 40, 72, 28))
            End Using
            Check(Not RaffleBettingLayoutDetector.HasEventEvidence(hudOnly, New Rectangle(Point.Empty, hudOnly.Size),
                  New List(Of OcrReader.OcrTextRegion) From {New OcrReader.OcrTextRegion With {.Text = "Ordinary game HUD"}}, "Enter"),
                  "Two ordinary HUD gold controls must not permanently latch a cleared event")
        End Using
        Using first = MakeFixture(4, 5, 130, 49, 8, New Point(180, 120), True),
              moved = MakeFixture(4, 5, 140, 55, 9, New Point(320, 180), True)
            ExpandSearch(first, New Size(1600, 1100), True)
            ExpandSearch(moved, New Size(1600, 1100), True)
            Dim a = RaffleBettingLayoutDetector.Detect(first.Frame, first.Search, first.Lines, "Enter")
            Dim b = RaffleBettingLayoutDetector.Detect(moved.Frame, moved.Search, moved.Lines, "Enter")
            Check(a IsNot Nothing AndAlso b IsNot Nothing AndAlso a.Identity <> b.Identity,
                  "Moved/resized dialogs in the same broad search must be rediscovered with fresh geometry")
            Check(RaffleBettingLayoutDetector.HasEventEvidence(first.Frame, first.Search, Nothing, "Enter"),
                  "A coherent visible event grid stays latched even when all OCR is unreadable")
        End Using
        Using first = MakeFixture(4, 5, 130, 49, 8, New Point(70, 80), True),
              second = MakeFixture(4, 5, 130, 49, 8, New Point(900, 80), True)
            Dim secondPanel = second.Search
            ExpandSearch(first, New Size(2000, 1000), True)
            ExpandSearch(second, New Size(2000, 1000), True)
            Using drawing = Graphics.FromImage(first.Frame)
                drawing.DrawImage(second.Frame, secondPanel, secondPanel, GraphicsUnit.Pixel)
            End Using
            first.Lines.AddRange(second.Lines)
            Check(RaffleBettingLayoutDetector.Detect(first.Frame, first.Search, first.Lines, "Enter") Is Nothing,
                  "Two actual complete event dialogs in one search must never select one opportunistically")
        End Using
    End Sub

    Private Shared Sub ExpandSearch(fixture As Fixture, size As Size, drawPanelFrame As Boolean)
        Dim oldSearch = fixture.Search
        Dim expanded As New Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb)
        Using drawing = Graphics.FromImage(expanded)
            drawing.Clear(Color.FromArgb(16, 15, 12))
            drawing.DrawImageUnscaled(fixture.Frame, 0, 0)
            If drawPanelFrame Then
                Using border As New Pen(Color.FromArgb(222, 205, 155), 2)
                    drawing.DrawRectangle(border, oldSearch.Left + 2, oldSearch.Top + 2, oldSearch.Width - 5, oldSearch.Height - 5)
                End Using
            End If
        End Using
        fixture.Frame.Dispose()
        fixture.Frame = expanded
        For Each line In fixture.Lines
            OffsetText(line, oldSearch.Location)
        Next
        fixture.Search = New Rectangle(Point.Empty, size)
    End Sub

    Private Shared Sub OffsetText(line As OcrReader.OcrTextRegion, offset As Point)
        Dim area = line.Bounds
        area.Offset(offset)
        line.Bounds = area
        For Each word In line.Words
            OffsetText(word, offset)
        Next
    End Sub

    Private Shared Sub AddTextButton(fixture As Fixture, drawing As Graphics, area As Rectangle, text As String)
        DrawButton(drawing, area)
        fixture.Lines.Add(New OcrReader.OcrTextRegion With {.Text = text, .Bounds = New Rectangle(area.Left + 12, area.Top + 8, Math.Min(area.Width - 24, text.Length * 7), 12)})
    End Sub

    Private Shared Sub IsolatedCellReadingTests()
        Using fixture = MakeFixture(4, 5, 130, 49, 8, New Point(17, 31), True)
            Dim aliasLayout = RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter")
            Check(aliasLayout IsNot Nothing AndAlso aliasLayout.SubmitText = "Enter raffle", "Legacy exact Enter setting also recognizes the exact Enter raffle footer")
            Dim completeCalls = 0
            Dim completeReason As String = ""
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter", completeReason,
                Function(cell)
                    completeCalls += 1
                    Return "unneeded"
                End Function) IsNot Nothing AndAlso completeCalls = 0, "Already-readable live labels need no additional OCR calls")
            Dim footer = fixture.Lines(fixture.Lines.Count - 1)
            footer.Text = "Enter raffle later"
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter") Is Nothing, "Enter alias never matches an arbitrary longer button phrase")
            footer.Text = "Enter raffle"
            fixture.Lines(2).Words(5).Text = "unreadable"
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter") Is Nothing, "Missing cell still fails when no isolated OCR reader is supplied")
            Dim calls = 0
            Dim borrowedCell As Bitmap = Nothing
            Dim reason As String = ""
            Dim repaired = RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter", reason,
                Function(cell)
                    calls += 1
                    borrowedCell = cell
                    Check(cell.Width >= 126 AndAlso cell.Width <= 134 AndAlso cell.Height >= 45 AndAlso cell.Height <= 53, "Retry reads only the actual missing gold frame")
                    Return "# 3"
                End Function)
            Check(repaired IsNot Nothing AndAlso repaired.Buttons.ContainsKey(3) AndAlso calls = 1, "Fresh isolated OCR repairs one colored/small number label without guessing")
            Dim disposed As Boolean = False
            Try
                borrowedCell.GetPixel(0, 0)
            Catch ex As ArgumentException
                disposed = True
            Catch ex As ObjectDisposedException
                disposed = True
            End Try
            Check(disposed, "The detector disposes every isolated cell crop after the callback")
            For Each invalid In {"3 4", "# 2", "# 99", "1Z", "", "number 3"}
                Dim invalidResult = RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter", reason, Function(cell) invalid)
                Check(invalidResult Is Nothing, "Invalid, duplicate or out-of-range isolated OCR is rejected: " & invalid)
            Next
            Dim cancelled As Boolean = False
            Try
                RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter", reason,
                    Function(cell) As String
                        Throw New OperationCanceledException()
                    End Function)
            Catch ex As OperationCanceledException
                cancelled = True
            End Try
            Check(cancelled, "Cancellation during isolated OCR propagates without continuing to input")
            For number = 1 To 7
                fixture.Lines(2 + (number - 1) \ 5).Words(((number - 1) Mod 5) * 2 + 1).Text = "unreadable"
            Next
            calls = 0
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter", reason,
                Function(cell)
                    calls += 1
                    Return "1"
                End Function) Is Nothing AndAlso calls = 0, "More than six missing labels never launches an unbounded OCR retry loop")
        End Using
        Using fixture = MakeFixture(3, 3, 44, 44, 6, New Point(0, 0), True)
            For number = 1 To 5
                fixture.Lines(2 + (number - 1) \ 3).Words(((number - 1) Mod 3) * 2 + 1).Text = "unreadable"
            Next
            Dim calls = 0, reason As String = ""
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter", reason,
                Function(cell)
                    calls += 1
                    Return "1"
                End Function) Is Nothing AndAlso calls = 0, "At least half the live number labels must anchor retry geometry")
        End Using
        Using fixture = MakeFixture(3, 4, 75, 31, 6, New Point(15, 21), True)
            For number = 1 To 6
                fixture.Lines(2 + (number - 1) \ 4).Words(((number - 1) Mod 4) * 2 + 1).Text = "unreadable"
            Next
            Dim calls = 0, reason As String = ""
            Dim found = RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter", reason,
                Function(cell)
                    calls += 1
                    Return "# " & calls.ToString()
                End Function)
            Check(found IsNot Nothing AndAlso found.NumberCount = 12 AndAlso calls = 6, "A bounded six-cell retry works when half the current grid remains independently anchored")
        End Using
    End Sub

    Private Shared Sub FailureCases()
        Using fixture = MakeFixture(4, 5, 130, 49, 8, New Point(17, 31), True)
            Dim row = fixture.Lines(2)
            Dim duplicate = New OcrReader.OcrTextRegion With {.Text = "1", .Bounds = row.Words(1).Bounds}
            row.Words.Add(duplicate)
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter raffle") Is Nothing, "Duplicate labels are ambiguous even on the same button")
            row.Words.Remove(duplicate)
            row.Words(1).Text = "2" : row.Words(3).Text = "1"
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter raffle") Is Nothing, "Visually reordered labels cannot be treated as a fixed grid")
            row.Words(1).Text = "1" : row.Words(3).Text = "2"
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Place bet") Is Nothing, "Do not substitute the wrong submit label")
            Dim saved = fixture.Lines(0).Text
            fixture.Lines(0).Text = "Pick a number 1-19 to enter."
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter raffle") Is Nothing, "Header range must agree with the complete numbered grid")
            fixture.Lines(0).Text = saved
            fixture.Lines.Add(New OcrReader.OcrTextRegion With {.Text = "Entry: 100 RP", .Bounds = New Rectangle(20, 70, 120, 12)})
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter raffle") Is Nothing, "Two competing Entry lines must not select one price")
            fixture.Lines.RemoveAt(fixture.Lines.Count - 1)
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, New Rectangle(-1, 0, 500, 350), fixture.Lines, "Enter raffle") Is Nothing, "Reject search outside captured frame")
            Dim oldSubmit = fixture.Lines(fixture.Lines.Count - 1).Bounds
            fixture.Lines(fixture.Lines.Count - 1).Bounds = New Rectangle(20, 72, oldSubmit.Width, oldSubmit.Height)
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Enter raffle") Is Nothing, "Instruction prose above the grid is never the submit button")
        End Using
        Using fixture = MakeFixture(4, 10, 40, 22, 5, New Point(0, 0), False)
            Using drawing = Graphics.FromImage(fixture.Frame)
                Dim hidden = fixture.Buttons(18)
                hidden.Inflate(2, 2)
                drawing.FillRectangle(Brushes.Black, hidden)
            End Using
            Check(RaffleBettingLayoutDetector.Detect(fixture.Frame, fixture.Search, fixture.Lines, "Place bet") Is Nothing, "OCR alone cannot supply an invisible button")
        End Using
        Using first = MakeFixture(4, 5, 130, 49, 8, New Point(0, 0), True), second = MakeFixture(3, 4, 75, 31, 6, New Point(0, 0), True)
            Dim a = RaffleBettingLayoutDetector.Detect(first.Frame, first.Search, first.Lines, "Enter raffle")
            Dim b = RaffleBettingLayoutDetector.Detect(second.Frame, second.Search, second.Lines, "Enter raffle")
            Check(a IsNot Nothing AndAlso b IsNot Nothing AndAlso a.Identity <> b.Identity, "Changed geometry invalidates the previous layout identity")
        End Using
    End Sub

    Private Shared Function MakeFixture(rows As Integer, columns As Integer, cellWidth As Integer, cellHeight As Integer, gap As Integer, offset As Point, hashLabels As Boolean) As Fixture
        Dim gridWidth = columns * cellWidth + (columns - 1) * gap
        Dim gridHeight = rows * cellHeight + (rows - 1) * gap
        Dim panelWidth = Math.Max(320, gridWidth + 28), panelHeight = 105 + gridHeight + 56
        Dim fixture As New Fixture With {.Search = New Rectangle(offset.X, offset.Y, panelWidth, panelHeight), .Frame = New Bitmap(panelWidth + offset.X + 30, panelHeight + offset.Y + 25, PixelFormat.Format24bppRgb)}
        Using g = Graphics.FromImage(fixture.Frame)
            g.SmoothingMode = SmoothingMode.None
            g.Clear(Color.FromArgb(16, 15, 12))
            Using dark As New SolidBrush(Color.FromArgb(42, 36, 23))
                g.FillRectangle(dark, fixture.Search)
            End Using
            Dim header As New OcrReader.OcrTextRegion With {.Text = "Pick a number 1-" & (rows * columns).ToString() & If(hashLabels, " to enter.", ". Entry: 1,000,000 Rupiah."), .Bounds = New Rectangle(14, 30, If(hashLabels, 220, 420), 13)}
            fixture.Lines.Add(header)
            fixture.Lines.Add(New OcrReader.OcrTextRegion With {.Text = If(hashLabels, "Entry: Vantu x1. Prizes are revealed when the timer ends.", "Prize: Veteran x1, Marut x1"), .Bounds = New Rectangle(14, 48, Math.Min(panelWidth - 28, 490), 13)})
            For rowIndex = 0 To rows - 1
                Dim line As New OcrReader.OcrTextRegion()
                For columnIndex = 0 To columns - 1
                    Dim number = rowIndex * columns + columnIndex + 1
                    Dim local As New Rectangle(12 + columnIndex * (cellWidth + gap), 101 + rowIndex * (cellHeight + gap), cellWidth, cellHeight)
                    Dim client = local : client.Offset(offset)
                    fixture.Buttons.Add(number, client)
                    DrawButton(g, client)
                    Dim digitWidth = If(number < 10, 7, 13)
                    Dim textY = local.Top + 4
                    Dim textX = local.Left + (local.Width - digitWidth) \ 2
                    If hashLabels Then
                        line.Words.Add(New OcrReader.OcrTextRegion With {.Text = "#", .Bounds = New Rectangle(textX - 9, textY, 7, 10)})
                    End If
                    line.Words.Add(New OcrReader.OcrTextRegion With {.Text = number.ToString(), .Bounds = New Rectangle(textX, textY, digitWidth, 10)})
                Next
                line.Text = String.Join(" ", line.Words.Select(Function(word) word.Text))
                line.Bounds = line.Words.Select(Function(word) word.Bounds).Aggregate(Function(a, b) Rectangle.Union(a, b))
                fixture.Lines.Add(line)
            Next
            Dim footer As New Rectangle(Math.Max(2, 12 + (gridWidth - 154) \ 2), 101 + gridHeight + 14, 154, 28)
            Dim footerClient = footer : footerClient.Offset(offset)
            DrawButton(g, footerClient)
            fixture.Lines.Add(New OcrReader.OcrTextRegion With {.Text = If(hashLabels, "Enter raffle", "Place bet"), .Bounds = New Rectangle(footer.Left + 34, footer.Top + 8, 87, 12)})
        End Using
        Return fixture
    End Function

    Private Shared Sub DrawButton(graphics As Graphics, area As Rectangle)
        Using fill As New SolidBrush(Color.FromArgb(120, 96, 60)), bright As New Pen(Color.FromArgb(222, 205, 155), 2), shadow As New Pen(Color.FromArgb(155, 127, 77), 2)
            graphics.FillRectangle(fill, area)
            graphics.DrawRectangle(bright, area.Left, area.Top, area.Width - 1, area.Height - 1)
            graphics.DrawRectangle(shadow, area.Left + 3, area.Top + 3, area.Width - 7, area.Height - 7)
        End Using
    End Sub

    Private Shared Sub Check(condition As Boolean, message As String)
        If Not condition Then Throw New Exception(message)
    End Sub

    Private NotInheritable Class Fixture
        Implements IDisposable
        Public Frame As Bitmap
        Public Search As Rectangle
        Public Lines As New List(Of OcrReader.OcrTextRegion)()
        Public Buttons As New Dictionary(Of Integer, Rectangle)()
        Public Sub Dispose() Implements IDisposable.Dispose
            Frame.Dispose()
        End Sub
    End Class
End Class
