' UI-thread snapshot shared by the preview grid, mini panel and session ledger.
Friend NotInheritable Class GameOverview
    Public Slot As Long
    Public Name As String = ""
    Public Status As String = ""
    Public Alert As String = ""
    Public MapName As String = ""
    Public Hp As Integer?
    Public Window As LauncherWindowNumbering.NumberedLauncher
    Public BlockPreviewInput As Boolean
    Public Online As Boolean
    Public Running As Boolean
    Public Recovering As Boolean
    Public HasProblem As Boolean
    Public Accent As Color
End Class

Partial Public Class SimpleKeyPresserForm
    Private _livePage As LivePreviewPage
    Private _statistics As SessionStatistics
    Private _sessionPage As SessionPage
    Private _miniPanel As MiniControlPanel
    Private _showMini As CheckBox
    Private _gameFpsEnabled As CheckBox
    Private _gameFps As NumericUpDown
    Private _gameFpsStatus As Label
    Private Const GameFpsHelp As String = "NVIDIA limits the frame rate of the numbered HTLauncher-N.exe game copies on the next launch. " &
        "Relaunch open games to use the new setting. Clear the checkbox to turn the cap off. Preview refresh is separate."
    Private _pauseAll As ModernButton
    Private _groupPaused As Boolean
    Private _disconnectCounted As Boolean

    Private Sub BuildOverviewTabs(tabs As TabControl)
        tabs.Padding = New System.Drawing.Point(6, 4)
        _statistics = New SessionStatistics()
        _livePage = New LivePreviewPage(AddressOf ActivateGame, AddressOf QueueSettingsSave)
        _livePage.PointerBusy = Function(slot)
            Dim game = _sessions.GetValueOrDefault(slot)
            Return game IsNot Nothing AndAlso (game._potionDragActive OrElse game._bagInputBusy OrElse game._autoTextBusy)
        End Function
        _previewOroSummary = AddOroSummary(_livePage)
        AddHandler _livePage.TargetSelectionChanged,
            Sub(slot)
                Dim game = _sessions.GetValueOrDefault(slot)
                If game IsNot Nothing AndAlso game._running AndAlso (game.MobFilterActive OrElse game.MobLootActive) Then game.MobSelectionChanged(Environment.TickCount64)
            End Sub
        _sessionPage = New SessionPage(_statistics)
        AddHandler _sessionPage.CharacterActivated, AddressOf ActivateSessionGame
        _sessionOroSummary = AddOroSummary(_sessionPage)
        _lootPage = New LootPage(AddressOf LootWindows, AddressOf ApplyLootSettings)
        _lootOroSummary = AddOroSummary(_lootPage)
        tabs.TabPages.AddRange({BuildDashboardTab(), _livePage, _sessionPage, _lootPage})
    End Sub

    Private Sub AddGroupControls(actions As FlowLayoutPanel)
        _showMini = New CheckBox With {.AutoSize = True, .Text = "Mini panel", .Anchor = AnchorStyles.Left}
        _pauseAll = New ModernButton With {.AutoSize = True, .Text = "Pause all"}
        _optionTips.SetToolTip(_pauseAll, "Pause combat, buffs and text actions. Healing and recovery stay active.")
        _optionTips.SetToolTip(_showMini, "Show character status and controls above your games.")
        AddHandler _pauseAll.Click, Sub() ToggleGroupPause()
        AddHandler _showMini.CheckedChanged, Sub()
            If _loadingUi OrElse Disposing OrElse IsDisposed Then Return
            UpdateMiniPanel()
            QueueSettingsSave()
        End Sub
        actions.Controls.AddRange({_pauseAll, _showMini})

        Dim limits As New FlowLayoutPanel With {.AutoSize = True, .WrapContents = False, .Margin = Padding.Empty, .Anchor = AnchorStyles.Left}
        _gameFpsEnabled = New CheckBox With {.AutoSize = True, .Text = "Game FPS cap", .Checked = True, .Anchor = AnchorStyles.Left}
        _gameFps = New RepeatIntervalEditor With {.AccessibleName = "Game FPS limit", .Width = 58, .Anchor = AnchorStyles.Left,
            .Minimum = KeyPresserSettings.MinGameFps, .Maximum = KeyPresserSettings.MaxGameFps, .Value = KeyPresserSettings.MaxGameFps}
        _gameFpsStatus = New Label With {.AccessibleName = "Game FPS status", .Width = 220, .TextAlign = ContentAlignment.MiddleLeft,
            .AutoEllipsis = True, .Anchor = AnchorStyles.Left, .Tag = "muted"}
        _optionTips.SetToolTip(_gameFpsEnabled, GameFpsHelp)
        _optionTips.SetToolTip(_gameFps, GameFpsHelp)
        AddHandler _gameFpsEnabled.CheckedChanged, Sub() ChangeGameFps()
        AddHandler _gameFps.ValueChanged, Sub() ChangeGameFps()
        limits.Controls.AddRange({_gameFpsEnabled, _gameFps, _gameFpsStatus})
        actions.Controls.Add(limits)
    End Sub

    Private Sub LoadGameFps()
        _gameFpsEnabled.Checked = _settings.GameFpsLimit <> 0
        _gameFps.Enabled = _gameFpsEnabled.Checked
        _gameFps.Value = If(_gameFpsEnabled.Checked, _settings.GameFpsLimit, KeyPresserSettings.MaxGameFps)
        ShowGameFpsStatus(If(_gameFpsEnabled.Checked, "Next game launch", "Off"))
    End Sub

    Private Sub ChangeGameFps()
        If _loadingUi OrElse Disposing OrElse IsDisposed Then Return
        _gameFps.Enabled = _gameFpsEnabled.Checked
        _settings.GameFpsLimit = If(_gameFpsEnabled.Checked, CInt(_gameFps.Value), 0)
        ShowGameFpsStatus(If(_gameFpsEnabled.Checked, "Next game launch", "Off on next launch"))
        QueueSettingsSave()
    End Sub

    Private Sub ShowGameFpsStatus(message As String)
        If _gameFpsStatus.Text = message Then Return
        _gameFpsStatus.Text = message
        _optionTips.SetToolTip(_gameFpsStatus, message & vbCrLf & GameFpsHelp)
    End Sub

    Private Sub UpdateMiniPanel()
        If Not _showMini.Checked Then
            _miniPanel?.Close()
            Return
        End If
        If _miniPanel IsNot Nothing Then Return
        Dim panel As New MiniControlPanel(AddressOf ActivateGame, AddressOf StartOpenGames, AddressOf ToggleGroupPause,
                                         Sub() StopAllGames("Stopped from mini panel."), Sub() OpenAlertDashboard(Me, EventArgs.Empty))
        _miniPanel = panel
        Dim saved = _settings.MiniPanelBounds
        Dim area = If(saved.IsEmpty, Screen.FromControl(Me), Screen.FromRectangle(saved)).WorkingArea
        If saved.IsEmpty Then saved = New Rectangle(area.Right - panel.Width - 12, area.Top + 12, panel.Width, panel.Height)
        panel.StartPosition = FormStartPosition.Manual
        panel.Bounds = FitPanel(saved, panel.MinimumSize, area)
        AddHandler panel.ResizeEnd, Sub()
            If panel.WindowState = FormWindowState.Normal Then
                _settings.MiniPanelBounds = panel.Bounds
                QueueSettingsSave()
            End If
        End Sub
        AddHandler panel.FormClosed, Sub()
            If _miniPanel IsNot panel Then Return
            _miniPanel = Nothing
            If Not Disposing AndAlso Not IsDisposed Then _showMini.Checked = False
        End Sub
        ' A form owned by the main window would disappear when the bot is minimized.
        panel.Show()
        RefreshAccountDashboard()
    End Sub

    Friend Shared Function FitPanel(saved As Rectangle, minimum As Size, area As Rectangle) As Rectangle
        Dim w = Math.Min(area.Width, Math.Max(minimum.Width, saved.Width))
        Dim h = Math.Min(area.Height, Math.Max(minimum.Height, saved.Height))
        Return New Rectangle(Math.Clamp(saved.X, area.Left, area.Right - w), Math.Clamp(saved.Y, area.Top, area.Bottom - h), w, h)
    End Function

    Private Sub DisposeMiniPanel()
        Dim panel = _miniPanel
        _miniPanel = Nothing
        panel?.Dispose()
    End Sub

    Private Sub ActivateGame(slot As Long)
        Dim game = _sessions.GetValueOrDefault(slot)
        ActivateTarget(TryCast(game?._targets.SelectedItem, WindowChoice))
    End Sub

    Private Sub ActivateSessionGame(character As SessionStatistics.Totals)
        Dim game = _sessions.GetValueOrDefault(character.Slot)
        If game IsNot Nothing AndAlso game.SessionName() <> character.Name Then
            _status.Text = $"Game {character.Slot} is now showing a different character."
            Return
        End If
        _status.Text = $"Selected {character} in Session."
        ActivateGame(character.Slot)
    End Sub

    Private Sub StartOpenGames()
        If _sessions.Count > 0 Then RunFromGeneral(True)
    End Sub

    Private ReadOnly Property GroupPaused As Boolean
        Get
            Return If(_workspace, Me)._groupPaused
        End Get
    End Property

    Private Sub ToggleGroupPause()
        SetGroupPause(Not _groupPaused)
        RefreshAccountDashboard()
    End Sub

    Private Sub SetGroupPause(paused As Boolean)
        If _groupPaused = paused Then Return
        _groupPaused = paused
        _pauseAll.Text = If(paused, "Resume all", "Pause all")
        For Each game In _sessions.Values.Append(Me)
            If Not game._running Then Continue For
            game.InterruptText()
            game.CancelAutoText()
            game.UpdateAutoTextControls()
            game.ResetMobEvidence()
            game._sentRepeat = False
            game._dashboardBars.Reset()
            If Not paused Then game._schedule?.Reset(game._clock.ElapsedMilliseconds)
        Next
        _status.Text = If(paused, "Combat, buffs and text actions paused for all games. Healing and recovery remain active.",
                          "Resumed running games.")
    End Sub

    Private Sub StopAllGames(message As String)
        _livePage?.ReleaseInput()
        SetGroupPause(False)
        _entryStoppedThrough = DateTime.UtcNow.Ticks
        _reconnectPaused = True
        ' F10 also cancels walks whose clients are between disconnect and relaunch.
        For Each slot In _expectedGames.Except(_sessions.Keys)
            Try
                IO.File.Delete(ReturnCheckpoint.FileFor(IO.Path.Combine(IO.Path.GetDirectoryName(_settingsPath), "games"), slot))
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _status.Text = $"Could not remove the saved return checkpoint for game {slot}."
            End Try
        Next
        ResetMissingGames()
        _launcherLogin?.SetNotice("Game recovery, party invitations and GM notices paused. Start a bot or launch an account to resume.")
        If _launcherWatch IsNot Nothing Then UpdateLauncherWatch()
        If _running Then StopPressing(message)
        For Each game In _sessions.Values
            game._entryWaitingForCharacter = False
            game.ClearGameFlash()
            game._map?.ClearReturnCheckpoint()
            game._map?.Halt("Navigation stopped.")
            If game._running OrElse game.LoginPending Then game.StopPressing(message)
        Next
        RefreshAccountDashboard()
    End Sub

    Private Function SessionName() As String
        If _confirmedWindowName.Length > 0 Then Return _confirmedWindowName
        If _settings.ExpectedCharacterName.Length > 0 Then Return _settings.ExpectedCharacterName
        If _nickname.Text.Trim().Length > 0 Then Return _nickname.Text.Trim()
        Return "Game " & _boundLauncher.Number
    End Function

    Private Sub ConfirmWindowName(character As String)
        If character = _confirmedWindowName Then Return
        ResetLoot()
        If _confirmedWindowName <> "" Then
            _map?.ClearReturnCheckpoint()
            _map?.CancelRespawnRecording()
            _experience = New ExperienceProgress()
        End If
        _workspace._statistics.ConfirmName(_boundLauncher.Number, If(_confirmedWindowName = "", SessionName(), ""), character)
        _confirmedWindowName = character
        If _running AndAlso _map IsNot Nothing AndAlso _map.CheckpointNeedsOwner Then
            _map.RestoreReturnCheckpoint(character, _settings.ExpectedCharacterName)
        End If
    End Sub

    Private Sub RecordSessionEvent(kind As SessionEvent, Optional detail As String = "")
        If _boundLauncher Is Nothing OrElse _workspace._sessions.GetValueOrDefault(_boundLauncher.Number) IsNot Me Then Return
        _workspace._statistics.Record(_boundLauncher.Number, SessionName(), kind, detail)
    End Sub

    Private Sub RecordDisconnect()
        If _disconnectCounted Then Return
        _disconnectCounted = True
        RecordSessionEvent(SessionEvent.Disconnected)
    End Sub

    Private Function DescribeGame(status As String, notes As String, hp As Integer?) As GameOverview
        If Not hp.HasValue AndAlso _observedHud IsNot Nothing AndAlso _characterName = _confirmedWindowName AndAlso
            Environment.TickCount64 - _hudReadAt < DashboardBarActivity.IdleHudHoldMs Then
            hp = _observedHud.Percent(_observedHud.Health, 0)
        End If
        Dim item As New GameOverview With {.Slot = _boundLauncher.Number, .Window = _boundLauncher, .Name = SessionName(),
            .Hp = hp, .Status = status, .Alert = notes, .MapName = _map.LastSeenMap(_confirmedWindowName), .Accent = UiTheme.Muted}
        Dim death = _deathAlertName IsNot Nothing
        Dim unavailable = FreezePending OrElse _unresponsive OrElse _disconnectActive OrElse _disconnectCounted
        item.BlockPreviewInput = unavailable OrElse LoginPending
        item.Online = _confirmedWindowName <> "" AndAlso Not LoginPending AndAlso Not unavailable
        Dim routing = _map.ReturnRecoveryActive OrElse _map.RecordingRespawnRoute
        Select Case True
            Case unavailable, status = "Error"
                If FreezePending Then item.Status = "Restarting"
                If _unresponsive AndAlso Not FreezePending Then item.Status = "Frozen"
                If _disconnectCounted AndAlso Not FreezePending Then item.Status = "Disconnected"
                item.Hp = Nothing
                item.HasProblem = True
                item.Accent = UiTheme.Health
            Case LoginPending
                item.Status = "Logging in"
                item.Hp = Nothing
                item.MapName = ""
                item.Accent = UiTheme.Mana
            Case death AndAlso _deathStage <> DeathAlertStage.Respawned
                item.Status = If(_deathStage = DeathAlertStage.Dead, "Dead", "Respawning")
                item.Hp = 0
                item.Accent = UiTheme.Health
                item.HasProblem = True
            Case routing
                item.Status = If(_map.RecordingRespawnRoute, "Recording", If(_map.ReturningToFarm, "Route", "Recovering"))
                item.HasProblem = _map.WaitingForWaypoint OrElse _map.WaitingForSavedSpawn
                item.Accent = If(item.HasProblem, UiTheme.Warning, UiTheme.Mana)
            Case _map.BlocksCombat, death
                item.Status = If(_map.BlocksCombat, "Route paused", "Respawned")
                item.HasProblem = True
                item.Accent = UiTheme.Warning
            Case _running AndAlso (GroupPaused OrElse _pauseRepeats)
                item.Status = "Paused"
                item.Accent = UiTheme.Warning
            Case _running AndAlso _wasReady
                item.Running = True
                If status = "Running" Then item.Status = "Farming"
                item.HasProblem = status = "No EXP"
                item.Accent = UiTheme.Success
        End Select
        item.Recovering = _running AndAlso (routing OrElse death OrElse _map.BlocksCombat OrElse unavailable)
        If notes <> "" AndAlso Not routing Then item.HasProblem = True
        If death Then item.Alert = ""
        If Not death AndAlso item.Hp.HasValue AndAlso item.Hp.Value < If(_settings.CriticalPixel.Bar?.StartBelow, 10) Then
            item.HasProblem = True
            item.Accent = UiTheme.Health
            If item.Alert = "" Then item.Alert = "Low HP"
        End If
        If item.HasProblem AndAlso item.Accent <> UiTheme.Health Then item.Accent = UiTheme.Warning
        Return item
    End Function
End Class
