Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms
Imports TantraBot
Imports Tile = TantraBot.LivePreviewPage.PreviewTile

Friend Module PreviewLayoutChecks
    Private NotInheritable Class PreviewHost
        Inherits Form

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property
    End Class

    Private ReadOnly FieldColor As Color = Color.FromArgb(19, 76, 120)

    Private Function Fixture() As Bitmap
        Dim frame As New Bitmap(1024, 768)
        Using g = Graphics.FromImage(frame)
            g.Clear(FieldColor)
            g.FillRectangle(Brushes.Red, 0, 0, 32, 32)
            g.FillRectangle(Brushes.Lime, frame.Width - 32, 0, 32, 32)
            g.FillRectangle(Brushes.Yellow, 0, frame.Height - 32, 32, 32)
            g.FillRectangle(Brushes.Cyan, frame.Width - 32, frame.Height - 32, 32, 32)
        End Using
        Return frame
    End Function

    Private Function Unobstructed(render As Bitmap, box As Rectangle) As Boolean
        If Not New Rectangle(Drawing.Point.Empty, render.Size).Contains(box) OrElse box.Width < 180 OrElse
           Math.Abs(3 * box.Width - 4 * box.Height) > 4 Then Return False
        If render.GetPixel(box.Left + 4, box.Top + 4).ToArgb() <> Color.Red.ToArgb() OrElse
           render.GetPixel(box.Right - 5, box.Top + 4).ToArgb() <> Color.Lime.ToArgb() OrElse
           render.GetPixel(box.Left + 4, box.Bottom - 5).ToArgb() <> Color.Yellow.ToArgb() OrElse
           render.GetPixel(box.Right - 5, box.Bottom - 5).ToArgb() <> Color.Cyan.ToArgb() Then Return False
        ' Any caption or HP overlay would interrupt the solid field between the markers.
        For y = box.Top + 5 To box.Bottom - 5 Step 3
            For x = box.Left + box.Width \ 20 To box.Right - box.Width \ 20 Step 3
                If render.GetPixel(x, y).ToArgb() <> FieldColor.ToArgb() Then Return False
            Next
        Next
        Return True
    End Function

    Private Function TightRow(row As Rectangle(), width As Integer) As Boolean
        If Math.Abs(row(0).Left + row.Last().Right - width) > 4 Then Return False
        Dim gaps As New List(Of Integer)
        For i = 1 To row.Length - 1
            If Math.Abs(row(i).Top - row(0).Top) > 1 Then Return False
            gaps.Add(row(i).Left - row(i - 1).Right)
        Next
        Return gaps.Min() >= 0 AndAlso gaps.Max() < 12 AndAlso gaps.Max() - gaps.Min() <= 2
    End Function

    Friend Sub Run(check As Action(Of Boolean, String))
        Using host As New PreviewHost With {.FormBorderStyle = FormBorderStyle.None, .ShowInTaskbar = False,
                .ClientSize = New Size(1880, 800), .StartPosition = FormStartPosition.Manual, .Location = New Drawing.Point(-22000, -22000)}
            Dim tabs As New ModernTabControl With {.Dock = DockStyle.Fill}
            Dim page As New LivePreviewPage(Sub(slot) host.Invalidate(), Sub() host.Invalidate())
            page.LoadPreferences(9, 5000)
            tabs.TabPages.Add(page)
            host.Controls.Add(tabs)
            host.Show()
            Dim games As New List(Of GameOverview)
            For slot = 1 To 7
                games.Add(New GameOverview With {.Slot = slot, .Name = $"Player{slot}", .MapName = "Shambala", .Hp = 100 - slot,
                    .Status = "Running", .Accent = UiTheme.Success, .Window = New LauncherWindowNumbering.NumberedLauncher With {.Number = slot}})
            Next
            page.UpdateGames(games)
            Dim board = page.Controls.OfType(Of Panel)().Single(Function(p) p.Dock = DockStyle.Fill)
            Dim cards = board.Controls.OfType(Of Tile)().OrderBy(Function(c) c.Slot).ToArray()
            For Each card In cards
                card.SetPreview(Fixture(), frameSize:=New Size(1024, 768))
            Next
            For Each target In {New Size(1867, 686), New Size(680, 900)}
                ' Recalculate the chrome after toolbar wrapping on a narrow host.
                For pass = 1 To 3
                    host.ClientSize = host.ClientSize + target - board.ClientSize
                    Application.DoEvents()
                    If board.ClientSize = target Then Exit For
                Next
                Dim orientation = If(target.Width > target.Height, "wide", "portrait")
                check(cards.Length = 7 AndAlso board.ClientSize = target AndAlso cards.All(Function(c)
                    Return c.Visible AndAlso board.ClientRectangle.Contains(c.Bounds) AndAlso c.ClientRectangle.Contains(c.ImageBounds) AndAlso
                        c.ImageBounds.Bottom + c.Font.Height <= c.Height AndAlso
                        Not cards.Any(Function(other) c IsNot other AndAlso c.Bounds.IntersectsWith(other.Bounds))
                End Function), $"All seven {orientation} previews and their footers fit without overlap on the {board.Width} by {board.Height} board")
                Dim images = cards.Select(Function(c)
                                              Dim box = c.ImageBounds
                                              box.Offset(c.Location)
                                              Return box
                                          End Function).ToArray()
                If orientation = "wide" Then
                    check(images.Length = 7 AndAlso images.All(Function(r) r.Width > 390 AndAlso r.Height > 290) AndAlso
                          images(4).Top >= images(0).Bottom AndAlso TightRow(images.Take(4).ToArray(), board.Width) AndAlso
                          TightRow(images.Skip(4).ToArray(), board.Width), "Seven large images form tightly spaced, centered rows of four and three")
                End If
                Using render As New Bitmap(page.Width, page.Height)
                    page.DrawToBitmap(render, page.ClientRectangle)
                    Dim folder = Environment.GetEnvironmentVariable("NEOBOT_RENDER_CHECKS")
                    If Directory.Exists(folder) Then render.Save(Path.Combine(folder, $"preview-seven-{orientation}.png"), Imaging.ImageFormat.Png)
                    check(images.All(Function(box)
                                         box.Offset(board.Location)
                                         Return Unobstructed(render, box)
                                     End Function), $"Every {orientation} image keeps all four corners, 4:3 proportions and an unobstructed game area")
                End Using
            Next
            ' A changed client shape must be reflected in the grid even when
            ' the same slots remain open and the board does not resize.
            Dim sizes = {New Size(1280, 720), New Size(800, 600), New Size(1280, 1024)}
            For i = 0 To cards.Length - 1
                Dim size = sizes(i Mod sizes.Length)
                cards(i).SetPreview(New Bitmap(size.Width, size.Height), frameSize:=size)
            Next
            check(cards.All(Function(c)
                                Dim size = sizes(CInt((c.Slot - 1) Mod sizes.Length))
                                Return Math.Abs(c.ImageBounds.Height * CDbl(size.Width) / size.Height - c.ImageBounds.Width) <= 1 AndAlso
                                    c.ImageBounds.Width >= c.Width - 6 AndAlso board.ClientRectangle.Contains(c.Bounds) AndAlso
                                    Not cards.Any(Function(other) c IsNot other AndAlso c.Bounds.IntersectsWith(other.Bounds))
                            End Function), "Mixed client sizes refit immediately without blank columns or distorted images")
        End Using
    End Sub
End Module
