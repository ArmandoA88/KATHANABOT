Imports System.IO
Imports GameWindow = TantraBot.LauncherWindowNumbering.NumberedLauncher

Friend NotInheritable Class LootPage
    Inherits TabPage

    Private ReadOnly _windows As Func(Of GameWindow())
    Private ReadOnly _apply As Action(Of LootOptions)
    Private ReadOnly _track As New CheckBox With {.Text = "Track pickups", .AutoSize = True}
    Private ReadOnly _verify As New CheckBox With {.Text = "Verify visible bags", .AutoSize = True}
    Private ReadOnly _alerts As New CheckBox With {.Text = "Show alerts", .AutoSize = True}
    Private ReadOnly _hover As New CheckBox With {.Text = "Auto-hover items", .AutoSize = True}
    Private ReadOnly _minimum As New UpgradeSelector With {.Width = 82, .DropDownStyle = ComboBoxStyle.DropDownList,
        .AccessibleName = "Minimum upgrade for all items"}
    Private ReadOnly _clearDay As ModernButton = ButtonFor("Clear day…")
    Private ReadOnly _clearAll As ModernButton = ButtonFor("Clear all…")
    Private ReadOnly _hint As New Label With {.AutoSize = True, .Tag = "muted", .Anchor = AnchorStyles.Left}
    Private ReadOnly _error As New Label With {.AutoSize = True, .Visible = False, .Dock = DockStyle.Bottom, .Tag = "health"}
    Private ReadOnly _list As New SessionPage.SessionGrid(Of LootItem)("Shared loot watchlist")
    Private ReadOnly _events As New SessionPage.SessionGrid(Of LootEntry)("Daily loot history")
    Private ReadOnly _day As New DateTimePicker With {.Format = DateTimePickerFormat.Short, .Width = 132, .AccessibleName = "Loot date"}
    Private ReadOnly _people As New ModernComboBox With {.Width = 165, .DropDownStyle = ComboBoxStyle.DropDownList, .AccessibleName = "Loot character"}
    Private ReadOnly _find As New TextBox With {.PlaceholderText = "Search items", .Width = 150, .AccessibleName = "Search items"}
    Private ReadOnly _summary As New Label With {.AutoSize = True, .Tag = "accent", .Anchor = AnchorStyles.Left}
    Private ReadOnly _prev As ModernButton = ButtonFor("Previous")
    Private ReadOnly _next As ModernButton = ButtonFor("Next")
    Private ReadOnly _export As ModernButton = ButtonFor("Export CSV…")
    Private ReadOnly _tabs As New ModernTabControl With {.Dock = DockStyle.Fill}
    Private ReadOnly _selectionActions As ModernButton()
    Private _store As LootStore
    Private _config As New LootOptions()
    Private _updating, _reading As Boolean
    Private _history As LootEntry() = {}
    Private _filtered As LootEntry() = {}
    Private _shownDay, _lastToday As DateTime
    Private _version As Long = -1
    Private _historyGeneration As Long
    Private _start As Integer
    Private _nextRefresh As Long
    Private Const PageSize As Integer = 150

    Private Class UpgradeSelector
        Inherits ModernComboBox
        Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
            If DroppedDown Then MyBase.OnMouseWheel(e)
        End Sub
    End Class

    Private Shared Function ButtonFor(caption As String) As ModernButton
        Return New ModernButton With {.AutoSize = True, .Text = caption, .Anchor = AnchorStyles.Left}
    End Function

    Private Shared Function Toolbar(ParamArray children As Control()) As FlowLayoutPanel
        Dim panel As New FlowLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .Padding = New Padding(4, 2, 4, 2)}
        For Each child In children
            child.Anchor = AnchorStyles.Left
            panel.Controls.Add(child)
        Next
        Return panel
    End Function

    Friend Sub New(windows As Func(Of GameWindow()), apply As Action(Of LootOptions))
        MyBase.New("Valuable Loot")
        _windows = windows
        _apply = apply
        Dim watch As New TabPage("Shared watchlist")
        Dim history As New TabPage("Daily history")
        Dim add = ButtonFor("Add item…"), edit = ButtonFor("Edit…"), mark = ButtonFor("Mark item…"), remove = ButtonFor("Remove")
        add.Tag = "primary"
        _list.AddField("Item name", 145, Function(row) row.Name, weight:=230)
        _list.AddField("Tracking", 82, Function(row) row.Enabled)
        _list.AddField("Sound", 70, Function(row) row.Sound)
        _list.AddField("Inventory check", 144, Function(row) Verification(row))
        AddHandler _list.SortChanged, AddressOf RenderItems
        watch.Controls.Add(_list)
        _minimum.Items.Add("Off")
        For level = 1 To 15
            _minimum.Items.Add($"+{level}")
        Next
        watch.Controls.Add(Toolbar(add, edit, mark, remove, New Label With {.Text = "All upgrades from", .AutoSize = True,
            .Margin = New Padding(16, 0, 0, 0)}, _minimum))
        watch.Controls.Add(Toolbar(_track, _verify, _hover, _alerts, _hint))
        watch.Controls.Add(New Label With {.Dock = DockStyle.Bottom, .AutoSize = True, .Padding = New Padding(6), .Tag = "muted",
            .Text = "The minimum also applies to unlisted items. Keep bags open in background games for auto-hover."})
        AddHandler add.Click, Sub() EditItem(Nothing, False)
        AddHandler edit.Click, Sub() EditItem(SelectedItem(), False)
        AddHandler mark.Click, Sub() EditItem(SelectedItem(), True)
        AddHandler remove.Click, Sub() RemoveItem()
        AddHandler _list.CellDoubleClick, Sub(s, e)
            If e.RowIndex >= 0 Then EditItem(SelectedItem(), False)
        End Sub
        _selectionActions = {edit, mark, remove}
        AddHandler _list.CurrentCellChanged, AddressOf UpdateSelection
        UpdateSelection()
        AddHandler _minimum.SelectedIndexChanged, Sub()
            If Not _updating Then SaveChanges(_config.Items)
        End Sub
        For Each toggle In {_track, _verify, _alerts, _hover}
            AddHandler toggle.CheckedChanged, Sub()
                If Not _updating Then SaveChanges(_config.Items)
            End Sub
        Next

        Dim today = ButtonFor("Today")
        _events.AddField("Local time", 90, Function(row) row.Acquired)
        _events.AddField("Character", 125, Function(row) row.Character)
        _events.AddField("Item", 136, Function(row) row.Item, weight:=180)
        _events.AddField("Qty", 56, Function(row) row.Quantity)
        _events.AddField("Upgrade", 84, Function(row) row.Upgrade)
        _events.AddField("Status", 114, Function(row) row.Evidence)
        _events.SetSort(0, SortOrder.Descending)
        _people.Items.Add("All characters")
        _people.SelectedIndex = 0
        history.Controls.Add(_events)
        _clearDay.Tag = "danger"
        _clearAll.Tag = "danger"
        history.Controls.Add(Toolbar(_prev, _next, _summary, _clearDay, _clearAll))
        history.Controls.Add(Toolbar(_day, today, _people, _find, _export))
        AddHandler _events.SortChanged, Sub() FilterHistory()
        AddHandler _day.ValueChanged, Sub()
            _history = {}
            _shownDay = DateTime.MinValue
            FilterHistory()
            RefreshHistory()
        End Sub
        AddHandler today.Click, Sub() _day.Value = DateTime.Now
        AddHandler _people.SelectedIndexChanged, Sub() FilterHistory()
        AddHandler _find.TextChanged, Sub() FilterHistory()
        AddHandler _prev.Click, Sub() RenderPage(_start - PageSize)
        AddHandler _next.Click, Sub() RenderPage(_start + PageSize)
        AddHandler _export.Click, Sub() ExportHistory()
        AddHandler _clearDay.Click, Sub() ClearHistory(_day.Value.Date)
        AddHandler _clearAll.Click, Sub() ClearHistory(Nothing)
        AddHandler history.VisibleChanged, Sub() RefreshHistory()
        _tabs.TabPages.AddRange({watch, history})
        AddHandler _error.TextChanged, Sub() _error.Visible = _error.Text.Length > 0
        Controls.Add(_tabs)
        Controls.Add(_error)
        _lastToday = DateTime.Today
    End Sub

    Friend Sub Initialize(store As LootStore, config As LootOptions)
        _store = store
        _config = config
        RestoreOptions()
        RenderItems()
    End Sub

    Friend Sub LoadFailed(reason As String)
        _tabs.Enabled = False
        _error.Text = "Watchlist unavailable. " & reason
    End Sub

    Private Sub RestoreOptions()
        _updating = True
        _track.Checked = _config.Track
        _verify.Checked = _config.VerifyInventory
        _alerts.Checked = _config.ShowAlerts
        _minimum.SelectedIndex = _config.MinimumUpgrade
        _hover.Checked = _config.CheckTooltips
        _updating = False
    End Sub

    Private Shared Function Verification(item As LootItem) As String
        If item.Icon Is Nothing Then Return "Messages only"
        Return If(item.Icon.Digits.IsEmpty, "Icon", "Icon + stack")
    End Function

    Private Function SelectedItem() As LootItem
        Return TryCast(_list.CurrentRow?.Tag, LootItem)
    End Function

    Private Sub UpdateSelection()
        For Each action In _selectionActions
            action.Enabled = SelectedItem() IsNot Nothing
        Next
    End Sub

    Private Sub RenderItems()
        Dim rows = _list.SetRows(_config.Items)
        For i = 0 To rows.Length - 1
            Dim item = rows(i)
            _list.UpdateValues(i, {item.Name,
                If(item.Enabled, "On", "Off"), If(item.Sound, "On", "Off"), Verification(item)})
            _list.Rows(i).Cells(0).Style.ForeColor = If(item.Enabled, UiTheme.AccentInk, UiTheme.Muted)
        Next
        If rows.Length > 0 AndAlso SelectedItem() Is Nothing Then _list.CurrentCell = _list.Rows(0).Cells(0)
        UpdateSelection()
        _hover.Enabled = _config.Track AndAlso _config.VerifyInventory AndAlso _config.MinimumUpgrade > 0
        Dim count = _config.EnabledItems().Length
        _hint.Text = If(_config.Track, If(count = 1, "1 named item", $"{count} named items"), "Tracking paused")
    End Sub

    Private Sub SaveChanges(items As List(Of LootItem))
        If _store Is Nothing Then Return
        Dim config As New LootOptions With {.Items = items, .Track = _track.Checked, .VerifyInventory = _verify.Checked, .ShowAlerts = _alerts.Checked,
            .MinimumUpgrade = _minimum.SelectedIndex, .CheckTooltips = _hover.Checked}
        Try
            _store.Save(config)
        Catch ex As Exception
            RestoreOptions()
            MessageBox.Show(Me, ex.Message, "Watchlist could not be saved", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End Try
        _config = config
        _apply(config)
        RenderItems()
    End Sub

    Private Sub EditItem(original As LootItem, pick As Boolean)
        Using editor As New LootItemEditor(If(original?.Copy(), New LootItem()), _windows(), pick)
            If editor.ShowDialog(Me) <> DialogResult.OK Then Return
            Dim items = _config.Items.ToList()
            If original Is Nothing Then
                items.Add(editor.Result)
            Else
                items(items.IndexOf(original)) = editor.Result
            End If
            SaveChanges(items)
        End Using
    End Sub

    Private Sub RemoveItem()
        Dim selected = SelectedItem()
        If selected Is Nothing Then Return
        If MessageBox.Show(Me, $"Remove {selected.Name} from every game's watchlist? History will be kept.", "Remove item",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
        SaveChanges(_config.Items.Where(Function(item) item IsNot selected).ToList())
    End Sub

    Friend Async Sub RefreshHistory()
        If IsDisposed OrElse Disposing OrElse _store Is Nothing OrElse Not Visible Then Return
        Dim failure = _store.Failure
        If failure <> _error.Text Then _error.Text = failure
        If _reading OrElse _tabs.SelectedIndex <> 1 Then Return
        If _lastToday <> DateTime.Today Then
            Dim follow = _day.Value.Date = _lastToday
            _lastToday = DateTime.Today
            If follow Then _day.Value = _lastToday
        End If
        Dim day = _day.Value.Date, version = _store.Version, generation = _historyGeneration
        If _shownDay = day AndAlso (day <> DateTime.Today OrElse _version = version OrElse Environment.TickCount64 < _nextRefresh) Then Return
        _reading = True
        _clearDay.Enabled = False
        _clearAll.Enabled = False
        Try
            Dim damaged As Integer
            Dim entries = Await Task.Run(Function() _store.ReadDay(day, damaged))
            If IsDisposed OrElse Disposing OrElse _day.Value.Date <> day OrElse generation <> _historyGeneration Then Return
            _shownDay = day
            _history = entries
            _version = version
            _nextRefresh = Environment.TickCount64 + 2000
            _damaged = damaged
            Dim keep = _people.Text
            _updating = True
            _people.Items.Clear()
            _people.Items.Add("All characters")
            For Each person In entries.Select(Function(row) PersonName(row)).Distinct().OrderBy(Function(name) name)
                _people.Items.Add(person)
            Next
            _people.SelectedIndex = Math.Max(0, _people.Items.IndexOf(keep))
            _updating = False
            FilterHistory(False)
        Catch ex As Exception
            If Not IsDisposed Then _error.Text = "Cannot read loot history. " & ex.Message
        Finally
            _reading = False
            _updating = False
            If Not IsDisposed Then
                _clearDay.Enabled = _history.Length > 0 OrElse _damaged > 0
                _clearAll.Enabled = True
            End If
        End Try
    End Sub

    Private _damaged As Integer
    Private Shared Function PersonName(entry As LootEntry) As String
        Return $"{entry.Slot} · {entry.Character}"
    End Function

    Private Sub FilterHistory(Optional first As Boolean = True)
        If _updating Then Return
        Dim search = LootMessages.Canonical(_find.Text)
        _filtered = _history.Where(Function(entry) (_people.SelectedIndex <= 0 OrElse PersonName(entry) = _people.Text) AndAlso
            LootMessages.Canonical(entry.Item).Contains(search)).ToArray()
        RenderPage(If(first, 0, _start))
    End Sub

    Private Sub RenderPage(start As Integer)
        _start = If(start < 0 OrElse start >= _filtered.Length, 0, start)
        _prev.Enabled = _start > 0
        _next.Enabled = _start + PageSize < _filtered.Length
        _export.Enabled = _filtered.Length > 0
        Dim rows = _events.SetRows(_filtered, _start, PageSize)
        For i = 0 To rows.Length - 1
            Dim row = rows(i)
            _events.UpdateValues(i, {row.Acquired.ToString("HH:mm:ss"), PersonName(row), row.Item,
                row.Quantity.ToString(), If(row.Upgrade > 0, $"+{row.Upgrade}", "—"), row.Evidence})
            _events.Rows(i).Cells(4).Style.ForeColor = If(row.Upgrade > 0, UiTheme.Warning, UiTheme.Muted)
            _events.Rows(i).Cells(5).Style.ForeColor = If(row.Verified > 0, UiTheme.Success, UiTheme.AccentInk)
        Next
        Dim total = _filtered.Sum(Function(row) CLng(row.Quantity))
        _summary.Text = If(total = 0, "No matching pickups", $"{_start + 1}–{_start + rows.Length} of {_filtered.Length}   ·   {total:N0} items") &
            If(_damaged > 0, $"   ·   Unreadable rows ({_damaged})", "")
    End Sub

    Private Sub ClearHistory(day As Date?)
        If _store Is Nothing OrElse _reading Then Return
        Dim scope = If(day.HasValue, $"on {day.Value:D}", "on ALL saved dates")
        If MessageBox.Show(Me, $"Permanently delete all loot records {scope} for every character, including rows hidden by filters?" &
            vbCrLf & vbCrLf & "The watchlist and session counters will stay unchanged.", "Clear loot history",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
        Try
            ' A refresh may have started while the confirmation dialog was open.
            _historyGeneration += 1
            _store.ClearHistory(day)
            _find.Clear()
            _people.SelectedIndex = 0
            _history = {}
            _damaged = 0
            FilterHistory()
        Catch ex As Exception
            MessageBox.Show(Me, ex.Message, "Could not finish clearing history", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            _shownDay = Date.MinValue
            RefreshHistory()
        End Try
    End Sub

    Private Sub ExportHistory()
        Using dialog As New SaveFileDialog With {.FileName = $"Valuable-loot-{_day.Value:yyyy-MM-dd}.csv", .Filter = "CSV files|*.csv", .DefaultExt = "csv"}
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
            Try
                LootStore.Export(dialog.FileName, _filtered)
            Catch ex As Exception
                MessageBox.Show(Me, ex.Message, "Export failed", MessageBoxButtons.OK, MessageBoxIcon.Error)
            End Try
        End Using
    End Sub
End Class
