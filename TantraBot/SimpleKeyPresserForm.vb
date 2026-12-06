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

    Private Class PixelCaptureResult
        Public Property Generation As Integer
        Public Property HealthColor As Color?
        Public Property ManaColor As Color?
        Public Property HealthError As String
        Public Property ManaError As String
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
    Private ReadOnly _clock As Stopwatch = Stopwatch.StartNew()
    Private ReadOnly _timer As New System.Windows.Forms.Timer With {.Interval = 25}
    Private ReadOnly _overlayTimer As New System.Windows.Forms.Timer With {.Interval = 100}
    Private ReadOnly _launcherTimer As New System.Windows.Forms.Timer With {.Interval = 1000}
    Private ReadOnly _launcherNumbers As New LauncherWindowNumbering
    Private _launcherWatch As CancellationTokenSource
    Private _launcherScanBusy As Boolean
    Private _queuedLaunchSlots As Long()
    Private _watchStarted As Long
    Private ReadOnly _loginWindows As New Dictionary(Of Long, LauncherWindowNumbering.NumberedLauncher)
    Private ReadOnly _launcherLogin As LauncherLoginControl
    Private ReadOnly _settingsSaveTimer As New System.Windows.Forms.Timer With {.Interval = 500}
    Private ReadOnly _rows As New Dictionary(Of String, KeyControls)
    Private ReadOnly _targets As New ModernComboBox With {.Dock = DockStyle.Fill, .DropDownStyle = ComboBoxStyle.DropDownList}
    Private ReadOnly _refresh As New ModernButton With {.Text = "Refresh", .Width = 100, .Height = 34, .Anchor = AnchorStyles.Top Or AnchorStyles.Right}
    Private ReadOnly _background As New CheckBox With {.Text = "Send keys in the background", .AutoSize = True, .Checked = True}
    Private Const NumberLaunchersLabel As String = "Auto-number HTLauncher windows (every second)"
    Private ReadOnly _numberLaunchers As New CheckBox With {.Text = NumberLaunchersLabel, .AutoSize = True, .Checked = True}
    Private ReadOnly _showFloating As New CheckBox With {.Text = "Show on/off button on the game", .AutoSize = True, .Checked = True}
    Private ReadOnly _offText As New TextBox With {.Dock = DockStyle.Fill, .MaxLength = 80, .Text = FloatingToggleForm.DefaultOffLabel, .AccessibleName = "Stopped button text"}
    Private ReadOnly _onText As New TextBox With {.Dock = DockStyle.Fill, .MaxLength = 80, .Text = FloatingToggleForm.DefaultOnLabel, .AccessibleName = "Running button text"}
    Private ReadOnly _accentHex As New TextBox With {.Text = UiTheme.DefaultAccentHex, .MaxLength = 7, .Width = 115, .AccessibleName = "Accent color hex code"}
    Private ReadOnly _accentStatus As New Label With {.Text = "Use a six-digit color such as #38BDF8.", .AutoSize = True, .Tag = "muted"}
    Private ReadOnly _runBadge As New Label With {.Text = "READY", .AutoSize = True, .Padding = New Padding(10, 5, 10, 5), .Font = New Font("Segoe UI", 9, FontStyle.Bold)}
    Private ReadOnly _summary As New Label With {.Text = "0 sent  /  0 keys  /  00:00", .AutoSize = True, .Tag = "muted", .Font = New Font("Consolas", 10)}
    Private ReadOnly _modeHelp As New Label With {.AutoSize = True, .MaximumSize = New Size(610, 0)}
    Private ReadOnly _start As New ModernButton With {.Text = "Start", .AutoSize = True, .Width = 120}
    Private ReadOnly _stop As New ModernButton With {.Text = "Stop", .AutoSize = True, .Width = 120, .Enabled = False}
    Private ReadOnly _status As New Label With {.AutoSize = True, .Dock = DockStyle.Fill, .Text = "Ready. Choose a window and enable at least one key."}
    Private ReadOnly _hotkeyStatus As New Label With {.AutoSize = True, .Dock = DockStyle.Fill, .ForeColor = SystemColors.GrayText}
    Private ReadOnly _keyTable As New TableLayoutPanel
    Private ReadOnly _healthWatch As New PixelWatchControl("Health / red bar", "9", Color.Red)
    Private ReadOnly _manaWatch As New PixelWatchControl("Mana / blue bar", "0", Color.Blue)
    Private ReadOnly _processRename As ProcessRenameControl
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
    Private _floatingToggle As FloatingToggleForm
    Private _canShowFloating As Boolean
    Private _floatingGameHandle As IntPtr
    Private _floatingGamePid As Integer
    Private _loadingUi As Boolean = True
    Private _applyingLiveTimings As Boolean
    Private _sessionStart As Long
    Private _sessionElapsed As TimeSpan

    Public Sub New()
        Me.New(Nothing, Nothing)
    End Sub

    Private Sub New(workspace As SimpleKeyPresserForm, launcher As LauncherWindowNumbering.NumberedLauncher)
        _workspace = workspace
        _boundLauncher = launcher
        If workspace Is Nothing Then
            _launcherLogin = New LauncherLoginControl
            _processRename = New ProcessRenameControl
        Else
            _loginWindows = workspace._loginWindows
            _settingsPath = Path.Combine(Path.GetDirectoryName(workspace._settingsPath), "games", launcher.Number.ToString() & ".json")
        End If
        Text = "NeoBot - Keys, Health and Mana"
        Font = New Font("Segoe UI", 10.0F)
        AutoScaleMode = AutoScaleMode.Dpi
        Dim workArea = Screen.PrimaryScreen.WorkingArea
        ClientSize = New Size(Math.Min(980, Math.Max(720, workArea.Width - 80)), Math.Min(840, Math.Max(590, workArea.Height - 100)))
        MinimumSize = New Size(760, 640)
        StartPosition = FormStartPosition.CenterScreen
        BuildUi()
        AddHandler _start.Click, Sub() StartPressing()
        AddHandler _stop.Click, Sub() StopPressing("Stopped.")
        AddHandler _refresh.Click, Sub() RefreshWindows()
        AddHandler _timer.Tick, AddressOf OnTimerTick
        AddHandler _overlayTimer.Tick, Sub() UpdateFloatingVisibility()
        AddHandler _launcherTimer.Tick, Async Sub() Await ScanLaunchersAsync()
        If _launcherLogin IsNot Nothing Then
            AddHandler _launcherLogin.SaveRequested, Sub() SaveLauncherAccounts()
            AddHandler _launcherLogin.LaunchRequested, AddressOf QueueLauncherAccounts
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
        AddHandler _accentHex.TextChanged, Sub() ApplyAccentColor()
        AddHandler _healthWatch.TimingChanged, Sub() ApplyLiveTimings()
        AddHandler _manaWatch.TimingChanged, Sub() ApplyLiveTimings()
        If _processRename IsNot Nothing Then AddHandler _processRename.UseSelectedProcessRequested, AddressOf UseSelectedExecutable
        AddHandler _background.CheckedChanged, Sub() UpdateModeHelp()
        AddHandler _showFloating.CheckedChanged,
            Sub()
                If Not _canShowFloating Then Return
                UpdateFloatingVisibility()
                SaveSettings()
            End Sub
        AddHandler _healthWatch.PickRequested, Async Sub() Await PickPixelAsync(_healthWatch, "Health / red bar")
        AddHandler _manaWatch.PickRequested, Async Sub() Await PickPixelAsync(_manaWatch, "Mana / blue bar")
        AddHandler _healthWatch.SampleRequested, Async Sub() Await PickPixelAsync(_healthWatch, "Health / red bar", sampleCoordinates:=True)
        AddHandler _manaWatch.SampleRequested, Async Sub() Await PickPixelAsync(_manaWatch, "Mana / blue bar", sampleCoordinates:=True)
        AddHandler _targets.SelectedIndexChanged,
            Sub()
                UpdatePixelTargetSize()
                UpdateFloatingVisibility()
            End Sub
        UpdateModeHelp()
        ApplyModernTheme()
    End Sub

    Private Sub BuildUi()
        Dim layout As New TableLayoutPanel With {
            .Dock = DockStyle.Fill, .Padding = New Padding(20), .ColumnCount = 1, .RowCount = 8, .Tag = "canvas"
        }
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        For index = 0 To 7
            layout.RowStyles.Add(New RowStyle(If(index = 4, SizeType.Percent, SizeType.AutoSize), If(index = 4, 100, 0)))
        Next
        Dim header As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True, .Margin = New Padding(0, 0, 0, 4)}
        header.Controls.Add(New Label With {
            .Text = If(_boundLauncher Is Nothing, "NeoBot", $"Game {_boundLauncher?.Number}"), .Font = New Font("Segoe UI", 24, FontStyle.Bold),
            .AutoSize = True, .Margin = New Padding(0, 0, 10, 2)
        })
        _runBadge.Margin = New Padding(10, 10, 10, 0)
        _summary.Margin = New Padding(14, 16, 0, 0)
        header.Controls.AddRange({_runBadge, _summary})
        layout.Controls.Add(header, 0, 0)
        layout.Controls.Add(New Label With {
            .Text = If(_boundLauncher Is Nothing, "Manual target and shared settings", $"HTLauncher · PID {_boundLauncher?.Pid}"),
            .AutoSize = True, .Tag = "muted", .Margin = New Padding(0, 0, 0, 16)
        }, 0, 1)
        Dim windowRow As New TableLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True, .ColumnCount = 2, .RowCount = 1, .Padding = New Padding(10), .Tag = "card", .Margin = New Padding(0, 0, 0, 10)}
        windowRow.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        windowRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        windowRow.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        _targets.AccessibleName = "Target window"
        _targets.DropDownWidth = 800
        windowRow.Controls.Add(_targets, 0, 0)
        windowRow.Controls.Add(_refresh, 1, 0)
        layout.Controls.Add(windowRow, 0, 2)
        Dim modePanel As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .AutoSize = True, .FlowDirection = FlowDirection.TopDown,
            .WrapContents = False, .Tag = "card", .Padding = New Padding(10), .Margin = New Padding(0, 0, 0, 14)
        }
        modePanel.Controls.Add(_background)
        modePanel.Controls.Add(_modeHelp)
        modePanel.Controls.Add(_showFloating)
        modePanel.Controls.Add(_numberLaunchers)
        _numberLaunchers.Visible = _workspace Is Nothing
        windowRow.Visible = _workspace Is Nothing
        layout.Controls.Add(modePanel, 0, 3)

        Dim keyScroll As New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True, .Margin = New Padding(0, 0, 0, 8)}
        _keyTable.Dock = DockStyle.Top
        _keyTable.AutoSize = True
        _keyTable.ColumnCount = 4
        _keyTable.RowCount = KeyPresserSettings.SupportedKeys.Count + 1
        _keyTable.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 70))
        _keyTable.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 70))
        _keyTable.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        _keyTable.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 90))
        Dim headings = {"Key", "Use", "Every (seconds)", "Sent"}
        For column = 0 To headings.Length - 1
            _keyTable.Controls.Add(New Label With {
                .Text = headings(column), .AutoSize = True, .Font = New Font(Font, FontStyle.Bold),
                .Margin = New Padding(8, 10, 8, 12), .Tag = "muted"
            }, column, 0)
        Next
        Dim rowIndex = 1
        For Each key In KeyPresserSettings.SupportedKeys
            Dim controls As New KeyControls With {
                .EnabledBox = New CheckBox With {.AutoSize = True, .AccessibleName = $"Enable {key}", .Anchor = AnchorStyles.Left},
                .Interval = New NumericUpDown With {
                    .Minimum = 0.1D, .Maximum = 86400D, .DecimalPlaces = 1, .Increment = 0.5D,
                    .Value = 3D, .Width = 160, .Margin = New Padding(8, 5, 8, 5), .Enabled = False, .AccessibleName = $"Interval for {key} in seconds"
                },
                .CountLabel = New Label With {.Text = "0", .AutoSize = True, .Anchor = AnchorStyles.Left, .Tag = "accent", .Font = New Font("Consolas", 11)}
            }
            AddHandler controls.EnabledBox.CheckedChanged, Sub() controls.Interval.Enabled = controls.EnabledBox.Checked
            AddHandler controls.Interval.ValueChanged, Sub() ApplyLiveTimings()
            _rows.Add(key, controls)
            _keyTable.RowStyles.Add(New RowStyle(SizeType.AutoSize))
            _keyTable.Controls.Add(New Label With {
                .Text = key, .Font = New Font("Consolas", 11, FontStyle.Bold), .Width = 44, .Height = 30,
                .AutoSize = False, .TextAlign = ContentAlignment.MiddleCenter, .Anchor = AnchorStyles.Left, .Tag = "keycap", .Margin = New Padding(8, 5, 8, 5)
            }, 0, rowIndex)
            _keyTable.Controls.Add(controls.EnabledBox, 1, rowIndex)
            _keyTable.Controls.Add(controls.Interval, 2, rowIndex)
            _keyTable.Controls.Add(controls.CountLabel, 3, rowIndex)
            rowIndex += 1
        Next
        keyScroll.Controls.Add(_keyTable)
        Dim featureTabs As New ModernTabControl With {.Dock = DockStyle.Fill, .Margin = New Padding(0, 0, 0, 10)}
        Dim repeatTab As New TabPage("Repeat keys")
        repeatTab.Controls.Add(keyScroll)
        repeatTab.Controls.Add(New Label With {
            .Text = "Intervals stay editable while running. Press Enter or leave the field to apply typed times.",
            .AutoSize = True, .Dock = DockStyle.Bottom, .Padding = New Padding(6), .Tag = "muted"
        })
        Dim pixelTab As New TabPage("Auto heal / mana")
        Dim pixelScroll As New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True}
        Dim pixelLayout As New FlowLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .WrapContents = True, .Padding = New Padding(8)}
        _healthWatch.Margin = New Padding(3, 3, 7, 8)
        _manaWatch.Margin = New Padding(3, 3, 7, 8)
        pixelLayout.Controls.AddRange({_healthWatch, _manaWatch})
        Dim pixelHelp As New Label With {
            .Text = "Pick each pixel while its bar is filled. Three changed samples trigger the chosen key; it repeats at the cooldown while low. Auto keys are excluded from Repeat keys.",
            .AutoSize = True, .MaximumSize = New Size(820, 0), .Tag = "muted", .Margin = New Padding(3, 8, 3, 8)
        }
        pixelLayout.Controls.Add(pixelHelp)
        pixelLayout.SetFlowBreak(_manaWatch, True)
        AddHandler pixelScroll.SizeChanged,
            Sub()
                Dim available = Math.Max(440, pixelScroll.ClientSize.Width - 24)
                Dim cardWidth = If(available >= 860, (available - 24) \ 2, available - 12)
                _healthWatch.Width = cardWidth
                _manaWatch.Width = cardWidth
                pixelHelp.MaximumSize = New Size(available - 12, 0)
            End Sub
        pixelScroll.Controls.Add(pixelLayout)
        pixelTab.Controls.Add(pixelScroll)
        featureTabs.TabPages.AddRange({repeatTab, pixelTab})
        Dim buttonTextTab As New TabPage("Button text")
        Dim textLayout As New TableLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .ColumnCount = 2, .Padding = New Padding(10)}
        textLayout.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        textLayout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        textLayout.Controls.Add(New Label With {.Text = "Stopped / OFF", .AutoSize = True, .Anchor = AnchorStyles.Left}, 0, 0)
        textLayout.Controls.Add(_offText, 1, 0)
        textLayout.Controls.Add(New Label With {.Text = "Running / ON", .AutoSize = True, .Anchor = AnchorStyles.Left}, 0, 1)
        textLayout.Controls.Add(_onText, 1, 1)
        Dim textHelp As New Label With {
            .Text = "Edit either label while the bot runs. Changes apply immediately and save automatically. Blank labels use the defaults.",
            .AutoSize = True, .MaximumSize = New Size(560, 0), .Margin = New Padding(3, 10, 3, 3)
        }
        textLayout.Controls.Add(textHelp, 0, 2)
        textLayout.SetColumnSpan(textHelp, 2)
        buttonTextTab.Controls.Add(textLayout)
        featureTabs.TabPages.Add(buttonTextTab)
        If _workspace Is Nothing Then
            Dim processTab As New TabPage("Rename process")
            processTab.Controls.Add(_processRename)
            featureTabs.TabPages.Add(processTab)
            featureTabs.TabPages.Add(BuildAppearanceTab())
            Dim loginTab As New TabPage("Launcher login")
            loginTab.Controls.Add(_launcherLogin)
            featureTabs.TabPages.Add(loginTab)
        End If
        layout.Controls.Add(featureTabs, 0, 4)
        Dim buttons As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True, .Tag = "card", .Padding = New Padding(8), .Margin = New Padding(0, 0, 0, 10)}
        _start.Tag = "primary"
        _stop.Tag = "danger"
        buttons.Controls.AddRange({_start, _stop})
        layout.Controls.Add(buttons, 0, 5)
        _status.MaximumSize = New Size(610, 0)
        layout.Controls.Add(_status, 0, 6)
        _hotkeyStatus.Text = "Ctrl+Shift or F8 toggles the active game or selected tab. F10 stops all games."
        _hotkeyStatus.MaximumSize = New Size(610, 0)
        _hotkeyStatus.Margin = New Padding(0, 8, 0, 0)
        _hotkeyStatus.Tag = "muted"
        layout.Controls.Add(_hotkeyStatus, 0, 7)
        Controls.Add(layout)
    End Sub

    Private Function BuildAppearanceTab() As TabPage
        Dim tab As New TabPage("Appearance")
        Dim layout As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoScroll = True, .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .Padding = New Padding(16)}
        layout.Controls.Add(New Label With {.Text = "Make it yours", .Font = New Font(Font.FontFamily, 16, FontStyle.Bold), .AutoSize = True, .Margin = New Padding(3, 3, 3, 12)})
        layout.Controls.Add(New Label With {.Text = "Accent color · #RRGGBB", .AutoSize = True, .Tag = "muted"})
        Dim row As New FlowLayoutPanel With {.AutoSize = True}
        row.Controls.Add(_accentHex)
        Dim pick As New ModernButton With {.Text = "Choose color...", .AutoSize = True}
        AddHandler pick.Click,
            Sub()
                Using chooser As New ColorDialog With {.Color = UiTheme.Accent, .FullOpen = True}
                    If chooser.ShowDialog(Me) = DialogResult.OK Then _accentHex.Text = UiTheme.ToHex(chooser.Color)
                End Using
            End Sub
        row.Controls.Add(pick)
        layout.Controls.Add(row)
        layout.Controls.Add(_accentStatus)
        layout.Controls.Add(New Label With {.Text = "Color guide", .Font = New Font(Font, FontStyle.Bold), .AutoSize = True, .Margin = New Padding(3, 24, 3, 8)})
        For Each item In {("Running / ready", UiTheme.Success), ("Waiting / paused", UiTheme.Warning), ("Health / heal", UiTheme.Health), ("Mana / recovery", UiTheme.Mana)}
            Dim legend As New FlowLayoutPanel With {.AutoSize = True, .Margin = New Padding(3, 3, 3, 7)}
            legend.Controls.Add(New Panel With {.Width = 24, .Height = 20, .BackColor = item.Item2, .Tag = "color-swatch"})
            legend.Controls.Add(New Label With {.Text = item.Item1 & "   " & UiTheme.ToHex(item.Item2), .AutoSize = True, .Margin = New Padding(8, 1, 3, 3)})
            layout.Controls.Add(legend)
        Next
        layout.Controls.Add(New Label With {.Text = "The game widget shows extra details as you resize it. Drag its header to move it and its lower-right corner to resize.", .AutoSize = True, .MaximumSize = New Size(600, 0), .Tag = "muted", .Margin = New Padding(3, 20, 3, 3)})
        tab.Controls.Add(layout)
        Return tab
    End Function

    Private Sub ApplyModernTheme()
        UiTheme.Apply(Me)
        _modeHelp.ForeColor = UiTheme.Muted
        UpdateDashboard()
        _floatingToggle?.Invalidate()
    End Sub

    Private Sub ApplyAccentColor()
        If _loadingUi OrElse IsDisposed OrElse Disposing Then Return
        Dim color As Color
        If Not UiTheme.TryParseHex(_accentHex.Text, color) Then
            _accentStatus.Text = "Enter a complete hex color, for example #38BDF8."
            _accentStatus.ForeColor = UiTheme.Warning
            Return
        End If
        _settings.AccentColorHex = UiTheme.ToHex(color)
        UiTheme.SetAccent(color)
        ApplyModernTheme()
        _accentStatus.Text = _settings.AccentColorHex & " applied · saved automatically"
        _accentStatus.ForeColor = UiTheme.Success
        QueueSettingsSave()
    End Sub

    Private Sub UpdateModeHelp()
        _modeHelp.Text = If(_background.Checked,
            "Keep using other windows while keys go to the selected target. Some games ignore background key messages.",
            "Start brings the target to the front. Switching windows or holding Ctrl, Alt, Shift, or Win pauses the timers.")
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
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is System.Text.Json.JsonException
            _status.Text = "Saved settings could not be loaded. Using defaults."
        End Try
        _background.Checked = _settings.BackgroundMode
        _numberLaunchers.Checked = _settings.NumberLauncherWindows
        If _workspace Is Nothing Then
            _launcherLogin.LoadAccounts(_settings)
        Else
            _settings.LauncherAccounts.Clear()
            _settings.LoginLauncherPath = ""
            _settings.AccentColorHex = _workspace._settings.AccentColorHex
        End If
        _showFloating.Checked = _settings.FloatingButtonVisible
        _offText.Text = _settings.FloatingButtonOffText
        _onText.Text = _settings.FloatingButtonOnText
        _accentHex.Text = _settings.AccentColorHex
        Dim accent As Color
        If UiTheme.TryParseHex(_settings.AccentColorHex, accent) Then UiTheme.SetAccent(accent)
        _healthWatch.LoadRule(_settings.HealthPixel)
        _manaWatch.LoadRule(_settings.ManaPixel)
        For Each rule In _settings.Rules
            _rows(rule.Key).Interval.Value = rule.IntervalSeconds
            _rows(rule.Key).EnabledBox.Checked = rule.Enabled
        Next
        If _boundLauncher Is Nothing Then
            RefreshWindows()
        Else
            _targets.Items.Add(New WindowChoice With {.Handle = _boundLauncher.Handle, .ProcessId = _boundLauncher.Pid,
                .ProcessName = "HTLauncher", .Title = _boundLauncher.Number.ToString()})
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
    End Sub

    Private Sub StopLauncherWatch()
        If _queuedLaunchSlots IsNot Nothing Then
            _queuedLaunchSlots = Nothing
            _launcherLogin.SetLaunchBusy(False)
        End If
        _launcherTimer.Stop()
        _launcherWatch?.Cancel()
        _launcherWatch?.Dispose()
        _launcherWatch = Nothing
    End Sub

    Private Sub UpdateLauncherWatch()
        StopLauncherWatch()
        _numberLaunchers.Text = NumberLaunchersLabel
        _watchStarted = DateTime.UtcNow.Ticks
        _launcherWatch = New CancellationTokenSource()
        _launcherTimer.Start()
        Dim initialScan = ScanLaunchersAsync()
    End Sub

    Private Async Sub QueueLauncherAccounts(slots As Long())
        If _launcherWatch Is Nothing OrElse slots.Length = 0 Then Return
        If Not File.Exists(_settings.LoginLauncherPath) OrElse
            Not String.Equals(Path.GetFileName(_settings.LoginLauncherPath), "HTLauncher.exe", StringComparison.OrdinalIgnoreCase) Then
            _launcherLogin.SetNotice("Choose your HTLauncher.exe and save the accounts before launching.")
            Return
        End If
        _queuedLaunchSlots = slots.Where(Function(slot) _settings.LauncherAccounts.ContainsKey(slot)).ToArray()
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
            Dim result = Await Task.Run(Function() _launcherNumbers.Scan(token, assignNumbers:=numbering, launchSlots:=slots,
                startInstance:=Function() Process.Start(New ProcessStartInfo(executable) With {
                    .UseShellExecute = False, .WorkingDirectory = Path.GetDirectoryName(executable)})))
            If token.IsCancellationRequested OrElse IsDisposed OrElse Disposing Then Return
            _numberLaunchers.Text = If(result.FailedCount = 0, NumberLaunchersLabel,
                NumberLaunchersLabel & " — could not rename a window")
            If SyncGameTabs(result.OpenWindows) OrElse result.WindowsChanged Then RefreshWindows()
            For Each entry In result.LaunchStatus
                _launcherLogin.SetSlotStatus(entry.Key, entry.Value)
            Next
            If slots IsNot Nothing Then
                Dim started = result.LaunchStatus.Values.Where(Function(status) status = "Starting").Count()
                _launcherLogin.SetNotice($"Started {started} of {slots.Length} requested. See each window’s status.")
            End If
            For Each launcher In result.NewLaunchers
                Dim encrypted As String = Nothing
                If launcher.Started >= _watchStarted AndAlso _settings.LauncherAccounts.TryGetValue(launcher.Number, encrypted) Then
                    RunLauncherLogin(launcher, encrypted, token)
                End If
            Next
        Catch ex As ComponentModel.Win32Exception
            If Not token.IsCancellationRequested Then _numberLaunchers.Text = NumberLaunchersLabel & " — scan unavailable"
        Finally
            _launcherScanBusy = False
            If slots IsNot Nothing AndAlso Not IsDisposed Then _launcherLogin.SetLaunchBusy(False)
        End Try
    End Function

    Private Async Sub RunLauncherLogin(launcher As LauncherWindowNumbering.NumberedLauncher, encrypted As String, token As CancellationToken)
        _loginWindows(launcher.Number) = launcher
        Try
            _launcherLogin.SetSlotStatus(launcher.Number, "Waiting for game")
            Dim sent = Await LauncherLogin.SendAsync(launcher, _settings.LoginLauncherPath, encrypted, token)
            If Not IsDisposed AndAlso Not token.IsCancellationRequested AndAlso _loginWindows.GetValueOrDefault(launcher.Number) Is launcher Then
                _launcherLogin.SetSlotStatus(launcher.Number, If(sent, "Sequence sent", "Check launcher"))
            End If
        Catch ex As OperationCanceledException
            If Not IsDisposed AndAlso _loginWindows.GetValueOrDefault(launcher.Number) Is launcher Then _launcherLogin.SetSlotStatus(launcher.Number, "Canceled")
        Finally
            If _loginWindows.GetValueOrDefault(launcher.Number) Is launcher Then _loginWindows.Remove(launcher.Number)
        End Try
    End Sub

    Private Sub SaveLauncherAccounts()
        Dim accounts As Dictionary(Of Long, String) = Nothing
        Dim executable As String = Nothing
        If Not _launcherLogin.TryReadAccounts(accounts, executable) Then Return
        Dim previous = _settings.LauncherAccounts
        Dim previousPath = _settings.LoginLauncherPath
        _settings.LauncherAccounts = accounts
        _settings.LoginLauncherPath = executable
        If SaveSettings() Then
            UpdateLauncherWatch()
            _launcherLogin.MarkSaved(accounts)
        Else
            _settings.LauncherAccounts = previous
            _settings.LoginLauncherPath = previousPath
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
        If _settings.HealthPixel.Enabled Then keys.Add(_settings.HealthPixel.Key)
        If _settings.ManaPixel.Enabled Then keys.Add(_settings.ManaPixel.Key)
        Dim activity = If(_running, "RUNNING", "READY")
        If _running AndAlso Not _settings.BackgroundMode AndAlso _target IsNot Nothing AndAlso
            (Not KeyPresserInput.IsTargetForeground(_target.Handle, _target.ProcessId) OrElse KeyPresserInput.IsModifierPressed()) Then activity = "PAUSED"
        If Not _running AndAlso _status.Text.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0 Then activity = "ERROR"
        Return New WidgetInfo With {
            .TargetName = If(selected Is Nothing, "Choose a game", $"{selected.ProcessName} · {selected.ProcessId}"),
            .DeliveryMode = If(_settings.BackgroundMode, "BACKGROUND", "FOREGROUND"),
            .Activity = activity,
            .ActiveKeyCount = keys.Count,
            .SentCount = _rows.Values.Sum(Function(row) row.PressCount),
            .Elapsed = If(_running, TimeSpan.FromMilliseconds(Math.Max(0, _clock.ElapsedMilliseconds - _sessionStart)), _sessionElapsed),
            .Health = PixelWidgetSummary(_settings.HealthPixel, _healthWatch),
            .Mana = PixelWidgetSummary(_settings.ManaPixel, _manaWatch)
        }
    End Function

    Private Function PixelWidgetSummary(rule As PixelTriggerRule, watch As PixelWatchControl) As String
        If Not rule.Enabled Then Return "OFF"
        If Not rule.HasPoint Then Return "SETUP"
        If Not _running Then Return rule.Key & " · READY"
        Dim status = watch.RuntimeStatus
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
        If _running Then
            StopPressing("Stopped.")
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

    Private Sub UseSelectedExecutable(sender As Object, e As EventArgs)
        Dim selected = TryCast(_targets.SelectedItem, WindowChoice)
        If selected Is Nothing OrElse Not KeyPresserInput.IsValidTarget(selected.Handle, selected.ProcessId) Then
            _processRename.ShowStatus("Choose an available process in the target list, or Browse EXE.")
            Return
        End If
        Try
            Using targetProcess = Process.GetProcessById(selected.ProcessId)
                Dim moduleInfo = targetProcess.MainModule
                If moduleInfo Is Nothing Then
                    _processRename.ShowStatus("Windows could not read that process's executable. Use Browse EXE.")
                Else
                    _processRename.SetSourceExecutable(moduleInfo.FileName)
                End If
            End Using
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException OrElse
            TypeOf ex Is NotSupportedException OrElse TypeOf ex Is System.ComponentModel.Win32Exception
            _processRename.ShowStatus("Could not read the executable: " & ex.Message & " Use Browse EXE.")
        End Try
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
        _settings.BackgroundMode = _background.Checked
        _settings.NumberLauncherWindows = _numberLaunchers.Checked
        _settings.FloatingButtonVisible = _showFloating.Checked
        _settings.FloatingButtonOffText = FloatingToggleForm.NormalizeLabel(_offText.Text, FloatingToggleForm.DefaultOffLabel)
        _settings.FloatingButtonOnText = FloatingToggleForm.NormalizeLabel(_onText.Text, FloatingToggleForm.DefaultOnLabel)
        Dim accent As Color
        If UiTheme.TryParseHex(_accentHex.Text, accent) Then _settings.AccentColorHex = UiTheme.ToHex(accent)
        _settings.HealthPixel = _healthWatch.ReadRule()
        _settings.ManaPixel = _manaWatch.ReadRule()
        _settings.Rules = KeyPresserSettings.SupportedKeys.Select(
            Function(key) New KeyPresserRule With {
                .Key = key, .Enabled = _rows(key).EnabledBox.Checked, .IntervalSeconds = _rows(key).Interval.Value
            }).ToList()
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
            If _running Then
                _schedule.UpdateRules(_settings.EffectiveRepeatRules(), _clock.ElapsedMilliseconds)
                _healthState.UpdateCooldown(healthCooldown)
                _manaState.UpdateCooldown(manaCooldown)
            End If
            QueueSettingsSave()
        Finally
            _applyingLiveTimings = False
        End Try
    End Sub

    Private Sub StartPressing()
        If _running OrElse _pickingPixel Then Return
        CaptureSettings()
        Dim selected = TryCast(_targets.SelectedItem, WindowChoice)
        If selected Is Nothing Then
            _status.Text = "Choose a target window first."
            Return
        End If
        If Not _settings.Rules.Any(Function(rule) rule.Enabled) AndAlso Not _settings.HealthPixel.Enabled AndAlso Not _settings.ManaPixel.Enabled Then
            _status.Text = "Enable at least one repeating key or a health / mana pixel check."
            Return
        End If
        For Each rule In {_settings.HealthPixel, _settings.ManaPixel}
            If rule.Enabled AndAlso Not rule.HasPoint Then
                _status.Text = "Pick a pixel, or enter X/Y and use Sample color, for each enabled check first."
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
            For Each rule In {_settings.HealthPixel, _settings.ManaPixel}
                Dim point As System.Drawing.Point
                If rule.Enabled AndAlso Not rule.TryResolvePoint(clientSize, point) Then
                    _status.Text = "A pixel coordinate is outside the game client. Correct X/Y and sample its color again."
                    Return
                End If
            Next
        End If
        Dim saved = SaveSettings()
        _target = selected
        If _settings.BackgroundMode AndAlso (_settings.HealthPixel.Enabled OrElse _settings.ManaPixel.Enabled) Then
            _backgroundCapture = New BackgroundPixelCapture(selected.Handle, selected.ProcessId)
        End If
        _schedule = New KeyPressSchedule(_settings.EffectiveRepeatRules(), _clock.ElapsedMilliseconds)
        _healthState = New PixelTriggerState(_settings.HealthPixel)
        _manaState = New PixelTriggerState(_settings.ManaPixel)
        _pixelGeneration += 1
        _nextPixelCaptureAt = 0
        For Each row In _rows.Values
            row.PressCount = 0
            row.CountLabel.Text = "0"
        Next
        _running = True
        _sessionStart = _clock.ElapsedMilliseconds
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
        _timer.Stop()
        ReleaseBackgroundCapture()
        If _running Then _sessionElapsed = TimeSpan.FromMilliseconds(Math.Max(0, _clock.ElapsedMilliseconds - _sessionStart))
        _running = False
        _wasReady = False
        _schedule = Nothing
        _pixelGeneration += 1
        _healthWatch.SetRuntimeStatus("Stopped")
        _manaWatch.SetRuntimeStatus("Stopped")
        SetEditingEnabled(True)
        _status.Text = message
        SaveSettings()
        UpdateDashboard()
    End Sub

    Private Sub SetEditingEnabled(enabled As Boolean)
        Dim allowLiveTiming = _running AndAlso Not _pickingPixel
        _targets.Enabled = enabled
        _refresh.Enabled = enabled
        _background.Enabled = enabled
        _healthWatch.SetEditingEnabled(enabled, allowLiveTiming)
        _manaWatch.SetEditingEnabled(enabled, allowLiveTiming)
        _keyTable.Enabled = enabled OrElse allowLiveTiming
        For Each row In _rows.Values
            row.EnabledBox.Enabled = enabled
            row.Interval.Enabled = (enabled OrElse allowLiveTiming) AndAlso row.EnabledBox.Checked
        Next
        _offText.Enabled = Not _pickingPixel
        _onText.Enabled = Not _pickingPixel
        _start.Enabled = enabled
        _stop.Enabled = Not enabled
        UpdateFloatingState()
    End Sub

    Private Sub OnTimerTick(sender As Object, e As EventArgs)
        If Not _running Then Return
        If _loginWindows.Count > 0 AndAlso _loginWindows.Values.Any(Function(window) window.Handle = _target.Handle AndAlso window.Pid = _target.ProcessId) Then
            _wasReady = False
            PausePixelChecks("Waiting for launcher login.")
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
                _status.Text = $"Paused — bring {_target.ProcessName} to the foreground. F10 stops."
                Return
            End If
            If KeyPresserInput.IsModifierPressed() Then
                _wasReady = False
                PausePixelChecks("Paused - release modifier keys.")
                _status.Text = "Paused — release Ctrl, Alt, Shift, and Win to resume. F10 stops."
                Return
            End If
        End If
        Dim now = _clock.ElapsedMilliseconds
        If Not _wasReady Then
            _schedule.Reset(now)
            _wasReady = True
            _status.Text = If(_settings.BackgroundMode,
                $"Running in background - {_target.ProcessName} ({_target.ProcessId}). F10 stops.",
                $"Running — {_target.ProcessName} ({_target.ProcessId}). F10 stops.")
        End If
        CheckPixelTriggers(now)
        If Not _running OrElse Not _wasReady Then Return
        ' Each enabled key may fire once per tick, including keys with equal intervals.
        For index = 1 To KeyPresserSettings.SupportedKeys.Count
            Dim key = _schedule.NextDueKey(now)
            If key Is Nothing Then Return
            If Not SendConfiguredKey(key) Then Return
            _schedule.RecordPress(key, _clock.ElapsedMilliseconds)
        Next
    End Sub

    Private Function SendConfiguredKey(key As String) As Boolean
        Dim errorMessage As String = Nothing
        Dim sent = If(_settings.BackgroundMode,
            KeyPresserInput.TryPressBackground(_target.Handle, _target.ProcessId, key, errorMessage),
            KeyPresserInput.TryPress(_target.Handle, _target.ProcessId, key, errorMessage))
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
        _rows(key).PressCount += 1
        _rows(key).CountLabel.Text = _rows(key).PressCount.ToString()
        Return True
    End Function

    Private Sub PausePixelChecks(message As String)
        _pixelGeneration += 1
        _healthState?.ResetConfirmation()
        _manaState?.ResetConfirmation()
        If _settings.HealthPixel.Enabled Then _healthWatch.SetRuntimeStatus(message)
        If _settings.ManaPixel.Enabled Then _manaWatch.SetRuntimeStatus(message)
    End Sub

    Private Sub CheckPixelTriggers(now As Long)
        If Not _settings.HealthPixel.Enabled AndAlso Not _settings.ManaPixel.Enabled Then Return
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
                    _healthWatch.SetTargetSize(result.ClientSize)
                    _manaWatch.SetTargetSize(result.ClientSize)
                    ProcessPixelSample(_settings.HealthPixel, _healthState, _healthWatch, result.HealthColor, now, result.HealthError)
                    If Not _running OrElse Not _wasReady Then Return
                    ProcessPixelSample(_settings.ManaPixel, _manaState, _manaWatch, result.ManaColor, now, result.ManaError)
                    If Not _running OrElse Not _wasReady Then Return
                End If
            End If
        End If
        If now < _nextPixelCaptureAt Then Return
        Dim targetHandle = _target.Handle
        Dim targetPid = _target.ProcessId
        Dim generation = _pixelGeneration
        Dim healthRule = _settings.HealthPixel
        Dim manaRule = _settings.ManaPixel
        _pixelCaptureStarted = now
        _nextPixelCaptureAt = now + 200
        Dim capture = _backgroundCapture
        _pixelCaptureTask = Task.Run(Function() CapturePixelSamples(targetHandle, targetPid, healthRule, manaRule, generation, capture))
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

    Private Shared Function CapturePixelSamples(hwnd As IntPtr, pid As Integer, health As PixelTriggerRule,
                                               mana As PixelTriggerRule, generation As Integer,
                                               capture As BackgroundPixelCapture) As PixelCaptureResult
        Dim result As New PixelCaptureResult With {.Generation = generation}
        Dim client As NativeMethods.RECT
        If Not KeyPresserInput.IsValidTarget(hwnd, pid) OrElse Not NativeMethods.GetClientRect(hwnd, client) Then
            result.ErrorMessage = "The selected target window is no longer available."
            Return result
        End If
        result.ClientSize = New Size(client.Right - client.Left, client.Bottom - client.Top)
        If health.Enabled AndAlso health.HasPoint Then result.HealthColor = ReadTargetPixel(hwnd, pid, health, result.ClientSize, result.HealthError)
        If mana.Enabled AndAlso mana.HasPoint Then result.ManaColor = ReadTargetPixel(hwnd, pid, mana, result.ClientSize, result.ManaError)
        If capture Is Nothing OrElse NativeMethods.IsIconic(hwnd) OrElse Not NativeMethods.IsWindowVisible(hwnd) Then Return result
        Dim hp, mp As System.Drawing.Point?
        Dim point As System.Drawing.Point
        If health.Enabled AndAlso health.HasPoint AndAlso Not result.HealthColor.HasValue AndAlso health.TryResolvePoint(result.ClientSize, point) Then hp = point
        If mana.Enabled AndAlso mana.HasPoint AndAlso Not result.ManaColor.HasValue AndAlso mana.TryResolvePoint(result.ClientSize, point) Then mp = point
        If hp.HasValue OrElse mp.HasValue Then
            Dim healthSample, manaSample As Color?
            Dim waiting = capture.Read(result.ClientSize, hp, mp, healthSample, manaSample)
            If hp.HasValue Then
                result.HealthColor = healthSample
                result.HealthError = waiting
            End If
            If mp.HasValue Then
                result.ManaColor = manaSample
                result.ManaError = waiting
            End If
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

    Private Sub ProcessPixelSample(rule As PixelTriggerRule, state As PixelTriggerState, control As PixelWatchControl,
                                   sample As Color?, now As Long, Optional sampleError As String = Nothing)
        If Not rule.Enabled Then Return
        Dim shouldSend = state.Evaluate(sample, now)
        If Not sample.HasValue Then
            control.SetRuntimeStatus(If(sampleError, "Pixel unavailable - waiting."))
        ElseIf state.ChangedSamples = 0 Then
            control.SetRuntimeStatus($"Color matches - #{sample.Value.R:X2}{sample.Value.G:X2}{sample.Value.B:X2}")
        ElseIf state.ChangedSamples < 3 Then
            control.SetRuntimeStatus($"Color changed - confirming {state.ChangedSamples}/3.")
        Else
            control.SetRuntimeStatus($"Color changed - key {rule.Key}, cooldown {rule.CooldownSeconds:0.0}s.")
        End If
        If Not shouldSend OrElse Not SendConfiguredKey(rule.Key) Then Return
        Dim sentAt = _clock.ElapsedMilliseconds
        ' A shared heal/mana key is sent once and uses a shared last-send time.
        If _settings.HealthPixel.Key = rule.Key Then _healthState.RecordSent(sentAt)
        If _settings.ManaPixel.Key = rule.Key Then _manaState.RecordSent(sentAt)
    End Sub

    Private Async Function PickPixelAsync(control As PixelWatchControl, caption As String,
                                          Optional sampleCoordinates As Boolean = False) As Task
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
        Dim requestedRule = control.ReadRule()
        Dim sampled As System.Drawing.Point
        Dim currentClient As NativeMethods.RECT
        If sampleCoordinates AndAlso NativeMethods.GetClientRect(selected.Handle, currentClient) AndAlso
            Not requestedRule.TryResolvePoint(New Size(currentClient.Right - currentClient.Left, currentClient.Bottom - currentClient.Top), sampled) Then
            _status.Text = "X/Y must be inside the game client. (0,0) is the top-left inside the game window."
            Return
        End If
        _pickingPixel = True
        SetEditingEnabled(False)
        _stop.Enabled = False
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
                control.SetTargetSize(result.Bitmap.Size)
                Using picker As New PixelPickerForm(result.Bitmap, caption)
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
                        control.SetPickedPixel(picker.SelectedPoint, picker.SelectedColor, result.Bitmap.Size)
                        SaveSettings()
                        _status.Text = "Pixel saved. Enable the check and choose its key and cooldown."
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
                    If _launcherWatch IsNot Nothing Then UpdateLauncherWatch()
                    If _running Then StopPressing("Stopped with F10.")
                    For Each game In _sessions.Values
                        If game._running Then game.StopPressing("Stopped with F10.")
                    Next
            End Select
        End If
        MyBase.WndProc(message)
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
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
            StopLauncherWatch()
            _launcherTimer.Dispose()
            ReleaseBackgroundCapture()
            _timer.Dispose()
            _overlayTimer.Dispose()
            _settingsSaveTimer.Dispose()
            _floatingToggle?.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
