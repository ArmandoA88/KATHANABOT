Imports System.Globalization

Friend NotInheritable Class SessionPage
    Inherits TabPage

    Private ReadOnly _tracker As SessionStatistics
    Private ReadOnly _heading As New Label With {.AutoSize = True, .Anchor = AnchorStyles.Left, .Tag = "accent"}
    Private ReadOnly _filter As New ModernComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 212,
        .AccessibleName = "Filter session by character", .Anchor = AnchorStyles.Right}
    Private ReadOnly _historyTitle As New Label With {.AutoSize = True, .Tag = "accent", .Margin = New Padding(3, 10, 3, 4)}
    Private ReadOnly _totals As New SessionGrid(Of SessionStatistics.Totals)("Character statistics")
    Private ReadOnly _history As New SessionGrid(Of SessionStatistics.HistoryEntry)("Session event history")
    Private _updating As Boolean
    Private _characterVersion As Long = -1
    Private _shownVersion As Long = -1
    Private _selected As SessionStatistics.Totals
    Friend Event CharacterActivated(character As SessionStatistics.Totals)

    Friend Sub New(tracker As SessionStatistics)
        MyBase.New("Session")
        _tracker = tracker
        Dim reset As New ModernButton With {.Text = "Reset session", .AutoSize = True, .Anchor = AnchorStyles.Right}
        Dim header As New TableLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True, .ColumnCount = 3, .RowCount = 1}
        header.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        header.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        header.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        header.Controls.Add(_heading, 0, 0)
        header.Controls.Add(_filter, 1, 0)
        header.Controls.Add(reset, 2, 0)

        _totals.AddField("Character", 142, Function(row) row.Name, "Sort by character name", comparer:=StringComparer.CurrentCultureIgnoreCase)
        _totals.AddField("Farming", 75, Function(row) row.FarmingMs, "Time actively farming")
        _totals.AddField("Recovery", 83, Function(row) row.RecoveringMs, "Time recovering instead of farming")
        _totals.AddField("EXP gain", 72, Function(row) row.Experience, "Confirmed percentage points gained, including level changes",
                         missing:=Function(row) Not row.Experience.HasValue)
        _totals.AddField("Oro earned", 90, Function(row) row.OroEarned, "Sum of positive balance changes during each connection",
                         missing:=Function(row) Not row.OroEarned.HasValue)
        _totals.AddField("Potions", 66, Function(row) row.Potions, "Successful critical health key sends")
        _totals.AddField("Deaths", 58, Function(row) row.Deaths)
        _totals.AddField("Returns", 72, Function(row) (row.ReturnsCompleted, row.ReturnsStarted), "Sort by completed returns, then started returns")
        _totals.AddField("Failed", 55, Function(row) row.ReturnsFailed, "Failed returns")
        _totals.AddField("Disconnects", 96, Function(row) row.Disconnects)
        _totals.AddField("Crashes", 68, Function(row) row.Crashes)
        _totals.AddField("Loot", 64, Function(row) row.LootCount, "Units of watched items collected this session")
        _totals.AddField("Last loot", 140, Function(row) row.LastLoot)
        _history.AddField("Local time", 132, Function(entry) entry.At)
        _history.AddField("Character", 160, Function(entry) entry.Character.Name, comparer:=StringComparer.CurrentCultureIgnoreCase)
        _history.AddField("Event", 146, Function(entry) EventText(entry.Kind), comparer:=StringComparer.CurrentCultureIgnoreCase)
        _history.AddField("Details", 220, Function(entry) entry.Detail, weight:=450, comparer:=StringComparer.CurrentCultureIgnoreCase)
        _history.SetSort(0, SortOrder.Descending)
        AddHandler _totals.CellMouseDoubleClick, AddressOf OpenCharacter
        AddHandler _history.CellMouseDoubleClick, AddressOf OpenCharacter
        AddHandler _totals.SortChanged, AddressOf RefreshStatistics
        AddHandler _history.SortChanged, Sub()
            _shownVersion = -1
            RefreshStatistics()
        End Sub

        Dim body As New TableLayoutPanel With {.Dock = DockStyle.Fill, .Padding = New Padding(12, 8, 12, 0),
            .ColumnCount = 1, .RowCount = 5}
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
            If MessageBox.Show(Me, "Clear all character statistics and history for this session? Saved Valuable Loot history stays on disk.", "Reset session",
                               MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
            _tracker.Reset()
            RefreshStatistics()
        End Sub
        UiTheme.Apply(Me)
    End Sub

    Private Sub OpenCharacter(sender As Object, e As DataGridViewCellMouseEventArgs)
        If e.Button <> MouseButtons.Left OrElse e.RowIndex < 0 OrElse e.ColumnIndex < 0 Then Return
        ' Both grids can reorder or filter their rows while the session runs.
        Dim item = DirectCast(sender, DataGridView).Rows(e.RowIndex).Tag
        Dim character = If(TryCast(item, SessionStatistics.Totals), TryCast(item, SessionStatistics.HistoryEntry)?.Character)
        If character IsNot Nothing Then RaiseEvent CharacterActivated(character)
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
            Dim rows = _totals.SetRows(If(selected Is Nothing, all, New SessionStatistics.Totals() {selected}))
            _heading.Text = If(all.Length = 0, "Waiting for character activity", $"Session since {_tracker.StartedAt:g}")
            For i = 0 To rows.Length - 1
                Dim item = rows(i)
                Dim cells = {item.ToString(), Duration(item.FarmingMs), Duration(item.RecoveringMs),
                    If(item.Experience.HasValue, $"{item.Experience.Value:N0} pp", "—"),
                    If(item.OroEarned.HasValue, item.OroEarned.Value.ToString("N0", CultureInfo.InvariantCulture), "—"),
                    item.Potions.ToString(), item.Deaths.ToString(), $"{item.ReturnsCompleted} / {item.ReturnsStarted}",
                    item.ReturnsFailed.ToString(), item.Disconnects.ToString(), item.Crashes.ToString(),
                    item.LootCount.ToString("N0"), item.LastLoot}
                _totals.UpdateValues(i, cells)
                _totals.Rows(i).Cells(0).Style.ForeColor = If(item.Recovering, UiTheme.Warning, If(item.Farming, UiTheme.Success, UiTheme.Muted))
            Next
            If _shownVersion = _tracker.HistoryVersion AndAlso _selected Is selected Then Return
            _selected = selected
            _shownVersion = _tracker.HistoryVersion
            Dim events = _history.SetRows(_tracker.History.Where(Function(entry) selected Is Nothing OrElse entry.Character Is selected))
            _historyTitle.Text = If(events.Length = 0, "Activity history  ·  No events yet", $"Activity history  ·  {events.Length} most recent")
            For i = 0 To events.Length - 1
                Dim entry = events(i)
                Dim label = EventText(entry.Kind)
                If entry.Count > 1 Then label &= $" ×{entry.Count}"
                _history.UpdateValues(i, {entry.At.ToString("MMM d  HH:mm:ss"), entry.Character.ToString(), label, entry.Detail})
                _history.Rows(i).Cells(2).Style.ForeColor = EventColor(entry.Kind)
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
            Case SessionEvent.Loot
                Return "Valuable loot"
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
            Case SessionEvent.ReturnCompleted, SessionEvent.Loot
                Return UiTheme.Success
            Case Else
                Return UiTheme.AccentInk
        End Select
    End Function

    Friend NotInheritable Class SessionGrid(Of T As Class)
        Inherits DataGridView

        Friend Event SortChanged()
        Private ReadOnly _fields As New List(Of (First As SortOrder, Order As Func(Of IEnumerable(Of T), Boolean, IEnumerable(Of T))))
        Private _sortIndex As Integer = -1
        Private _sortChanged As Boolean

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

        Friend Sub AddField(Of TKey)(title As String, minimum As Integer, key As Func(Of T, TKey),
                                    Optional hint As String = "", Optional weight As Integer = 0,
                                    Optional comparer As IComparer(Of TKey) = Nothing, Optional missing As Func(Of T, Boolean) = Nothing)
            Columns.Add(New DataGridViewTextBoxColumn With {.HeaderText = title, .ToolTipText = hint,
                .MinimumWidth = LogicalToDeviceUnits(minimum), .FillWeight = If(weight > 0, weight, minimum),
                .SortMode = DataGridViewColumnSortMode.Programmatic})
            ' Stable ordering keeps ties in the tracker's original slot or event order.
            Dim order As Func(Of IEnumerable(Of T), Boolean, IEnumerable(Of T)) =
                Function(source, descending)
                    If missing Is Nothing Then Return If(descending, source.OrderByDescending(key, comparer), source.OrderBy(key, comparer))
                    Dim presentFirst = source.OrderBy(missing)
                    Return If(descending, presentFirst.ThenByDescending(key, comparer), presentFirst.ThenBy(key, comparer))
                End Function
            _fields.Add((If(GetType(TKey) Is GetType(String), SortOrder.Ascending, SortOrder.Descending), order))
        End Sub

        Friend Sub SetSort(index As Integer, direction As SortOrder)
            If _sortIndex >= 0 Then Columns(_sortIndex).HeaderCell.SortGlyphDirection = SortOrder.None
            _sortIndex = index
            Columns(index).HeaderCell.SortGlyphDirection = direction
            _sortChanged = True
            RaiseEvent SortChanged()
        End Sub

        Protected Overrides Sub OnColumnHeaderMouseClick(e As DataGridViewCellMouseEventArgs)
            MyBase.OnColumnHeaderMouseClick(e)
            If e.Button <> MouseButtons.Left OrElse e.ColumnIndex < 0 Then Return
            Dim direction = _fields(e.ColumnIndex).First
            If e.ColumnIndex = _sortIndex Then
                direction = If(Columns(_sortIndex).HeaderCell.SortGlyphDirection = SortOrder.Ascending, SortOrder.Descending, SortOrder.Ascending)
            End If
            SetSort(e.ColumnIndex, direction)
        End Sub

        Protected Overrides Sub OnCellPainting(e As DataGridViewCellPaintingEventArgs)
            MyBase.OnCellPainting(e)
            If e.Handled OrElse e.RowIndex <> -1 OrElse _sortIndex < 0 OrElse e.ColumnIndex <> _sortIndex Then Return
            ' The default header omits its arrow on narrow columns such as Deaths and Failed.
            e.PaintBackground(e.ClipBounds, False)
            Dim bounds = e.CellBounds, pad = LogicalToDeviceUnits(4)
            Dim x = bounds.Right - 2 * pad, y = bounds.Top + bounds.Height \ 2
            Dim textBox As New Rectangle(bounds.Left + pad, bounds.Top, bounds.Width - 4 * pad, bounds.Height)
            TextRenderer.DrawText(e.Graphics, CStr(e.FormattedValue), e.CellStyle.Font, textBox, UiTheme.AccentInk,
                                  TextFormatFlags.NoPadding Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis)
            Dim tip = If(Columns(_sortIndex).HeaderCell.SortGlyphDirection = SortOrder.Ascending, -1, 1) * (pad \ 2)
            Using ink As New SolidBrush(UiTheme.AccentInk)
                e.Graphics.FillPolygon(ink, {New Drawing.Point(x - pad, y - tip), New Drawing.Point(x + pad, y - tip), New Drawing.Point(x, y + tip)})
            End Using
            e.Handled = True
        End Sub

        Friend Function SetRows(source As IEnumerable(Of T), Optional start As Integer = 0, Optional limit As Integer = Integer.MaxValue) As T()
            If _sortIndex >= 0 Then
                source = _fields(_sortIndex).Order(source, Columns(_sortIndex).HeaderCell.SortGlyphDirection = SortOrder.Descending)
            End If
            Dim items = source.Skip(start).Take(limit).ToArray()
            ' Keep the highlighted record and the user's place as live counters or new events move rows.
            Dim current = TryCast(CurrentRow?.Tag, T)
            Dim top = FirstDisplayedScrollingRowIndex, horizontal = HorizontalScrollingOffset
            Dim anchor = If(Not _sortChanged AndAlso top > 0, TryCast(Rows(top).Tag, T), Nothing)
            RowCount = items.Length
            For i = 0 To items.Length - 1
                Rows(i).Tag = items(i)
                If items(i) Is current AndAlso CurrentCell IsNot Nothing AndAlso CurrentCell.RowIndex <> i Then
                    CurrentCell = Rows(i).Cells(CurrentCell.ColumnIndex)
                End If
            Next
            If items.Length > 0 AndAlso DisplayedRowCount(False) > 0 Then
                Dim first = If(anchor Is Nothing, 0, Array.IndexOf(items, anchor))
                If first >= 0 AndAlso FirstDisplayedScrollingRowIndex <> first Then FirstDisplayedScrollingRowIndex = first
                If HorizontalScrollingOffset <> horizontal Then HorizontalScrollingOffset = horizontal
            End If
            _sortChanged = False
            Return items
        End Function

        Friend Sub UpdateValues(index As Integer, values As String())
            Dim row = Rows(index)
            For i = 0 To values.Length - 1
                If Not Object.Equals(row.Cells(i).Value, values(i)) Then row.Cells(i).Value = values(i)
            Next
        End Sub
    End Class
End Class
