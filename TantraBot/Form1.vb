
Imports System.ComponentModel
Imports System.IO
Imports System.Linq
Imports System.Text

Public Class Form1
    Private ReadOnly _configPath As String = Path.Combine(AppContext.BaseDirectory, "config.json")
    Private ReadOnly _engine As New BotEngine()
    Private _config As AppConfig = AppConfig.CreateDefault()
    Private _isBinding As Boolean
    Private _skillsBinding As BindingList(Of SkillRule)
    Private _overlay As OverlayForm
    Private _latestSnapshot As FrameSnapshot

    Private Const HotkeyEmergencyStopId As Integer = 3001
    Private Const HotkeyPauseResumeId As Integer = 3002
    Private Const HotkeyOverlayId As Integer = 3003

    Private _tabControl As TabControl
    Private _pgSettings As PropertyGrid
    Private _dgvSkills As DataGridView
    Private _txtBlacklist As TextBox
    Private _txtNeverAttack As TextBox
    Private _txtSafeNpc As TextBox
    Private _cboBlacklistMode As ComboBox
    Private _chkCaseSensitive As CheckBox
    Private _txtKeywords As TextBox
    Private _txtSummary As TextBox

    Private _btnStart As Button
    Private _btnPauseResume As Button
    Private _btnStop As Button
    Private _btnSave As Button
    Private _btnReset As Button
    Private _btnImport As Button
    Private _btnExport As Button

    Private _statusStrip As StatusStrip
    Private _statusLabel As ToolStripStatusLabel

    Public Sub New()
        InitializeComponent()
        InitializeUi()
        HookEvents()
    End Sub

    Private Sub InitializeUi()
        SuspendLayout()

        Text = "Tantra Online Bot - Compact Control"
        Width = 1180
        Height = 780
        StartPosition = FormStartPosition.CenterScreen
        Font = New Font("Segoe UI", 9.0F)

        Dim topBar As New FlowLayoutPanel With {
            .Dock = DockStyle.Top,
            .Height = 44,
            .Padding = New Padding(8, 8, 8, 4),
            .WrapContents = False,
            .AutoScroll = True
        }

        _btnStart = New Button With {.Text = "Start", .Width = 90, .Height = 28}
        _btnPauseResume = New Button With {.Text = "Pause", .Width = 90, .Height = 28}
        _btnStop = New Button With {.Text = "Stop", .Width = 90, .Height = 28}
        _btnSave = New Button With {.Text = "Save", .Width = 90, .Height = 28}
        _btnReset = New Button With {.Text = "Reset Defaults", .Width = 120, .Height = 28}
        _btnImport = New Button With {.Text = "Import JSON", .Width = 110, .Height = 28}
        _btnExport = New Button With {.Text = "Export JSON", .Width = 110, .Height = 28}

        topBar.Controls.AddRange({_btnStart, _btnPauseResume, _btnStop, _btnSave, _btnReset, _btnImport, _btnExport})

        _tabControl = New TabControl With {.Dock = DockStyle.Fill}

        Dim settingsTab As New TabPage("Settings")
        Dim skillsTab As New TabPage("Skills 1-0")
        Dim filterTab As New TabPage("Target Filters")
        Dim keywordTab As New TabPage("GM/Whisper")
        Dim summaryTab As New TabPage("Summary")

        _pgSettings = New PropertyGrid With {
            .Dock = DockStyle.Fill,
            .ToolbarVisible = True,
            .HelpVisible = True
        }
        settingsTab.Controls.Add(_pgSettings)

        _dgvSkills = BuildSkillsGrid()
        Dim skillsLayout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .RowCount = 2, .ColumnCount = 1}
        skillsLayout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        skillsLayout.RowStyles.Add(New RowStyle(SizeType.Percent, 100.0F))
        skillsLayout.Controls.Add(New Label With {
            .Dock = DockStyle.Top,
            .Text = "Configure key behavior, priority, cooldowns, trigger thresholds, and target requirements.",
            .AutoSize = True,
            .Padding = New Padding(8, 8, 8, 4)
        }, 0, 0)
        skillsLayout.Controls.Add(_dgvSkills, 0, 1)
        skillsTab.Controls.Add(skillsLayout)

        Dim filterLayout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .RowCount = 7, .ColumnCount = 1, .Padding = New Padding(8)}
        filterLayout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        filterLayout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        filterLayout.RowStyles.Add(New RowStyle(SizeType.Percent, 33.0F))
        filterLayout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        filterLayout.RowStyles.Add(New RowStyle(SizeType.Percent, 33.0F))
        filterLayout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        filterLayout.RowStyles.Add(New RowStyle(SizeType.Percent, 34.0F))

        Dim modePanel As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True, .WrapContents = False}
        _cboBlacklistMode = New ComboBox With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .Width = 180,
            .DataSource = [Enum].GetValues(GetType(NameMatchMode))
        }
        _chkCaseSensitive = New CheckBox With {.Text = "Case Sensitive", .AutoSize = True, .Padding = New Padding(12, 4, 0, 0)}
        modePanel.Controls.Add(New Label With {.Text = "Blacklist Mode:", .AutoSize = True, .Padding = New Padding(0, 6, 0, 0)})
        modePanel.Controls.Add(_cboBlacklistMode)
        modePanel.Controls.Add(_chkCaseSensitive)

        _txtBlacklist = New TextBox With {.Dock = DockStyle.Fill, .Multiline = True, .ScrollBars = ScrollBars.Vertical}
        _txtNeverAttack = New TextBox With {.Dock = DockStyle.Fill, .Multiline = True, .ScrollBars = ScrollBars.Vertical}
        _txtSafeNpc = New TextBox With {.Dock = DockStyle.Fill, .Multiline = True, .ScrollBars = ScrollBars.Vertical}

        filterLayout.Controls.Add(modePanel, 0, 0)
        filterLayout.Controls.Add(New Label With {.Text = "Blacklist Names (one per line):", .AutoSize = True}, 0, 1)
        filterLayout.Controls.Add(_txtBlacklist, 0, 2)
        filterLayout.Controls.Add(New Label With {.Text = "Never Attack Names (one per line):", .AutoSize = True}, 0, 3)
        filterLayout.Controls.Add(_txtNeverAttack, 0, 4)
        filterLayout.Controls.Add(New Label With {.Text = "Safe NPC/Friendly Names (one per line):", .AutoSize = True}, 0, 5)
        filterLayout.Controls.Add(_txtSafeNpc, 0, 6)
        filterTab.Controls.Add(filterLayout)

        Dim keywordLayout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .RowCount = 2, .ColumnCount = 1, .Padding = New Padding(8)}
        keywordLayout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        keywordLayout.RowStyles.Add(New RowStyle(SizeType.Percent, 100.0F))
        keywordLayout.Controls.Add(New Label With {
            .Text = "Pause trigger keywords (GM/whisper). One keyword per line.",
            .Dock = DockStyle.Top,
            .AutoSize = True
        }, 0, 0)
        _txtKeywords = New TextBox With {.Dock = DockStyle.Fill, .Multiline = True, .ScrollBars = ScrollBars.Vertical}
        keywordLayout.Controls.Add(_txtKeywords, 0, 1)
        keywordTab.Controls.Add(keywordLayout)

        _txtSummary = New TextBox With {
            .Dock = DockStyle.Fill,
            .ReadOnly = True,
            .Multiline = True,
            .ScrollBars = ScrollBars.Vertical,
            .Font = New Font("Consolas", 10.0F)
        }
        summaryTab.Controls.Add(_txtSummary)

        _tabControl.TabPages.Add(settingsTab)
        _tabControl.TabPages.Add(skillsTab)
        _tabControl.TabPages.Add(filterTab)
        _tabControl.TabPages.Add(keywordTab)
        _tabControl.TabPages.Add(summaryTab)

        _statusLabel = New ToolStripStatusLabel("Ready")
        _statusStrip = New StatusStrip()
        _statusStrip.Items.Add(_statusLabel)

        Controls.Add(_tabControl)
        Controls.Add(topBar)
        Controls.Add(_statusStrip)

        ResumeLayout(False)
        PerformLayout()
    End Sub

    Private Function BuildSkillsGrid() As DataGridView
        Dim grid As New DataGridView With {
            .Dock = DockStyle.Fill,
            .AutoGenerateColumns = False,
            .AllowUserToAddRows = False,
            .AllowUserToDeleteRows = False,
            .SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            .MultiSelect = False
        }

        grid.Columns.Add(New DataGridViewTextBoxColumn With {.DataPropertyName = NameOf(SkillRule.SlotKey), .HeaderText = "Key", .Width = 45, .ReadOnly = True})
        grid.Columns.Add(New DataGridViewCheckBoxColumn With {.DataPropertyName = NameOf(SkillRule.Enabled), .HeaderText = "On", .Width = 40})
        grid.Columns.Add(New DataGridViewTextBoxColumn With {.DataPropertyName = NameOf(SkillRule.ActionName), .HeaderText = "Action", .Width = 140})
        grid.Columns.Add(New DataGridViewComboBoxColumn With {
            .DataPropertyName = NameOf(SkillRule.ActionType),
            .HeaderText = "Type",
            .DataSource = [Enum].GetValues(GetType(SkillActionType)),
            .Width = 85
        })
        grid.Columns.Add(New DataGridViewTextBoxColumn With {.DataPropertyName = NameOf(SkillRule.Priority), .HeaderText = "Prio", .Width = 55})
        grid.Columns.Add(New DataGridViewTextBoxColumn With {.DataPropertyName = NameOf(SkillRule.CooldownMs), .HeaderText = "CD", .Width = 55})
        grid.Columns.Add(New DataGridViewTextBoxColumn With {.DataPropertyName = NameOf(SkillRule.CastTimeMs), .HeaderText = "Cast", .Width = 55})
        grid.Columns.Add(New DataGridViewTextBoxColumn With {.DataPropertyName = NameOf(SkillRule.MinHpPercent), .HeaderText = "MinHP", .Width = 58})
        grid.Columns.Add(New DataGridViewTextBoxColumn With {.DataPropertyName = NameOf(SkillRule.MinMpPercent), .HeaderText = "MinMP", .Width = 58})
        grid.Columns.Add(New DataGridViewTextBoxColumn With {.DataPropertyName = NameOf(SkillRule.TriggerWhenHpBelowPercent), .HeaderText = "HP<=", .Width = 58})
        grid.Columns.Add(New DataGridViewTextBoxColumn With {.DataPropertyName = NameOf(SkillRule.TriggerWhenMpBelowPercent), .HeaderText = "MP<=", .Width = 58})
        grid.Columns.Add(New DataGridViewCheckBoxColumn With {.DataPropertyName = NameOf(SkillRule.AllowWhenNoTarget), .HeaderText = "NoTgt", .Width = 55})
        grid.Columns.Add(New DataGridViewCheckBoxColumn With {.DataPropertyName = NameOf(SkillRule.RequiresTarget), .HeaderText = "NeedTgt", .Width = 65})

        Return grid
    End Function

    Private Sub HookEvents()
        AddHandler Load, AddressOf OnFormLoad
        AddHandler FormClosing, AddressOf HandleFormClosing

        AddHandler _btnStart.Click, AddressOf OnStartClicked
        AddHandler _btnPauseResume.Click, AddressOf OnPauseResumeClicked
        AddHandler _btnStop.Click, AddressOf OnStopClicked
        AddHandler _btnSave.Click, AddressOf OnSaveClicked
        AddHandler _btnReset.Click, AddressOf OnResetClicked
        AddHandler _btnImport.Click, AddressOf OnImportClicked
        AddHandler _btnExport.Click, AddressOf OnExportClicked

        AddHandler _pgSettings.PropertyValueChanged, AddressOf OnPropertyGridValueChanged
        AddHandler _txtBlacklist.TextChanged, AddressOf OnTargetingTextChanged
        AddHandler _txtNeverAttack.TextChanged, AddressOf OnTargetingTextChanged
        AddHandler _txtSafeNpc.TextChanged, AddressOf OnTargetingTextChanged
        AddHandler _cboBlacklistMode.SelectedIndexChanged, AddressOf OnTargetingOptionsChanged
        AddHandler _chkCaseSensitive.CheckedChanged, AddressOf OnTargetingOptionsChanged
        AddHandler _txtKeywords.TextChanged, AddressOf OnKeywordsChanged

        AddHandler _dgvSkills.CellValueChanged, AddressOf OnSkillsGridChanged
        AddHandler _dgvSkills.CurrentCellDirtyStateChanged, AddressOf OnSkillsGridDirtyStateChanged
        AddHandler _dgvSkills.DataError, AddressOf OnSkillsGridDataError

        AddHandler _engine.StateChanged, AddressOf OnBotStateChanged
        AddHandler _engine.Heartbeat, AddressOf OnBotHeartbeat
        AddHandler _engine.SnapshotUpdated, AddressOf OnSnapshotUpdated
        AddHandler _engine.AlertTriggered, AddressOf OnAlertTriggered
    End Sub
    Private Sub OnFormLoad(sender As Object, e As EventArgs)
        _overlay = New OverlayForm()
        _overlay.Hide()

        _config = ConfigStore.Load(_configPath)
        BindConfigToUi()
        RegisterHotkeys()
        SetStatus("Loaded config.json")
    End Sub

    Private Sub HandleFormClosing(sender As Object, e As FormClosingEventArgs)
        Try
            UnregisterHotkeys()
            If _overlay IsNot Nothing Then
                _overlay.Close()
            End If
            _engine.StopBot()
        Catch
        End Try

        Persist("App closing")
    End Sub

    Protected Overrides Sub WndProc(ByRef m As Message)
        If m.Msg = NativeMethods.WM_HOTKEY Then
            Dim id As Integer = m.WParam.ToInt32()
            Select Case id
                Case HotkeyEmergencyStopId
                    _engine.StopBot()
                    SetStatus("Emergency stop hotkey pressed")
                Case HotkeyPauseResumeId
                    If _engine.State = BotState.Running Then
                        _engine.Pause()
                    ElseIf _engine.State = BotState.Paused Then
                        _engine.ResumeBot(_config)
                    End If
                Case HotkeyOverlayId
                    _config.Debugging.EnableDebugOverlay = Not _config.Debugging.EnableDebugOverlay
                    Persist("Toggled overlay hotkey")
                    UpdateOverlayVisibility()
            End Select
        End If

        MyBase.WndProc(m)
    End Sub

    Private Sub BindConfigToUi()
        _isBinding = True

        _pgSettings.SelectedObject = _config

        _cboBlacklistMode.SelectedItem = _config.Targeting.BlacklistMode
        _chkCaseSensitive.Checked = _config.Targeting.CaseSensitive
        _txtBlacklist.Lines = _config.Targeting.BlacklistedNames.ToArray()
        _txtNeverAttack.Lines = _config.Targeting.NeverAttackNames.ToArray()
        _txtSafeNpc.Lines = _config.Targeting.SafeNpcNames.ToArray()
        _txtKeywords.Lines = _config.Alerts.GmWhisperKeywords.ToArray()

        If _skillsBinding IsNot Nothing Then
            RemoveHandler _skillsBinding.ListChanged, AddressOf OnSkillsListChanged
        End If

        _skillsBinding = New BindingList(Of SkillRule)(_config.Skills)
        AddHandler _skillsBinding.ListChanged, AddressOf OnSkillsListChanged
        _dgvSkills.DataSource = _skillsBinding

        _isBinding = False
        RefreshSummary()
        UpdateButtonStates()
        RegisterHotkeys()
        UpdateOverlayVisibility()
    End Sub

    Private Sub OnPropertyGridValueChanged(sender As Object, e As PropertyValueChangedEventArgs)
        If _isBinding Then
            Return
        End If

        Persist($"Updated {e.ChangedItem.Label}")
        RegisterHotkeys()
        UpdateOverlayVisibility()
    End Sub

    Private Sub OnTargetingTextChanged(sender As Object, e As EventArgs)
        If _isBinding Then
            Return
        End If

        SyncTargetingTextBoxesToConfig()
        Persist("Updated target filters")
    End Sub

    Private Sub OnTargetingOptionsChanged(sender As Object, e As EventArgs)
        If _isBinding Then
            Return
        End If

        If _cboBlacklistMode.SelectedItem IsNot Nothing Then
            _config.Targeting.BlacklistMode = CType(_cboBlacklistMode.SelectedItem, NameMatchMode)
        End If
        _config.Targeting.CaseSensitive = _chkCaseSensitive.Checked
        Persist("Updated filter options")
    End Sub

    Private Sub OnKeywordsChanged(sender As Object, e As EventArgs)
        If _isBinding Then
            Return
        End If

        _config.Alerts.GmWhisperKeywords = NormalizeLines(_txtKeywords.Lines)
        Persist("Updated GM/whisper keywords")
    End Sub

    Private Sub OnSkillsGridDirtyStateChanged(sender As Object, e As EventArgs)
        If _dgvSkills.IsCurrentCellDirty Then
            _dgvSkills.CommitEdit(DataGridViewDataErrorContexts.Commit)
        End If
    End Sub

    Private Sub OnSkillsGridChanged(sender As Object, e As DataGridViewCellEventArgs)
        If _isBinding Then
            Return
        End If

        Persist("Updated skill rule")
    End Sub

    Private Sub OnSkillsListChanged(sender As Object, e As ListChangedEventArgs)
        If _isBinding Then
            Return
        End If

        Persist("Updated skill list")
    End Sub

    Private Sub OnSkillsGridDataError(sender As Object, e As DataGridViewDataErrorEventArgs)
        e.Cancel = True
        SetStatus("Skills grid has invalid value. Check numeric fields.")
    End Sub

    Private Sub OnStartClicked(sender As Object, e As EventArgs)
        Dim errors As List(Of String) = ValidateForRun()
        If errors.Count > 0 Then
            MessageBox.Show(String.Join(Environment.NewLine, errors.Select(Function(item) "- " & item)), "Configuration Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            SetStatus("Validation failed")
            Return
        End If

        If _engine.State = BotState.Paused Then
            _engine.ResumeBot(_config)
        Else
            _engine.Start(_config)
        End If
    End Sub

    Private Sub OnPauseResumeClicked(sender As Object, e As EventArgs)
        If _engine.State = BotState.Running Then
            _engine.Pause()
        ElseIf _engine.State = BotState.Paused Then
            _engine.ResumeBot(_config)
        End If
    End Sub

    Private Sub OnStopClicked(sender As Object, e As EventArgs)
        _engine.StopBot()
    End Sub

    Private Sub OnSaveClicked(sender As Object, e As EventArgs)
        Persist("Manual save")
    End Sub

    Private Sub OnResetClicked(sender As Object, e As EventArgs)
        Dim result As DialogResult = MessageBox.Show("Reset all settings to defaults?", "Confirm Reset", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
        If result <> DialogResult.Yes Then
            Return
        End If

        _config = AppConfig.CreateDefault()
        BindConfigToUi()
        Persist("Reset defaults")
    End Sub
    Private Sub OnImportClicked(sender As Object, e As EventArgs)
        Using dialog As New OpenFileDialog()
            dialog.Filter = "JSON Files (*.json)|*.json|All Files (*.*)|*.*"
            dialog.Title = "Import Bot Configuration"
            If dialog.ShowDialog() <> DialogResult.OK Then
                Return
            End If

            _config = ConfigStore.Load(dialog.FileName)
            BindConfigToUi()
            Persist($"Imported from {Path.GetFileName(dialog.FileName)}")
        End Using
    End Sub

    Private Sub OnExportClicked(sender As Object, e As EventArgs)
        Using dialog As New SaveFileDialog()
            dialog.Filter = "JSON Files (*.json)|*.json|All Files (*.*)|*.*"
            dialog.FileName = $"tantra-bot-config-{DateTime.Now:yyyyMMdd-HHmmss}.json"
            dialog.Title = "Export Bot Configuration"
            If dialog.ShowDialog() <> DialogResult.OK Then
                Return
            End If

            ConfigStore.Save(dialog.FileName, _config)
            SetStatus($"Exported: {dialog.FileName}")
        End Using
    End Sub

    Private Sub OnBotStateChanged(newState As BotState)
        If InvokeRequired Then
            BeginInvoke(New Action(Of BotState)(AddressOf OnBotStateChanged), newState)
            Return
        End If

        UpdateButtonStates()
        SetStatus($"Bot state: {newState}")
        RefreshSummary()
        UpdateOverlayVisibility()
    End Sub

    Private Sub OnBotHeartbeat(message As String)
        If InvokeRequired Then
            BeginInvoke(New Action(Of String)(AddressOf OnBotHeartbeat), message)
            Return
        End If

        _statusLabel.Text = message
    End Sub

    Private Sub OnSnapshotUpdated(snapshot As FrameSnapshot)
        If InvokeRequired Then
            BeginInvoke(New Action(Of FrameSnapshot)(AddressOf OnSnapshotUpdated), snapshot)
            Return
        End If

        _latestSnapshot = snapshot
        UpdateOverlay(snapshot)
        RefreshSummary()
    End Sub

    Private Sub OnAlertTriggered(reason As String, screenshotPath As String)
        If InvokeRequired Then
            BeginInvoke(New Action(Of String, String)(AddressOf OnAlertTriggered), reason, screenshotPath)
            Return
        End If

        Dim detail As String = reason
        If Not String.IsNullOrWhiteSpace(screenshotPath) Then
            detail &= Environment.NewLine & screenshotPath
        End If

        SetStatus($"ALERT: {reason}")
        MessageBox.Show(detail, "Bot Alert", MessageBoxButtons.OK, MessageBoxIcon.Warning)
    End Sub

    Private Sub UpdateButtonStates()
        Select Case _engine.State
            Case BotState.Running
                _btnStart.Enabled = False
                _btnPauseResume.Enabled = True
                _btnPauseResume.Text = "Pause"
                _btnStop.Enabled = True
            Case BotState.Paused
                _btnStart.Enabled = True
                _btnPauseResume.Enabled = True
                _btnPauseResume.Text = "Resume"
                _btnStop.Enabled = True
            Case Else
                _btnStart.Enabled = True
                _btnPauseResume.Enabled = False
                _btnPauseResume.Text = "Pause"
                _btnStop.Enabled = False
        End Select
    End Sub

    Private Function ValidateForRun() As List(Of String)
        Dim issues As New List(Of String)()

        If String.IsNullOrWhiteSpace(_config.Window.ExactWindowTitle) Then
            issues.Add("Window title cannot be empty.")
        End If
        If _config.Window.ResolutionWidth < 640 OrElse _config.Window.ResolutionHeight < 480 Then
            issues.Add("Resolution must be at least 640x480.")
        End If
        If _config.Window.DpiPercent < 100 OrElse _config.Window.DpiPercent > 300 Then
            issues.Add("DPI percent must be between 100 and 300.")
        End If

        If _config.Input.LoopTickMs < 25 OrElse _config.Input.LoopTickMs > 2000 Then
            issues.Add("Loop tick must be between 25ms and 2000ms.")
        End If
        If _config.Input.KeyPressDurationMs < 10 OrElse _config.Input.KeyPressDurationMs > 1000 Then
            issues.Add("Key press duration must be between 10ms and 1000ms.")
        End If
        If _config.Input.KeyPressJitterMs < 0 OrElse _config.Input.KeyPressJitterMs > _config.Input.KeyPressDurationMs Then
            issues.Add("Key press jitter must be >= 0 and <= key press duration.")
        End If
        If _config.Input.GlobalCooldownMs < 0 OrElse _config.Input.GlobalCooldownMs > 60000 Then
            issues.Add("Global cooldown must be between 0ms and 60000ms.")
        End If

        If _config.Detection.OcrConfidenceThreshold <= 0.0 OrElse _config.Detection.OcrConfidenceThreshold > 1.0 Then
            issues.Add("OCR confidence must be in range (0, 1].")
        End If
        If _config.Detection.OcrFailureLimit < 1 OrElse _config.Detection.OcrFailureLimit > 100 Then
            issues.Add("OCR failure limit must be between 1 and 100.")
        End If
        If _config.Detection.HpMpSmoothingFrames < 1 OrElse _config.Detection.HpMpSmoothingFrames > 10 Then
            issues.Add("HP/MP smoothing frames must be between 1 and 10.")
        End If
        If _config.Detection.TemplateFallbackMinScore < 0 OrElse _config.Detection.TemplateFallbackMinScore > 1 Then
            issues.Add("Template fallback min score must be between 0 and 1.")
        End If
        If _config.Detection.BlackScreenMinLuma < 0 OrElse _config.Detection.BlackScreenMinLuma > 255 Then
            issues.Add("Black screen min luma must be between 0 and 255.")
        End If

        If _config.Resources.HpFloorPercent < 0 OrElse _config.Resources.HpFloorPercent > 100 Then
            issues.Add("HP floor must be between 0 and 100.")
        End If
        If _config.Resources.MpFloorPercent < 0 OrElse _config.Resources.MpFloorPercent > 100 Then
            issues.Add("MP floor must be between 0 and 100.")
        End If

        If Not IsValidHotkeyText(_config.Safety.EmergencyStopHotkey) Then
            issues.Add("Emergency stop hotkey is invalid.")
        End If
        If Not IsValidHotkeyText(_config.Safety.PauseResumeHotkey) Then
            issues.Add("Pause/resume hotkey is invalid.")
        End If
        If Not IsValidHotkeyText(_config.Debugging.OverlayToggleHotkey) Then
            issues.Add("Overlay toggle hotkey is invalid.")
        End If
        If String.Equals(_config.Safety.EmergencyStopHotkey, _config.Safety.PauseResumeHotkey, StringComparison.OrdinalIgnoreCase) Then
            issues.Add("Emergency stop and pause/resume hotkeys must be different.")
        End If

        If _config.Combat.NoTargetWaitSeconds < 0 OrElse _config.Combat.NoTargetWaitSeconds > 120 Then
            issues.Add("No-target wait seconds must be between 0 and 120.")
        End If
        If _config.Combat.MaxNoTargetRetries < 0 OrElse _config.Combat.MaxNoTargetRetries > 100 Then
            issues.Add("Max no-target retries must be between 0 and 100.")
        End If
        If _config.Combat.MaxStuckTargetSeconds < 1 OrElse _config.Combat.MaxStuckTargetSeconds > 300 Then
            issues.Add("Max stuck target seconds must be between 1 and 300.")
        End If

        Dim validKeys As New HashSet(Of String)({"1", "2", "3", "4", "5", "6", "7", "8", "9", "0"})
        If _config.Skills Is Nothing OrElse _config.Skills.Count <> 10 Then
            issues.Add("Skill table must contain exactly keys 1..0.")
        Else
            For Each rule As SkillRule In _config.Skills
                If rule Is Nothing Then
                    issues.Add("Skill table contains an empty row.")
                    Continue For
                End If

                If Not validKeys.Contains(rule.SlotKey) Then
                    issues.Add($"Invalid skill key '{rule.SlotKey}'.")
                End If
                If rule.CooldownMs < 0 OrElse rule.CooldownMs > 60000 Then
                    issues.Add($"Skill {rule.SlotKey} cooldown must be between 0 and 60000ms.")
                End If
                If rule.CastTimeMs < 0 OrElse rule.CastTimeMs > 10000 Then
                    issues.Add($"Skill {rule.SlotKey} cast time must be between 0 and 10000ms.")
                End If
                If rule.MinHpPercent < 0 OrElse rule.MinHpPercent > 100 Then
                    issues.Add($"Skill {rule.SlotKey} min HP must be between 0 and 100.")
                End If
                If rule.MinMpPercent < 0 OrElse rule.MinMpPercent > 100 Then
                    issues.Add($"Skill {rule.SlotKey} min MP must be between 0 and 100.")
                End If
                If rule.TriggerWhenHpBelowPercent < 0 OrElse rule.TriggerWhenHpBelowPercent > 100 Then
                    issues.Add($"Skill {rule.SlotKey} trigger HP must be between 0 and 100.")
                End If
                If rule.TriggerWhenMpBelowPercent < 0 OrElse rule.TriggerWhenMpBelowPercent > 100 Then
                    issues.Add($"Skill {rule.SlotKey} trigger MP must be between 0 and 100.")
                End If
            Next
        End If

        Return issues
    End Function

    Private Function IsValidHotkeyText(text As String) As Boolean
        Dim modifiers As UInteger
        Dim key As UInteger
        Return HotkeyUtil.ParseHotkey(text, modifiers, key)
    End Function

    Private Sub RegisterHotkeys()
        If Not IsHandleCreated Then
            Return
        End If

        UnregisterHotkeys()

        Dim m As UInteger
        Dim k As UInteger

        If HotkeyUtil.ParseHotkey(_config.Safety.EmergencyStopHotkey, m, k) Then
            NativeMethods.RegisterHotKey(Handle, HotkeyEmergencyStopId, m, k)
        End If

        If HotkeyUtil.ParseHotkey(_config.Safety.PauseResumeHotkey, m, k) Then
            NativeMethods.RegisterHotKey(Handle, HotkeyPauseResumeId, m, k)
        End If

        If HotkeyUtil.ParseHotkey(_config.Debugging.OverlayToggleHotkey, m, k) Then
            NativeMethods.RegisterHotKey(Handle, HotkeyOverlayId, m, k)
        End If
    End Sub

    Private Sub UnregisterHotkeys()
        If Not IsHandleCreated Then
            Return
        End If

        NativeMethods.UnregisterHotKey(Handle, HotkeyEmergencyStopId)
        NativeMethods.UnregisterHotKey(Handle, HotkeyPauseResumeId)
        NativeMethods.UnregisterHotKey(Handle, HotkeyOverlayId)
    End Sub
