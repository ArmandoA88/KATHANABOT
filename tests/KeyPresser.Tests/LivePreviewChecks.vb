Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms
Imports TantraBot
Imports Tile = TantraBot.LivePreviewPage.PreviewTile

Friend Module LivePreviewChecks
    Private NotInheritable Class PreviewHost
        Inherits Form
        Public ReadOnly InputLog As New List(Of Integer)
        Public RecordInput As Boolean

        Protected Overrides Sub WndProc(ByRef m As Message)
            If RecordInput AndAlso (m.Msg = &H201 OrElse m.Msg = &H202 OrElse m.Msg = &H20A OrElse m.Msg = &H100 OrElse m.Msg = &H101) Then
                InputLog.Add(m.Msg)
                Return
            End If
            MyBase.WndProc(m)
        End Sub

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property
    End Class

    Private Function Fixture() As GameTextReading
        Using stream = GetType(LivePreviewChecks).Assembly.GetManifestResourceStream("ShambalaPortal.png"),
              bmp As New Bitmap(stream)
            Dim frame As New GameTextReading With {.ClientSize = bmp.Size, .CapturedArea = New Rectangle(Point.Empty, bmp.Size),
                .Pixels = New Integer(bmp.Width * bmp.Height - 1) {}}
            For y = 0 To bmp.Height - 1
                For x = 0 To bmp.Width - 1
                    frame.Pixels(y * bmp.Width + x) = bmp.GetPixel(x, y).ToArgb()
                Next
            Next
            Return frame
        End Using
    End Function

    Private Function HasPreview(card As Tile) As Boolean
        Return GetType(Tile).GetField("_preview", Reflection.BindingFlags.NonPublic Or Reflection.BindingFlags.Instance).GetValue(card) IsNot Nothing
    End Function

    Friend Sub CheckCapture(check As Action(Of Boolean, String))
        Using target As New PreviewHost With {.ShowInTaskbar = False, .BackColor = Color.Lime, .ClientSize = New Size(240, 160),
                   .StartPosition = FormStartPosition.Manual, .Location = New Point(20, 20)},
              cover As New PreviewHost With {.ShowInTaskbar = False, .BackColor = Color.Blue, .ClientSize = target.ClientSize,
                   .StartPosition = FormStartPosition.Manual, .Location = target.Location},
              host As New PreviewHost With {.ShowInTaskbar = False, .ClientSize = New Size(760, 480),
                   .StartPosition = FormStartPosition.Manual, .Location = New Point(-22000, -22000)}
            target.Show()
            cover.Show()
            Dim tabs As New ModernTabControl With {.Dock = DockStyle.Fill}
            Dim page As New LivePreviewPage(Sub(slot) target.Invalidate(), Sub() target.Invalidate())
            page.LoadPreferences(2, 500)
            tabs.TabPages.Add(page)
            tabs.TabPages.Add("Other")
            host.Controls.Add(tabs)
            host.Show()
            Dim client As New LauncherWindowNumbering.NumberedLauncher With {.Number = 1, .Handle = target.Handle, .Pid = Environment.ProcessId}
            Using self = Diagnostics.Process.GetCurrentProcess()
                client.Started = self.StartTime.ToUniversalTime().Ticks
            End Using
            page.UpdateGames({New GameOverview With {.Slot = 1, .Window = client}})
            Dim board = page.Controls.OfType(Of Panel)().Single(Function(c) c.Dock = DockStyle.Fill)
            Dim card = board.Controls.OfType(Of Tile)().Single()
            Dim image = GetType(Tile).GetField("_preview", Reflection.BindingFlags.NonPublic Or Reflection.BindingFlags.Instance)
            For Each expected In {Color.Lime, Color.Red}
                target.BackColor = expected
                target.Refresh()
                Dim deadline = Environment.TickCount64 + 5000
                Dim matched As Boolean = False
                Do
                    Application.DoEvents()
                    Dim frame = TryCast(image.GetValue(card), Bitmap)
                    If frame IsNot Nothing Then
                        Dim sample = frame.GetPixel(frame.Width \ 2, frame.Height \ 2)
                        matched = Math.Abs(CInt(sample.R) - expected.R) < 10 AndAlso Math.Abs(CInt(sample.G) - expected.G) < 10 AndAlso sample.B < 10
                    End If
                    If matched Then Exit Do
                    Threading.Thread.Sleep(25)
                Loop While Environment.TickCount64 < deadline
                check(matched, $"Live preview refreshes a covered receiver to {expected.Name} using its own window pixels")
            Next
            ' Deliver a wheel message to the focused host as Windows can do when
            ' hover scrolling is disabled. Its screen position is over the live image.
            target.RecordInput = True
            Dim box = card.ImageBounds
            Dim center As New Point(box.Left + box.Width \ 2, box.Top + box.Height \ 2)
            check(page.Visible AndAlso Not page.UsingBagPointer(1), "Watching a live preview keeps background bag II checks available")
            card.ForwardPointer(PreviewInput.MouseMove, IntPtr.Zero, center)
            check(page.UsingBagPointer(1) AndAlso Not page.UsingBagPointer(2), "Pointer movement pauses cleanup only on the preview being used")
            Dim screen = card.PointToScreen(center)
            NativeMethods.PostMessage(host.Handle, &H20A, New IntPtr(120 << 16), New IntPtr((screen.Y << 16) Or (screen.X And &HFFFF)))
            Application.DoEvents()
            check(target.InputLog.SequenceEqual({&H20A}) AndAlso page.ControlledSlot = 0,
                  "Scrolling over a live image reaches that game without moving keyboard focus")
            target.InputLog.Clear()
            Dim position As New IntPtr((center.Y << 16) Or (center.X And &HFFFF))
            NativeMethods.SendMessage(card.Handle, &H201, New IntPtr(1), position)
            NativeMethods.SendMessage(card.Handle, &H100, New IntPtr(CInt(Keys.W)), New IntPtr(&H110001))
            Dim started = Environment.TickCount64
            Dim firstDrop As String = Nothing
            Do
                Application.DoEvents()
                If firstDrop Is Nothing AndAlso (Not card.Capture OrElse page.ControlledSlot <> 1) Then
                    firstDrop = $"after {Environment.TickCount64 - started} ms, frame={HasPreview(card)}, focus={card.Focused}, capture={card.Capture}"
                End If
                Threading.Thread.Sleep(10)
            Loop While Environment.TickCount64 - started < 2100
            If firstDrop IsNot Nothing Then Console.WriteLine($"Hold ended {firstDrop}, messages {String.Join(",", target.InputLog)}")
            check(firstDrop Is Nothing AndAlso target.InputLog.SequenceEqual({&H201, &H100}), "Live capture keeps a held click and W down across refreshes")
            check(page.UsingBagPointer(1) AndAlso Not page.UsingBagPointer(2), "Controlling a tile keeps its bag paused beyond the pointer timeout")
            card.RefreshPreview()
            tabs.SelectedIndex = 1
            Dim finish = Environment.TickCount64 + 350
            Do
                Application.DoEvents()
                Threading.Thread.Sleep(10)
            Loop While Environment.TickCount64 < finish
            check(Not HasPreview(card), "A late capture cannot repopulate a hidden preview")
            check(Not page.UsingBagPointer(1), "Leaving the preview releases the bag check hold")
            check(page.ControlledSlot = 0 AndAlso Not card.Capture AndAlso target.InputLog.SequenceEqual({&H201, &H100, &H202, &H101}),
                  "Changing tabs during capture releases the original game's button and key exactly once")
        End Using
    End Sub

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim selected As Long, saves As Integer
        Dim frame = Fixture()
        Using thumbnail = Tile.Thumbnail(frame, New Size(160, 160))
            check(thumbnail IsNot Nothing AndAlso thumbnail.Size = New Size(160, 100) AndAlso
                  thumbnail.GetPixel(20, 20) <> thumbnail.GetPixel(100, 80),
                  "The native portal fixture scales down to a nonblank thumbnail with its aspect ratio intact")
        End Using
        Dim games As New List(Of GameOverview)
        For slot = 13 To 1 Step -1
            ' A zero HWND keeps this isolated from real applications and the capture DLL.
            games.Add(New GameOverview With {.Slot = slot, .Name = $"Player{slot}", .MapName = If(slot Mod 2 = 0, "Mandara", "Shambala"),
                .Hp = 100 - slot * 3, .Status = If(slot = 3, "Returning", "Running"), .Alert = If(slot = 2, "Low HP", ""),
                .Accent = If(slot = 2, UiTheme.Health, If(slot = 3, UiTheme.Warning, UiTheme.Success)),
                .Window = New LauncherWindowNumbering.NumberedLauncher With {.Number = slot, .Pid = slot, .Started = 123}})
        Next
        games.Add(New GameOverview With {.Slot = 14, .Name = "Closed"})
        Using host As New PreviewHost With {.ClientSize = New Size(930, 590), .ShowInTaskbar = False,
                .Font = New Font("Segoe UI", 10.0F), .StartPosition = FormStartPosition.Manual, .Location = New Point(-22000, -22000)}
            Dim tabs As New ModernTabControl With {.Dock = DockStyle.Fill}
            Dim page As New LivePreviewPage(Sub(slot) selected = slot, Sub() saves += 1)
            tabs.TabPages.Add(page)
            tabs.TabPages.Add("Other")
            host.Controls.Add(tabs)
            host.Show()
            Dim board = page.Controls.OfType(Of Panel)().Single(Function(c) c.Dock = DockStyle.Fill)
            Dim bar = page.Controls.OfType(Of FlowLayoutPanel)().Single()
            Dim cards = Function() board.Controls.OfType(Of Tile)().OrderBy(Function(c) c.Slot).ToArray()
            Dim forward = bar.Controls.OfType(Of Button)().Single(Function(b) b.Text = "Next")
            Dim back = bar.Controls.OfType(Of Button)().Single(Function(b) b.Text = "Previous")
            page.LoadPreferences(5, 0)
            check(page.GridCount = 4 AndAlso page.RefreshMs = 1000 AndAlso saves = 0,
                  "Invalid preview settings use safe defaults without saving during a load")
            page.UpdateGames(games)
            For Each n In {2, 4, 6, 9, 12}
                page.LoadPreferences(n, 2000)
                host.ClientSize = If(n = 6, New Size(740, 480), New Size(930, 590))
                Application.DoEvents()
                Dim displayed = cards()
                If n = 6 Then
                    check(bar.Height <= bar.Controls.Cast(Of Control)().Max(Function(item) item.Height + item.Margin.Vertical) + bar.Padding.Vertical,
                          "The preview toolbar gives unused rows back to the grid after resizing")
                End If
                check(displayed.Length = n AndAlso displayed.First().Slot = 1 AndAlso displayed.Last().Slot = n AndAlso
                      displayed.All(Function(c) board.ClientRectangle.Contains(c.Bounds) AndAlso c.Width > 140 AndAlso c.Height > 90 AndAlso
                          Not displayed.Any(Function(other) c IsNot other AndAlso c.Bounds.IntersectsWith(other.Bounds))),
                      $"The {n}-game grid fits without overlap and lists open slots in order")
                For Each card In displayed
                    card.SetPreview(Tile.Thumbnail(frame, card.ClientSize))
                Next
                Using rendered As New Bitmap(page.Width, page.Height)
                    page.DrawToBitmap(rendered, page.ClientRectangle)
                    Dim folder = Environment.GetEnvironmentVariable("NEOBOT_RENDER_CHECKS")
                    If Directory.Exists(folder) Then rendered.Save(Path.Combine(folder, $"live-preview-{n}.png"), Imaging.ImageFormat.Png)
                    Dim origin = board.Location + New Size(displayed(0).Left, displayed(0).Top)
                    check(rendered.GetPixel(origin.X + 1, origin.Y + 12).ToArgb() = UiTheme.Success.ToArgb(),
                          $"The {n}-game preview renders the game's status border")
                End Using
            Next
            check(saves = 0 AndAlso page.RefreshMs = 2000, "Loading grid and refresh preferences does not trigger edits")
            Dim current = cards().First()
            games.Single(Function(g) g.Slot = 1).Hp = 42
            page.UpdateGames(games)
            check(current Is cards().First() AndAlso HasPreview(current) AndAlso current.AccessibleName.Contains("HP 42%") AndAlso
                  current.AccessibleName.Contains("Shambala"), "Status changes preserve the image and update the HP and map")
            games.Single(Function(g) g.Slot = 1).Window.Started += 1
            page.UpdateGames(games)
            check(current.IsDisposed AndAlso Not HasPreview(cards().First()), "A reused PID and slot discard the previous process image")
            forward.PerformClick()
            check(cards().Length = 1 AndAlso cards().First().Slot = 13 AndAlso Not forward.Enabled AndAlso back.Enabled,
                  "The final page omits closed games and cannot advance past its last slot")
            Dim lastTile = cards().First()
            Dim location As New IntPtr((20 << 16) Or 20)
            NativeMethods.SendMessage(lastTile.Handle, &H201, New IntPtr(1), location)
            NativeMethods.SendMessage(lastTile.Handle, &H202, IntPtr.Zero, location)
            check(selected = 0, "A single click never opens another window")
            NativeMethods.SendMessage(lastTile.Handle, &H203, New IntPtr(1), location)
            NativeMethods.SendMessage(lastTile.Handle, &H202, IntPtr.Zero, location)
            check(selected = 13, "Double-clicking a preview opens its numbered game")
            games.Single(Function(g) g.Slot = 13).Window = Nothing
            page.UpdateGames(games)
            check(cards().Length = 12 AndAlso cards().First().Slot = 1 AndAlso Not forward.Visible AndAlso Not back.Visible,
                  "Closing game 13 returns to a single page with all twelve previews")
            Dim options = bar.Controls.OfType(Of ComboBox)().ToArray()
            options(0).SelectedIndex = 0
            options(1).SelectedIndex = 3
            check(page.GridCount = 2 AndAlso page.RefreshMs = 5000 AndAlso saves = 2, "Each preview preference change requests one save")
            games.Single(Function(g) g.Slot = 12).Window = Nothing
            page.UpdateGames(games)
            forward.PerformClick()
            options(0).SelectedItem = "12 games"
            check(page.GridCount = 12 AndAlso page.RefreshMs = 5000 AndAlso saves = 3 AndAlso
                  cards().Length = 11 AndAlso cards().First().Slot = 1 AndAlso cards().Last().Slot = 11 AndAlso
                  Not forward.Visible AndAlso Not back.Visible, "Selecting 12 games brings all eleven open games together and keeps the refresh interval")
            Dim first = cards().First()
            first.SetPreview(Tile.Thumbnail(frame, first.ClientSize))
            tabs.SelectedIndex = 1
            check(Not HasPreview(first), "Leaving Live preview releases visible thumbnails")
            page.UpdateGames(Array.Empty(Of GameOverview)())
            check(cards().Length = 0 AndAlso first.IsDisposed, "An empty game list releases every preview tile")
        End Using
    End Sub
End Module
