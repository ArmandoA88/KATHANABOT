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
    Private ReadOnly _drop As New CheckBox With {.Text = "Auto-drop gear from bag II (all games)", .AutoSize = True}
    Private ReadOnly _dropStatus As New Label With {.AutoEllipsis = True, .Width = 388, .Height = 23,
        .TextAlign = ContentAlignment.MiddleLeft, .Tag = "muted"}
    Private ReadOnly _blocked As New SortedSet(Of Long)()
    Private _removed As Integer
    Private ReadOnly _minimum As New UpgradeSelector With {.Width = 82, .DropDownStyle = ComboBoxStyle.DropDownList,
        .AccessibleName = "Minimum upgrade for all items"}
    Private ReadOnly _clearDay As ModernButton = ButtonFor("Clear day…")
    Private ReadOnly _clearAll As ModernButton = ButtonFor("Clear all…")
    Private ReadOnly _hint As New Label With {.AutoSize = True, .Tag = "muted", .Anchor = AnchorStyles.Left}
    Private ReadOnly _error As New Label With {.AutoSize = True, .Visible = False, .Dock = DockStyle.Bottom, .Tag = "health"}
    Private ReadOnly _list As New SessionPage.SessionGrid(Of LootItem)("Shared loot watchlist")
    Private ReadOnly _events As New SessionPage.SessionGrid(Of LootEntry)("Daily loot history")
    Private ReadOnly _dropped As RadioButton = HistoryChoice("Dropped items")
    Private ReadOnly _day As New DateTimePicker With {.Format = DateTimePickerFormat.Short, .Width = 126, .AccessibleName = "Loot date"}
    Private ReadOnly _people As New ModernComboBox With {.Width = 148, .DropDownStyle = ComboBoxStyle.DropDownList, .AccessibleName = "Loot character"}
    Private ReadOnly _find As New TextBox With {.PlaceholderText = "Search items", .Width = 120, .AccessibleName = "Search items"}
    Private ReadOnly _summary As New Label With {.AutoSize = True, .MinimumSize = New Size(186, 0), .Tag = "accent", .Anchor = AnchorStyles.Left}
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

    Private Shared Function HistoryChoice(caption As String) As RadioButton
        Dim choice As New RadioButton With {.Text = caption, .Appearance = Appearance.Button, .AutoSize = True,
            .FlatStyle = FlatStyle.Flat, .UseVisualStyleBackColor = False, .Padding = New Padding(5, 3, 5, 3),
            .TextAlign = ContentAlignment.MiddleCenter, .Cursor = Cursors.Hand}
        choice.FlatAppearance.BorderColor = UiTheme.Border
        choice.FlatAppearance.CheckedBackColor = UiTheme.Tint(UiTheme.Accent, 0.35)
        choice.FlatAppearance.MouseOverBackColor = UiTheme.Raised
        Return choice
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
        watch.Controls.Add(Toolbar(_drop, _dropStatus))
        _minimum.Items.Add("Off")
        For level = 1 To 15
            _minimum.Items.Add($"+{level}")
        Next
        watch.Controls.Add(Toolbar(add, edit, mark, remove, New Label With {.Text = "All upgrades from", .AutoSize = True,
            .Margin = New Padding(16, 0, 0, 0)}, _minimum))
        watch.Controls.Add(Toolbar(_track, _verify, _hover, _alerts, _hint))
        watch.Controls.Add(New Label With {.Dock = DockStyle.Bottom, .AutoSize = True, .Padding = New Padding(6), .Tag = "muted",
            .Text = "Keep inventory open. Valioso, watchlist items, protected upgrades, potions and materials stay."})
        AddHandler _drop.CheckedChanged, AddressOf DropChanged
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
        Dim valuables = HistoryChoice("Valiosos")
        valuables.Checked = True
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
        history.Controls.Add(Toolbar(_prev, _next, _summary, _export, _clearDay, _clearAll))
        history.Controls.Add(Toolbar(valuables, _dropped, _day, today, _people, _find))
        AddHandler _events.SortChanged, Sub() FilterHistory()
        AddHandler _day.ValueChanged, AddressOf ResetHistory
        AddHandler _dropped.CheckedChanged, AddressOf ResetHistory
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
        _drop.Checked = _config.DropEnabled
        _updating = False
    End Sub

    Private Sub DropChanged(sender As Object, e As EventArgs)
        If _updating Then Return
        If _drop.Checked Then
            Dim protect = If(_config.MinimumUpgrade = 0, "all upgrades", $"upgrades +{_config.MinimumUpgrade} and above")
            If MessageBox.Show(Me, "Drop unprotected clothing, earrings, necklaces, rings, bracelets and weapons from bag II in ALL running games?" &
                vbCrLf & vbCrLf & $"Keeps items marked Valioso or Valiosa, watchlist items, {protect}, potions, materials and unrecognized items." &
                vbCrLf & vbCrLf & "MANCO-BOT will open bag II and accept matching drop prompts automatically. Dropped items may be lost permanently.",
                "Enable automatic drops?", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then
                RestoreOptions()
                Return
            End If
        End If
        SaveChanges(_config.Items)
    End Sub

    Friend Sub ShowDrop(slot As Long, owner As String, item As String, result As BagDropResult)
        If IsDisposed OrElse Not _config.DropEnabled Then Return
        If result = BagDropResult.Removed Then _removed += 1
        If result = BagDropResult.CheckGame Then
            _blocked.Add(slot)
        Else
            _blocked.Remove(slot)
        End If
        UpdateDropStatus(If(result = BagDropResult.Removed, $"{slot} · {owner} · {item}", $"Game {slot} · rechecking bag II"))
    End Sub

    ' A relaunched game gets a fresh inventory scan and no pending drag.
    Friend Sub ForgetDropWarning(slot As Long)
        If Not IsDisposed AndAlso _blocked.Remove(slot) Then UpdateDropStatus("Checking equipment in bag II")
    End Sub

    Private Sub UpdateDropStatus(status As String)
        If _blocked.Count > 0 Then status = $"Check game {String.Join(", ", _blocked)} · awaiting clear bag"
        _dropStatus.Text = $"Dropped {_removed} · {status}"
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
        _hover.Enabled = _config.Track AndAlso _config.VerifyInventory
        _drop.Enabled = _hover.Enabled AndAlso _config.CheckTooltips
        If Not _config.DropEnabled Then
            _blocked.Clear()
            _dropStatus.Text = If(_drop.Enabled, "Off · bag I is never cleared", "Needs tracking, visible bags and auto-hover")
        ElseIf _blocked.Count = 0 Then
            _dropStatus.Text = If(_removed = 0, "On · checking equipment in bag II", $"On · dropped {_removed} this session")
        End If
        Dim count = _config.EnabledItems().Length
        _hint.Text = If(_config.Track, If(count = 1, "1 named item", $"{count} named items"), "Tracking paused")
    End Sub

    Private Sub SaveChanges(items As List(Of LootItem))
        If _store Is Nothing Then Return
        Dim config As New LootOptions With {.Items = items, .Track = _track.Checked, .VerifyInventory = _verify.Checked, .ShowAlerts = _alerts.Checked,
            .MinimumUpgrade = _minimum.SelectedIndex, .CheckTooltips = _hover.Checked,
            .DropSecondBagGear = _drop.Checked AndAlso _track.Checked AndAlso _verify.Checked AndAlso _hover.Checked}
        Try
            _store.Save(config)
        Catch ex As Exception
            RestoreOptions()
            MessageBox.Show(Me, ex.Message, "Watchlist could not be saved", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End Try
        _config = config
        RestoreOptions()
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

    Private Sub ResetHistory()
        _historyGeneration += 1
        _history = {}
        _damaged = 0
        _shownDay = DateTime.MinValue
        FilterHistory()
        RefreshHistory()
    End Sub

    Friend Async Sub RefreshHistory()
        If IsDisposed OrElse Disposing OrElse _store Is Nothing OrElse Not Visible Then Return
        Dim failure = _store.Failure
        If failure <> _error.Text Then _error.Text = failure
        If _reading OrElse _tabs.SelectedIndex <> 1 Then Return
        If _lastToday <> DateTime.Today Then
            Dim follow = _day.Value.Date = _lastToday
            _lastToday = DateTime.Today
            If follow Then
                _day.Value = _lastToday
                Return
            End If
        End If
        Dim day = _day.Value.Date, dropped = _dropped.Checked
        Dim version = _store.Version(dropped), generation = _historyGeneration
        If _shownDay = day AndAlso (day <> DateTime.Today OrElse _version = version OrElse Environment.TickCount64 < _nextRefresh) Then Return
        _reading = True
        _clearDay.Enabled = False
        _clearAll.Enabled = False
        Try
            Dim damaged As Integer
            Dim entries = Await Task.Run(Function() _store.ReadDay(day, damaged, dropped))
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
            If Not IsDisposed AndAlso generation = _historyGeneration Then _error.Text = "Cannot read loot history. " & ex.Message
        Finally
            _reading = False
            _updating = False
            If Not IsDisposed AndAlso Not Disposing Then
                _clearDay.Enabled = _history.Length > 0 OrElse _damaged > 0
                _clearAll.Enabled = True
                ' A day or history switch during the read invalidates the result and queues the latest view.
                If generation <> _historyGeneration Then RefreshHistory()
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
            _events.Rows(i).Cells(5).Style.ForeColor = If(row.Dropped, UiTheme.Warning, If(row.Verified > 0, UiTheme.Success, UiTheme.AccentInk))
        Next
        Dim total = _filtered.Sum(Function(row) CLng(row.Quantity))
        Dim empty = If(_dropped.Checked, If(_history.Length = 0, "No confirmed drops", "No matching drops"), "No matching pickups")
        Dim count = If(total = 1, "1 item", $"{total:N0} items")
        Dim range = If(_filtered.Length > PageSize, $"{_start + 1}–{_start + rows.Length} of {_filtered.Length} · ", "")
        _summary.Text = If(total = 0, empty, range & count) &
            If(_damaged > 0, $" · {_damaged} unreadable", "")
    End Sub

    Private Sub ClearHistory(day As Date?)
        If _store Is Nothing OrElse _reading Then Return
        Dim dropped = _dropped.Checked
        Dim category = If(dropped, "dropped item", "Valiosos")
        Dim scope = If(day.HasValue, $"on {day.Value:D}", "on ALL saved dates")
        If MessageBox.Show(Me, $"Permanently delete all {category} records {scope} for every character, including rows hidden by filters?" &
            vbCrLf & vbCrLf & "The other history, watchlist and session counters will stay unchanged.", "Clear loot history",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
        Try
            _store.ClearHistory(day, dropped)
            _find.Clear()
            _people.SelectedIndex = 0
        Catch ex As Exception
            MessageBox.Show(Me, ex.Message, "Could not finish clearing history", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            ResetHistory()
        End Try
    End Sub

    Private Sub ExportHistory()
        Dim prefix = If(_dropped.Checked, "Dropped-items", "Valuable-loot")
        Dim rows = _filtered
        Using dialog As New SaveFileDialog With {.FileName = $"{prefix}-{_day.Value:yyyy-MM-dd}.csv", .Filter = "CSV files|*.csv", .DefaultExt = "csv"}
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
            Try
                LootStore.Export(dialog.FileName, rows)
            Catch ex As Exception
                MessageBox.Show(Me, ex.Message, "Export failed", MessageBoxButtons.OK, MessageBoxIcon.Error)
            End Try
        End Using
    End Sub
End Class
