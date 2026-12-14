Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module MiniPanelChecks
    Private Iterator Function ChildrenOf(parent As Control) As IEnumerable(Of Control)
        For Each child As Control In parent.Controls
            Yield child
            For Each nested In ChildrenOf(child)
                Yield nested
            Next
        Next
    End Function

    Private Sub ClickAt(rows As ListBox, y As Integer, Optional mouse As MouseButtons = MouseButtons.Left)
        Dim click = New MouseEventArgs(mouse, 1, rows.ClientSize.Width \ 2, y, 0)
        GetType(ListBox).GetMethod("OnMouseClick", BindingFlags.NonPublic Or BindingFlags.Instance).Invoke(rows, {click})
    End Sub

    Private Sub Render(panel As MiniControlPanel, name As String)
        Dim folder = Environment.GetEnvironmentVariable("NEOBOT_RENDER_CHECKS")
        If Not Directory.Exists(folder) Then Return
        Using image As New Bitmap(panel.Width, panel.Height)
            panel.DrawToBitmap(image, New Rectangle(Point.Empty, image.Size))
            image.Save(Path.Combine(folder, name & ".png"), Imaging.ImageFormat.Png)
        End Using
    End Sub

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim activated As New List(Of Long), starts, pauses, stops, dashboards As Integer
        Dim games = Enumerable.Range(1, 12).Select(Function(i) New GameOverview With {
            .Slot = i, .Name = $"Player {i}", .Status = "Running", .Running = True, .Online = True, .Accent = UiTheme.Success,
            .MapName = "Mandara", .Hp = 100 - i, .Window = New LauncherWindowNumbering.NumberedLauncher With {.Number = i}}).ToList()
        games(0).Name = "xCOSMICGAROUx"
        games(0).MapName = "Shambala"
        games(1) = New GameOverview With {.Slot = 2, .Name = "Sora", .Status = "Closed", .HasProblem = True, .Accent = UiTheme.Muted}
        games(2).Name = "xBLASTx"
        games(2).MapName = "Jina"
        games(2).Hp = 9
        games(2).HasProblem = True
        games(2).Alert = "Low health"
        games(2).Accent = UiTheme.Health
        games(3).Name = "Long name that should never overlap the map"
        games(3).Status = "Returning to farm"
        games(3).Recovering = True
        games(3).Accent = UiTheme.Warning
        Using panel As New MiniControlPanel(AddressOf activated.Add, Sub() starts += 1, Sub() pauses += 1,
                                             Sub() stops += 1, Sub() dashboards += 1)
            panel.Location = New Point(-22000, -22000)
            panel.UpdateGames(games, False)
            panel.Show()
            Application.DoEvents()
            Dim controls = ChildrenOf(panel).ToList()
            Dim rows = controls.OfType(Of ListBox)().Single()
            Dim filter = controls.OfType(Of CheckBox)().Single()
            Dim summary = controls.OfType(Of Label)().Single(Function(label) label.Visible)
            Dim buttons = controls.OfType(Of Button)().ToArray()
            Dim press As Action(Of String) = Sub(caption) buttons.Single(Function(b) b.Text = caption).PerformClick()
            check(panel.TopMost AndAlso Not panel.ShowInTaskbar AndAlso panel.Owner Is Nothing AndAlso
                  panel.FormBorderStyle = FormBorderStyle.SizableToolWindow AndAlso panel.ControlBox,
                  "The mini panel is independently movable, resizable, closable and always on top")
            check(rows.Items.Count = 12 AndAlso summary.Text = "11 / 12 online" AndAlso filter.Text = "Problems (2)",
                  "The mini panel includes closed accounts in the total and counts problems separately")
            Render(panel, "mini-panel")
            check(rows.ClientSize.Height >= 7 * rows.ItemHeight, "Seven character rows fit before scrolling at the default size")
            ClickAt(rows, rows.ItemHeight \ 2)
            ClickAt(rows, rows.ItemHeight + 1)
            ClickAt(rows, rows.ItemHeight * 2 + 1, MouseButtons.Right)
            check(activated.SequenceEqual({1L}), "Only a left click on an open game requests activation")
            filter.Checked = True
            ClickAt(rows, rows.ItemHeight + 1)
            ClickAt(rows, rows.ItemHeight * 2 + 1)
            check(rows.Items.Count = 2 AndAlso summary.Text = "11 / 12 online" AndAlso activated.SequenceEqual({1L, 3L}),
                  "Filtered game rows keep their real slot numbers and ignore clicks in empty space")
            press("Start all")
            press("Pause all")
            panel.UpdateGames(games, True)
            Render(panel, "mini-panel-paused")
            press("Resume all")
            press("Stop all")
            press("Dashboard")
            check(starts = 1 AndAlso pauses = 2 AndAlso stops = 1 AndAlso dashboards = 1,
                  "Global buttons dispatch once per click and reflect the latest pause state")
            filter.Checked = False
            panel.Size = panel.MinimumSize
            Application.DoEvents()
            rows.TopIndex = 5
            games(5).Hp = 51
            panel.UpdateGames(games, False)
            ClickAt(rows, 1)
            check(rows.Height >= rows.ItemHeight AndAlso rows.TopIndex = 5 AndAlso activated.LastOrDefault() = 6,
                  "Overflow scrolls at minimum size and a fresh HP reading preserves the visible game")
            check(buttons.All(Function(b) b.Parent.ClientRectangle.Contains(b.Bounds) AndAlso b.Height >= b.Font.Height + 4 AndAlso
                  b.Width >= TextRenderer.MeasureText(b.Text, b.Font).Width + 8) AndAlso
                  summary.Right <= filter.Left AndAlso filter.Right <= buttons.Single(Function(b) b.Text = "Dashboard").Left,
                  "At minimum size each command fits and the header controls stay separate")
            Render(panel, "mini-panel-minimum")
            filter.Checked = True
            panel.UpdateGames(games.Where(Function(g) Not g.HasProblem).ToList(), False)
            check(Not rows.Visible AndAlso controls.OfType(Of Label)().Any(Function(label) label.Visible AndAlso label.Text = "No problems"),
                  "The active filter shows a clear empty state after problems resolve")
            panel.Close()
            check(panel.IsDisposed, "Closing the mini panel disposes its floating window")
        End Using
    End Sub
End Module
