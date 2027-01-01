Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

Partial Public Class SimpleKeyPresserForm
    Inherits Form

    Private Class WindowChoice
        Public Property Handle As IntPtr
        Public Property ProcessId As Integer
        Public Property ProcessName As String
        Public Property Title As String

        Public Overrides Function ToString() As String
            Return $"{ProcessName} ({ProcessId}) — {Title}"
        End Function
    End Class

    Private Class KeyControls
        Public Property EnabledBox As CheckBox
        Public Property Interval As NumericUpDown
        Public Property CountLabel As Label
        Public Property PressCount As Long
    End Class

    Private NotInheritable Class RepeatIntervalEditor
        Inherits NumericUpDown

        Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
            ' Consume scrolling before NumericUpDown can step the interval.
            Dim wheel = TryCast(e, HandledMouseEventArgs)
            If wheel IsNot Nothing Then wheel.Handled = True
        End Sub
    End Class

    Private Class PixelCaptureResult
        Public Percentages(4) As Integer?
        Public BuffPresent(BuffIcon.MaxBuffs - 1) As Boolean?
        Public Property Generation As Integer
        Public Samples(4) As Color?
        Public Errors(FirstBuffRule + BuffIcon.MaxBuffs - 1) As String
        Public Property ClientSize As Size
        Public Property ErrorMessage As String
    End Class

    Private Class PreviewCaptureResult
        Public Property Bitmap As Bitmap
        Public Property SampleColor As Color?
        Public Property SamplePoint As System.Drawing.Point
        Public Property ClientSize As Size
        Public Property ErrorMessage As String
    End Class

    Private Const ToggleHotkeyId As Integer = 4101
    Private Const StopHotkeyId As Integer = 4102
    Private Const NoRepeatModifier As UInteger = &H4000UI
    Private ReadOnly _ctrlShift As New CtrlShiftShortcut
    Private _ctrlShiftRegistered As Boolean
    Private ReadOnly _settingsPath As String = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NeoimperioKeyPresser", "settings.json")
    Private _sharedFarmRoutes As FarmRouteStore.SharedRoutes
    Private ReadOnly _clock As Stopwatch = Stopwatch.StartNew()
    Private ReadOnly _timer As New System.Windows.Forms.Timer With {.Interval = 25}
    Private ReadOnly _overlayTimer As New System.Windows.Forms.Timer With {.Interval = 100}
    Private ReadOnly _launcherTimer As New System.Windows.Forms.Timer With {.Interval = 1000}
    Private ReadOnly _launcherNumbers As New LauncherWindowNumbering
    Private ReadOnly _frameLimit As New GameFrameLimit()
    Private _launcherWatch As CancellationTokenSource
    Private _launcherScanBusy As Boolean
    Private _queuedLaunchSlots As Long()
    Private _watchStarted As Long
    Private ReadOnly _loginWindows As New Dictionary(Of Long, LauncherWindowNumbering.NumberedLauncher)
    Private ReadOnly _launcherLogin As LauncherLoginControl
    Private ReadOnly _recoveries As New Dictionary(Of Long, DisconnectRecovery)
    Private ReadOnly _loginCancellation As New Dictionary(Of Long, CancellationTokenSource)
    Private ReadOnly _returnHandoff As New HashSet(Of String)(StringComparer.Ordinal)
    Private ReadOnly _returnWaypoints As New Dictionary(Of String, (Map As String, Position As System.Drawing.Point, Origin As System.Drawing.Point?))(StringComparer.Ordinal)
    Private _entryConsidered As Boolean
    Private _entryWaitingForCharacter As Boolean
    Private _entryStoppedThrough As Long
    Private _recoveryCancel As CancellationTokenSource
    Private _freezeCancel As CancellationTokenSource
    Private _reconnectPaused As Boolean
    Private ReadOnly _deathEpisode As New DisconnectRecovery.DeathEpisode()
    Private ReadOnly _settingsSaveTimer As New System.Windows.Forms.Timer With {.Interval = 500}
    Private ReadOnly _rows As New Dictionary(Of String, KeyControls)
    Private ReadOnly _targets As New ModernComboBox With {.Dock = DockStyle.Fill, .DropDownStyle = ComboBoxStyle.DropDownList}
    Private ReadOnly _refresh As New ModernButton With {.Text = "Refresh", .AutoSize = True, .Anchor = AnchorStyles.Right}
    Private ReadOnly _background As New CheckBox With {.Text = "Send keys in the background", .AutoSize = True, .Checked = True}
    Private Const NumberLaunchersLabel As String = "Name game windows by character"
    Private ReadOnly _numberLaunchers As New CheckBox With {.Text = NumberLaunchersLabel, .AutoSize = True, .Checked = True}
    Private ReadOnly _showFloating As New CheckBox With {.Text = "Show on/off button on the game", .AutoSize = True, .Checked = True}
    Private ReadOnly _offText As New TextBox With {.Dock = DockStyle.Fill, .MaxLength = 80, .Text = FloatingToggleForm.DefaultOffLabel, .AccessibleName = "Stopped button text"}
    Private ReadOnly _onText As New TextBox With {.Dock = DockStyle.Fill, .MaxLength = 80, .Text = FloatingToggleForm.DefaultOnLabel, .AccessibleName = "Running button text"}
    Private ReadOnly _runBadge As New Label With {.Text = "READY", .AutoSize = True, .Padding = New Padding(10, 5, 10, 5), .Font = New Font("Segoe UI", 9, FontStyle.Bold)}
    Private ReadOnly _summary As New Label With {.Text = "0 sent  /  0 keys  /  00:00", .AutoSize = True, .Tag = "muted", .Font = New Font("Consolas", 10)}
    Private ReadOnly _optionTips As New ToolTip()
    Private ReadOnly _start As New ModernButton With {.Text = "Start", .AutoSize = True, .Width = 96}
    Private ReadOnly _stop As New ModernButton With {.Text = "Stop", .AutoSize = True, .Width = 96, .Enabled = False}
    Private ReadOnly _forceCloseAll As New ModernButton With {.Text = "Force close all games", .Tag = "danger",
        .AutoSize = True, .Enabled = False, .Margin = New Padding(12, 3, 3, 3)}
    Private ReadOnly _accountRunScope As New Label With {.AutoSize = True, .Anchor = AnchorStyles.Left, .Tag = "muted", .Visible = False}
    Private ReadOnly _status As New Label With {.AutoSize = True, .Dock = DockStyle.Fill, .Text = "Ready. Choose a window and enable at least one key."}
    Private ReadOnly _hotkeyStatus As New Label With {.AutoSize = True, .Dock = DockStyle.Fill, .ForeColor = SystemColors.GrayText}
    Private ReadOnly _keyTable As New TableLayoutPanel
    Private ReadOnly _healthWatch As New PixelWatchControl("Health / red bar", "9", Color.Red, allowBar:=True)
    Private ReadOnly _manaWatch As New PixelWatchControl("Mana / blue bar", "0", Color.Blue, allowBar:=True, manaBar:=True)
    Private _healthPercent As Integer?
    Private ReadOnly _expWatch As New PixelWatchControl("Experience / EXP", "9", Color.Gold, allowBar:=True, displayOnly:=True)
    Private _experience As New ExperienceProgress()
    Private _sentRepeat As Boolean
    Private _expPercent As Integer?
    Private _manaPercent As Integer?
    Private _barsReadAt As Long
    Private Const BarReadingLifetimeMs As Long = 1500
    Private ReadOnly _criticalWatch As New PixelWatchControl("Critical health", "8", Color.Red, allowBar:=True, criticalBar:=True)
    Private ReadOnly _disconnectWatch As New PixelWatchControl("Reconnect alert", "9", Color.White, alertOnly:=True)
    Private _criticalState As PixelTriggerState
    Private _deferUntil As Long
    Private _manaPending As Boolean
    Private _disconnectMatches As Integer
    Private _disconnectMisses As Integer
    Private _disconnectActive As Boolean
    Private _settings As New KeyPresserSettings
    Private _schedule As KeyPressSchedule
    Private _target As WindowChoice
    Private _running As Boolean
    Private _wasReady As Boolean
    Private _healthState As PixelTriggerState
    Private _manaState As PixelTriggerState
    Private _pixelCaptureTask As Task(Of PixelCaptureResult)
    Private _backgroundCapture As BackgroundPixelCapture
    Private _previewCaptureTask As Task(Of PreviewCaptureResult)
    Private _pixelCaptureStarted As Long
    Private _nextPixelCaptureAt As Long
    Private _pixelGeneration As Integer
    Private _pickingPixel As Boolean
    Private _map As MapNavigator
    Private _floatingToggle As FloatingToggleForm
    Private _canShowFloating As Boolean
    Private _floatingGameHandle As IntPtr
    Private _floatingGamePid As Integer
    Private _loadingUi As Boolean = True
    Private _applyingLiveTimings As Boolean
    Private _sessionStart As Long
    Private _sessionElapsed As TimeSpan

    Private Shared ReadOnly AppIcon As New Icon(GetType(SimpleKeyPresserForm), "App.ico")
    Private ReadOnly _findBars As New ModernButton With {.Text = "Find HP and MP bars…", .AutoSize = True}
    Private ReadOnly _followHud As New CheckBox With {.Text = "Follow moving HP/MP panel", .AutoSize = True}

    Public Sub New()
        Me.New(Nothing, Nothing)
    End Sub

    Friend Sub InitializeSharedRoutes()
        _sharedFarmRoutes = New FarmRouteStore.SharedRoutes(Path.Combine(Path.GetDirectoryName(_settingsPath), "games"))
    End Sub

    Private Sub New(workspace As SimpleKeyPresserForm, launcher As LauncherWindowNumbering.NumberedLauncher)
        _workspace = workspace
        _boundLauncher = launcher
        If workspace Is Nothing Then
            Me.Icon = AppIcon
            _launcherLogin = New LauncherLoginControl
        Else
            _loginWindows = workspace._loginWindows
            _settingsPath = Path.Combine(Path.GetDirectoryName(workspace._settingsPath), "games", launcher.Number.ToString() & ".json")
        End If
        Text = BotWindowTitle
        Font = New Font("Segoe UI", 10.0F)
        AutoScaleMode = AutoScaleMode.Dpi
        Dim workArea = Screen.PrimaryScreen.WorkingArea
        ClientSize = New Size(Math.Min(980, Math.Max(720, workArea.Width - 80)), Math.Min(840, Math.Max(590, workArea.Height - 100)))
        MinimumSize = New Size(760, 640)
        StartPosition = FormStartPosition.CenterScreen
        BuildUi()
        If _workspace Is Nothing Then
            AddHandler _start.Click, Sub() RunFromGeneral(True)
            AddHandler _stop.Click, Sub() RunFromGeneral(False)
        Else
            AddHandler _start.Click, Sub() StartPressing()
            AddHandler _stop.Click, Sub() StopFromControls("Stopped.")
        End If
        AddHandler _refresh.Click, Sub() RefreshWindows()
        AddHandler _timer.Tick, AddressOf OnTimerTick
        AddHandler _overlayTimer.Tick, Sub() UpdateFloatingVisibility()
        AddHandler _launcherTimer.Tick, Async Sub() Await ScanLaunchersAsync()
        If _launcherLogin IsNot Nothing Then
            AddHandler _launcherLogin.SaveRequested, Sub() SaveLauncherAccounts()
            AddHandler _launcherLogin.LaunchRequested, AddressOf QueueLauncherAccounts
            AddHandler _launcherLogin.ReconnectBox.CheckedChanged, Sub()
                If _launcherLogin.ReconnectBox.Checked Then
                    _reconnectPaused = False
                Else
                    CancelRecoveryToken(_recoveryCancel)
                    For Each slot In _recoveries.Where(Function(entry) entry.Value.Clicked).Select(Function(entry) entry.Key).ToArray()
                        _recoveries(slot).Dispose()
                        _recoveries.Remove(slot)
                    Next
                End If
                QueueSettingsSave()
            End Sub
            AddHandler _launcherLogin.FreezeBox.CheckedChanged, Sub()
                If _launcherLogin.FreezeBox.Checked Then
                    _reconnectPaused = False
                Else
                    CancelRecoveryToken(_freezeCancel)
                    For Each monitor In _recoveries.Values
                        monitor.ResetFreeze()
                    Next
                End If
                QueueSettingsSave()
            End Sub
            AddHandler _launcherLogin.MissingBox.CheckedChanged, Sub()
                If _launcherLogin.MissingBox.Checked Then
                    _reconnectPaused = False
                Else
                    ResetMissingGames()
                End If
                QueueSettingsSave()
            End Sub
            AddHandler _launcherLogin.PartyInviteBox.CheckedChanged, Sub()
                If _launcherLogin.PartyInviteBox.Checked Then _reconnectPaused = False
                QueueSettingsSave()
            End Sub
            AddHandler _launcherLogin.GameNoticeBox.CheckedChanged, Sub()
                If _launcherLogin.GameNoticeBox.Checked Then
                    _reconnectPaused = False
                Else
                    For Each monitor In _recoveries.Values
                        monitor.ResetNotices()
                    Next
                End If
                QueueSettingsSave()
            End Sub
        End If
        AddHandler _numberLaunchers.CheckedChanged,
            Sub()
                If _loadingUi Then Return
                UpdateLauncherWatch()
                QueueSettingsSave()
            End Sub
        AddHandler _settingsSaveTimer.Tick,
            Sub()
                _settingsSaveTimer.Stop()
                SaveSettings()
            End Sub
        AddHandler _offText.TextChanged, Sub() ApplyButtonLabels()
        AddHandler _onText.TextChanged, Sub() ApplyButtonLabels()
        AddHandler _healthWatch.TimingChanged, Sub() ApplyLiveTimings()
        AddHandler _manaWatch.TimingChanged, Sub() ApplyLiveTimings()
        AddHandler _criticalWatch.TimingChanged, Sub() ApplyLiveTimings()
        AddHandler _disconnectWatch.PickRequested, Async Sub() Await PickPixelAsync(_disconnectWatch, _disconnectWatch.Text)
        AddHandler _disconnectWatch.SampleRequested, Async Sub() Await PickPixelAsync(_disconnectWatch, _disconnectWatch.Text, sampleCoordinates:=True)
        AddHandler _background.CheckedChanged, Sub() UpdateModeHelp()
        AddHandler _showFloating.CheckedChanged,
            Sub()
                If Not _canShowFloating Then Return
                UpdateFloatingVisibility()
                SaveSettings()
            End Sub
        For Each watch In {_healthWatch, _manaWatch, _expWatch}.Concat(_buffWatches)
            AddHandler watch.PreviewRequested, Sub()
                Dim selected = TryCast(_targets.SelectedItem, WindowChoice)
                Dim rule = watch.ReadRule()
                If selected Is Nothing OrElse rule.Bar Is Nothing Then
                    _status.Text = "Select the game and mark a bar first."
                    Return
                End If
                Dim preview As New BarSamplePreview(watch.Text & " · " & AccountLabel(), selected.Handle, selected.ProcessId, rule)
                AddHandler Disposed, AddressOf preview.OwnerDisposed
                AddHandler preview.FormClosed, Sub() RemoveHandler Disposed, AddressOf preview.OwnerDisposed
                preview.Show(If(_workspace, Me))
            End Sub
            AddHandler watch.BarPickRequested, Async Sub() Await PickPixelAsync(watch, watch.Text, markBar:=True)
            AddHandler watch.BarSettingsChanged, Sub() SaveSettings()
        Next
        AddHandler _criticalWatch.BarSettingsChanged, Sub() SaveSettings()
        AddHandler _targets.SelectedIndexChanged,
            Sub()
                UpdatePixelTargetSize()
                UpdateFloatingVisibility()
            End Sub
        UpdateModeHelp()
        ApplyModernTheme()
    End Sub

    Private Sub AddRepeatKeyRow(key As String, column As Integer, row As Integer)
        Dim controls As New KeyControls With {
            .EnabledBox = New CheckBox With {.Text = key, .AutoSize = True, .AccessibleName = $"Enable {key}",
                .Margin = New Padding(6, 1, 1, 1), .Anchor = AnchorStyles.Left},
            .Interval = New RepeatIntervalEditor With {
                .Minimum = 0.1D, .Maximum = 86400D, .DecimalPlaces = 1, .Increment = 0.5D,
                .Value = 3D, .Dock = DockStyle.Fill, .Margin = New Padding(6, 1, 4, 0), .Enabled = False, .AccessibleName = $"Interval for {key} in seconds"
            },
            .CountLabel = New Label With {.Text = "0", .AutoSize = False, .AutoEllipsis = True, .Dock = DockStyle.Fill,
                .TextAlign = ContentAlignment.MiddleLeft, .Margin = New Padding(6, 1, 2, 1), .Tag = "accent"}
        }
        AddHandler controls.EnabledBox.CheckedChanged, Sub() controls.Interval.Enabled = controls.EnabledBox.Checked
        AddHandler controls.Interval.ValueChanged, Sub() ApplyLiveTimings()
        _rows.Add(key, controls)
        _keyTable.Controls.Add(controls.EnabledBox, column, row)
        _keyTable.Controls.Add(controls.Interval, column + 1, row)
        _keyTable.Controls.Add(controls.CountLabel, column + 2, row)
    End Sub

    Private Sub BuildUi()
        Dim layout As New TableLayoutPanel With {
            .Dock = DockStyle.Fill, .Padding = New Padding(8, 4, 8, 6), .ColumnCount = 1, .RowCount = 6, .Tag = "canvas"
        }
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        For index = 0 To 5
            layout.RowStyles.Add(New RowStyle(If(index = 2, SizeType.Percent, SizeType.AutoSize), If(index = 2, 100, 0)))
        Next
        Dim header As New TableLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True, .Margin = Padding.Empty,
            .ColumnCount = 6, .RowCount = 1}
        For index = 0 To 5
            header.ColumnStyles.Add(New ColumnStyle(If(index = 3, SizeType.Percent, SizeType.AutoSize), If(index = 3, 100, 0)))
        Next
        header.Controls.Add(New Label With {
            .Text = If(_boundLauncher Is Nothing, BotName, $"Game {_boundLauncher?.Number}"), .Font = New Font("Segoe UI", 15, FontStyle.Bold),
            .AutoSize = True, .Anchor = AnchorStyles.Left, .Margin = New Padding(0, 0, 8, 0)
        }, 0, 0)
        _runBadge.Anchor = AnchorStyles.Left
        _summary.Anchor = AnchorStyles.Left
        _summary.Margin = New Padding(6, 0, 12, 0)
        header.Controls.Add(_runBadge, 1, 0)
        header.Controls.Add(_summary, 2, 0)
        layout.Controls.Add(header, 0, 0)
        _targets.AccessibleName = "Target window"
        _targets.DropDownWidth = 800
        _targets.Dock = DockStyle.None
        _targets.Anchor = AnchorStyles.Left Or AnchorStyles.Right
        header.Controls.Add(_targets, 3, 0)
        header.Controls.Add(_refresh, 4, 0)
        _targets.Visible = _workspace Is Nothing
        _refresh.Visible = _workspace Is Nothing
        If _boundLauncher IsNot Nothing Then
            header.Controls.Add(New Label With {.Text = $"HTLauncher · PID {_boundLauncher.Pid}", .Tag = "muted",
                .AutoSize = True, .Anchor = AnchorStyles.Right}, 5, 0)
        End If
        Dim modePanel As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .AutoSize = True, .WrapContents = True, .Tag = "card",
            .Padding = New Padding(4, 0, 4, 0), .Margin = New Padding(0, 0, 0, 3)
        }
        modePanel.Controls.Add(_background)
        modePanel.Controls.Add(_showFloating)
        modePanel.Controls.Add(_numberLaunchers)
        _optionTips.SetToolTip(_numberLaunchers, "Assign each game a slot and show its character name in the window title once verified in game.")
        _numberLaunchers.Visible = _workspace Is Nothing
        layout.Controls.Add(modePanel, 0, 1)

        Dim keyGroups = {KeyPresserSettings.NumberKeys, KeyPresserSettings.FunctionKeys, KeyPresserSettings.LetterKeys}
        Dim keysPerGroup = keyGroups.Max(Function(group) group.Count)
        _keyTable.Dock = DockStyle.Top
        _keyTable.AutoSize = True
        _keyTable.AutoSizeMode = AutoSizeMode.GrowAndShrink
        _keyTable.Padding = New Padding(4, 0, 4, 0)
        _keyTable.RowCount = keysPerGroup + 1
        _keyTable.ColumnCount = 9
        Dim headings = {"Key", "Every (s)", "Sent"}
        Dim widths = {24.0F, 46.0F, 30.0F}
        For group = 0 To keyGroups.Length - 1
            For column = 0 To headings.Length - 1
                _keyTable.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, widths(column)))
                _keyTable.Controls.Add(New Label With {
                    .Text = If(group = 1 AndAlso column = 0, "Skill", headings(column)), .AutoSize = True, .Font = New Font(Font, FontStyle.Bold),
                    .Margin = New Padding(6, 1, 2, 2), .Tag = "muted"
                }, group * 3 + column, 0)
            Next
        Next
        For row = 0 To keysPerGroup
            _keyTable.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        Next
        For group = 0 To keyGroups.Length - 1
            For index = 0 To keyGroups(group).Count - 1
                AddRepeatKeyRow(keyGroups(group)(index), group * headings.Length, index + 1)
            Next
        Next
        Dim featureTabs As New ModernTabControl With {.Multiline = True, .Dock = DockStyle.Fill, .Margin = New Padding(0, 0, 0, 10)}
        If _workspace Is Nothing Then BuildOverviewTabs(featureTabs)
        Dim repeatTab As New TabPage("Repeat keys") With {.AutoScroll = True}
        repeatTab.Controls.Add(_keyTable)
        AddHandler _keyTable.VisibleChanged,
            Sub()
                If Not _keyTable.Visible Then Return
                _keyTable.SuspendLayout()
                Try
                    For Each row In _rows.Values
                        row.CountLabel.Text = row.PressCount.ToString()
                    Next
                Finally
                    _keyTable.ResumeLayout()
                End Try
            End Sub
        Dim repeatMatch As New ModernButton With {.Text = "Match to tabs…", .AutoSize = True, .Anchor = AnchorStyles.Left,
            .AccessibleName = "Match repeat keys to tabs"}
        _keyTable.Controls.Add(repeatMatch, 6, KeyPresserSettings.LetterKeys.Count + 1)
        _keyTable.SetColumnSpan(repeatMatch, 3)
        ' The empty space below E/R/F can fit the button without stretching the fourth key row.
        _keyTable.SetRowSpan(repeatMatch, 2)
        AddHandler repeatMatch.Click, Sub() ShowRepeatMatch()
        Dim pixelTab As New TabPage("Auto heal / mana")
        Dim pixelScroll As New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True}
        Dim pixelLayout As New FlowLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .WrapContents = True, .Padding = New Padding(8)}
        _healthWatch.Margin = New Padding(3, 3, 7, 8)
        _manaWatch.Margin = New Padding(3, 3, 7, 8)
        Dim buffPanel = BuildBuffPanel()
        pixelLayout.Controls.AddRange({_healthWatch, _manaWatch, _criticalWatch, _disconnectWatch, _expWatch, buffPanel})
        pixelLayout.SetFlowBreak(_manaWatch, True)
        pixelLayout.SetFlowBreak(_disconnectWatch, True)
        AddHandler pixelScroll.SizeChanged,
            Sub()
                Dim available = Math.Max(440, pixelScroll.ClientSize.Width - 24)
                Dim cardWidth = If(available >= 860, (available - 24) \ 2, available - 12)
                _healthWatch.Width = cardWidth
                _manaWatch.Width = cardWidth
                _criticalWatch.Width = cardWidth
                _disconnectWatch.Width = cardWidth
                _expWatch.Width = cardWidth
                buffPanel.Width = cardWidth
            End Sub
        pixelScroll.Controls.Add(pixelLayout)
        pixelTab.Controls.Add(pixelScroll)
        Dim toolbar As New FlowLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .WrapContents = True,
            .Padding = New Padding(8, 2, 8, 0)}
        Dim recoveryMatch As New ModernButton With {.Text = "Match to tabs…", .AutoSize = True, .Tag = "primary",
            .AccessibleName = "Match heal and mana to tabs"}
        AddHandler recoveryMatch.Click, Sub() ShowRecoveryMatch()
        AddHandler _findBars.Click, AddressOf FindHudBars
        toolbar.Controls.AddRange({recoveryMatch, _findBars, BuildManaRefillButton(), BuildHpRefillButton()})
        If _boundLauncher IsNot Nothing Then
            toolbar.Controls.Add(_followHud)
            AddHandler _followHud.CheckedChanged, Sub()
                If _loadingUi Then Return
                _nextCharacterRead = 0
                QueueSettingsSave()
            End Sub
        End If
        pixelTab.Controls.Add(toolbar)
        featureTabs.TabPages.AddRange({repeatTab, BuildMobFilterTab(), pixelTab})
        featureTabs.TabPages.Add(BuildTextTab())
        If _boundLauncher IsNot Nothing Then
            _map = New MapNavigator(_boundLauncher, Path.Combine(Path.GetDirectoryName(_settingsPath), $"map-{_boundLauncher.Number}.json"),
                                    Function() Not _running AndAlso Not _pickingPixel AndAlso Not IsDisposed,
                                    sharedRoutes:=_workspace._sharedFarmRoutes)
            _map.BindReturn(Function() _running AndAlso Not IsDisposed,
                Function() If(_observedHud Is Nothing, Rectangle.Empty, _observedHud.Frame.CapturedArea),
                Function() _settings.HealthPixel.Tolerance,
                Function() FreezePending OrElse _disconnectActive OrElse _loginWindows.Values.Any(Function(w) w.Handle = _boundLauncher.Handle AndAlso w.Pid = _boundLauncher.Pid),
                Function() _settings.AutoRespawn, Function() _confirmedWindowName)
            AddHandler _map.CharacterDeathConfirmed, AddressOf ReportMapDeath
            AddHandler _map.RespawnRequested, Sub()
                _deathEpisode.RespawnClicked = True
                ReportRespawnRequested()
            End Sub
            AddHandler _map.LivingRespawnConfirmed, AddressOf ReportMapRespawned
            AddHandler _map.FarmingAreaReached, AddressOf ReportReturnCompleted
            AddHandler _map.ReturnStarted, Sub(mapName) RecordSessionEvent(SessionEvent.ReturnStarted, mapName)
            AddHandler _map.ReturnSucceeded, Sub(mapName) RecordSessionEvent(SessionEvent.ReturnCompleted, mapName)
            AddHandler _map.ReturnFailed, Sub(reason) RecordSessionEvent(SessionEvent.ReturnFailed, reason)
            featureTabs.TabPages.Add(_map)
        End If
        featureTabs.TabPages.Add(BuildProfileTab())
        If _workspace Is Nothing Then
            Dim loginTab As New TabPage("Launcher login")
            loginTab.Controls.Add(_launcherLogin)
            featureTabs.TabPages.Add(loginTab)
        End If
        layout.Controls.Add(featureTabs, 0, 2)
        Dim buttons As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True, .Tag = "card", .Padding = New Padding(8), .Margin = New Padding(0, 0, 0, 10)}
        _start.Tag = "primary"
        _stop.Tag = "danger"
        Dim owner = If(_workspace, Me)
        AddHandler _forceCloseAll.Click, AddressOf owner.ForceCloseAllGames
        buttons.Controls.AddRange({_start, _stop, owner._launcherLogin.CreateLaunchAllShortcut(), _forceCloseAll, _accountRunScope})
        layout.Controls.Add(buttons, 0, 3)
        _status.MaximumSize = New Size(610, 0)
        layout.Controls.Add(_status, 0, 4)
        _hotkeyStatus.Text = "Ctrl+Shift or F8 toggles the active game or selected tab. F10 stops all bots."
        _hotkeyStatus.MaximumSize = New Size(610, 0)
        _hotkeyStatus.Margin = New Padding(0, 8, 0, 0)
        _hotkeyStatus.Tag = "muted"
        layout.Controls.Add(_hotkeyStatus, 0, 5)
        Controls.Add(layout)
    End Sub

    Private Sub ApplyModernTheme()
        UiTheme.Apply(Me)
        UpdateDashboard()
        _floatingToggle?.Invalidate()
    End Sub

    Private Sub UpdateModeHelp()
        Dim help = If(_background.Checked,
            "Keep using other windows while keys go to the selected target. Some games ignore background key messages.",
            "Start brings the target to the front. Switching windows or holding Ctrl, Alt, Shift, or Win pauses the timers.")
        _optionTips.SetToolTip(_background, help)
        _background.AccessibleDescription = help
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        If _workspace IsNot Nothing Then Return
        InitializeGameTabs()
        LoadController()
        Dim toggleRegistered = NativeMethods.RegisterHotKey(Handle, ToggleHotkeyId, NoRepeatModifier, CUInt(Keys.F8))
        Dim stopRegistered = NativeMethods.RegisterHotKey(Handle, StopHotkeyId, NoRepeatModifier, CUInt(Keys.F10))
        _ctrlShiftRegistered = _ctrlShift.SetTarget(Handle)
        If Not _ctrlShiftRegistered OrElse Not toggleRegistered OrElse Not stopRegistered Then
            _hotkeyStatus.Text = $"Ctrl+Shift {If(_ctrlShiftRegistered, "toggles", "unavailable")}   ·   F8 {If(toggleRegistered, "toggles", "unavailable")}   ·   F10 {If(stopRegistered, "stops all", "unavailable")}"
        End If
    End Sub

    Private Sub LoadController()
        Try
            Dim source = _settingsPath
            If _workspace IsNot Nothing AndAlso Not File.Exists(source) Then source = _workspace._settingsPath
            _settings = KeyPresserSettings.Load(source)
            If source <> _settingsPath Then
                _settings.Nickname = ""
                _settings.ExpectedCharacterName = ""
                _settings.AutoRespawn = True
                _settings.Rules = KeyPresserSettings.CreateDefaultRules()
                _settings.HealthPixel = PixelTriggerRule.HealthDefault()
                _settings.ManaPixel = PixelTriggerRule.ManaDefault()
                _settings.CopyManaRefillFrom(New KeyPresserSettings())
                _settings.CopyHpRefillFrom(New KeyPresserSettings())
                _settings.CriticalPixel = PixelTriggerRule.CriticalDefault()
                _settings.BuffPixel = New KeyPresserSettings().BuffPixel
                _settings.AdditionalBuffs = New KeyPresserSettings().AdditionalBuffs
                _settings.NoProgressMinutes = 0
                _settings.TextWatch = New TextWatchSettings()
                _settings.AutoText = New AutoTextSettings()
                _settings.MobFilter = New MobTargetFilter()
            End If
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is System.Text.Json.JsonException
            _status.Text = "Saved settings could not be loaded. Using defaults."
        End Try
        _background.Checked = _settings.BackgroundMode
        _followHud.Checked = _boundLauncher IsNot Nothing AndAlso _settings.FollowCharacterHud
        _numberLaunchers.Checked = _settings.NumberLauncherWindows
        If _workspace Is Nothing Then
            LoadLoot()
            RestoreDashboardColumns()
            _livePage.LoadPreferences(_settings.PreviewGrid, _settings.PreviewRefreshMs)
            _showMini.Checked = _settings.ShowMiniPanel
            LoadGameFps()
            _openInventoryForOro.Checked = _settings.OpenInventoryForMissingOro
            ImperioLauncher.SelectDefault(_settings, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
            _launcherLogin.LoadAccounts(_settings)
        Else
            _settings.DashboardColumnOrder = Array.Empty(Of String)()
            _settings.DashboardColumnWidths.Clear()
            _settings.LauncherAccounts.Clear()
            _settings.LauncherProcessNames.Clear()
            _settings.LoginLauncherPath = ""
            _settings.LauncherPathConfirmed = False
            _settings.ImperioOnlineUpgradeHandled = False
            _settings.AccentColorHex = _workspace._settings.AccentColorHex
        End If
        _showFloating.Checked = _settings.FloatingButtonVisible
        _offText.Text = _settings.FloatingButtonOffText
        _onText.Text = _settings.FloatingButtonOnText
        Dim accent As Color
        If UiTheme.TryParseHex(_settings.AccentColorHex, accent) Then UiTheme.SetAccent(accent)
        LoadProfileControls()
        If _boundLauncher Is Nothing Then
            RefreshWindows()
        Else
            _targets.Items.Add(New WindowChoice With {.Handle = _boundLauncher.Handle, .ProcessId = _boundLauncher.Pid,
                .ProcessName = If(_boundLauncher.ProcessName, "HTLauncher"), .Title = _boundLauncher.Number.ToString()})
            _targets.SelectedIndex = 0
            _status.Text = $"Ready for game {_boundLauncher.Number}."
        End If
        _loadingUi = False
        ApplyModernTheme()
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        If _workspace IsNot Nothing Then Return
        _canShowFloating = True
        _overlayTimer.Start()
        UpdateLauncherWatch()
        UpdateFloatingVisibility()
        UpdateMiniPanel()
    End Sub

    Private Sub StopLauncherWatch()
        ClearRecoveries()
        If _queuedLaunchSlots IsNot Nothing Then
            _queuedLaunchSlots = Nothing
            _launcherLogin.SetLaunchBusy(False)
        End If
        _launcherTimer.Stop()
        _launcherWatch?.Cancel()
        _launcherWatch?.Dispose()
        _launcherWatch = Nothing
    End Sub

    Private Shared Sub CancelRecoveryToken(ByRef source As CancellationTokenSource)
        source?.Cancel()
        source?.Dispose()
        source = Nothing
    End Sub

    Private Sub ClearRecoveries()
        CancelRecoveryToken(_recoveryCancel)
        CancelRecoveryToken(_freezeCancel)
        CancelRecoveryToken(_missingCancel)
        For Each recovery In _recoveries.Values
            recovery.Dispose()
        Next
        _recoveries.Clear()
    End Sub

    Private ReadOnly Property FreezePending As Boolean
        Get
            Return _boundLauncher IsNot Nothing AndAlso If(_workspace._recoveries.GetValueOrDefault(_boundLauncher.Number)?.FreezePending, False)
        End Get
    End Property

    Private ReadOnly Property DeathMonitoring As Boolean
        Get
            Return _running AndAlso _boundLauncher IsNot Nothing AndAlso Not LoginPending AndAlso Not _disconnectActive
        End Get
    End Property

    Private Sub AutoRespawnChanged()
        If _boundLauncher Is Nothing Then Return
        _workspace._recoveries.GetValueOrDefault(_boundLauncher.Number)?.ResetRespawn()
        _map?.AutoRespawnChanged()
    End Sub

    Private Function MonitorForWindow(window As LauncherWindowNumbering.NumberedLauncher) As DisconnectRecovery
        Dim monitor As DisconnectRecovery = Nothing
        If Not _recoveries.TryGetValue(window.Number, monitor) Then
            Dim game = _sessions.GetValueOrDefault(window.Number)
            Dim bound = game?._boundLauncher
            Dim sameWindow = bound IsNot Nothing AndAlso bound.Pid = window.Pid AndAlso
                bound.Started = window.Started AndAlso bound.Handle = window.Handle
            monitor = New DisconnectRecovery(window, If(sameWindow, game._deathEpisode, Nothing))
            _recoveries.Add(window.Number, monitor)
        End If
        Return If(monitor.Matches(window), monitor, Nothing)
    End Function

    Private Sub ReportMapDeath()
        If Not DeathMonitoring OrElse _workspace._sessions.GetValueOrDefault(_boundLauncher.Number) IsNot Me Then Return
        Dim monitor = _workspace.MonitorForWindow(_boundLauncher)
        If monitor IsNot Nothing AndAlso monitor.TryMarkDeathReported() Then ReportCharacterDeath()
    End Sub

    Private Sub PollGameDialogs(windows As List(Of LauncherWindowNumbering.NumberedLauncher), paths As Dictionary(Of Long, String))
        If _reconnectPaused Then Return
        Dim acceptParty = _launcherLogin.PartyInviteBox.Checked
        Dim acceptNotices = _launcherLogin.GameNoticeBox.Checked
        Dim bySlot = windows.ToDictionary(Function(w) w.Number)
        For Each slot In _recoveries.Keys.ToArray()
            Dim monitor = _recoveries(slot)
            Dim saved = paths.ContainsKey(slot) AndAlso _launcherLogin.IsSavedAccount(slot)
            Dim reconnect = saved AndAlso _launcherLogin.ReconnectBox.Checked
            Dim freeze = saved AndAlso _launcherLogin.FreezeBox.Checked
            If Not freeze Then monitor.ResetFreeze()
            If (reconnect AndAlso monitor.Clicked) OrElse (freeze AndAlso monitor.FreezePending) Then Continue For
            Dim watchDeath = If(_sessions.GetValueOrDefault(slot)?.DeathMonitoring, False)
            If Not monitor.Clicked AndAlso (acceptParty OrElse acceptNotices OrElse reconnect OrElse watchDeath OrElse freeze) AndAlso monitor.Matches(bySlot.GetValueOrDefault(slot)) Then Continue For
            monitor.Dispose()
            _recoveries.Remove(slot)
        Next
        For Each window In windows
            Dim slot = window.Number
            Dim saved = paths.ContainsKey(slot) AndAlso _launcherLogin.IsSavedAccount(slot)
            Dim reconnect = saved AndAlso _launcherLogin.ReconnectBox.Checked
            Dim freeze = saved AndAlso _launcherLogin.FreezeBox.Checked
            Dim game = _sessions.GetValueOrDefault(slot)
            Dim watchDeath = If(game?.DeathMonitoring, False)
            game?.CheckGameResponsiveness(game._running OrElse freeze OrElse reconnect)
            If game Is Nothing AndAlso Not freeze Then Continue For
            If Not reconnect AndAlso Not acceptParty AndAlso Not acceptNotices AndAlso Not watchDeath AndAlso Not freeze Then Continue For
            Try
                Dim monitor = MonitorForWindow(window)
                If monitor Is Nothing Then Continue For
                If freeze Then
                    Dim executable = If(window.LaunchedPath, _settings.LoginLauncherPath)
                    If window.LaunchedPath Is Nothing OrElse String.Equals(paths(slot), executable, StringComparison.OrdinalIgnoreCase) Then
                        Select Case monitor.PollFreeze(executable, _freezeCancel.Token)
                            Case DisconnectRecovery.FreezeState.Closing
                                game?.SetGameUnresponsive(True)
                                If game IsNot Nothing AndAlso game.LoginPending Then
                                    _loginCancellation.GetValueOrDefault(slot)?.Cancel()
                                    game._entryConsidered = False
                                End If
                                _launcherLogin.SetSlotStatus(slot, "Game frozen · waiting for exit")
                                Continue For
                            Case DisconnectRecovery.FreezeState.Recovered
                                game?.SetGameUnresponsive(False)
                                _launcherLogin.SetSlotStatus(slot, "Game responding again")
                            Case DisconnectRecovery.FreezeState.Failed
                                _launcherLogin.SetSlotStatus(slot, "Could not close frozen game · check window")
                        End Select
                    End If
                End If
                ' A verified launcher with an unresponsive first window can
                ' be checked for a freeze, but must not receive dialog input.
                If game Is Nothing OrElse game._potionDragActive OrElse game._bagInputBusy OrElse game._autoTextBusy Then Continue For
                Dim reportDeath As Action = If(watchDeath, New Action(AddressOf game.ReportCharacterDeath), Nothing)
                Dim reportDeathCleared As Action = If(watchDeath, New Action(AddressOf game.ReportDeathPromptCleared), Nothing)
                Dim autoRespawn = watchDeath AndAlso game._settings.AutoRespawn AndAlso Not If(game._map?.OwnsRespawnClick, False)
                Dim clicked = monitor.Poll(reconnect, acceptParty, autoRespawn, reportDeath, reportDeathCleared, acceptNotices AndAlso Not game.LoginPending)
                If clicked = DisconnectRecovery.DialogKind.Disconnect Then
                    game.RecordDisconnect()
                    If game._map.ReturnRecoveryActive Then game.RecordSessionEvent(SessionEvent.ReturnFailed, "Disconnected during return")
                    _loginCancellation.GetValueOrDefault(slot)?.Cancel()
                    If game IsNot Nothing AndAlso game._running Then game.StopPressing("Disconnected. Waiting for the game to close.")
                    game?.SetGameFlash(TaskbarWarning.WaitingForExit, True)
                    _launcherLogin.SetSlotStatus(slot, "Accepted disconnect · waiting for exit")
                ElseIf clicked = DisconnectRecovery.DialogKind.PartyInvite Then
                    _launcherLogin.SetSlotStatus(slot, "Party invitation accepted")
                ElseIf clicked = DisconnectRecovery.DialogKind.GameNotice Then
                    _launcherLogin.SetSlotStatus(slot, "GM notice dismissed")
                ElseIf clicked = DisconnectRecovery.DialogKind.Death Then
                    game.ReportRespawnRequested()
                    _launcherLogin.SetSlotStatus(slot, "Respawn requested")
                ElseIf monitor.ExitDelayed Then
                    _launcherLogin.SetSlotStatus(slot, "Game still open · check Aceptar")
                End If
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ComponentModel.Win32Exception
                _launcherLogin.SetSlotStatus(slot, "Checking game window")
            End Try
        Next
    End Sub

    Private Sub UpdateLauncherWatch()
        StopLauncherWatch()
        _numberLaunchers.Text = NumberLaunchersLabel
        _watchStarted = DateTime.UtcNow.Ticks
        _launcherWatch = New CancellationTokenSource()
        _launcherTimer.Start()
        Dim initialScan = ScanLaunchersAsync()
    End Sub

    Friend Sub ReadReturnHandoff(args As IEnumerable(Of String))
        _returnHandoff.UnionWith(args.Where(Function(arg) arg.StartsWith("--resume-return=", StringComparison.Ordinal)))
        Const prefix = "--return-waypoint="
        For Each arg In args.Where(Function(value) value.StartsWith(prefix, StringComparison.Ordinal))
            Dim fields = arg.Substring(prefix.Length).Split("|"c)
            Dim x As Integer, y As Integer
            If (fields.Length <> 4 AndAlso fields.Length <> 6) OrElse String.IsNullOrWhiteSpace(fields(1)) OrElse
                Not Integer.TryParse(fields(2), x) OrElse Not Integer.TryParse(fields(3), y) OrElse
                x < 0 OrElse y < 0 OrElse x > 9999 OrElse y > 9999 Then Continue For
            Dim handoff = "--resume-return=" & fields(0)
            If Not _returnHandoff.Contains(handoff) Then Continue For
            Dim origin As System.Drawing.Point? = Nothing
            Dim ox, oy As Integer
            If fields.Length = 6 AndAlso Integer.TryParse(fields(4), ox) AndAlso Integer.TryParse(fields(5), oy) AndAlso
                ox >= 0 AndAlso oy >= 0 AndAlso ox <= 9999 AndAlso oy <= 9999 Then origin = New System.Drawing.Point(ox, oy)
            _returnWaypoints(handoff) = (fields(1), New System.Drawing.Point(x, y), origin)
        Next
    End Sub

    Friend Sub LaunchSavedAccounts()
        If _entryStoppedThrough > 0 Then Return
        QueueLauncherAccounts(_settings.LauncherAccounts.Keys.OrderBy(Function(number) number).ToArray())
    End Sub

    Private Async Sub QueueLauncherAccounts(slots As Long())
        If _launcherWatch Is Nothing OrElse slots.Length = 0 Then Return
        If Not File.Exists(_settings.LoginLauncherPath) OrElse
            Not String.Equals(Path.GetFileName(_settings.LoginLauncherPath), "HTLauncher.exe", StringComparison.OrdinalIgnoreCase) Then
            _launcherLogin.SetNotice("Choose your HTLauncher.exe and save the accounts before launching.")
            Return
        End If
        _queuedLaunchSlots = slots.Where(Function(slot) _settings.LauncherAccounts.ContainsKey(slot)).ToArray()
        _reconnectPaused = False
        If _launcherLogin.MissingBox.Checked Then _expectedGames.UnionWith(_queuedLaunchSlots)
        _launcherLogin.SetLaunchBusy(True)
        _launcherLogin.SetNotice("Opening the requested game windows…")
        Await ScanLaunchersAsync()
    End Sub

    Private Async Function ScanLaunchersAsync() As Task
        If _launcherScanBusy OrElse _launcherWatch Is Nothing Then Return
        Dim token = _launcherWatch.Token
        Dim slots = _queuedLaunchSlots
        _queuedLaunchSlots = Nothing
        _launcherScanBusy = True
        Try
            Dim numbering = _numberLaunchers.Checked
            Dim executable = _settings.LoginLauncherPath
            Dim paths As New Dictionary(Of Long, String)
            If File.Exists(executable) Then
                For Each slot In _settings.LauncherAccounts.Keys
                    Try
                        paths(slot) = ProcessRenameService.LauncherPath(executable, slot, _settings.LauncherProcessNames.GetValueOrDefault(slot))
                    Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is UnauthorizedAccessException
                        ' Keep other accounts usable if a saved name is invalid.
                    End Try
                Next
            End If
            If _recoveryCancel Is Nothing Then _recoveryCancel = New CancellationTokenSource()
            If _freezeCancel Is Nothing Then _freezeCancel = New CancellationTokenSource()
            If _missingCancel Is Nothing Then _missingCancel = New CancellationTokenSource()
            Dim missingToken = _missingCancel.Token
            Dim reopen As New Dictionary(Of Long, CancellationToken)
            For Each entry In _recoveries
                If _reconnectPaused OrElse Not paths.ContainsKey(entry.Key) OrElse Not _launcherLogin.IsSavedAccount(entry.Key) OrElse
                    Not entry.Value.ReadyToLaunch Then Continue For
                If entry.Value.Clicked Then
                    If _launcherLogin.ReconnectBox.Checked Then reopen(entry.Key) = _recoveryCancel.Token
                ElseIf _launcherLogin.FreezeBox.Checked Then
                    reopen(entry.Key) = _freezeCancel.Token
                End If
            Next
            Dim reserved = _recoveries.Where(Function(entry) entry.Value.Clicked OrElse entry.Value.FreezePending).Select(Function(entry) entry.Key).ToArray()
            Dim manual = If(slots, Array.Empty(Of Long)()).Except(reserved).ToArray()
            Dim missing = DueMissingGames(Environment.TickCount64, paths).Except(reserved).Except(manual).ToArray()
            Dim requested = manual.Union(reopen.Keys).Union(missing).ToArray()
            Dim automatic = missing.Union(reopen.Keys).ToArray()
            Dim held = reserved.Union(_expectedGames).ToArray()
            Dim processName = If(String.IsNullOrWhiteSpace(executable), "HTLauncher", Path.GetFileNameWithoutExtension(executable))
            Dim characterNames As New Dictionary(Of (Pid As Integer, Started As Long, Handle As IntPtr), String)
            For Each game In _sessions.Values
                Dim window = game._boundLauncher
                If game._confirmedWindowName.Length > 0 Then characterNames((window.Pid, window.Started, window.Handle)) = game._confirmedWindowName
            Next
            Dim fps = _settings.GameFpsLimit
            Dim fpsStatus = Await Task.Run(Function() _frameLimit.Apply(executable, paths, fps, requested.Length > 0), token)
            If token.IsCancellationRequested OrElse IsDisposed OrElse Disposing Then Return
            If fps = _settings.GameFpsLimit Then ShowGameFpsStatus(fpsStatus)
            Dim result = Await Task.Run(Function() _launcherNumbers.Scan(token, processName:=processName, assignNumbers:=numbering, launchSlots:=requested, reservedSlots:=held,
                launcherPaths:=paths, sourceExecutable:=executable, characterNames:=characterNames, automaticSlots:=automatic, startInstance:=Function(slot)
                    Dim recoveryToken = If(missing.Contains(slot), missingToken, reopen.GetValueOrDefault(slot, token))
                    Dim path As String = Nothing
                    If Not paths.TryGetValue(slot, path) Then Throw New IOException("Check the launcher path and process name.")
                    Return ProcessRenameService.StartLauncher(executable, path, slot:=slot, cancellation:=recoveryToken)
                End Function))
            If token.IsCancellationRequested OrElse IsDisposed OrElse Disposing Then Return
            ' Account for the old process before disposing a completed freeze or disconnect monitor.
            Dim tabsChanged = SyncGameTabs(result.OpenWindows)
            For Each slot In reopen.Keys
                Dim monitor = _recoveries.GetValueOrDefault(slot)
                If monitor Is Nothing Then Continue For
                Dim status = result.LaunchStatus.GetValueOrDefault(slot)
                If status = "Starting" OrElse status = "Already open or starting" OrElse
                    (_sessions.ContainsKey(slot) AndAlso Not monitor.Matches(_sessions(slot)._boundLauncher)) Then
                    _recoveries.Remove(slot)
                    monitor.Dispose()
                Else
                    monitor.DeferRelaunch()
                End If
            Next
            _numberLaunchers.Text = If(result.FailedCount = 0, NumberLaunchersLabel,
                NumberLaunchersLabel & " — could not rename a window")
            If tabsChanged OrElse result.WindowsChanged Then RefreshWindows()
            _previousVersionSlots = result.PreviousVersionSlots
            For Each slot In _previousVersionSlots.Keys
                If Not _reconnectPaused AndAlso _launcherLogin.MissingBox.Checked AndAlso _launcherLogin.IsSavedAccount(slot) AndAlso
                    _previousVersionSlots(slot) > _entryStoppedThrough Then
                    _expectedGames.Add(slot)
                    _launcherLogin.SetSlotStatus(slot, "Previous game version still open")
                End If
            Next
            For Each entry In result.LaunchStatus
                NoteLaunchResult(entry.Key, entry.Value, Environment.TickCount64)
                Dim restarting = entry.Value = "Starting" AndAlso missing.Contains(entry.Key)
                _launcherLogin.SetSlotStatus(entry.Key, If(restarting, "Reopening missing game", entry.Value))
            Next
            RefreshAccountDashboard()
            If slots IsNot Nothing Then
                Dim started = manual.Count(Function(slot) result.LaunchStatus.GetValueOrDefault(slot) = "Starting")
                _launcherLogin.SetNotice($"Started {started} of {slots.Length} requested. See each window’s status.")
            End If
            ' A startup --launch-saved request may arrive during the initial scan.
            CheckLoginWindows(result, If(slots, _queuedLaunchSlots), token, AddressOf CharacterEntry.RunAsync)
            Dim monitored = result.OpenWindows.Concat(result.FreezeCandidates).ToList()
            RememberOpenGames(monitored, paths)
            PollGameDialogs(monitored, paths)
        Catch ex As OperationCanceledException When token.IsCancellationRequested
            ' The launcher watch stopped while the worker was queued.
        Catch ex As ComponentModel.Win32Exception
            If Not token.IsCancellationRequested Then _numberLaunchers.Text = NumberLaunchersLabel & " — scan unavailable"
        Finally
            _launcherScanBusy = False
            If slots IsNot Nothing AndAlso Not IsDisposed Then _launcherLogin.SetLaunchBusy(False)
        End Try
    End Function

    Private Sub CheckLoginWindows(result As LauncherWindowNumbering.ScanResult, requested As Long(), token As CancellationToken,
                                  verify As Func(Of LauncherWindowNumbering.NumberedLauncher, String, CancellationToken, Task(Of String)))
        For Each window In result.OpenWindows
            Dim slot = window.Number
            Dim game = _sessions.GetValueOrDefault(slot)
            Dim encrypted As String = Nothing
            If game Is Nothing OrElse Not _settings.LauncherAccounts.TryGetValue(slot, encrypted) Then Continue For
            If game.FreezePending Then Continue For
            Dim retry = requested IsNot Nothing AndAlso requested.Contains(slot)
            If game._entryConsidered AndAlso Not retry Then Continue For
            game._entryConsidered = True
            If _reconnectPaused OrElse (Not retry AndAlso window.Started <= _entryStoppedThrough) OrElse
                game._running OrElse game.LoginPending Then Continue For
            ' Existing windows can already be in the world. On an explicit retry the
            ' verified V2 copy must show an empty login form before receiving text.
            Dim needsLogin = window.Started >= _watchStarted AndAlso result.NewLaunchers.Contains(window)
            Dim checkEmptyLogin = Not needsLogin AndAlso retry AndAlso window.LaunchedPath IsNot Nothing
            If Not needsLogin AndAlso Not checkEmptyLogin AndAlso String.IsNullOrWhiteSpace(game._settings.ExpectedCharacterName) Then
                game._entryWaitingForCharacter = True
                _launcherLogin.SetSlotStatus(slot, "Set the usual character in Profile")
                Continue For
            End If
            RunLauncherLogin(game, If(needsLogin, encrypted, Nothing), token, verify, checkEmptyLogin)
        Next
    End Sub

    Private ReadOnly Property LoginPending As Boolean
        Get
            Return _boundLauncher IsNot Nothing AndAlso _loginWindows.GetValueOrDefault(_boundLauncher.Number) Is _boundLauncher
        End Get
    End Property

    Private Async Sub RunLauncherLogin(game As SimpleKeyPresserForm, encrypted As String, token As CancellationToken,
                                       verify As Func(Of LauncherWindowNumbering.NumberedLauncher, String, CancellationToken, Task(Of String)),
                                       checkEmptyLogin As Boolean)
        Dim launcher = game._boundLauncher
        Dim slot = launcher.Number
        game._entryWaitingForCharacter = False
        Dim loginCancel = CancellationTokenSource.CreateLinkedTokenSource(token)
        _loginCancellation(slot) = loginCancel
        _loginWindows(slot) = launcher
        game.UpdateRunButtons()
        UpdateRunButtons()
        Dim startVerified As Boolean
        Try
            If checkEmptyLogin AndAlso launcher.LaunchedPath IsNot Nothing AndAlso ImperioLauncher.UsesV2Login(launcher.LaunchedPath) AndAlso
                Await ImperioLoginPanel.EmptyLoginAsync(launcher, loginCancel.Token) Then
                loginCancel.Token.ThrowIfCancellationRequested()
                If game.IsDisposed OrElse _sessions.GetValueOrDefault(slot) IsNot game Then Return
                encrypted = _settings.LauncherAccounts.GetValueOrDefault(slot)
            End If
            If encrypted IsNot Nothing Then
                Dim executable = _settings.LoginLauncherPath
                If launcher.LaunchedPath IsNot Nothing Then
                    executable = ProcessRenameService.LauncherPath(executable, slot, _settings.LauncherProcessNames.GetValueOrDefault(slot))
                    If Not String.Equals(executable, launcher.LaunchedPath, StringComparison.OrdinalIgnoreCase) Then
                        _launcherLogin.SetSlotStatus(slot, "Launcher name belongs to a different slot")
                        Return
                    End If
                End If
                _launcherLogin.SetSlotStatus(slot, "Waiting for game")
                Dim sent = Await LauncherLogin.SendAsync(launcher, executable, encrypted, loginCancel.Token,
                    sendFollowUp:=String.IsNullOrWhiteSpace(game._settings.ExpectedCharacterName))
                loginCancel.Token.ThrowIfCancellationRequested()
                If Not sent Then
                    _launcherLogin.SetSlotStatus(slot, "Check launcher")
                    Return
                End If
            End If
            Dim expected = game._settings.ExpectedCharacterName
            If String.IsNullOrWhiteSpace(expected) Then
                game._entryWaitingForCharacter = True
                _launcherLogin.SetSlotStatus(slot, "Set the usual character in Profile")
                Return
            End If
            _launcherLogin.SetSlotStatus(slot, "Checking for " & expected)
            Dim issue = Await verify(launcher, expected, loginCancel.Token)
            loginCancel.Token.ThrowIfCancellationRequested()
            If game.IsDisposed OrElse _sessions.GetValueOrDefault(slot) IsNot game Then Return
            If Not String.Equals(expected, game._settings.ExpectedCharacterName, StringComparison.Ordinal) Then
                _launcherLogin.SetSlotStatus(slot, "Character changed · launch again")
            ElseIf issue Is Nothing OrElse issue.Length > 0 Then
                _launcherLogin.SetSlotStatus(slot, If(issue, "Character could not be verified"))
            Else
                game.ConfirmWindowName(expected)
                game._windowNameConfirmation.Reset()
                startVerified = True
            End If
        Catch ex As Exception When loginCancel.IsCancellationRequested OrElse TypeOf ex Is OperationCanceledException
            If Not IsDisposed AndAlso Not Disposing AndAlso _sessions.GetValueOrDefault(slot) Is game AndAlso
                _loginCancellation.GetValueOrDefault(slot) Is loginCancel AndAlso
                Not If(_recoveries.GetValueOrDefault(slot)?.Clicked, False) Then _launcherLogin.SetSlotStatus(slot, "Canceled")
        Catch ex As Exception
            If Not IsDisposed AndAlso Not Disposing AndAlso _sessions.GetValueOrDefault(slot) Is game AndAlso
                _loginCancellation.GetValueOrDefault(slot) Is loginCancel Then _launcherLogin.SetSlotStatus(slot, "Could not check game window")
        Finally
            If _loginCancellation.GetValueOrDefault(slot) Is loginCancel Then
                _loginWindows.Remove(slot)
                _loginCancellation.Remove(slot)
            End If
            loginCancel.Dispose()
            If Not IsDisposed AndAlso Not Disposing AndAlso _sessions.GetValueOrDefault(slot) Is game Then
                game.UpdateRunButtons()
                UpdateRunButtons()
            End If
        End Try
        If startVerified Then
            game.StartPressing()
            ' Attaching to an already open client must not start a walk.
            If encrypted IsNot Nothing AndAlso game._running Then game._map?.CheckLoginSpawn(game._settings.ExpectedCharacterName)
            _launcherLogin.SetSlotStatus(slot, If(game._running, "Running · " & game._settings.ExpectedCharacterName, game._status.Text))
        End If
    End Sub

    Private Sub SaveLauncherAccounts()
        Dim accounts As Dictionary(Of Long, String) = Nothing
        Dim names As Dictionary(Of Long, String) = Nothing
        Dim executable As String = Nothing
        If Not _launcherLogin.TryReadAccounts(accounts, executable, names) Then Return
        Dim previous = _settings.LauncherAccounts
        Dim previousPath = _settings.LoginLauncherPath
        Dim pathConfirmed = _settings.LauncherPathConfirmed
        Dim upgradeHandled = _settings.ImperioOnlineUpgradeHandled
        Dim previousNames = _settings.LauncherProcessNames
        _settings.LauncherProcessNames = names
        _settings.LauncherAccounts = accounts
        _settings.LoginLauncherPath = executable
        _settings.LauncherPathConfirmed = Not String.IsNullOrWhiteSpace(executable)
        _settings.ImperioOnlineUpgradeHandled = _settings.LauncherPathConfirmed
        If SaveSettings() Then
            ' Re-encryption changes even unedited account blobs. Keep pending
            ' recovery for rows whose identity and launcher were left alone.
            For Each slot In _expectedGames.ToArray()
                If Not String.Equals(previousPath, executable, StringComparison.OrdinalIgnoreCase) OrElse
                    Not accounts.ContainsKey(slot) OrElse Not _launcherLogin.IsSavedAccount(slot) Then ForgetGame(slot)
            Next
            _launcherLogin.MarkSaved(accounts)
            UpdateLauncherWatch()
        Else
            _settings.LauncherAccounts = previous
            _settings.LoginLauncherPath = previousPath
            _settings.LauncherPathConfirmed = pathConfirmed
            _settings.ImperioOnlineUpgradeHandled = upgradeHandled
            _settings.LauncherProcessNames = previousNames
            _launcherLogin.SetNotice("Could not save accounts. Check the settings folder and try again.")
        End If
    End Sub

    Private Sub UpdateFloatingVisibility()
        If Not _canShowFloating OrElse IsDisposed OrElse Disposing Then Return
        UpdateDashboard()
        Dim selected = TryCast(_targets.SelectedItem, WindowChoice)
        Dim gameBounds As Rectangle
        If Not _showFloating.Checked OrElse _pickingPixel OrElse selected Is Nothing OrElse
            Not GameOverlayTarget.TryGetVisibleClient(selected.Handle, selected.ProcessId, gameBounds) OrElse
            gameBounds.Width < 148 OrElse gameBounds.Height < 62 Then
            If _floatingToggle IsNot Nothing AndAlso Not _floatingToggle.IsDisposed Then _floatingToggle.Hide()
            Return
        End If
        If _floatingToggle Is Nothing OrElse _floatingToggle.IsDisposed Then
            _floatingToggle = New FloatingToggleForm
            _floatingToggle.SetLabels(_settings.FloatingButtonOffText, _settings.FloatingButtonOnText)
            AddHandler _floatingToggle.ToggleRequested, Sub() TogglePressing()
            AddHandler _floatingToggle.PositionChanged, Sub() SaveFloatingGeometry()
            AddHandler _floatingToggle.SizeChangedByUser, Sub() SaveFloatingGeometry()
            Dim savedSize As Size? = Nothing
            If _settings.FloatingButtonWidth.HasValue AndAlso _settings.FloatingButtonHeight.HasValue Then
                savedSize = New Size(_settings.FloatingButtonWidth.Value, _settings.FloatingButtonHeight.Value)
            End If
            _floatingToggle.RestoreOverlaySize(savedSize)
            _floatingGameHandle = IntPtr.Zero
        End If
        If _floatingGameHandle <> selected.Handle OrElse _floatingGamePid <> selected.ProcessId Then
            Dim savedOffset As System.Drawing.Point? = Nothing
            If _settings.FloatingButtonOffsetX.HasValue AndAlso _settings.FloatingButtonOffsetY.HasValue Then
                savedOffset = New System.Drawing.Point(_settings.FloatingButtonOffsetX.Value, _settings.FloatingButtonOffsetY.Value)
            End If
            _floatingToggle.SetGameBounds(gameBounds, savedOffset)
            _floatingGameHandle = selected.Handle
            _floatingGamePid = selected.ProcessId
        Else
            _floatingToggle.SetGameBounds(gameBounds)
        End If
        UpdateFloatingState()
        _floatingToggle.SetInfo(BuildWidgetInfo())
        ' Visibility follows the selected game independently of the bot's run timer.
        If Not _floatingToggle.Visible Then _floatingToggle.Show()
    End Sub

    Private Function BuildWidgetInfo() As WidgetInfo
        Dim selected = If(_running, _target, TryCast(_targets.SelectedItem, WindowChoice))
        Dim keys As New HashSet(Of String)(_settings.EffectiveRepeatRules().Where(Function(rule) rule.Enabled).Select(Function(rule) rule.Key))
        If _settings.MobFilter.LootOnDeath Then keys.Add("F")
        If _settings.CriticalPixel.Enabled Then keys.Add(_settings.CriticalPixel.Key)
        If _settings.HealthPixel.Enabled Then keys.Add(_settings.HealthPixel.Key)
        If _settings.ManaPixel.Enabled Then keys.Add(_settings.ManaPixel.Key)
        keys.UnionWith(_settings.BuffRules().Where(Function(rule) rule.Enabled).Select(Function(rule) rule.Key))
        keys.UnionWith(_settings.TextWatch.KeyActions().Select(Function(rule) rule.Key))
        Dim activity = If(_running, "RUNNING", "READY")
        If _running AndAlso GroupPaused Then activity = "PAUSED"
        If _running AndAlso Not _settings.BackgroundMode AndAlso _target IsNot Nothing AndAlso
            (Not KeyPresserInput.IsTargetForeground(_target.Handle, _target.ProcessId) OrElse KeyPresserInput.IsModifierPressed()) Then activity = "PAUSED"
        If _running AndAlso _map IsNot Nothing AndAlso _map.BlocksCombat Then activity = If(_map.ReturningToFarm, "ROUTE", "PAUSED")
        If Not _running AndAlso _status.Text.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0 Then activity = "ERROR"
        Return New WidgetInfo With {
            .TargetName = If(selected Is Nothing, "Choose a game", $"{selected.ProcessName} · {selected.ProcessId}"),
            .DeliveryMode = If(_settings.BackgroundMode, "BACKGROUND", "FOREGROUND"),
            .Activity = If(_disconnectActive, "RECONNECT", activity),
            .ActiveKeyCount = keys.Count,
            .SentCount = _rows.Values.Sum(Function(row) row.PressCount),
            .Elapsed = If(_running, TimeSpan.FromMilliseconds(Math.Max(0, _clock.ElapsedMilliseconds - _sessionStart)), _sessionElapsed),
            .Health = PixelWidgetSummary(_settings.HealthPixel, _healthWatch),
            .Mana = PixelWidgetSummary(_settings.ManaPixel, _manaWatch),
            .Breadcrumbs = If(_map?.BreadcrumbSummary, "")
        }
    End Function

    Private Function PixelWidgetSummary(rule As PixelTriggerRule, watch As PixelWatchControl) As String
        If Not rule.NeedsSample() Then Return "OFF"
        If Not rule.HasPoint Then Return "SETUP"
        If Not _running Then Return rule.Key & " · READY"
        Dim status = watch.RuntimeStatus
        If rule.Bar IsNot Nothing Then
            Dim separator = status.IndexOf("%"c)
            If separator > 0 AndAlso Char.IsDigit(status(0)) Then Return status.Substring(0, separator + 1)
        End If
        If status.StartsWith("Color matches", StringComparison.Ordinal) Then Return rule.Key & " · MATCH"
        If status.StartsWith("Color changed", StringComparison.Ordinal) Then Return rule.Key & If(status.Contains("confirming", StringComparison.Ordinal), " · CHECK", " · LOW")
        Return rule.Key & " · WAIT"
    End Function

    Private Sub UpdateDashboard()
        Dim info = BuildWidgetInfo()
        _runBadge.Text = info.Activity
        Dim color = If(info.Activity = "RUNNING", UiTheme.Success, If(info.Activity = "ERROR", UiTheme.Health, If(info.Activity = "PAUSED", UiTheme.Warning, UiTheme.Accent)))
        Dim badgeBack = UiTheme.Tint(color)
        _runBadge.ForeColor = If(UiTheme.ContrastRatio(color, badgeBack) >= 4.5, color, UiTheme.Text)
        _runBadge.BackColor = badgeBack
        _summary.Text = $"{info.SentCount:N0} sent  /  {info.ActiveKeyCount} keys  /  {FloatingToggleForm.FormatElapsed(info.Elapsed)}"
        _status.ForeColor = If(info.Activity = "ERROR", UiTheme.Health, UiTheme.Muted)
    End Sub

    Private Sub SaveFloatingGeometry()
        If _floatingToggle Is Nothing OrElse _floatingToggle.IsDisposed Then Return
        _settings.FloatingButtonOffsetX = _floatingToggle.GameOffset.X
        _settings.FloatingButtonOffsetY = _floatingToggle.GameOffset.Y
        _settings.FloatingButtonWidth = _floatingToggle.Width
        _settings.FloatingButtonHeight = _floatingToggle.Height
        _settings.FloatingButtonX = _floatingToggle.Location.X
        _settings.FloatingButtonY = _floatingToggle.Location.Y
        SaveSettings()
    End Sub

    Private Sub UpdateFloatingState()
        If _floatingToggle Is Nothing OrElse _floatingToggle.IsDisposed Then Return
        Dim canToggle = Not _pickingPixel AndAlso Not IsDisposed AndAlso Not Disposing
        If _floatingToggle.IsRunning <> _running OrElse _floatingToggle.CanToggle <> canToggle Then
            _floatingToggle.UpdateState(_running, canToggle)
        End If
        If _pickingPixel Then
            _floatingToggle.Hide()
        End If
    End Sub

    Private Sub TogglePressing()
        If _pickingPixel OrElse IsDisposed OrElse Disposing Then Return
        If _running OrElse LoginPending Then
            StopFromControls("Stopped.")
        Else
            StartPressing()
        End If
        UpdateFloatingState()
    End Sub

    Private Sub RefreshWindows()
        Dim previous = TryCast(_targets.SelectedItem, WindowChoice)
        Dim choices As New List(Of WindowChoice)
        Dim ownProcessId = Environment.ProcessId
        NativeMethods.EnumWindows(
            Function(hwnd, parameter)
                If Not NativeMethods.IsWindowVisible(hwnd) Then Return True
                Dim title As New StringBuilder(1024)
                NativeMethods.GetWindowText(hwnd, title, title.Capacity)
                If title.Length = 0 Then Return True
                Dim pid As UInteger
                NativeMethods.GetWindowThreadProcessId(hwnd, pid)
                If pid = 0 OrElse pid = ownProcessId Then Return True
                If _sessions.Values.Any(Function(game) game._boundLauncher.Handle = hwnd AndAlso game._boundLauncher.Pid = pid) Then Return True
                Try
                    Using targetProcess = Process.GetProcessById(CInt(pid))
                        choices.Add(New WindowChoice With {
                            .Handle = hwnd, .ProcessId = CInt(pid), .ProcessName = targetProcess.ProcessName, .Title = title.ToString()
                        })
                    End Using
                Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is System.ComponentModel.Win32Exception
                    ' A process can close while Windows is being enumerated.
                End Try
                Return True
            End Function, IntPtr.Zero)
        _targets.BeginUpdate()
        _targets.Items.Clear()
        For Each choice In choices.OrderBy(Function(item) item.ProcessName).ThenBy(Function(item) item.Title)
            _targets.Items.Add(choice)
        Next
        Dim selected = choices.FirstOrDefault(Function(item) previous IsNot Nothing AndAlso item.Handle = previous.Handle AndAlso item.ProcessId = previous.ProcessId)
        If selected Is Nothing Then
            selected = choices.FirstOrDefault(Function(item) item.ProcessName = _settings.TargetProcessName AndAlso item.Title = _settings.TargetWindowTitle)
        End If
        If selected IsNot Nothing Then _targets.SelectedItem = selected
        _targets.EndUpdate()
        UpdatePixelTargetSize()
        If choices.Count = 0 Then _status.Text = "No target windows found. Open the target application, then Refresh."
    End Sub

    Private Sub UpdatePixelTargetSize()
        Dim selected = TryCast(_targets.SelectedItem, WindowChoice)
        Dim client As NativeMethods.RECT
        Dim clientSize As Size = Size.Empty
        If selected IsNot Nothing AndAlso KeyPresserInput.IsValidTarget(selected.Handle, selected.ProcessId) AndAlso
            NativeMethods.GetClientRect(selected.Handle, client) Then
            clientSize = New Size(Math.Max(0, client.Right - client.Left), Math.Max(0, client.Bottom - client.Top))
        End If
        _healthWatch.SetTargetSize(clientSize)
        _manaWatch.SetTargetSize(clientSize)
        _criticalWatch.SetTargetSize(clientSize)
        _disconnectWatch.SetTargetSize(clientSize)
        _expWatch.SetTargetSize(clientSize)
    End Sub

    Private Function IsPixelCaptureCurrent(selected As WindowChoice, capturedSize As Size) As Boolean
        Dim current = TryCast(_targets.SelectedItem, WindowChoice)
        Dim client As NativeMethods.RECT
        Return current IsNot Nothing AndAlso current.Handle = selected.Handle AndAlso current.ProcessId = selected.ProcessId AndAlso
            KeyPresserInput.IsValidTarget(selected.Handle, selected.ProcessId) AndAlso
            NativeMethods.GetClientRect(selected.Handle, client) AndAlso
            client.Right - client.Left = capturedSize.Width AndAlso client.Bottom - client.Top = capturedSize.Height
    End Function

    Private Sub CaptureSettings()
        If _accountList IsNot Nothing Then
            _settings.OpenInventoryForMissingOro = _openInventoryForOro.Checked
            _settings.PreviewGrid = _livePage.GridCount
            _settings.PreviewRefreshMs = _livePage.RefreshMs
            _settings.ShowMiniPanel = _showMini.Checked
            If _miniPanel IsNot Nothing AndAlso _miniPanel.WindowState = FormWindowState.Normal Then _settings.MiniPanelBounds = _miniPanel.Bounds
            _settings.DashboardColumnOrder = _accountList.Columns.Cast(Of ColumnHeader)().OrderBy(Function(c) c.DisplayIndex).Select(Function(c) c.Name).ToArray()
        End If
        If _launcherLogin IsNot Nothing Then
            _settings.ReopenDisconnectedAccounts = _launcherLogin.ReconnectBox.Checked
            _settings.ReopenFrozenAccounts = _launcherLogin.FreezeBox.Checked
            _settings.ReopenMissingAccounts = _launcherLogin.MissingBox.Checked
            _settings.AcceptPartyInvitations = _launcherLogin.PartyInviteBox.Checked
            _settings.DismissGameNotices = _launcherLogin.GameNoticeBox.Checked
        End If
        _settings.BackgroundMode = _background.Checked
        If _boundLauncher IsNot Nothing Then _settings.FollowCharacterHud = _followHud.Checked
        _settings.NumberLauncherWindows = _numberLaunchers.Checked
        _settings.FloatingButtonVisible = _showFloating.Checked
        _settings.FloatingButtonOffText = FloatingToggleForm.NormalizeLabel(_offText.Text, FloatingToggleForm.DefaultOffLabel)
        _settings.FloatingButtonOnText = FloatingToggleForm.NormalizeLabel(_onText.Text, FloatingToggleForm.DefaultOnLabel)
        _settings.Nickname = _nickname.Text.Trim()
        _settings.TextWatch = ReadTextControls()
        If _boundLauncher IsNot Nothing Then _settings.AutoText = ReadAutoText()
        _settings.MobFilter = ReadMobFilterControls()
        _criticalWatch.UseHealthArea(_healthWatch.ReadRule())
        _settings.CriticalPixel = _criticalWatch.ReadRule()
        _settings.BuffPixel = _buffWatches(0).ReadRule()
        _settings.AdditionalBuffs = _buffWatches.Skip(1).Select(Function(watch) watch.ReadRule()).ToArray()
        _settings.NoProgressMinutes = CInt(_expWatch.AlertMinutes.Value)
        _settings.DisconnectPixel = _disconnectWatch.ReadRule()
        _settings.HealthPixel = _healthWatch.ReadRule()
        _settings.ManaPixel = _manaWatch.ReadRule()
        _settings.ExpPixel = _expWatch.ReadRule()
        _settings.Rules = ReadRepeatRules(KeyPresserSettings.SupportedKeys).ToList()
        Dim selected = TryCast(_targets.SelectedItem, WindowChoice)
        If selected IsNot Nothing Then
            _settings.TargetProcessName = selected.ProcessName
            _settings.TargetWindowTitle = selected.Title
        End If
    End Sub

    Private Function SaveSettings() As Boolean
        _settingsSaveTimer.Stop()
        Try
            CaptureSettings()
            _settings.Save(_settingsPath)
            _settingsSaveTimer.Stop()
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            _status.Text = "Could not save settings: " & ex.Message
            Return False
        End Try
    End Function

    Private Sub QueueSettingsSave()
        If _loadingUi OrElse IsDisposed OrElse Disposing Then Return
        _settingsSaveTimer.Stop()
        _settingsSaveTimer.Start()
    End Sub

    Private Sub ApplyButtonLabels()
        If _loadingUi OrElse IsDisposed OrElse Disposing Then Return
        _settings.FloatingButtonOffText = FloatingToggleForm.NormalizeLabel(_offText.Text, FloatingToggleForm.DefaultOffLabel)
        _settings.FloatingButtonOnText = FloatingToggleForm.NormalizeLabel(_onText.Text, FloatingToggleForm.DefaultOnLabel)
        If _floatingToggle IsNot Nothing AndAlso Not _floatingToggle.IsDisposed Then
            _floatingToggle.SetLabels(_settings.FloatingButtonOffText, _settings.FloatingButtonOnText)
        End If
        QueueSettingsSave()
    End Sub

    Private Sub ApplyLiveTimings()
        If _loadingUi OrElse _applyingLiveTimings OrElse _pickingPixel OrElse IsDisposed OrElse Disposing Then Return
        _applyingLiveTimings = True
        Try
            For Each rule In _settings.Rules
                rule.IntervalSeconds = _rows(rule.Key).Interval.Value
            Next
            Dim healthCooldown = _healthWatch.ReadRule().CooldownSeconds
            Dim manaCooldown = _manaWatch.ReadRule().CooldownSeconds
            _settings.HealthPixel.CooldownSeconds = healthCooldown
            _settings.ManaPixel.CooldownSeconds = manaCooldown
            _settings.CriticalPixel.CooldownSeconds = _criticalWatch.ReadRule().CooldownSeconds
            If _running Then
                _schedule.UpdateRules(_settings.EffectiveRepeatRules(), _clock.ElapsedMilliseconds)
                _healthState.UpdateCooldown(healthCooldown)
                _manaState.UpdateCooldown(manaCooldown)
                _criticalState.UpdateCooldown(_settings.CriticalPixel.CooldownSeconds)
            End If
            QueueSettingsSave()
        Finally
            _applyingLiveTimings = False
        End Try
    End Sub

    Private Sub StartPressing()
        If _running OrElse _pickingPixel OrElse LoginPending Then Return
        If _followHud.Checked AndAlso _observedHud IsNot Nothing Then ApplyObservedHud()
        CaptureSettings()
        Dim selected = TryCast(_targets.SelectedItem, WindowChoice)
        If selected Is Nothing Then
            _status.Text = "Choose a target window first."
            Return
        End If
        Dim textEnabled = Enumerable.Range(0, 4).Any(AddressOf _settings.TextWatch.Active)
        If Not (_boundLauncher IsNot Nothing AndAlso (_settings.AutoRespawn OrElse _settings.AutoText.Enabled)) AndAlso Not _settings.MobFilter.LootOnDeath AndAlso Not OroRecoveryEnabled AndAlso Not textEnabled AndAlso
            Not _settings.Rules.Any(Function(rule) rule.Enabled) AndAlso Not PixelRules().Any(Function(rule) rule.NeedsSample()) Then
            _status.Text = "Enable an action or mark a bar area to monitor."
            Return
        End If
        Dim buffs = _settings.BuffRules()
        Dim duplicate = DuplicateBuffKey(buffs)
        If duplicate IsNot Nothing Then
            _status.Text = $"Choose a different key for each enabled buff. {duplicate} is assigned twice."
            Return
        End If
        Dim validationRules = PixelRules().Skip(If(_followHud.Checked, 3, 0)).ToArray()
        For Each rule In validationRules
            If rule.NeedsSample() AndAlso Not rule.HasPoint Then
                _status.Text = If(buffs.Contains(rule), $"Mark the icon for buff {Array.IndexOf(buffs, rule) + 1} first.", If(rule Is _settings.DisconnectPixel, "Pick a pixel for the reconnect alert first.", "Mark a bar area for each enabled recovery rule first."))
                Return
            End If
        Next
        If Not KeyPresserInput.IsValidTarget(selected.Handle, selected.ProcessId) Then
            _status.Text = "The target closed. Refresh and choose its window again."
            Return
        End If
        Dim client As NativeMethods.RECT
        If NativeMethods.GetClientRect(selected.Handle, client) Then
            Dim clientSize As New Size(client.Right - client.Left, client.Bottom - client.Top)
            Dim textError = _settings.TextWatch.Validate(clientSize, False)
            If textError IsNot Nothing Then
                _status.Text = textError
                Return
            End If
            For Each rule In validationRules
                Dim point As System.Drawing.Point
                If rule.NeedsSample() AndAlso Not rule.TryResolvePoint(clientSize, point) Then
                    _status.Text = If(buffs.Contains(rule), "The buff row is outside the game client. Learn the row again.", If(rule Is _settings.DisconnectPixel, "Reconnect pixel is outside the game client. Pick it again.", "Recovery calibration is outside the game client. Mark the bar area again."))
                    Return
                End If
            Next
        End If
        Dim saved = SaveSettings()
        _target = selected
        StartMobFilter()
        Dim owner = If(_workspace, Me)
        owner._reconnectPaused = False
        _stoppedByUser = False
        If _boundLauncher IsNot Nothing AndAlso owner._launcherLogin.MissingBox.Checked AndAlso
            owner._launcherLogin.IsSavedAccount(_boundLauncher.Number) Then owner._expectedGames.Add(_boundLauncher.Number)
        ResetTextActions()
        ConfigureTextRun()
        If _followHud.Checked OrElse RequiresWindowCapture() Then
            _backgroundCapture = New BackgroundPixelCapture(selected.Handle, selected.ProcessId)
        End If
        _schedule = New KeyPressSchedule(_settings.EffectiveRepeatRules(), _clock.ElapsedMilliseconds)
        _experience = New ExperienceProgress()
        ResetBuffRuntime()
        _sentRepeat = False
        _healthState = New PixelTriggerState(_settings.HealthPixel)
        _manaState = New PixelTriggerState(_settings.ManaPixel)
        ResetPotionRefills()
        _criticalState = New PixelTriggerState(_settings.CriticalPixel)
        _manaPending = False
        _healthPercent = Nothing
        _manaPercent = Nothing
        _expPercent = Nothing
        _deferUntil = 0
        _pixelGeneration += 1
        _nextPixelCaptureAt = 0
        For Each row In _rows.Values
            row.PressCount = 0
            row.CountLabel.Text = "0"
        Next
        _map?.Halt("Navigation stopped.")
        _running = True
        RecordSessionEvent(SessionEvent.Note, "Bot started")
        _map?.CombatChanged()
        ' On an update, only the same verified character in the same live client can reclaim a pending return.
        Dim handoff = If(_boundLauncher Is Nothing, "", FormattableString.Invariant($"--resume-return={_boundLauncher.Number}:{_boundLauncher.Pid}:{_boundLauncher.Started}:{_confirmedWindowName}"))
        If _map IsNot Nothing AndAlso KeyPresserSettings.IsCharacterName(_confirmedWindowName) AndAlso owner._returnHandoff.Remove(handoff) Then
            _characterAtDeath = _confirmedWindowName
            _deathAlertName = _confirmedWindowName
            _deathStage = DeathAlertStage.Respawned
            Dim pending As (Map As String, Position As System.Drawing.Point, Origin As System.Drawing.Point?) = Nothing
            If owner._returnWaypoints.Remove(handoff, pending) AndAlso _map.ReturnEnabledForSession() Then
                _map.RestoreInterruptedWaypoint(_confirmedWindowName, pending.Map, pending.Position, pending.Origin)
            ElseIf _map.ReturnEnabledForSession() Then
                _map.PrepareRespawnRecording(_confirmedWindowName)
                _map.BeginRespawnRecording(_confirmedWindowName)
            End If
            RefreshDeathAlert()
        ElseIf _map IsNot Nothing Then
            _map.RestoreReturnCheckpoint(_confirmedWindowName, _settings.ExpectedCharacterName)
        End If
        _sessionStart = _clock.ElapsedMilliseconds
        ResetAutoText()
        _sessionElapsed = TimeSpan.Zero
        _wasReady = False
        SetEditingEnabled(False)
        If saved Then _status.Text = If(_settings.BackgroundMode,
            $"Running in background - {_target.ProcessName} ({_target.ProcessId}). F10 stops.",
            $"Waiting for {_target.ProcessName}. F10 stops.")
        _timer.Start()
        If Not _settings.BackgroundMode Then
            If NativeMethods.IsIconic(_target.Handle) Then NativeMethods.ShowWindow(_target.Handle, NativeMethods.SW_RESTORE)
            NativeMethods.SetForegroundWindow(_target.Handle)
        End If
    End Sub

    Private Sub StopPressing(message As String)
        CancelAutoText()
        ResetPotionRefills()
        If _boundLauncher IsNot Nothing Then _workspace._recoveries.GetValueOrDefault(_boundLauncher.Number)?.ResetRespawn()
        _entryWaitingForCharacter = False
        If LoginPending Then _workspace._loginCancellation.GetValueOrDefault(_boundLauncher.Number)?.Cancel()
        _timer.Stop()
        ReleaseTextSession()
        ReleaseBackgroundCapture()
        ReleaseMobCapture()
        If _running Then
            _sessionElapsed = TimeSpan.FromMilliseconds(Math.Max(0, _clock.ElapsedMilliseconds - _sessionStart))
            RecordSessionEvent(SessionEvent.Note, message)
        End If
        _running = False
        ResetMobEvidence()
        _map?.CombatChanged()
        _dashboardBars.Reset()
        _wasReady = False
        _schedule = Nothing
        _pixelGeneration += 1
        _healthWatch.SetRuntimeStatus("Stopped")
        _manaWatch.SetRuntimeStatus("Stopped")
        _criticalWatch.SetRuntimeStatus("Stopped")
        _disconnectWatch.SetRuntimeStatus("Stopped")
        _expWatch.SetRuntimeStatus("Stopped")
        For Each watch In _buffWatches
            watch.SetRuntimeStatus("Stopped")
        Next
        _experience.Pause()
        _disconnectMatches = 0
        _disconnectMisses = 0
        SetDisconnectAlert(False)
        ClearGameFlash()
        SetEditingEnabled(True)
        _status.Text = message
        SaveSettings()
        UpdateDashboard()
    End Sub

    Private Sub SetEditingEnabled(enabled As Boolean)
        _findBars.Enabled = enabled
        _manaRefillButton.Enabled = enabled
        _hpRefillButton.Enabled = enabled
        _followHud.Enabled = enabled
        _markText.Enabled = enabled
        _testText.Enabled = enabled
        _goldText.Enabled = enabled
        _greenText.Enabled = enabled
        _textGrid.Enabled = enabled
        _areaSelect.Enabled = enabled OrElse _running
        _inventoryControls.Enabled = enabled
        _tryFrozen.Enabled = enabled
        UpdateAutoTextControls()
        Dim allowLiveTiming = _running AndAlso Not _pickingPixel
        _targets.Enabled = enabled
        _refresh.Enabled = enabled
        _background.Enabled = enabled
        _healthWatch.SetEditingEnabled(enabled, allowLiveTiming)
        _manaWatch.SetEditingEnabled(enabled, allowLiveTiming)
        _criticalWatch.SetEditingEnabled(enabled, allowLiveTiming)
        _disconnectWatch.SetEditingEnabled(enabled)
        _expWatch.SetEditingEnabled(enabled)
        _buffCount.Enabled = enabled
        _learnRow.Enabled = enabled
        For Each watch In _buffWatches
            watch.SetEditingEnabled(enabled)
        Next
        _restoreProfile.Enabled = enabled
        _keyTable.Enabled = enabled OrElse allowLiveTiming
        For Each row In _rows.Values
            row.EnabledBox.Enabled = enabled
            row.Interval.Enabled = (enabled OrElse allowLiveTiming) AndAlso row.EnabledBox.Checked
        Next
        _offText.Enabled = Not _pickingPixel
        _onText.Enabled = Not _pickingPixel
        UpdateRunButtons()
        _workspace?.UpdateRunButtons()
        UpdateFloatingState()
    End Sub

    Private Sub OnTimerTick(sender As Object, e As EventArgs)
        If Not _running Then Return
        ' A recovery, buff or repeat key while chat is open would become text.
        If _autoTextBusy Then Return
        If _mobLootKey.Holding AndAlso Not CanHoldMobLoot() Then ResetMobEvidence()
        If FreezePending Then
            If _wasReady Then
                PausePixelChecks("Waiting for frozen game to close.")
                InterruptText()
                _wasReady = False
            End If
            _status.Text = "Waiting for frozen game to close."
            Return
        End If
        If _map IsNot Nothing AndAlso _map.BlocksCombat Then
            If _wasReady Then
                PausePixelChecks("Combat paused for respawn recovery.")
                InterruptText()
                _wasReady = False
            End If
            CheckRouteRecovery()
            _status.Text = _map.RecoveryNotice
            Return
        End If
        ResetRouteRecovery()
        If _loginWindows.Count > 0 AndAlso _loginWindows.Values.Any(Function(window) window.Handle = _target.Handle AndAlso window.Pid = _target.ProcessId) Then
            _wasReady = False
            PausePixelChecks("Waiting for launcher login.")
            InterruptText()
            Return
        End If
        If Not KeyPresserInput.IsValidTarget(_target.Handle, _target.ProcessId) Then
            StopPressing("Target closed. Refresh and choose its window again.")
            Return
        End If
        If Not _settings.BackgroundMode Then
            If Not KeyPresserInput.IsTargetForeground(_target.Handle, _target.ProcessId) Then
                _wasReady = False
                PausePixelChecks("Paused - target is not foreground.")
                InterruptText()
                _status.Text = $"Paused — bring {_target.ProcessName} to the foreground. F10 stops."
                Return
            End If
            If KeyPresserInput.IsModifierPressed() Then
                _wasReady = False
                PausePixelChecks("Paused - release modifier keys.")
                InterruptText()
                _status.Text = "Paused — release Ctrl, Alt, Shift, and Win to resume. F10 stops."
                Return
            End If
        End If
        Dim now = _clock.ElapsedMilliseconds
        If Not _wasReady Then
            _oroWaitFrom = Environment.TickCount64
            _dashboardBars.Reset()
            _schedule.Reset(now)
            _wasReady = True
            _status.Text = If(_settings.BackgroundMode,
                $"Running in background - {_target.ProcessName} ({_target.ProcessId}). F10 stops.",
                $"Running — {_target.ProcessName} ({_target.ProcessId}). F10 stops.")
        End If
        CheckPixelTriggers(now)
        If Not _running OrElse Not _wasReady OrElse (_map IsNot Nothing AndAlso _map.BlocksCombat) Then Return
        If _bagInputBusy OrElse CheckPotionRefill() Then Return
        If now < _deferUntil Then Return
        If _manaPending Then
            _manaPending = False
            If Not SendRecovery(_settings.ManaPixel, False) Then Return
        End If
        If GroupPaused Then Return
        If Not _pauseBuffs AndAlso Not SendDueBuff(now) Then Return
        Dim targetUpdated = PollMobTarget()
        If Not CheckTextTriggers(now) Then Return
        If targetUpdated AndAlso MobLootActive AndAlso Not CheckMobLoot() Then Return
        PollLoot()
        If _bagInputBusy Then Return
        ' Leave E and attack deadlines pending until F-up. Safety checks, potions
        ' and monitoring above still run, and no other character has to wait.
        If _mobLootKey.Holding Then
            If Not CanHoldMobLoot() OrElse Not _mobLootKey.RepeatIfDue() Then ResetMobEvidence()
            Return
        End If
        If PollAutoText(now) Then Return
        If _potionCheck Is Nothing Then CheckMissingOro(Environment.TickCount64)
        If _pauseRepeats Then Return
        Dim paused = ReservedKeys(now)
        If Not PrepareMobRepeats(now, paused, targetUpdated) Then Return
        ' Each enabled key may fire once per tick, including keys with equal intervals.
        For index = 1 To KeyPresserSettings.SupportedKeys.Count
            Dim key = _schedule.NextDueKey(now, paused)
            If key Is Nothing Then Return
            If Not SendConfiguredKey(key) Then Return
            _schedule.RecordPress(key, _clock.ElapsedMilliseconds)
            _sentRepeat = True
            ' The remaining keys need evidence for the new target on the next tick.
            If key = "E" AndAlso MobFilterActive Then Return
        Next
    End Sub

    Private Function SendConfiguredKey(key As String, Optional holdForLoot As Boolean = False) As Boolean
        Dim errorMessage As String = Nothing
        Dim sent As Boolean
        If key = "F" AndAlso holdForLoot Then
            sent = _mobLootKey.TryHold(_target.Handle, _target.ProcessId, Not _settings.BackgroundMode, errorMessage)
        Else
            ' Another rule must not release F early or switch targets during pickup.
            If (key = "F" OrElse key = "E") AndAlso _mobLootKey.Holding Then Return True
            sent = If(_settings.BackgroundMode,
                KeyPresserInput.TryPressBackground(_target.Handle, _target.ProcessId, key, errorMessage),
                KeyPresserInput.TryPress(_target.Handle, _target.ProcessId, key, errorMessage))
        End If
        If Not sent Then
            If errorMessage.StartsWith("Waiting", StringComparison.Ordinal) Then
                _wasReady = False
                PausePixelChecks(errorMessage)
                _status.Text = errorMessage
            Else
                StopPressing(errorMessage)
            End If
            Return False
        End If
        Dim row = _rows(key)
        row.PressCount += 1
        If _keyTable.Visible Then row.CountLabel.Text = row.PressCount.ToString()
        If key = "E" AndAlso (MobFilterActive OrElse MobLootActive) Then MobSelectionChanged(Environment.TickCount64)
        Return True
    End Function

    Private Sub PausePixelChecks(message As String)
        ResetMobEvidence()
        _experience.Pause()
        _sentRepeat = False
        Dim buffs = _settings.BuffRules()
        For slot = 0 To buffs.Length - 1
            _buffPending(slot) = False
            _buffRenewals(slot).Due(Nothing, _clock.ElapsedMilliseconds, 0)
            If buffs(slot).Enabled Then _buffWatches(slot).SetRuntimeStatus(message)
        Next
        _expPercent = Nothing
        If _settings.ExpPixel.Bar IsNot Nothing Then _expWatch.SetRuntimeStatus(message)
        _healthPercent = Nothing
        _manaPercent = Nothing
        _pixelGeneration += 1
        _healthState?.ResetConfirmation()
        _manaState?.ResetConfirmation()
        _criticalState?.ResetConfirmation()
        _manaPending = False
        _disconnectMatches = 0
        _disconnectMisses = 0
        If _settings.CriticalPixel.Enabled Then _criticalWatch.SetRuntimeStatus(message)
        If _settings.DisconnectPixel.Enabled Then _disconnectWatch.SetRuntimeStatus(message)
        If _settings.HealthPixel.NeedsSample() Then _healthWatch.SetRuntimeStatus(message)
        If _settings.ManaPixel.NeedsSample() Then _manaWatch.SetRuntimeStatus(message)
    End Sub

    Private Sub CheckPixelTriggers(now As Long)
        If Not PixelRules().Any(Function(rule) rule.NeedsSample()) Then Return
        If _previewCaptureTask IsNot Nothing Then
            If Not _previewCaptureTask.IsCompleted Then
                PausePixelChecks("Pixel preview is still waiting for the target to respond.")
                Return
            End If
            _previewCaptureTask = Nothing
        End If
        If NativeMethods.IsIconic(_target.Handle) Then
            PausePixelChecks("Pixel checks paused - target is minimized.")
            Return
        End If

        If _pixelCaptureTask IsNot Nothing Then
            If Not _pixelCaptureTask.IsCompleted Then
                If now - _pixelCaptureStarted > 2000 Then PausePixelChecks("Pixel capture is not responding. Waiting for the target.")
                Return
            End If
            Dim result As PixelCaptureResult
            Try
                result = _pixelCaptureTask.GetAwaiter().GetResult()
            Catch ex As Exception
                result = New PixelCaptureResult With {.Generation = _pixelGeneration, .ErrorMessage = "Pixel capture unavailable: " & ex.Message}
            End Try
            _pixelCaptureTask = Nothing
            If result.Generation = _pixelGeneration AndAlso now - _pixelCaptureStarted <= 2000 Then
                If Not String.IsNullOrEmpty(result.ErrorMessage) Then
                    PausePixelChecks(result.ErrorMessage)
                ElseIf Not IsPixelCaptureCurrent(_target, result.ClientSize) Then
                    UpdatePixelTargetSize()
                    PausePixelChecks("Game size changed. Waiting for a fresh pixel capture.")
                Else
                    ProcessCapturedFrame(result, now)
                    If Not _running OrElse Not _wasReady Then Return
                End If
            End If
        End If
        If now < _nextPixelCaptureAt Then Return
        Dim targetHandle = _target.Handle
        Dim targetPid = _target.ProcessId
        Dim generation = _pixelGeneration
        Dim rules = PixelRules()
        _pixelCaptureStarted = now
        _nextPixelCaptureAt = now + 200
        Dim capture = _backgroundCapture
        Dim follow = _followHud.Checked
        Dim hudArea = Rectangle.Empty
        If follow AndAlso _observedHud IsNot Nothing AndAlso SameHudBar(rules(1).Bar, _observedHud.Health) AndAlso
            SameHudBar(rules(2).Bar, _observedHud.Mana) Then hudArea = _observedHud.Frame.CapturedArea
        _pixelCaptureTask = Task.Run(Function() CapturePixelSamples(targetHandle, targetPid, rules, generation, capture, follow, hudArea))
    End Sub

    Private Sub ReleaseBackgroundCapture()
        Dim capture = _backgroundCapture
        If capture Is Nothing Then Return
        _backgroundCapture = Nothing
        If _pixelCaptureTask Is Nothing OrElse _pixelCaptureTask.IsCompleted Then
            capture.Dispose()
        Else
            _pixelCaptureTask.ContinueWith(Sub(task) capture.Dispose(), TaskScheduler.Default)
        End If
    End Sub

    Private Shared Function CapturePixelSamples(hwnd As IntPtr, pid As Integer, rules As PixelTriggerRule(), generation As Integer,
                                               capture As BackgroundPixelCapture, follow As Boolean, hudArea As Rectangle) As PixelCaptureResult
        Dim result As New PixelCaptureResult With {.Generation = generation}
        Dim client As NativeMethods.RECT
        If Not KeyPresserInput.IsValidTarget(hwnd, pid) OrElse Not NativeMethods.GetClientRect(hwnd, client) Then
            result.ErrorMessage = "The selected target window is no longer available."
            Return result
        End If
        result.ClientSize = New Size(client.Right - client.Left, client.Bottom - client.Top)
        Dim points = Enumerable.Repeat(New System.Drawing.Point(-1, -1), rules.Length).ToList()
        Dim offsets = Enumerable.Repeat(-1, rules.Length).ToArray()
        Dim buffOffsets As New List(Of Integer)
        Dim watchRow = rules.Skip(FirstBuffRule).Any(Function(rule) rule.Enabled)
        For i = 0 To rules.Length - 1
            Dim rule = rules(i)
            If i >= FirstBuffRule Then
                If Not watchRow OrElse rule.Icon Is Nothing Then Continue For
                If rule.Icon.Fits(result.ClientSize) Then
                    buffOffsets.Add(points.Count)
                    For j = 0 To 8
                        points.Add(rule.Icon.SamplePoint(j))
                    Next
                Else
                    buffOffsets.Add(-1)
                    result.Errors(i) = "Buff icon outside the game client."
                End If
                Continue For
            End If
            If Not rule.NeedsSample() OrElse Not rule.HasPoint Then Continue For
            If i = 0 AndAlso rules(1).Bar IsNot Nothing Then Continue For
            If rule.Bar IsNot Nothing Then
                If rule.Bar.Fits(result.ClientSize) Then
                    offsets(i) = points.Count
                    For j = 0 To BarCalibration.SampleCount - 1
                        points.Add(rule.Bar.PointAt(j))
                    Next
                Else
                    result.Errors(i) = "Bar outside game client. Mark the full bar again."
                End If
                Continue For
            End If
            result.Samples(i) = ReadTargetPixel(hwnd, pid, rule, result.ClientSize, result.Errors(i))
            Dim point As System.Drawing.Point
            If Not result.Samples(i).HasValue AndAlso rule.TryResolvePoint(result.ClientSize, point) Then points(i) = point
        Next
        Dim hudMarkerOffset = points.Count
        Dim verifyHud = follow AndAlso Not hudArea.IsEmpty AndAlso New Rectangle(Drawing.Point.Empty, result.ClientSize).Contains(hudArea)
        If verifyHud Then
            For Each marker In HudBarProposal.Markers
                points.Add(New Drawing.Point(hudArea.X + marker.X, hudArea.Y + marker.Y))
            Next
        End If
        Dim hudMatches = False
        If capture IsNot Nothing AndAlso points.Any(Function(p) p.X >= 0) AndAlso
            Not NativeMethods.IsIconic(hwnd) AndAlso NativeMethods.IsWindowVisible(hwnd) Then
            Dim samples(points.Count - 1) As Color?
            Dim waiting = capture.Read(result.ClientSize, points.ToArray(), samples)
            If verifyHud Then
                hudMatches = True
                For j = 0 To HudBarProposal.Markers.Length - 1
                    Dim pixel = samples(hudMarkerOffset + j)
                    If Not pixel.HasValue OrElse (pixel.Value.ToArgb() And &HFFFFFF) <> HudBarProposal.Markers(j).Rgb Then
                        hudMatches = False
                        Exit For
                    End If
                Next
            End If
            For i = 0 To rules.Length - 1
                If i >= FirstBuffRule Then
                    If rules(i).Enabled AndAlso rules(i).Icon IsNot Nothing Then
                        Dim slot = i - FirstBuffRule
                        result.BuffPresent(slot) = rules(i).Icon.PresentInRow(samples, buffOffsets, rules(i).Tolerance)
                        If Not result.BuffPresent(slot).HasValue Then result.Errors(i) = If(result.Errors(i), waiting)
                    End If
                ElseIf offsets(i) >= 0 Then
                    result.Percentages(i) = rules(i).Bar.Estimate(samples, offsets(i), rules(i).Tolerance)
                    If Not result.Percentages(i).HasValue Then result.Errors(i) = waiting
                ElseIf points(i).X >= 0 Then
                    result.Samples(i) = samples(i)
                    result.Errors(i) = waiting
                End If
            Next
        End If
        If follow AndAlso Not hudMatches Then
            For i = 0 To 2
                result.Percentages(i) = Nothing
                result.Samples(i) = Nothing
                result.Errors(i) = "Looking for the character's HP/MP panel."
            Next
        End If
        Return result
    End Function

    Private Shared Function ReadTargetPixel(hwnd As IntPtr, pid As Integer, rule As PixelTriggerRule,
                                            expectedSize As Size, ByRef errorMessage As String) As Color?
        Dim point As System.Drawing.Point
        If Not rule.TryResolvePoint(expectedSize, point) Then
            errorMessage = $"Pixel is outside the game client ({expectedSize.Width} x {expectedSize.Height}). Correct X/Y."
            Return Nothing
        End If
        Dim color As Color
        Dim actualSize As Size
        If Not TargetPixelCapture.TryReadClientPixel(hwnd, pid, point, color, actualSize, errorMessage) Then Return Nothing
        If actualSize <> expectedSize Then
            errorMessage = "Game size changed. Waiting for a fresh pixel read."
            Return Nothing
        End If
        Return color
    End Function

    Private Function RecoveryDue(rule As PixelTriggerRule, state As PixelTriggerState, control As PixelWatchControl,
                                   sample As Color?, now As Long, Optional sampleError As String = Nothing,
                                   Optional percent As Integer? = Nothing) As Boolean
        If rule.Bar IsNot Nothing AndAlso rule.NeedsSample() Then
            Dim due = state.EvaluatePercent(percent, now)
            Dim info = If(percent.HasValue, $"{percent.GetValueOrDefault()}%", If(sampleError, "Bar unreadable"))
            If rule.Enabled AndAlso state.ChangedSamples >= 3 Then info &= $" · recovering to {rule.Bar.RecoverTo}%"
            If control Is _manaWatch AndAlso ReservedKeys(now)?.Length > 0 Then info &= " · offensive keys paused"
            control.SetRuntimeStatus(info)
            Return due
        End If
        If Not rule.Enabled Then Return False
        Dim shouldSend = state.Evaluate(sample, now)
        If Not sample.HasValue Then
            control.SetRuntimeStatus(If(sampleError, "Pixel unavailable - waiting."))
        ElseIf state.ChangedSamples = 0 Then
            control.SetRuntimeStatus($"Color matches - #{sample.Value.R:X2}{sample.Value.G:X2}{sample.Value.B:X2}")
        ElseIf state.ChangedSamples < 3 Then
            control.SetRuntimeStatus($"Color changed - confirming {state.ChangedSamples}/3.")
        Else
            control.SetRuntimeStatus("Color changed - low confirmed.")
        End If
        Return shouldSend
    End Function

    Private Function SendRecovery(rule As PixelTriggerRule, heal As Boolean) As Boolean
        If Not SendConfiguredKey(rule.Key) Then Return False
        If _wasReady Then NotePotionAttempt(rule, heal)
        If rule Is _settings.CriticalPixel Then RecordSessionEvent(SessionEvent.Potion, "Critical health · " & rule.Key)
        Dim watch = If(heal, If(rule Is _settings.CriticalPixel, _criticalWatch, _healthWatch), _manaWatch)
        watch.SetRuntimeStatus(watch.RuntimeStatus & $" · queued {rule.Key}")
        Dim sentAt = _clock.ElapsedMilliseconds
        If heal Then _deferUntil = sentAt + 150
        Dim buffs = _settings.BuffRules()
        For slot = 0 To buffs.Length - 1
            If buffs(slot).Enabled AndAlso buffs(slot).Key = rule.Key Then
                _buffPending(slot) = False
                _buffRenewals(slot).RecordSent(sentAt)
            End If
        Next
        ' A shared heal/mana key is sent once and uses a shared last-send time.
        If _settings.HealthPixel.Key = rule.Key Then _healthState.RecordSent(sentAt)
        If _settings.ManaPixel.Key = rule.Key Then
            _manaState.RecordSent(sentAt)
            _manaPending = False
        End If
        If _settings.CriticalPixel.Key = rule.Key Then _criticalState.RecordSent(sentAt)
        Return True
    End Function

    Private Async Sub FindHudBars(sender As Object, e As EventArgs)
        If _running OrElse _pickingPixel Then Return
        Dim selected = TryCast(_targets.SelectedItem, WindowChoice)
        If selected Is Nothing Then
            _status.Text = "Select a game window or open its numbered tab to find the bars."
            Return
        End If
        _pickingPixel = True
        SetEditingEnabled(False)
        Try
            _status.Text = "Looking for the character nameplate and bars…"
            Dim proposal = Await Task.Run(Function() HudBarProposal.Capture(selected.Handle, selected.ProcessId))
            If IsDisposed OrElse Disposing Then Return
            If proposal Is Nothing Then
                _status.Text = "Could not find both bars. Restore the game and make sure the nameplate and some red and blue fill are visible."
                Return
            End If
            If Not IsPixelCaptureCurrent(selected, proposal.Frame.ClientSize) Then
                _status.Text = "The game window changed. Find the bars again."
                Return
            End If
            If Not proposal.Confirm(If(_workspace, Me), AccountLabel(), _healthWatch.ReadRule().Tolerance, _manaWatch.ReadRule().Tolerance) Then
                If Not IsDisposed Then _status.Text = "Bar detection canceled."
                Return
            End If
            If IsDisposed OrElse Disposing Then Return
            If Not IsPixelCaptureCurrent(selected, proposal.Frame.ClientSize) Then
                _status.Text = "The game window changed. Find the bars again."
                Return
            End If
            _healthWatch.SetDetectedBar(proposal.Health, proposal.Frame.ClientSize)
            _manaWatch.SetDetectedBar(proposal.Mana, proposal.Frame.ClientSize)
            If SaveSettings() Then _status.Text = "Detected HP and MP bar areas saved."
        Catch ex As Exception
            If Not IsDisposed Then _status.Text = "Could not detect the bars: " & ex.Message
        Finally
            _pickingPixel = False
            If Not IsDisposed Then SetEditingEnabled(True)
        End Try
    End Sub

    Private Async Function PickPixelAsync(control As PixelWatchControl, caption As String,
                                          Optional sampleCoordinates As Boolean = False, Optional markBar As Boolean = False, Optional rowCount As Integer = 0) As Task
        If _running OrElse _pickingPixel Then Return
        Dim selected = TryCast(_targets.SelectedItem, WindowChoice)
        If selected Is Nothing Then
            _status.Text = "Choose the game window before picking a pixel."
            Return
        End If
        If _pixelCaptureTask IsNot Nothing AndAlso Not _pixelCaptureTask.IsCompleted Then
            _status.Text = "The previous pixel capture is still waiting on the target. Try again when it responds."
            Return
        End If
        If _previewCaptureTask IsNot Nothing AndAlso Not _previewCaptureTask.IsCompleted Then
            _status.Text = "The previous preview is still waiting on the target. Regular key timers remain available."
            Return
        End If
        Dim requestedRule = control?.ReadRule()
        If sampleCoordinates Then requestedRule.Bar = Nothing
        Dim sampled As System.Drawing.Point
        Dim currentClient As NativeMethods.RECT
        If sampleCoordinates AndAlso NativeMethods.GetClientRect(selected.Handle, currentClient) AndAlso
            Not requestedRule.TryResolvePoint(New Size(currentClient.Right - currentClient.Left, currentClient.Bottom - currentClient.Top), sampled) Then
            _status.Text = "X/Y must be inside the game client. (0,0) is the top-left inside the game window."
            Return
        End If
        _pickingPixel = True
        SetEditingEnabled(False)
        _status.Text = If(sampleCoordinates, "Sampling the color at the entered X/Y...", "Capturing target preview...")
        Try
            ' Let the hidden floating control leave the composed screen before sampling.
            Await Task.Delay(75)
            If IsDisposed OrElse Disposing Then Return
            _previewCaptureTask = Task.Run(
                Function()
                    If sampleCoordinates Then
                        Dim sampleResult As New PreviewCaptureResult
                        Dim client As NativeMethods.RECT
                        If Not KeyPresserInput.IsValidTarget(selected.Handle, selected.ProcessId) OrElse
                            Not NativeMethods.GetClientRect(selected.Handle, client) Then
                            sampleResult.ErrorMessage = "The selected target window is no longer available."
                            Return sampleResult
                        End If
                        sampleResult.ClientSize = New Size(client.Right - client.Left, client.Bottom - client.Top)
                        If Not requestedRule.TryResolvePoint(sampleResult.ClientSize, sampleResult.SamplePoint) Then
                            sampleResult.ErrorMessage = "The entered X/Y is outside the game client. Correct the coordinates."
                            Return sampleResult
                        End If
                        sampleResult.SampleColor = ReadTargetPixel(selected.Handle, selected.ProcessId, requestedRule, sampleResult.ClientSize, sampleResult.ErrorMessage)
                        Return sampleResult
                    End If
                    Dim bitmap As Bitmap = Nothing
                    Dim errorMessage As String = Nothing
                    TargetPixelCapture.TryCaptureClient(selected.Handle, selected.ProcessId, bitmap, errorMessage)
                    Return New PreviewCaptureResult With {.Bitmap = bitmap, .ErrorMessage = errorMessage}
                End Function)
            Dim captureTask = _previewCaptureTask
            If Await Task.WhenAny(captureTask, Task.Delay(2000)) IsNot captureTask Then
                ' Leave this task tracked until it ends: starting another native capture
                ' would accumulate blocked workers. Dispose any late frame off the UI thread.
                Dim cleanup = captureTask.ContinueWith(
                    Sub(completed)
                        If completed.Status = TaskStatus.RanToCompletion Then
                            completed.Result.Bitmap?.Dispose()
                        ElseIf completed.IsFaulted Then
                            Dim ignored = completed.Exception
                        End If
                    End Sub, TaskScheduler.Default)
                If Not IsDisposed Then _status.Text = "The target did not answer the preview request. Pixel checks will wait; regular key timers are available."
                Return
            End If
            Dim result = Await captureTask
            _previewCaptureTask = Nothing
            If IsDisposed OrElse Disposing Then
                result.Bitmap?.Dispose()
                Return
            End If
            If sampleCoordinates Then
                If Not result.SampleColor.HasValue Then
                    _status.Text = result.ErrorMessage
                    Return
                End If
                If Not IsPixelCaptureCurrent(selected, result.ClientSize) Then
                    _status.Text = "The game closed or changed size during sampling. Sample the pixel again."
                    Return
                End If
                control.SetTargetSize(result.ClientSize)
                control.SetSampledPixel(result.SamplePoint, result.SampleColor.Value)
                SaveSettings()
                _status.Text = $"Saved pixel ({result.SamplePoint.X}, {result.SamplePoint.Y}) and its reference color."
                Return
            End If
            If result.Bitmap Is Nothing Then
                _status.Text = result.ErrorMessage
                Return
            End If
            Using result.Bitmap
                If Not IsPixelCaptureCurrent(selected, result.Bitmap.Size) Then
                    _status.Text = "The game closed or changed size during capture. Refresh and select the pixel again."
                    Return
                End If
                control?.SetTargetSize(result.Bitmap.Size)
                Dim isBuff = _buffWatches.Contains(control)
                Using picker As New PixelPickerForm(result.Bitmap, caption, markBar, icon:=isBuff, rowCount:=rowCount, textArea:=control Is Nothing)
                    Dim closePicker As EventHandler = Sub() picker.Close()
                    AddHandler Disposed, closePicker
                    Dim picked As DialogResult
                    Try
                        picked = picker.ShowDialog(If(_workspace, Me))
                    Finally
                        RemoveHandler Disposed, closePicker
                    End Try
                    If IsDisposed OrElse Disposing Then Return
                    If picked = DialogResult.OK Then
                        If Not IsPixelCaptureCurrent(selected, result.Bitmap.Size) Then
                            _status.Text = "The game closed or changed size while picking. Select the pixel again."
                            Return
                        End If
                        If control Is Nothing Then
                            If Not (New TextWatchSettings With {.Area = picker.BarArea}).Fits(result.Bitmap.Size) Then
                                _status.Text = "Choose a smaller text area (up to 2048 × 1024)."
                                Return
                            End If
                            SetTextArea(picker.BarArea)
                        ElseIf rowCount > 0 Then
                            LearnBuffRow(picker.BarArea, rowCount, result.Bitmap)
                        ElseIf isBuff Then
                            control.SetIcon(picker.BarArea, result.Bitmap)
                        ElseIf markBar Then
                            control.SetBar(picker.BarArea, picker.FillPoint, result.Bitmap)
                        Else
                            control.SetPickedPixel(picker.SelectedPoint, picker.SelectedColor, result.Bitmap.Size)
                        End If
                        If Not SaveSettings() Then Return
                        _status.Text = If(markBar, "Bar area saved. Start the bot to see its percentage.", "Pixel saved. Enable the check and choose its key and cooldown.")
                        If isBuff Then _status.Text = If(rowCount > 0, $"Learned {rowCount} icons from left to right. Set a key and enable each buff you want to renew.", "Active buff icon saved. Choose its key and enable renewal.")
                        If control Is Nothing Then _status.Text = "Text area saved. Use Read once to check the wording."
                    Else
                        _status.Text = "Pixel selection canceled."
                    End If
                End Using
            End Using
        Catch ex As Exception
            If Not IsDisposed Then _status.Text = "Could not open pixel preview: " & ex.Message
        Finally
            _pickingPixel = False
            If Not IsDisposed Then
                SetEditingEnabled(True)
                UpdateFloatingVisibility()
            End If
        End Try
    End Function

    Protected Overrides Sub WndProc(ByRef message As Message)
        If message.Msg = CtrlShiftShortcut.InputMessage AndAlso _ctrlShiftRegistered Then
            If _ctrlShift.HandleInput(message.LParam) Then HotkeyController().TogglePressing()
        ElseIf message.Msg = NativeMethods.WM_HOTKEY Then
            Select Case message.WParam.ToInt32()
                Case ToggleHotkeyId
                    HotkeyController().TogglePressing()
                Case StopHotkeyId
                    StopAllGames("Stopped with F10.")
            End Select
        End If
        MyBase.WndProc(message)
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        _mobLootKey.Release()
        _timer.Stop()
        _overlayTimer.Stop()
        _settingsSaveTimer.Stop()
        _running = False
        _pixelGeneration += 1
        SaveSettings()
        NativeMethods.UnregisterHotKey(Handle, ToggleHotkeyId)
        NativeMethods.UnregisterHotKey(Handle, StopHotkeyId)
        MyBase.OnFormClosing(e)
        If Not e.Cancel Then
            DisposeMiniPanel()
            StopLauncherWatch()
            For Each slot In _sessions.Keys.ToArray()
                RemoveGameTab(slot)
            Next
            If _ctrlShiftRegistered Then
                _ctrlShift.SetTarget(IntPtr.Zero)
                _ctrlShiftRegistered = False
            End If
            _canShowFloating = False
            _floatingToggle?.Close()
        End If
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _mobLootKey.Release()
            ResetPotionRefills()
            DisposeMiniPanel()
            ClearGameFlash()
            StopLauncherWatch()
            _frameLimit.Dispose()
            _launcherTimer.Dispose()
            ReleaseTextSession()
            _lootStore?.Flush()
            ReleaseBackgroundCapture()
            ReleaseMobCapture()
            _timer.Dispose()
            _overlayTimer.Dispose()
            _settingsSaveTimer.Dispose()
            _optionTips.Dispose()
            _floatingToggle?.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
