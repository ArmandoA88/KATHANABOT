Partial Public Class SimpleKeyPresserForm
    Private ReadOnly _mobMode As New ModernComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 235, .AccessibleName = "Mob target mode"}
    Private ReadOnly _useBlockList As New CheckBox With {.Text = "Use block list", .AutoSize = True}
    Private ReadOnly _lockRetarget As New CheckBox With {.Text = "Lock E retargeting", .AutoSize = True, .Anchor = AnchorStyles.Left}
    Private ReadOnly _lootOnDeath As New CheckBox With {.Text = "Hold F for 1.5 seconds when a mob dies (overrides timed F)", .AutoSize = True, .Anchor = AnchorStyles.Left}
    Private ReadOnly _blockedMobs As TextBox = MobNameEditor("Blocked mob names")
    Private ReadOnly _allowedMobs As TextBox = MobNameEditor("Allowed mob names")
    Private ReadOnly _mobTarget As New Label With {.AutoSize = True, .Text = "Current target: —", .AccessibleName = "Current mob target"}
    Private ReadOnly _mobAction As New Label With {.AutoSize = True, .Tag = "muted", .AccessibleName = "Mob filter action"}
    Private ReadOnly _blockTarget As New ModernButton With {.AutoSize = True, .Enabled = False, .Text = "Block current target"}
    Private ReadOnly _allowTarget As New ModernButton With {.AutoSize = True, .Enabled = False, .Text = "Add current to allowed"}
    Private _currentMobName As String = ""
    Private _currentMobAction As String = ""
    Private _loadingMobFilter As Boolean

    Private Shared Function MobNameEditor(caption As String) As TextBox
        Return New TextBox With {.AccessibleName = caption, .Multiline = True, .AcceptsReturn = True,
            .WordWrap = False, .ScrollBars = ScrollBars.Both, .Dock = DockStyle.Fill}
    End Function

    Private Function BuildMobFilterTab() As TabPage
        Dim tab As New TabPage("Mob targets") With {.AutoScroll = True}
        Dim layout As New TableLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .ColumnCount = 2, .RowCount = 7,
            .Padding = New Padding(10)}
        For column = 0 To 1
            layout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
        Next
        For row = 0 To layout.RowCount - 1
            layout.RowStyles.Add(New RowStyle(If(row = 3, SizeType.Absolute, SizeType.AutoSize), If(row = 3, 104, 0)))
        Next
        _mobMode.Items.AddRange({"Normal targeting", "Only attack allowed mobs"})
        _mobMode.SelectedIndex = 0
        Dim modes As New FlowLayoutPanel With {.AutoSize = True, .Dock = DockStyle.Fill}
        modes.Controls.Add(New Label With {.AutoSize = True, .Text = "Target mode", .Anchor = AnchorStyles.Left})
        modes.Controls.Add(_mobMode)
        modes.Controls.Add(_lockRetarget)
        modes.Controls.Add(_lootOnDeath)
        _optionTips.SetToolTip(_lootOnDeath, "Hold F for 1.5 seconds after a kill. Retargeting and attack repeats wait until F is released. Turn this off to restore timed F.")
        layout.Controls.Add(modes, 0, 0)
        layout.SetColumnSpan(modes, 2)
        Dim help As New Label With {.AutoSize = True, .Text = "Enable E under Repeat keys to skip blocked mobs before attacking. Enter one mob name per line.", .Tag = "muted"}
        layout.Controls.Add(help, 0, 1)
        layout.SetColumnSpan(help, 2)
        layout.Controls.Add(_useBlockList, 0, 2)
        layout.Controls.Add(New Label With {.AutoSize = True, .Text = "Allowed names"}, 1, 2)
        layout.Controls.Add(_blockedMobs, 0, 3)
        layout.Controls.Add(_allowedMobs, 1, 3)
        layout.Controls.Add(_mobTarget, 0, 4)
        layout.SetColumnSpan(_mobTarget, 2)
        layout.Controls.Add(_mobAction, 0, 5)
        layout.SetColumnSpan(_mobAction, 2)
        Dim actions As New FlowLayoutPanel With {.AutoSize = True, .Dock = DockStyle.Fill}
        actions.Controls.AddRange({_blockTarget, _allowTarget})
        layout.Controls.Add(actions, 0, 6)
        layout.SetColumnSpan(actions, 2)
        tab.Controls.Add(layout)
        AddHandler _mobTarget.VisibleChanged, Sub() RefreshMobTargetLabels()
        LoadMobFilterControls(_settings.MobFilter)
        AddHandler _mobMode.SelectedIndexChanged, AddressOf MobFilterEdited
        AddHandler _useBlockList.CheckedChanged, AddressOf MobFilterEdited
        AddHandler _lockRetarget.CheckedChanged, AddressOf MobFilterEdited
        AddHandler _lootOnDeath.CheckedChanged, AddressOf MobFilterEdited
        AddHandler _blockedMobs.TextChanged, AddressOf MobFilterEdited
        AddHandler _allowedMobs.TextChanged, AddressOf MobFilterEdited
        AddHandler _blockTarget.Click, Sub() AddCurrentMob(_blockedMobs)
        AddHandler _allowTarget.Click, Sub() AddCurrentMob(_allowedMobs)
        Return tab
    End Function

    Private Sub MobFilterEdited(sender As Object, e As EventArgs)
        ' Matching another tab also changes this option without recording a local edit.
        If _running AndAlso sender Is _lootOnDeath Then ResetMobEvidence()
        If _loadingUi OrElse _loadingMobFilter Then Return
        _settings.MobFilter = ReadMobFilterControls()
        If _running AndAlso sender Is _lootOnDeath Then _schedule.UpdateRules(_settings.EffectiveRepeatRules(), _clock.ElapsedMilliseconds)
        If _running AndAlso (sender Is _useBlockList OrElse sender Is _lockRetarget) Then ResetMobEvidence()
        QueueSettingsSave()
    End Sub

    Private Function ReadMobFilterControls() As MobTargetFilter
        Return New MobTargetFilter With {.UseBlockList = _useBlockList.Checked, .LockRetarget = _lockRetarget.Checked,
            .LootOnDeath = _lootOnDeath.Checked, .WhitelistOnly = _mobMode.SelectedIndex = 1,
            .BlockedNames = _blockedMobs.Lines, .AllowedNames = _allowedMobs.Lines}
    End Function

    Private Sub LoadMobFilterControls(filter As MobTargetFilter)
        _loadingMobFilter = True
        Try
            _useBlockList.Checked = filter.UseBlockList
            _lockRetarget.Checked = filter.LockRetarget
            _lootOnDeath.Checked = filter.LootOnDeath
            _mobMode.SelectedIndex = If(filter.WhitelistOnly, 1, 0)
            _blockedMobs.Lines = filter.BlockedNames
            _allowedMobs.Lines = filter.AllowedNames
        Finally
            _loadingMobFilter = False
        End Try
    End Sub

    Friend Sub UpdateMobTargetReading(name As String, action As String)
        _currentMobName = MobTargetFilter.NormalizeName(name)
        _currentMobAction = If(action, "")
        Dim available = _currentMobName.Length > 0
        _blockTarget.Enabled = available
        _allowTarget.Enabled = available
        RefreshMobTargetLabels()
    End Sub

    Private Sub RefreshMobTargetLabels()
        ' Changing an AutoSize label lays out its entire tab, even for a hidden game.
        If Not _mobTarget.Visible Then Return
        _mobTarget.Text = "Current target: " & If(_currentMobName.Length > 0, _currentMobName, "—")
        _mobAction.Text = _currentMobAction
    End Sub

    Private Sub AddCurrentMob(editor As TextBox)
        If _currentMobName.Length = 0 OrElse editor.Lines.Any(Function(name) String.Equals(MobTargetFilter.NormalizeName(name), _currentMobName, StringComparison.OrdinalIgnoreCase)) Then Return
        editor.Lines = editor.Lines.Where(Function(name) Not String.IsNullOrWhiteSpace(name)).Append(_currentMobName).ToArray()
    End Sub
End Class
