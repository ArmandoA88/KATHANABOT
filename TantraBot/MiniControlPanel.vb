Imports System.Runtime.InteropServices

Friend NotInheritable Class MiniControlPanel
    Inherits Form

    Private ReadOnly _activateGame As Action(Of Long)
    Private ReadOnly _summary As New Label With {.Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleLeft, .AutoEllipsis = True}
    Private ReadOnly _balanceTitle As New Label, _hourlyTitle As New Label
    Private ReadOnly _balance As New Label With {.AccessibleName = "Total Oro"}
    Private ReadOnly _hourly As New Label With {.AccessibleName = "Oro/hour"}
    Private ReadOnly _problems As New CheckBox With {.AutoSize = True, .Anchor = AnchorStyles.Left, .AccessibleName = "Show only games with problems"}
    Private ReadOnly _pause As New ModernButton With {.Dock = DockStyle.Fill}
    Private ReadOnly _rows As New ListBox With {.Dock = DockStyle.Fill, .BorderStyle = BorderStyle.None,
        .IntegralHeight = False, .DrawMode = DrawMode.OwnerDrawFixed, .AccessibleName = "Games", .Tag = "card"}
    Private ReadOnly _empty As New Label With {.Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleCenter, .Tag = "muted"}
    Private ReadOnly _tips As New ToolTip With {.ShowAlways = True}
    Private ReadOnly _bold As Font
    Private _games As IReadOnlyList(Of GameOverview) = Array.Empty(Of GameOverview)()
    Private _shown As GameOverview() = {}

    Friend Sub New(activate As Action(Of Long), startAll As Action, togglePause As Action, stopAll As Action, dashboard As Action)
        _activateGame = activate
        SuspendLayout()
        Text = $"{BotName} · Mini panel"
        FormBorderStyle = FormBorderStyle.SizableToolWindow
        MinimizeBox = False
        MaximizeBox = False
        ShowInTaskbar = False
        TopMost = True
        StartPosition = FormStartPosition.Manual
        AutoScaleMode = AutoScaleMode.Dpi
        AutoScaleDimensions = New SizeF(96, 96)
        Font = New Font("Segoe UI", 9.0F)
        _bold = New Font(Font, FontStyle.Bold)
        _summary.Font = _bold
        MinimumSize = New Size(340, 222)
        ClientSize = New Size(348, 352)
        Padding = New Padding(6)

        Const oroHeight = 42
        Dim layout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 3, .RowCount = 4}
        For i = 1 To 3
            layout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F / 3))
        Next
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 40))
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, oroHeight))
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 40))
        Dim header As New TableLayoutPanel With {.Dock = DockStyle.Fill, .Margin = Padding.Empty, .ColumnCount = 3, .RowCount = 1}
        header.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        header.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        header.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 94))
        Dim dashboardButton As New ModernButton With {.Dock = DockStyle.Fill, .Text = "Dashboard"}
        header.Controls.Add(_summary, 0, 0)
        header.Controls.Add(_problems, 1, 0)
        header.Controls.Add(dashboardButton, 2, 0)
        layout.Controls.Add(header, 0, 0)
        layout.SetColumnSpan(header, 3)
        Dim body As New Panel With {.Dock = DockStyle.Fill, .Tag = "card"}
        body.Controls.AddRange({_rows, _empty})
        layout.Controls.Add(body, 0, 1)
        layout.SetColumnSpan(body, 3)
        Dim totals As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 2, .Tag = "card"}
        For i = 1 To 2
            totals.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
            totals.RowStyles.Add(New RowStyle(SizeType.Percent, 50))
        Next
        AddOroColumn(totals, 0, _balanceTitle, _balance, "Current Oro across open games with a recent balance.")
        AddOroColumn(totals, 1, _hourlyTitle, _hourly, "Combined net Oro per hour. Each game needs 30 seconds of readable balances.")
        layout.Controls.Add(totals, 0, 2)
        layout.SetColumnSpan(totals, 3)
        Dim startButton As New ModernButton With {.Dock = DockStyle.Fill, .Text = "Start all", .Tag = "primary"}
        Dim stopButton As New ModernButton With {.Dock = DockStyle.Fill, .Text = "Stop all", .Tag = "danger"}
        layout.Controls.Add(startButton, 0, 3)
        layout.Controls.Add(_pause, 1, 3)
        layout.Controls.Add(stopButton, 2, 3)
        Controls.Add(layout)
        UiTheme.Apply(Me)
        _tips.SetToolTip(startButton, "Start all open games.")
        _tips.SetToolTip(_summary, "Verified characters in responsive games, out of all open and saved slots.")
        _tips.SetToolTip(_pause, "Pause or resume combat, buffs and text-trigger actions. Automatic healing and recovery stay active.")
        _tips.SetToolTip(stopButton, "Stop all games and pause automatic recovery (F10).")
        _tips.SetToolTip(dashboardButton, $"Open the full {BotName} dashboard.")
        AddHandler dashboardButton.Click, Sub() dashboard()
        AddHandler startButton.Click, Sub() startAll()
        AddHandler _pause.Click, Sub() togglePause()
        AddHandler stopButton.Click, Sub() stopAll()
        AddHandler _problems.CheckedChanged, Sub() RefreshRows()
        AddHandler _rows.DrawItem, AddressOf DrawGame
        AddHandler _rows.MouseMove, AddressOf DescribeGame
        AddHandler _rows.MouseClick, Sub(sender, e)
                                         If e.Button = MouseButtons.Left Then ActivateRow(RowAt(e.Location))
                                     End Sub
        AddHandler _rows.KeyDown, Sub(sender, e)
                                      If e.KeyCode <> Keys.Enter Then Return
                                      e.SuppressKeyPress = True
                                      ActivateRow(_rows.SelectedIndex)
                                  End Sub
        ResumeLayout(True)
        ' Keep seven two-line rows in the previously saved default window height.
        _rows.ItemHeight = 2 * Font.Height + LogicalToDeviceUnits(6)
        ClientSize = New Size(ClientSize.Width, 7 * _rows.ItemHeight + LogicalToDeviceUnits(98 + oroHeight))
        UpdateGames(_games, False)
        UpdateOro("—", "—", 0, 0, 0)
    End Sub

    Private Sub AddOroColumn(table As TableLayoutPanel, column As Integer, title As Label, amount As Label, tip As String)
        For Each field In {title, amount}
            field.Dock = DockStyle.Fill
            field.Margin = Padding.Empty
            field.AutoEllipsis = True
            _tips.SetToolTip(field, tip)
        Next
        title.TextAlign = ContentAlignment.BottomCenter
        title.Tag = "muted"
        amount.TextAlign = ContentAlignment.TopCenter
        amount.Font = _bold
        amount.Tag = "warning"
        table.Controls.Add(title, column, 0)
        table.Controls.Add(amount, column, 1)
    End Sub

    Friend Sub UpdateOro(total As String, hourly As String, balancesRead As Integer, ratesRead As Integer, openGames As Integer)
        _balanceTitle.Text = _balance.AccessibleName & If(balancesRead < openGames, $" ({balancesRead}/{openGames})", "")
        _hourlyTitle.Text = _hourly.AccessibleName & If(ratesRead < openGames, $" ({ratesRead}/{openGames})", "")
        _balance.Text = total
        _hourly.Text = hourly
    End Sub

    Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
        Get
            Return True
        End Get
    End Property

    <DllImport("dwmapi.dll")>
    Private Shared Function DwmSetWindowAttribute(window As IntPtr, attribute As Integer, ByRef value As Integer, size As Integer) As Integer
    End Function

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        ' Older Windows versions keep the native caption if dark captions are unavailable.
        Const immersiveDarkMode As Integer = 20
        Dim enabled = 1
        DwmSetWindowAttribute(Handle, immersiveDarkMode, enabled, 4)
    End Sub

    Friend Sub UpdateGames(games As IReadOnlyList(Of GameOverview), paused As Boolean)
        _games = games
        Dim online = games.Where(Function(game) game.Window IsNot Nothing AndAlso game.Online).Count()
        Dim problems = games.Where(Function(game) game.HasProblem).Count()
        _summary.Text = $"{online} / {games.Count} online"
        _problems.Text = $"Problems ({problems})"
        _problems.ForeColor = If(problems > 0, UiTheme.Warning, UiTheme.Muted)
        _pause.Text = If(paused, "Resume all", "Pause all")
        RefreshRows()
    End Sub

    Private Sub RefreshRows()
        ' Preserve the visible game and selection across status updates, even when a filtered row disappears.
        Dim top = _rows.TopIndex, selected = _rows.SelectedIndex
        Dim firstSlot = If(top >= 0 AndAlso top < _shown.Length, _shown(top).Slot, -1L)
        Dim selectedSlot = If(selected >= 0 AndAlso selected < _shown.Length, _shown(selected).Slot, -1L)
        _shown = _games.Where(Function(game) Not _problems.Checked OrElse game.HasProblem).ToArray()
        Dim labels = _shown.Select(Function(game) $"{game.Slot}  {game.Name}").ToArray()
        If Not _rows.Items.Cast(Of String)().SequenceEqual(labels) Then
            _rows.BeginUpdate()
            Try
                _rows.Items.Clear()
                _rows.Items.AddRange(labels)
                _rows.SelectedIndex = Array.FindIndex(_shown, Function(game) game.Slot = selectedSlot)
                If _shown.Length > 0 Then _rows.TopIndex = Math.Max(0, Array.FindIndex(_shown, Function(game) game.Slot = firstSlot))
            Finally
                _rows.EndUpdate()
            End Try
            _tips.SetToolTip(_rows, Nothing)
        End If
        _empty.Text = If(_problems.Checked, "No problems", "No games yet")
        _empty.Visible = _shown.Length = 0
        _rows.Visible = _shown.Length > 0
        _rows.Invalidate()
    End Sub

    Private Sub ActivateRow(index As Integer)
        If index >= 0 AndAlso index < _shown.Length AndAlso _shown(index).Window IsNot Nothing Then _activateGame(_shown(index).Slot)
    End Sub

    Private Function RowAt(location As System.Drawing.Point) As Integer
        Dim index = _rows.IndexFromPoint(location)
        Return If(index >= 0 AndAlso index < _shown.Length AndAlso _rows.GetItemRectangle(index).Contains(location), index, -1)
    End Function

    Private Sub DescribeGame(sender As Object, e As MouseEventArgs)
        Dim index = RowAt(e.Location)
        Dim item = If(index >= 0, _shown(index), Nothing)
        _rows.Cursor = If(item?.Window Is Nothing, Cursors.Default, Cursors.Hand)
        Dim tip = If(item Is Nothing, "", String.Join(vbCrLf, {item.Name, item.Status, item.MapName, item.Alert}.
                     Where(Function(part) Not String.IsNullOrWhiteSpace(part))))
        If tip <> _tips.GetToolTip(_rows) Then _tips.SetToolTip(_rows, tip)
    End Sub

    Private Sub DrawGame(sender As Object, e As DrawItemEventArgs)
        If e.Index < 0 OrElse e.Index >= _shown.Length Then Return
        Dim game = _shown(e.Index), rect = e.Bounds, pad = LogicalToDeviceUnits(8)
        Dim accent = If(game.Accent.IsEmpty, UiTheme.Muted, game.Accent)
        Dim background = If((e.State And DrawItemState.Selected) <> 0, UiTheme.Raised, UiTheme.Surface)
        Dim ink = If(UiTheme.ContrastRatio(accent, background) >= 4.5, accent, UiTheme.Text)
        Using fill As New SolidBrush(background), stripe As New SolidBrush(accent), line As New Pen(UiTheme.Canvas)
            e.Graphics.FillRectangle(fill, rect)
            e.Graphics.FillRectangle(stripe, rect.Left, rect.Top + pad, LogicalToDeviceUnits(3), rect.Height - 2 * pad)
            e.Graphics.DrawLine(line, rect.Left, rect.Bottom - 1, rect.Right, rect.Bottom - 1)
        End Using
        Const flags = TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix
        Dim slotWidth = LogicalToDeviceUnits(37), rightWidth = Math.Min(rect.Width \ 3, LogicalToDeviceUnits(98))
        Dim slotRect As New Rectangle(rect.X + pad, rect.Y, slotWidth, rect.Height)
        TextRenderer.DrawText(e.Graphics, game.Slot.ToString(), _bold, slotRect, ink, flags Or TextFormatFlags.HorizontalCenter)
        Dim left = slotRect.Right, middle = rect.Right - rightWidth - pad, half = rect.Height \ 2
        Dim title As New Rectangle(left, rect.Top + 1, middle - left, half)
        Dim detail As New Rectangle(left, rect.Top + half - 1, middle - left, half)
        Dim name = If(String.IsNullOrWhiteSpace(game.Name), $"Game {game.Slot}", game.Name)
        Dim status = If(String.IsNullOrWhiteSpace(game.Alert), game.Status, game.Alert)
        TextRenderer.DrawText(e.Graphics, name, _bold, title, If(game.Window Is Nothing, UiTheme.Muted, UiTheme.Text), flags)
        TextRenderer.DrawText(e.Graphics, status, Font, detail, ink, flags)
        Dim mapRect As New Rectangle(middle, title.Y, rightWidth, half)
        TextRenderer.DrawText(e.Graphics, game.MapName, Font, mapRect, UiTheme.Muted, flags Or TextFormatFlags.Right)
        If game.Hp.HasValue AndAlso game.Window IsNot Nothing Then
            Dim hpInk = If(game.Hp.Value <= 30, UiTheme.Health, UiTheme.Success)
            TextRenderer.DrawText(e.Graphics, $"{game.Hp.Value}% HP", Font, New Rectangle(middle, detail.Y, rightWidth, half),
                                  hpInk, flags Or TextFormatFlags.Right)
        End If
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _tips.Dispose()
            _bold?.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
