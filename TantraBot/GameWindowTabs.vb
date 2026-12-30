Partial Public Class SimpleKeyPresserForm
    Private ReadOnly _workspace As SimpleKeyPresserForm
    Private ReadOnly _boundLauncher As LauncherWindowNumbering.NumberedLauncher
    Private ReadOnly _sessions As New SortedDictionary(Of Long, SimpleKeyPresserForm)
    Private _gameTabs As ModernTabControl
    Private _closingGames As Boolean

    Private Sub InitializeGameTabs()
        If _gameTabs IsNot Nothing Then Return
        Dim manualControls = Controls(0)
        _gameTabs = New ModernTabControl With {.Dock = DockStyle.Fill, .AccessibleName = "Game windows"}
        Dim general As New TabPage("General")
        general.Controls.Add(manualControls)
        _gameTabs.TabPages.Add(general)
        Controls.Add(_gameTabs)
        _lootAlert = New Label With {.Visible = False, .Dock = DockStyle.Top, .Height = LogicalToDeviceUnits(28),
            .AutoEllipsis = True, .TextAlign = ContentAlignment.MiddleCenter, .BackColor = UiTheme.Raised,
            .ForeColor = UiTheme.Warning, .AccessibleName = "Valuable loot notification"}
        Controls.Add(_lootAlert)
    End Sub

    Private Function SyncGameTabs(windows As IEnumerable(Of LauncherWindowNumbering.NumberedLauncher)) As Boolean
        Dim open = windows.ToDictionary(Function(window) window.Number)
        Dim changed As Boolean
        Dim selectedGame = TryCast(_gameTabs.SelectedTab?.Tag, SimpleKeyPresserForm)
        Dim manual = TryCast(_targets.SelectedItem, WindowChoice)
        For Each slot In _sessions.Keys.ToArray()
            Dim game = _sessions(slot)
            Dim current As LauncherWindowNumbering.NumberedLauncher = Nothing
            Dim bound = game._boundLauncher
            If open.TryGetValue(slot, current) AndAlso current.Pid = bound.Pid AndAlso
                current.Started = bound.Started AndAlso current.Handle = bound.Handle Then Continue For
            Dim monitor = _recoveries.GetValueOrDefault(slot)
            Dim unexpectedExit = monitor IsNot Nothing AndAlso monitor.Matches(bound) AndAlso monitor.ExitedUnexpectedly()
            Dim frozenExit = monitor IsNot Nothing AndAlso monitor.Matches(bound) AndAlso monitor.FreezePending
            If unexpectedExit OrElse frozenExit Then
                game.RecordSessionEvent(SessionEvent.Crashed, If(frozenExit, "Frozen game closed", "Unexpected process exit"))
            ElseIf Not game._disconnectCounted Then
                game.RecordSessionEvent(SessionEvent.Note, "Game window closed")
            End If
            If game._map.ReturnRecoveryActive Then game.RecordSessionEvent(SessionEvent.ReturnFailed, "Game closed during return")
            Dim label = If(game._confirmedWindowName.Length > 0, game._confirmedWindowName, game.DashboardAccountLabel())
            RemoveGameTab(slot)
            If unexpectedExit AndAlso Visible Then
                ShowGameNotification($"Game {slot} closed unexpectedly", $"Check the game for {label}.", True, exitWarning:=True)
            End If
            changed = True
        Next
        For Each launcher In open.Values.OrderBy(Function(window) window.Number)
            If _sessions.ContainsKey(launcher.Number) Then Continue For
            If Not KeyPresserInput.IsValidTarget(launcher.Handle, launcher.Pid) Then Continue For
            Dim wasManualTarget = manual IsNot Nothing AndAlso manual.Handle = launcher.Handle AndAlso manual.ProcessId = launcher.Pid
            If wasManualTarget AndAlso _running Then StopPressing($"Game {launcher.Number} now has its own tab.")
            Dim game As New SimpleKeyPresserForm(Me, launcher) With {
                .TopLevel = False, .FormBorderStyle = FormBorderStyle.None, .MinimumSize = Size.Empty, .Dock = DockStyle.Fill
            }
            game.LoadController()
            Dim page As New TabPage(game.AccountLabel()) With {.Tag = game}
            page.Controls.Add(game)
            Dim index = 1 + _sessions.Keys.TakeWhile(Function(slot) slot < launcher.Number).Count()
            _sessions.Add(launcher.Number, game)
            _gameTabs.TabPages.Insert(index, page)
            game.Show()
            game._canShowFloating = True
            game._overlayTimer.Start()
            If (selectedGame IsNot Nothing AndAlso selectedGame._boundLauncher.Number = launcher.Number) OrElse
                (selectedGame Is Nothing AndAlso wasManualTarget) Then _gameTabs.SelectedTab = page
            changed = True
        Next
        If changed Then UpdateRunButtons()
        Return changed
    End Function

    Private Sub UpdateRunButtons()
        If _workspace Is Nothing Then
            _forceCloseAll.Enabled = _sessions.Count > 0 AndAlso Not _closingGames
            For Each game In _sessions.Values
                game._forceCloseAll.Enabled = _forceCloseAll.Enabled
            Next
        End If
        If _sessions.Count = 0 Then
            _accountRunScope.Visible = False
            _start.Enabled = Not _running AndAlso Not _pickingPixel AndAlso Not LoginPending
            _stop.Enabled = _running OrElse LoginPending
            Return
        End If
        Dim runningCount = _sessions.Values.Where(Function(game) game._running).Count()
        _accountRunScope.Text = $"All accounts · {runningCount}/{_sessions.Count} running"
        _accountRunScope.Visible = True
        _start.Enabled = _sessions.Values.Any(Function(game) Not game._running AndAlso Not game._pickingPixel AndAlso Not game.LoginPending)
        _stop.Enabled = runningCount > 0 OrElse _sessions.Values.Any(Function(game) game.LoginPending)
    End Sub

    Private Function ConfirmForceClose(windows As LauncherWindowNumbering.NumberedLauncher()) As Boolean
        Dim slots = String.Join(", ", windows.Select(Function(window) window.Number))
        Dim target = If(windows.Length = 1, $"game {slots}", $"all {windows.Length} games")
        Using dialog As New Form With {.Text = "Force close all games", .StartPosition = FormStartPosition.CenterParent,
            .FormBorderStyle = FormBorderStyle.FixedDialog, .MinimizeBox = False, .MaximizeBox = False,
            .ShowInTaskbar = False, .Font = Font, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink}
            Dim layout As New TableLayoutPanel With {.ColumnCount = 1, .AutoSize = True, .Dock = DockStyle.Fill, .Padding = New Padding(16)}
            layout.Controls.Add(New Label With {.AutoSize = True, .Tag = "warning",
                .Text = $"Are you sure you want to force close {target}?"})
            If windows.Length > 1 Then layout.Controls.Add(New Label With {.AutoSize = True, .MaximumSize = New Size(420, 0),
                .Margin = New Padding(3, 8, 3, 0), .Text = $"Game tabs {slots}"})
            layout.Controls.Add(New Label With {.AutoSize = True, .Margin = New Padding(3, 8, 3, 10),
                .Text = "Unsaved progress may be lost. MANCO-BOT will stay open" & vbCrLf &
                        "and pause automatic game recovery."})
            Dim keep As New ModernButton With {.Text = "No, keep open", .AutoSize = True, .DialogResult = DialogResult.No}
            Dim close As New ModernButton With {.Text = "Yes, force close", .AutoSize = True, .Tag = "danger", .DialogResult = DialogResult.Yes}
            Dim buttons As New FlowLayoutPanel With {.AutoSize = True, .Anchor = AnchorStyles.Right, .WrapContents = False}
            buttons.Controls.AddRange({keep, close})
            layout.Controls.Add(buttons)
            dialog.Controls.Add(layout)
            dialog.AcceptButton = keep
            dialog.CancelButton = keep
            dialog.ActiveControl = keep
            UiTheme.Apply(dialog)
            Return dialog.ShowDialog(Me) = DialogResult.Yes
        End Using
    End Function

    Private Async Sub ForceCloseAllGames()
        If _closingGames OrElse _sessions.Count = 0 Then Return
        ' Only numbered clients belong to this action. General's manual target can be any application.
        Dim windows = _sessions.Values.Select(Function(game) game._boundLauncher).ToArray()
        Dim source = _settings.LoginLauncherPath
        If Not String.Equals(IO.Path.GetFileName(source), "HTLauncher.exe", StringComparison.OrdinalIgnoreCase) OrElse
            Not IO.Path.IsPathFullyQualified(source) OrElse windows.Any(Function(window) window.LaunchedPath IsNot Nothing AndAlso
                Not String.Equals(IO.Path.GetDirectoryName(window.LaunchedPath), IO.Path.GetDirectoryName(source), StringComparison.OrdinalIgnoreCase)) Then
            _gameTabs.SelectedIndex = 0
            _status.Text = "Check the game folder in Launcher login before closing games."
            Return
        End If
        If Not ConfirmForceClose(windows) OrElse IsDisposed OrElse Disposing Then Return
        _gameTabs.SelectedIndex = 0
        ' The modal dialog pumps messages, so a slot could have been removed or replaced.
        If Not windows.SequenceEqual(_sessions.Values.Select(Function(game) game._boundLauncher)) OrElse
            Not String.Equals(source, _settings.LoginLauncherPath, StringComparison.OrdinalIgnoreCase) Then
            _status.Text = "The game list changed. Review the open games and confirm again."
            Return
        End If

        _closingGames = True
        UpdateRunButtons()
        Try
            StopAllGames("Stopped for force close.")
            _status.Text = "Closing games…"
            Dim closed = Await Task.WhenAll(windows.Select(Function(window)
                Dim executable = If(window.LaunchedPath, source)
                Return Task.Run(Function() DisconnectRecovery.ForceCloseGame(window, executable))
            End Function))
            If IsDisposed OrElse Disposing Then Return
            Dim failed = windows.Where(Function(window, index) Not closed(index)).Select(Function(window) window.Number).ToArray()
            _status.Text = If(failed.Length = 0, "All games closed. Automatic recovery paused.",
                $"Could not confirm closure of game tabs {String.Join(", ", failed)}. Automatic recovery paused.")
        Finally
            _closingGames = False
            If Not IsDisposed AndAlso Not Disposing Then UpdateRunButtons()
        End Try
    End Sub

    Private Sub RunFromGeneral(startAccounts As Boolean)
        SetGroupPause(False)
        If _sessions.Count = 0 Then
            If startAccounts Then
                StartPressing()
            Else
                StopPressing("Stopped.")
            End If
            Return
        End If

        Dim skipped As New List(Of String)
        For Each game In _sessions.Values
            If startAccounts Then
                If game._running Then Continue For
                game.StartPressing()
                If Not game._running Then skipped.Add(game.AccountLabel())
            Else
                game._entryWaitingForCharacter = False
                If game._running OrElse game.LoginPending Then game.StopFromControls("Stopped from General.")
            End If
        Next
        _status.Text = If(startAccounts, _accountRunScope.Text & ".", "Stopped all numbered accounts.")
        If skipped.Count > 0 Then _status.Text &= " Check " & String.Join(", ", skipped) & " for details."
        RefreshAccountDashboard()
    End Sub

    Private Sub RemoveGameTab(slot As Long)
        Dim game = _sessions(slot)
        _loginCancellation.GetValueOrDefault(slot)?.Cancel()
        _sessions.Remove(slot)
        _lootPage?.ForgetDropWarning(slot)
        Dim page = DirectCast(game.Parent, TabPage)
        game._timer.Stop()
        game._running = False
        game.SaveSettings()
        _gameTabs.TabPages.Remove(page)
        page.Dispose()
        UpdateAlertTitle()
    End Sub

    Private Function HotkeyController() As SimpleKeyPresserForm
        For Each game In _sessions.Values
            Dim launcher = game._boundLauncher
            If KeyPresserInput.IsTargetForeground(launcher.Handle, launcher.Pid) Then Return game
        Next
        If _livePage IsNot Nothing AndAlso _livePage.ContainsFocus Then
            Dim controlled = _sessions.GetValueOrDefault(_livePage.ControlledSlot)
            If controlled IsNot Nothing Then Return controlled
        End If
        Dim manual = TryCast(_targets.SelectedItem, WindowChoice)
        If manual IsNot Nothing AndAlso KeyPresserInput.IsTargetForeground(manual.Handle, manual.ProcessId) Then Return Me
        Return If(TryCast(_gameTabs?.SelectedTab?.Tag, SimpleKeyPresserForm), Me)
    End Function

    Private Sub ShowRepeatMatch()
        Dim choices = {$"All {KeyPresserSettings.SupportedKeys.Count} keys"}.Concat(KeyPresserSettings.SupportedKeys).ToArray()
        ShowMatchDialog("Match repeat keys from " & AccountLabel(), "Copy settings for", choices,
            Sub(index, games) MatchRepeatKeys(If(index = 0, Nothing, choices(index)), games))
    End Sub

    Private Const AllSettingsChoice As String = "All repeat keys, recovery, alerts and mob targets"

    <Flags>
    Private Enum RecoveryRules
        None = 0
        Health = 1
        Mana = 2
        Critical = 4
        Experience = 8
        Reconnect = 16
        Buff = 32
        TextTriggers = 64
        All = Health Or Mana Or Critical Or Experience Or Reconnect Or Buff Or TextTriggers
    End Enum

    Private Sub ShowRecoveryMatch()
        Dim choices As (Label As String, Rules As RecoveryRules)() = {
            ("All recovery and alert settings", RecoveryRules.All),
            ("Health and mana", RecoveryRules.Health Or RecoveryRules.Mana),
            ("Health only", RecoveryRules.Health), ("Mana only", RecoveryRules.Mana),
            ("Critical health only", RecoveryRules.Critical),
            ("Health, mana and critical health", RecoveryRules.Health Or RecoveryRules.Mana Or RecoveryRules.Critical),
            ("EXP only", RecoveryRules.Experience),
            ("Health, mana and EXP", RecoveryRules.Health Or RecoveryRules.Mana Or RecoveryRules.Experience),
            ("Reconnect alert only", RecoveryRules.Reconnect), ("Buff renewal only", RecoveryRules.Buff), ("Text triggers only", RecoveryRules.TextTriggers)}
        ShowMatchDialog("Match recovery and alerts from " & AccountLabel(), "Copy settings for",
            choices.Select(Function(item) item.Label).ToArray(),
            Sub(index, games) MatchRecoveryRules(choices(index).Rules, choices(index).Label, games))
    End Sub

    Private Sub ShowMatchDialog(title As String, prompt As String, choices As String(),
                                match As Action(Of Integer, SimpleKeyPresserForm()))
        Dim owner = If(_workspace, Me)
        Dim games = owner._sessions.Values.Where(Function(game) game IsNot Me).ToArray()
        If games.Length = 0 Then
            _status.Text = "Open another numbered game window to copy settings to."
            Return
        End If
        Using dialog As New Form With {.Text = title, .StartPosition = FormStartPosition.CenterParent,
            .FormBorderStyle = FormBorderStyle.FixedDialog, .MinimizeBox = False, .MaximizeBox = False,
            .ShowInTaskbar = False, .Font = Font, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink}
            Dim layout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True, .ColumnCount = 1, .Padding = New Padding(12)}
            Dim selection As New ModernComboBox With {.Width = 325, .DropDownStyle = ComboBoxStyle.DropDownList, .AccessibleName = prompt}
            selection.Items.AddRange(choices)
            selection.Items.Add(AllSettingsChoice)
            selection.SelectedIndex = 0
            Dim targets As New CheckedListBox With {.Width = 325, .Height = 140, .CheckOnClick = True, .AccessibleName = "Destination game tabs"}
            For Each game In games
                targets.Items.Add(game.AccountLabel(), True)
            Next
            Dim apply As New ModernButton With {.Text = "Match now", .Tag = "primary", .AutoSize = True, .DialogResult = DialogResult.OK}
            Dim cancel As New ModernButton With {.Text = "Cancel", .AutoSize = True, .DialogResult = DialogResult.Cancel}
            AddHandler targets.ItemCheck, Sub(sender, e)
                                              Dim count = targets.CheckedItems.Count + If(e.NewValue = CheckState.Checked, 1, -1)
                                              apply.Enabled = count > 0
                                          End Sub
            Dim buttons As New FlowLayoutPanel With {.AutoSize = True}
            buttons.Controls.AddRange({apply, cancel})
            layout.Controls.Add(New Label With {.Text = prompt, .AutoSize = True, .MaximumSize = New Size(325, 0)})
            layout.Controls.Add(selection)
            layout.Controls.Add(New Label With {.Text = "Apply once to these game tabs", .AutoSize = True})
            layout.Controls.Add(targets)
            layout.Controls.Add(buttons)
            dialog.Controls.Add(layout)
            dialog.CancelButton = cancel
            UiTheme.Apply(dialog)
            If dialog.ShowDialog(owner) <> DialogResult.OK Then Return
            If IsDisposed OrElse (_boundLauncher IsNot Nothing AndAlso owner._sessions.GetValueOrDefault(_boundLauncher.Number) IsNot Me) Then
                owner._status.Text = "The source game closed. No settings were copied."
                Return
            End If
            Dim chosen = targets.CheckedIndices.Cast(Of Integer)().Select(Function(i) games(i)).ToArray()
            If selection.SelectedIndex = choices.Length Then
                MatchAllSettings(chosen)
            Else
                match(selection.SelectedIndex, chosen)
            End If
        End Using
    End Sub

    Private Sub MatchRepeatKeys(key As String, games As SimpleKeyPresserForm())
        Dim keys = If(key Is Nothing, KeyPresserSettings.SupportedKeys.ToArray(), {key})
        Dim repeats = ReadRepeatRules(keys)
        MatchSelectedTabs(If(key Is Nothing, "all repeat keys", "key " & key), games,
            Function(game) game.ApplyMatch(Me, RecoveryRules.None, repeats))
    End Sub

    Private Sub MatchAllSettings(games As SimpleKeyPresserForm())
        Dim repeats = ReadRepeatRules(KeyPresserSettings.SupportedKeys)
        MatchSelectedTabs(AllSettingsChoice, games, Function(game) game.ApplyMatch(Me, RecoveryRules.All, repeats, copyMobFilter:=True))
    End Sub

    Private Sub MatchSelectedTabs(description As String, games As SimpleKeyPresserForm(), apply As Func(Of SimpleKeyPresserForm, String))
        Dim owner = If(_workspace, Me)
        Dim matched As New List(Of String)
        Dim skipped As New List(Of String)
        For Each game In games
            Dim slot = game._boundLauncher.Number
            If game Is Me OrElse owner._sessions.GetValueOrDefault(slot) IsNot game OrElse game._pickingPixel Then
                skipped.Add($"{slot} (closed, replaced or busy)")
            Else
                Dim reason = apply(game)
                If reason Is Nothing Then
                    matched.Add(slot.ToString())
                Else
                    skipped.Add($"{slot} ({reason})")
                End If
            End If
        Next
        Dim result As New List(Of String)
        If matched.Count > 0 Then result.Add($"Matched {description} to {String.Join(", ", matched)}.")
        If skipped.Count > 0 Then result.Add("Skipped " & String.Join(", ", skipped) & ".")
        _status.Text = String.Join(" ", result)
    End Sub

    Private Sub MatchRecoveryRules(selected As RecoveryRules, description As String, games As SimpleKeyPresserForm())
        MatchSelectedTabs(description, games, Function(game) game.ApplyMatch(Me, selected, Array.Empty(Of KeyPresserRule)()))
    End Sub

    Private Function ApplyMatch(source As SimpleKeyPresserForm, selected As RecoveryRules, repeats As KeyPresserRule(), Optional copyMobFilter As Boolean = False) As String
        Dim changes As New List(Of (Watch As PixelWatchControl, Rule As PixelTriggerRule, State As PixelTriggerState))
        Dim sharedHealth = If(selected.HasFlag(RecoveryRules.Health), source._healthWatch.ReadRule(), _healthWatch.ReadRule())
        If selected.HasFlag(RecoveryRules.Health) Then changes.Add((_healthWatch, source._healthWatch.ReadRule(), _healthState))
        If selected.HasFlag(RecoveryRules.Mana) Then changes.Add((_manaWatch, source._manaWatch.ReadRule(), _manaState))
        If selected.HasFlag(RecoveryRules.Critical) OrElse (selected.HasFlag(RecoveryRules.Health) AndAlso sharedHealth.Bar IsNot Nothing) Then
            Dim critical = If(selected.HasFlag(RecoveryRules.Critical), source._criticalWatch.ReadRule(), _criticalWatch.ReadRule())
            If sharedHealth.Bar IsNot Nothing Then
                critical = PixelWatchControl.SharedCriticalRule(sharedHealth, critical)
            ElseIf selected.HasFlag(RecoveryRules.Critical) AndAlso Not selected.HasFlag(RecoveryRules.Health) AndAlso source._healthWatch.ReadRule().Bar IsNot Nothing Then
                Return "mark Health here or match Health and Critical together"
            End If
            changes.Add((_criticalWatch, critical, _criticalState))
        End If
        If selected.HasFlag(RecoveryRules.Experience) Then changes.Add((_expWatch, source._expWatch.ReadRule(), Nothing))
        If selected.HasFlag(RecoveryRules.Reconnect) Then changes.Add((_disconnectWatch, source._disconnectWatch.ReadRule(), Nothing))
        If selected.HasFlag(RecoveryRules.Buff) Then
            Dim buffs = source._buffWatches.Select(Function(w) w.ReadRule()).ToArray()
            Dim duplicate = DuplicateBuffKey(buffs)
            If duplicate IsNot Nothing Then Return $"choose distinct buff keys in {source.AccountLabel()} ({duplicate} is assigned twice)"
            For slot = 0 To buffs.Length - 1
                changes.Add((_buffWatches(slot), buffs(slot), Nothing))
            Next
        End If

        Dim size As Size
        Dim copyText = selected.HasFlag(RecoveryRules.TextTriggers)
        Dim incomingText = If(copyText, source.ReadTextControls(), Nothing)
        If changes.Count > 0 OrElse copyText Then
            Dim client As NativeMethods.RECT
            If Not KeyPresserInput.IsValidTarget(_boundLauncher.Handle, _boundLauncher.Pid) OrElse
                Not NativeMethods.GetClientRect(_boundLauncher.Handle, client) Then Return "window unavailable"
            size = New Size(client.Right - client.Left, client.Bottom - client.Top)
        End If
        If copyText Then
            Dim invalid = incomingText.Validate(size, True)
            If invalid IsNot Nothing Then Return invalid
        End If
        For Each change In changes
            Dim point As System.Drawing.Point
            If change.Rule.NeedsSample() AndAlso Not change.Rule.HasPoint Then Return $"sample {change.Watch.Text} in {source.AccountLabel()} first"
            If change.Rule.HasPoint AndAlso Not change.Rule.TryResolvePoint(size, point) Then Return $"{change.Watch.Text} pixel outside game"
        Next

        Dim previous = changes.Select(Function(change) change.Watch.ReadRule()).ToArray()
        Dim previousRepeats = ReadRepeatRules(repeats.Select(Function(rule) rule.Key))
        Dim previousMinutes = _expWatch.AlertMinutes.Value
        Dim previousText = If(copyText, ReadTextControls(), Nothing)
        Dim previousMobs = If(copyMobFilter, ReadMobFilterControls(), Nothing)
        Dim previousRefill = If(selected.HasFlag(RecoveryRules.Mana), _settings.ManaRefillSnapshot(), Nothing)
        ' HP refill follows only the potion rule selected on the source tab.
        Dim sourceHpRule = If(source._settings.HpRefillUseHealth, RecoveryRules.Health, RecoveryRules.Critical)
        Dim previousHpRefill = If(selected.HasFlag(sourceHpRule), _settings.HpRefillSnapshot(), Nothing)
        If previousRefill IsNot Nothing Then _settings.CopyManaRefillFrom(source._settings)
        If previousHpRefill IsNot Nothing Then _settings.CopyHpRefillFrom(source._settings)
        If copyMobFilter Then LoadMobFilterControls(source.ReadMobFilterControls())
        If copyText Then LoadTextControls(incomingText)
        If selected.HasFlag(RecoveryRules.Experience) Then _expWatch.AlertMinutes.Value = source._expWatch.AlertMinutes.Value
        For Each change In changes
            change.Watch.SetTargetSize(size)
            change.Watch.LoadRule(change.Rule)
        Next
        SetRepeatRows(repeats)
        If Not SaveSettings() Then
            If previousRefill IsNot Nothing Then _settings.CopyManaRefillFrom(previousRefill)
            If previousHpRefill IsNot Nothing Then _settings.CopyHpRefillFrom(previousHpRefill)
            If copyMobFilter Then LoadMobFilterControls(previousMobs)
            If copyText Then LoadTextControls(previousText)
            _expWatch.AlertMinutes.Value = previousMinutes
            For i = 0 To changes.Count - 1
                changes(i).Watch.LoadRule(previous(i))
            Next
            SetRepeatRows(previousRepeats)
            CaptureSettings()
            Return "save failed"
        End If
        If _running AndAlso changes.Count > 0 Then
            If selected.HasFlag(RecoveryRules.Health) OrElse selected.HasFlag(RecoveryRules.Mana) OrElse selected.HasFlag(RecoveryRules.Experience) Then _dashboardBars.Reset()
            _pixelGeneration += 1
            _nextPixelCaptureAt = 0
            _manaPending = False
            If selected.HasFlag(RecoveryRules.Health) Then _healthPercent = Nothing
            If selected.HasFlag(If(_settings.HpRefillUseHealth, RecoveryRules.Health, RecoveryRules.Critical)) Then ResetHpRefill()
            If selected.HasFlag(RecoveryRules.Mana) Then
                _manaPercent = Nothing
                ResetManaRefill()
            End If
            If selected.HasFlag(RecoveryRules.Experience) Then
                _expPercent = Nothing
                _experience = New ExperienceProgress()
            End If
            If selected.HasFlag(RecoveryRules.Buff) Then
                ResetBuffRuntime()
            End If
            If selected.HasFlag(RecoveryRules.Reconnect) Then
                _disconnectMatches = 0
                _disconnectMisses = 0
                SetDisconnectAlert(False)
            End If
            For Each change In changes
                change.State?.Configure(change.Rule)
                change.Watch.SetRuntimeStatus(If(change.Rule.NeedsSample(), "Waiting for a fresh sample.", "Off"))
            Next
            If Not RequiresWindowCapture() Then
                ReleaseBackgroundCapture()
            ElseIf _backgroundCapture Is Nothing Then
                _backgroundCapture = New BackgroundPixelCapture(_target.Handle, _target.ProcessId)
            End If
        End If
        If selected.HasFlag(RecoveryRules.Buff) Then _buffCount.Value = source._buffCount.Value
        If copyText AndAlso _running Then ConfigureTextRun()
        If _running Then _schedule.UpdateRules(_settings.EffectiveRepeatRules(), _clock.ElapsedMilliseconds)
        UpdateDashboard()
        Return Nothing
    End Function

    Private Function ReadRepeatRules(keys As IEnumerable(Of String)) As KeyPresserRule()
        Return keys.Select(Function(key) New KeyPresserRule With {
            .Key = key, .Enabled = _rows(key).EnabledBox.Checked, .IntervalSeconds = _rows(key).Interval.Value}).ToArray()
    End Function

    Private Sub SetRepeatRows(source As KeyPresserRule())
        _applyingLiveTimings = True
        Try
            For Each template In source
                Dim row = _rows(template.Key)
                row.Interval.Value = template.IntervalSeconds
                row.EnabledBox.Checked = template.Enabled
            Next
        Finally
            _applyingLiveTimings = False
        End Try
    End Sub
End Class
