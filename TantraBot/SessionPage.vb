Imports System.Globalization

Friend NotInheritable Class SessionPage
    Inherits TabPage

    Private ReadOnly _tracker As SessionStatistics
    Private ReadOnly _heading As New Label With {.AutoSize = True, .Anchor = AnchorStyles.Left, .Tag = "accent"}
    Private ReadOnly _filter As New ModernComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 212,
        .AccessibleName = "Filter session by character", .Anchor = AnchorStyles.Right}
    Private ReadOnly _historyTitle As New Label With {.AutoSize = True, .Tag = "accent", .Margin = New Padding(3, 10, 3, 4)}
    Private ReadOnly _totals As New SessionGrid("Character statistics")
    Private ReadOnly _history As New SessionGrid("Session event history")
    Private _updating As Boolean
    Private _characterVersion As Long = -1
    Private _shownVersion As Long = -1
    Private _selected As SessionStatistics.Totals

    Friend Sub New(tracker As SessionStatistics)
        MyBase.New("Session")
        _tracker = tracker
        Padding = New Padding(12, 8, 12, 10)
        Dim reset As New ModernButton With {.Text = "Reset session", .AutoSize = True, .Anchor = AnchorStyles.Right}
        Dim header As New TableLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True, .ColumnCount = 3, .RowCount = 1}
        header.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        header.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        header.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        header.Controls.Add(_heading, 0, 0)
        header.Controls.Add(_filter, 1, 0)
        header.Controls.Add(reset, 2, 0)

        _totals.AddField("Character", 142)
        _totals.AddField("Farming", 75, "Time actively farming")
        _totals.AddField("Recovery", 83, "Time recovering instead of farming")
        _totals.AddField("EXP gain", 72, "Confirmed percentage points gained, including level changes")
        _totals.AddField("Oro earned", 90, "Sum of positive balance changes during each connection")
        _totals.AddField("Potions", 66, "Successful critical health key sends")
        _totals.AddField("Deaths", 58)
        _totals.AddField("Returns", 72, "Completed returns / started returns")
        _totals.AddField("Failed", 55, "Failed returns")
        _totals.AddField("Disconnects", 96)
        _totals.AddField("Crashes", 68)
        _history.AddField("Local time", 132)
        _history.AddField("Character", 160)
        _history.AddField("Event", 146)
        _history.AddField("Details", 220, weight:=450)

        Dim body As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 5}
        body.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        For Each style In {New RowStyle(SizeType.AutoSize), New RowStyle(SizeType.Percent, 43),
                          New RowStyle(SizeType.AutoSize), New RowStyle(SizeType.AutoSize), New RowStyle(SizeType.Percent, 57)}
            body.RowStyles.Add(style)
        Next
        body.Controls.Add(header, 0, 0)
        body.Controls.Add(_totals, 0, 1)
        body.Controls.Add(New Label With {.Dock = DockStyle.Fill, .AutoSize = True, .Tag = "muted",
            .Text = "Returns show completed / started. Oro counts balance increases. Potions count critical health key sends."}, 0, 2)
        body.Controls.Add(_historyTitle, 0, 3)
        body.Controls.Add(_history, 0, 4)
        Controls.Add(body)
        AddHandler _filter.SelectedIndexChanged, Sub() RefreshStatistics()
        AddHandler VisibleChanged, Sub() RefreshStatistics()
        AddHandler reset.Click, Sub()
            If MessageBox.Show(Me, "Clear all character statistics and history for this session?", "Reset session",
                               MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
            _tracker.Reset()
            RefreshStatistics()
        End Sub
        UiTheme.Apply(Me)
    End Sub

    Friend Sub RefreshStatistics()
        If _updating OrElse Not Visible OrElse IsDisposed OrElse Disposing Then Return
        _updating = True
        Try
            Dim all = _tracker.Characters.ToArray()
            If _characterVersion <> _tracker.CharacterVersion Then
                Dim keep = TryCast(_filter.SelectedItem, SessionStatistics.Totals)
                _characterVersion = _tracker.CharacterVersion
                _filter.Items.Clear()
                _filter.Items.Add("All characters")
                For Each item In all
                    _filter.Items.Add(item)
                Next
                _filter.SelectedIndex = If(keep Is Nothing, 0, 1 + Array.FindIndex(all,
                    Function(row) row.Slot = keep.Slot AndAlso row.Name = keep.Name))
            End If
            Dim selected = TryCast(_filter.SelectedItem, SessionStatistics.Totals)
            Dim rows = If(selected Is Nothing, all, New SessionStatistics.Totals() {selected})
            _heading.Text = If(all.Length = 0, "Waiting for character activity", $"Session since {_tracker.StartedAt:g}")
            _totals.RowCount = rows.Length
            For i = 0 To rows.Length - 1
                Dim item = rows(i)
                Dim cells = {item.ToString(), Duration(item.FarmingMs), Duration(item.RecoveringMs),
                    If(item.Experience.HasValue, $"{item.Experience.Value:N0} pp", "—"),
                    If(item.OroEarned.HasValue, item.OroEarned.Value.ToString("N0", CultureInfo.InvariantCulture), "—"),
                    item.Potions.ToString(), item.Deaths.ToString(), $"{item.ReturnsCompleted} / {item.ReturnsStarted}",
                    item.ReturnsFailed.ToString(), item.Disconnects.ToString(), item.Crashes.ToString()}
                _totals.UpdateValues(i, cells)
                _totals.Rows(i).Cells(0).Style.ForeColor = If(item.Recovering, UiTheme.Warning, If(item.Farming, UiTheme.Success, UiTheme.Muted))
            Next
            If _shownVersion = _tracker.HistoryVersion AndAlso _selected Is selected Then Return
            _selected = selected
            _shownVersion = _tracker.HistoryVersion
            Dim events = _tracker.History.Where(Function(entry) selected Is Nothing OrElse entry.Character Is selected).ToArray()
            _historyTitle.Text = If(events.Length = 0, "Activity history  ·  No events yet", $"Activity history  ·  {events.Length} most recent")
            Dim top = _history.FirstDisplayedScrollingRowIndex
            Dim anchor = If(top > 0, _history.Rows(top).Tag, Nothing)
            _history.RowCount = events.Length
            For i = 0 To events.Length - 1
                Dim entry = events(i)
                _history.Rows(i).Tag = entry
                Dim label = EventText(entry.Kind)
                If entry.Count > 1 Then label &= $" ×{entry.Count}"
                _history.UpdateValues(i, {entry.At.ToString("MMM d  HH:mm:ss"), entry.Character.ToString(), label, entry.Detail})
                _history.Rows(i).Cells(2).Style.ForeColor = EventColor(entry.Kind)
                If anchor Is entry AndAlso _history.DisplayedRowCount(False) > 0 Then _history.FirstDisplayedScrollingRowIndex = i
            Next
        Finally
            _updating = False
        End Try
    End Sub

    Private Shared Function Duration(milliseconds As Long) As String
        Dim elapsed = TimeSpan.FromMilliseconds(milliseconds)
        Return $"{milliseconds \ 3600000:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}"
    End Function

    Private Shared Function EventText(kind As SessionEvent) As String
        Select Case kind
            Case SessionEvent.Death
                Return "Death"
            Case SessionEvent.ReturnStarted
                Return "Return started"
            Case SessionEvent.ReturnCompleted
                Return "Farm reached"
            Case SessionEvent.ReturnFailed
                Return "Return failed"
            Case SessionEvent.Disconnected
                Return "Disconnected"
            Case SessionEvent.Crashed
                Return "Game crashed"
            Case SessionEvent.Potion
                Return "Critical health key"
            Case SessionEvent.Gains
                Return "Gains"
            Case Else
                Return "Activity"
        End Select
    End Function

    Private Shared Function EventColor(kind As SessionEvent) As Color
        Select Case kind
            Case SessionEvent.Death, SessionEvent.ReturnFailed, SessionEvent.Crashed
                Return UiTheme.Health
            Case SessionEvent.Disconnected, SessionEvent.Potion
                Return UiTheme.Warning
            Case SessionEvent.ReturnCompleted
                Return UiTheme.Success
            Case Else
                Return UiTheme.AccentInk
        End Select
    End Function

    Private NotInheritable Class SessionGrid
        Inherits DataGridView

        Friend Sub New(label As String)
            AccessibleName = label
            Dock = DockStyle.Fill
            DoubleBuffered = True
            BackgroundColor = UiTheme.Canvas
            BorderStyle = BorderStyle.None
            EnableHeadersVisualStyles = False
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None
            ColumnHeadersDefaultCellStyle = New DataGridViewCellStyle With {.BackColor = UiTheme.Raised, .ForeColor = UiTheme.Text,
                .SelectionBackColor = UiTheme.Raised, .SelectionForeColor = UiTheme.Text}
            DefaultCellStyle = New DataGridViewCellStyle With {.BackColor = UiTheme.Canvas, .ForeColor = UiTheme.Text,
                .SelectionBackColor = UiTheme.Tint(UiTheme.Accent, 0.28), .SelectionForeColor = UiTheme.Text}
            AlternatingRowsDefaultCellStyle.BackColor = UiTheme.Surface
            GridColor = UiTheme.Border
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal
            AllowUserToAddRows = False
            AllowUserToDeleteRows = False
            AllowUserToResizeRows = False
            RowHeadersVisible = False
            [ReadOnly] = True
            MultiSelect = False
            SelectionMode = DataGridViewSelectionMode.FullRowSelect
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            ColumnHeadersHeight = LogicalToDeviceUnits(32)
            RowTemplate.Height = LogicalToDeviceUnits(28)
        End Sub

        Friend Sub AddField(title As String, minimum As Integer, Optional hint As String = "", Optional weight As Integer = 0)
            Columns.Add(New DataGridViewTextBoxColumn With {.HeaderText = title, .ToolTipText = hint,
                .MinimumWidth = LogicalToDeviceUnits(minimum), .FillWeight = If(weight > 0, weight, minimum),
                .SortMode = DataGridViewColumnSortMode.NotSortable})
        End Sub

        Friend Sub UpdateValues(index As Integer, values As String())
            Dim row = Rows(index)
            For i = 0 To values.Length - 1
                If Not Object.Equals(row.Cells(i).Value, values(i)) Then row.Cells(i).Value = values(i)
            Next
        End Sub
    End Class
End Class
