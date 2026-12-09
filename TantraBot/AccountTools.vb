Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text.Json

Friend Class CharacterNameConfirmation
    Private _name As String
    Private _observedAt As Long

    Friend Sub Reset()
        _name = Nothing
        _observedAt = 0
    End Sub

    Friend Function Observe(name As String, observedAt As Long, now As Long) As Boolean
        ' HUD reads are scheduled five seconds apart. Ignore stale, repeated or missing frames.
        If Not KeyPresserSettings.IsCharacterName(name) OrElse observedAt <= 0 OrElse observedAt > now OrElse now - observedAt > 6000 Then
            Reset()
            Return False
        End If
        Dim confirmed = String.Equals(name, _name, StringComparison.Ordinal) AndAlso
            observedAt > _observedAt AndAlso observedAt - _observedAt <= 12000
        _name = name
        _observedAt = observedAt
        Return confirmed
    End Function
End Class

Partial Public Class SimpleKeyPresserForm
    Private ReadOnly _nickname As New TextBox With {.Width = 225, .MaxLength = 32, .AccessibleName = "Profile nickname"}
    Private ReadOnly _expectedCharacter As New TextBox With {.Width = 225, .MaxLength = 32, .AccessibleName = "Character to select on launch"}
    Private ReadOnly _autoRespawn As New CheckBox With {.Text = "Auto-respawn on death", .AutoSize = True,
        .AccessibleDescription = "Click Aceptar on the death warning to return this character to its last saved location."}
    Private ReadOnly _learnCharacter As New CharacterNameConfirmation()
    Private ReadOnly _restoreProfile As New ModernButton With {.AutoSize = True, .Text = "Restore profile…"}
    Private _accountList As ListView
    Private _sizingDashboardColumn As Boolean
    Private _jumpToGame As ModernButton
    Private _accountSummary As Label
    Private ReadOnly _oroSummary As New Label With {.Text = "Total Oro  —", .Dock = DockStyle.Bottom, .AutoSize = True,
        .Padding = New Padding(8, 4, 8, 4), .AccessibleName = "Total Oro", .Tag = "warning"}
    Private ReadOnly _knownNicknames As New Dictionary(Of Long, String)
    Private _characterName As String = ""
    Private _characterRead As Task(Of CharacterNameReader.HudReading)
    Private _oro As Long?
    Private ReadOnly _oroProgress As New OroProgress
    Private _oroReadAt As Long
    Private _openInventoryForOro As CheckBox
    Private Const OroInventoryDelayMs As Long = 180000
    Private _oroWaitFrom As Long
    Private _nextCharacterRead As Long
    Private _observedHud As HudBarProposal
    Private ReadOnly _dashboardBars As New DashboardBarActivity
    Private _dashboardCharacter As String = ""
    Private Shared ReadOnly IdleFlashColor As Color = Color.FromArgb(108, 57, 19)
    Private ReadOnly _inactiveRows As New List(Of ListViewItem)
    Private _flashTimer As System.Windows.Forms.Timer
    Private _flashLit As Boolean

    Private Sub LearnExpectedCharacter(detected As CharacterNameReader.HudReading, now As Long)
        If _boundLauncher Is Nothing OrElse _settings.ExpectedCharacterName.Length > 0 Then Return
        If _expectedCharacter.Focused OrElse _expectedCharacter.Text.Length > 0 Then
            _learnCharacter.Reset()
            Return
        End If
        Dim name = If(detected?.Panel Is Nothing, Nothing, detected.CharacterName)
        If Not _learnCharacter.Observe(name, If(detected?.ObservedAt, 0), now) Then Return
        _settings.ExpectedCharacterName = name
        If SaveSettings() Then
            _expectedCharacter.Text = name
            RetryEntryWithSavedCharacter()
        Else
            _settings.ExpectedCharacterName = ""
        End If
    End Sub

    Private Sub RetryEntryWithSavedCharacter()
        If Not _entryWaitingForCharacter OrElse _settings.ExpectedCharacterName.Length = 0 Then Return
        _entryWaitingForCharacter = False
        _entryConsidered = False
    End Sub

    Private Sub PollCharacterHud()
        Dim now = Environment.TickCount64
        If _characterRead IsNot Nothing AndAlso _characterRead.IsCompleted Then
            Dim completed = If(_characterRead.IsCompletedSuccessfully, _characterRead.Result, Nothing)
            LearnExpectedCharacter(completed, now)
            _oro = Nothing
            _characterName = ""
            _observedHud = Nothing
            If completed IsNot Nothing Then
                Dim detected = completed
                _characterName = detected.CharacterName
                If _characterName.Length > 0 AndAlso _characterName <> _dashboardCharacter Then
                    If _dashboardCharacter.Length > 0 Then _dashboardBars.Reset()
                    _dashboardCharacter = _characterName
                End If
                _observedHud = detected.Panel
                If _followHud.Checked AndAlso Not _pickingPixel AndAlso _observedHud IsNot Nothing Then ApplyObservedHud()
                If Not _running AndAlso _followHud.Checked AndAlso _observedHud IsNot Nothing Then
                    _dashboardBars.Observe(detected.ObservedAt, _observedHud.Percent(_observedHud.Health, _settings.HealthPixel.Tolerance),
                        _observedHud.Percent(_observedHud.Mana, _settings.ManaPixel.Tolerance), Nothing, 0)
                End If
                _oro = detected.Oro
                _oroReadAt = detected.ObservedAt
                If _oro.HasValue Then _oroWaitFrom = Math.Max(_oroWaitFrom, detected.ObservedAt)
            End If
            _oroProgress.Observe(_characterName, _oro, _oroReadAt)
            _characterRead = Nothing
            _nextCharacterRead = now + If(_characterName.Length > 0, 5000, 3000)
        End If
        If _characterRead Is Nothing AndAlso now >= _nextCharacterRead Then
            Dim window = _boundLauncher
            _characterRead = Task.Run(Function() CharacterNameReader.Read(window))
        End If
    End Sub

    Private ReadOnly Property OroRecoveryEnabled As Boolean
        Get
            Return _boundLauncher IsNot Nothing AndAlso _workspace._openInventoryForOro.Checked
        End Get
    End Property

    Private Sub CheckMissingOro(now As Long)
        If Not OroRecoveryEnabled OrElse now - _oroWaitFrom <= OroInventoryDelayMs Then Return
        If _disconnectActive OrElse NativeMethods.IsIconic(_target.Handle) Then Return
        _oroWaitFrom = now
        Dim reason As String = Nothing
        Dim sent = If(_settings.BackgroundMode,
            KeyPresserInput.TryPressBackgroundKey(_target.Handle, _target.ProcessId, CUInt(Keys.I), reason),
            KeyPresserInput.TryPressForegroundKey(_target.Handle, _target.ProcessId, CUInt(Keys.I), reason))
        If Not sent Then _status.Text = "Could not open inventory for Oro. " & reason
    End Sub

    Private Shared Function SameHudBar(existing As BarCalibration, detected As BarCalibration) As Boolean
        Return existing IsNot Nothing AndAlso existing.StartX = detected.StartX AndAlso existing.StartY = detected.StartY AndAlso
            existing.EndX = detected.EndX AndAlso existing.EndY = detected.EndY AndAlso existing.SampleY.GetValueOrDefault(-1) = detected.SampleY.Value
    End Function

    Private Sub ApplyObservedHud()
        Dim hp = _healthWatch.ReadRule(), mp = _manaWatch.ReadRule()
        If SameHudBar(hp.Bar, _observedHud.Health) AndAlso SameHudBar(mp.Bar, _observedHud.Mana) AndAlso
            hp.Bar.FillArgb = _observedHud.Health.FillArgb AndAlso mp.Bar.FillArgb = _observedHud.Mana.FillArgb Then Return
        Dim size = _observedHud.Frame.ClientSize
        _healthWatch.SetDetectedBar(_observedHud.Health, size)
        _manaWatch.SetDetectedBar(_observedHud.Mana, size)
        _settings.HealthPixel = _healthWatch.ReadRule()
        _settings.ManaPixel = _manaWatch.ReadRule()
        _criticalWatch.UseHealthArea(_settings.HealthPixel)
        _settings.CriticalPixel = _criticalWatch.ReadRule()
        _pixelGeneration += 1
        _healthPercent = Nothing
        _manaPercent = Nothing
        _manaPending = False
        _healthState?.Configure(_settings.HealthPixel)
        _criticalState?.Configure(_settings.CriticalPixel)
        _manaState?.Configure(_settings.ManaPixel)
    End Sub

    Private Function DashboardAccountLabel() As String
        If _boundLauncher Is Nothing OrElse _characterName.Length = 0 Then Return AccountLabel()
        Dim caption = _boundLauncher.Number & " · " & _characterName
        Dim nickname = _nickname.Text.Trim()
        Return If(nickname.Length = 0 OrElse String.Equals(_characterName, nickname, StringComparison.OrdinalIgnoreCase),
                  caption, caption & " · " & nickname)
    End Function

    Private Function PixelRules() As PixelTriggerRule()
        Return {_settings.CriticalPixel, _settings.HealthPixel, _settings.ManaPixel, _settings.DisconnectPixel, _settings.ExpPixel}.Concat(_settings.BuffRules()).ToArray()
    End Function

    Private Function RequiresWindowCapture() As Boolean
        Return PixelRules().Any(Function(rule) rule.NeedsSample() AndAlso (_settings.BackgroundMode OrElse rule.Bar IsNot Nothing OrElse rule.Icon IsNot Nothing))
    End Function

    Private Function ReservedKeys(now As Long) As String()
        Dim bar = _settings.ManaPixel.Bar
        If bar Is Nothing OrElse bar.ReserveBelow = 0 Then Return Nothing
        If Not _manaPercent.HasValue OrElse now - _barsReadAt > BarReadingLifetimeMs OrElse _manaPercent.Value < bar.ReserveBelow Then Return bar.OffensiveKeys
        Return Nothing
    End Function

    Private Sub ProcessCapturedFrame(result As PixelCaptureResult, now As Long)
        For Each watch In {_criticalWatch, _healthWatch, _manaWatch, _disconnectWatch, _expWatch}
            watch.SetTargetSize(result.ClientSize)
        Next
        UpdateDisconnect(result.Samples(3), result.Errors(3))
        If Not _disconnectActive Then
            Dim tracked = If(_settings.HealthPixel.Bar Is Nothing, 0, 1) Or If(_settings.ManaPixel.Bar Is Nothing, 0, 2) Or
                If(_settings.ExpPixel.Bar Is Nothing, 0, 4)
            _dashboardBars.Observe(Environment.TickCount64, result.Percentages(1), result.Percentages(2), result.Percentages(4), tracked)
        End If
        _healthPercent = result.Percentages(1)
        If _followHud.Checked AndAlso _healthPercent.HasValue AndAlso _healthPercent.Value = 0 AndAlso _map IsNot Nothing Then
            _map.ObserveEmptyHealth(_characterName)
            If _map.BlocksCombat Then Return
        End If
        _manaPercent = result.Percentages(2)
        _expPercent = result.Percentages(4)
        _barsReadAt = now
        Dim pausedKeys = ReservedKeys(now)
        Dim repeating = Not _pauseRepeats AndAlso _sentRepeat AndAlso _settings.EffectiveRepeatRules().Any(Function(r) r.Enabled AndAlso (pausedKeys Is Nothing OrElse Not pausedKeys.Contains(r.Key)))
        _experience.Observe(If(_disconnectActive, CType(Nothing, Integer?), _expPercent), now, repeating, _settings.NoProgressMinutes)
        Dim buffs = _settings.BuffRules()
        For slot = 0 To buffs.Length - 1
            If Not buffs(slot).Enabled Then Continue For
            Dim present = If(_disconnectActive, CType(Nothing, Boolean?), result.BuffPresent(slot))
            _buffPending(slot) = _buffRenewals(slot).Due(present, now, buffs(slot).CooldownSeconds)
            _buffWatches(slot).SetRuntimeStatus(If(Not present.HasValue, If(result.Errors(FirstBuffRule + slot), "Waiting for buff row"),
                                                If(present.GetValueOrDefault(), "Buff active", "Icon missing · awaiting renewal")))
        Next
        If _settings.ExpPixel.Bar IsNot Nothing Then _expWatch.SetRuntimeStatus(If(_expPercent.HasValue, $"{_expPercent}%", If(result.Errors(4), "Waiting for EXP bar.")))
        If _experience.Stalled Then _expWatch.SetRuntimeStatus($"{_expPercent}% · no EXP gain for {_settings.NoProgressMinutes} min")
        Dim hpIndex = If(_settings.HealthPixel.Bar Is Nothing, 0, 1)
        Dim critical = RecoveryDue(_settings.CriticalPixel, _criticalState, _criticalWatch, result.Samples(hpIndex), now, result.Errors(hpIndex), result.Percentages(hpIndex))
        Dim low = RecoveryDue(_settings.HealthPixel, _healthState, _healthWatch, result.Samples(1), now, result.Errors(1), _healthPercent)
        _manaPending = RecoveryDue(_settings.ManaPixel, _manaState, _manaWatch, result.Samples(2), now, result.Errors(2), _manaPercent)
        Dim heal As PixelTriggerRule = Nothing
        If critical Then
            heal = _settings.CriticalPixel
        ElseIf low AndAlso (_criticalState.ChangedSamples < 3 OrElse _settings.HealthPixel.Key <> _settings.CriticalPixel.Key) Then
            ' A different normal heal can run during the emergency key's cooldown.
            ' If both rules use one key, keep the critical cooldown while critical.
            heal = _settings.HealthPixel
        End If
        If heal IsNot Nothing Then
            If Not SendRecovery(heal, True) Then Return
            If heal.Key = _settings.ManaPixel.Key Then _manaPending = False
        End If
    End Sub

    Private Sub UpdateDisconnect(sample As Color?, reason As String)
        Dim rule = _settings.DisconnectPixel
        If Not rule.Enabled Then Return
        If Not sample.HasValue Then
            _disconnectMatches = 0
            _disconnectMisses = 0
            _disconnectWatch.SetRuntimeStatus(If(reason, "Waiting for a readable frame."))
            Return
        End If
        If PixelTriggerState.ColorsMatch(sample.Value, rule.ReferenceColor(), rule.Tolerance) Then
            _disconnectMatches = Math.Min(3, _disconnectMatches + 1)
            _disconnectMisses = 0
            If _disconnectMatches = 3 Then SetDisconnectAlert(True)
        Else
            _disconnectMatches = 0
            _disconnectMisses = Math.Min(3, _disconnectMisses + 1)
            If _disconnectMisses = 3 Then SetDisconnectAlert(False)
        End If
        _disconnectWatch.SetRuntimeStatus(If(_disconnectActive, "Disconnect screen detected", "Watching for disconnect cue"))
    End Sub

    Private Sub SetDisconnectAlert(active As Boolean)
        If _disconnectActive = active Then Return
        _disconnectActive = active
        _dashboardBars.Reset()
        UpdateProfileCaption()
        Dim owner = If(_workspace, Me)
        owner.UpdateReconnectTitle()
        If active Then System.Media.SystemSounds.Exclamation.Play()
        UpdateDashboard()
    End Sub

    Private Sub UpdateReconnectTitle()
        Dim names = _sessions.Values.Where(Function(game) game._disconnectActive).Select(Function(game) game.AccountLabel()).ToList()
        If _disconnectActive Then names.Insert(0, AccountLabel())
        Text = If(names.Count = 0, "NeoBot - Keys, Health and Mana", "Reconnect · " & String.Join(", ", names) & " | NeoBot")
    End Sub

    Private Function AccountLabel() As String
        Dim number = If(_boundLauncher Is Nothing, "General", _boundLauncher?.Number.ToString())
        Return If(_nickname.Text.Trim().Length = 0, number, number & " · " & _nickname.Text.Trim())
    End Function

    Private Sub UpdateProfileCaption()
        Dim page = TryCast(Parent, TabPage)
        If _boundLauncher Is Nothing Then page = _gameTabs?.TabPages(0)
        If page IsNot Nothing Then page.Text = AccountLabel() & If(_disconnectActive, " · Reconnect", "")
        If _workspace IsNot Nothing Then _workspace._knownNicknames(_boundLauncher.Number) = _nickname.Text.Trim()
    End Sub

    Private Sub LoadProfileControls()
        Dim loading = _loadingUi
        _loadingUi = True
        Try
            _nickname.Text = _settings.Nickname
            _expectedCharacter.Text = _settings.ExpectedCharacterName
            _autoRespawn.Checked = _settings.AutoRespawn
            LoadTextControls(_settings.TextWatch)
            _criticalWatch.LoadRule(_settings.CriticalPixel)
            _healthWatch.LoadRule(_settings.HealthPixel)
            _criticalWatch.UseHealthArea(_healthWatch.ReadRule())
            Dim buffs = _settings.BuffRules()
            For slot = 0 To buffs.Length - 1
                _buffWatches(slot).LoadRule(buffs(slot))
            Next
            _buffCount.Value = Math.Max(1, Array.FindLastIndex(buffs, Function(b) b.Icon IsNot Nothing) + 1)
            _expWatch.AlertMinutes.Value = _settings.NoProgressMinutes
            _manaWatch.LoadRule(_settings.ManaPixel)
            _expWatch.LoadRule(_settings.ExpPixel)
            _disconnectWatch.LoadRule(_settings.DisconnectPixel)
            For Each rule In _settings.Rules
                _rows(rule.Key).Interval.Value = rule.IntervalSeconds
                _rows(rule.Key).EnabledBox.Checked = rule.Enabled
            Next
            UpdateProfileCaption()
        Finally
            _loadingUi = loading
        End Try
    End Sub

    Private Function BuildProfileTab() As TabPage
        Dim page As New TabPage("Profile")
        Dim layout As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .FlowDirection = FlowDirection.TopDown,
            .AutoScroll = True, .WrapContents = False, .Padding = New Padding(12)}
        Dim save As New ModernButton With {.Text = "Save profile", .AutoSize = True}
        Dim export As New ModernButton With {.Text = "Export profile…", .AutoSize = True}
        Dim actions As New FlowLayoutPanel With {.AutoSize = True}
        actions.Controls.AddRange({save, export, _restoreProfile})
        layout.Controls.Add(New Label With {.Text = If(_boundLauncher Is Nothing, "General profile nickname",
            $"Nickname for account {_boundLauncher?.Number}"), .AutoSize = True})
        layout.Controls.Add(_nickname)
        If _boundLauncher IsNot Nothing Then
            layout.Controls.Add(New Label With {.Text = "Character to select on launch", .AutoSize = True})
            layout.Controls.Add(_expectedCharacter)
            layout.Controls.Add(New Label With {.Text = "Enter the exact name and choose Save profile, or leave it empty to learn from the game HUD.",
                .MaximumSize = New Size(490, 0), .AutoSize = True})
            layout.Controls.Add(_autoRespawn)
            _optionTips.SetToolTip(_autoRespawn, _autoRespawn.AccessibleDescription)
            AddHandler _autoRespawn.CheckedChanged, Sub()
                                                        If _loadingUi Then Return
                                                        _settings.AutoRespawn = _autoRespawn.Checked
                                                        AutoRespawnChanged()
                                                        SaveSettings()
                                                    End Sub
        End If
        layout.Controls.Add(actions)
        layout.Controls.Add(New Label With {.Text = "Backups include this profile’s nickname, keys, timers and pixel rules. Login details stay on this PC.",
            .MaximumSize = New Size(490, 0), .AutoSize = True})
        Dim labels As New TableLayoutPanel With {.ColumnCount = 2, .AutoSize = True, .Margin = New Padding(0, 10, 0, 0)}
        labels.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        labels.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 225))
        labels.Controls.Add(New Label With {.Text = "Widget label when stopped", .AutoSize = True, .Anchor = AnchorStyles.Left}, 0, 0)
        labels.Controls.Add(_offText, 1, 0)
        labels.Controls.Add(New Label With {.Text = "Widget label when running", .AutoSize = True, .Anchor = AnchorStyles.Left}, 0, 1)
        labels.Controls.Add(_onText, 1, 1)
        layout.Controls.Add(labels)
        AddHandler _nickname.TextChanged, Sub()
                                              If _loadingUi Then Return
                                              UpdateProfileCaption()
                                              QueueSettingsSave()
                                          End Sub
        AddHandler save.Click, Sub() SaveEditedProfile()
        AddHandler export.Click, Sub() TransferProfile(False)
        AddHandler _restoreProfile.Click, Sub() TransferProfile(True)
        page.Controls.Add(layout)
        Return page
    End Function

    Private Sub SaveEditedProfile()
        Dim previous = _settings.ExpectedCharacterName
        If _boundLauncher IsNot Nothing Then
            Dim name = _expectedCharacter.Text.Trim()
            If name.Length > 0 AndAlso Not KeyPresserSettings.IsCharacterName(name) Then
                _status.Text = "Use letters, numbers, underscores or hyphens for the character name."
                _expectedCharacter.Focus()
                Return
            End If
            _settings.ExpectedCharacterName = name
            _expectedCharacter.Text = name
            _learnCharacter.Reset()
        End If
        If SaveSettings() Then
            If Not String.Equals(previous, _settings.ExpectedCharacterName, StringComparison.Ordinal) Then RetryEntryWithSavedCharacter()
            _status.Text = AccountLabel() & " profile saved."
        Else
            _settings.ExpectedCharacterName = previous
        End If
    End Sub

    Private Sub TransferProfile(restore As Boolean)
        If restore AndAlso (_running OrElse _pickingPixel) Then Return
        Dim picker As FileDialog
        If restore Then
            picker = New OpenFileDialog With {.Title = "Restore settings into " & AccountLabel()}
        Else
            picker = New SaveFileDialog With {.FileName = "NeoBot-profile-" & If(_boundLauncher?.Number.ToString(), "general") & ".json"}
        End If
        Using picker
            picker.Filter = "NeoBot profile (*.json)|*.json"
            If picker.ShowDialog(If(_workspace, Me)) <> DialogResult.OK OrElse IsDisposed Then Return
            Try
                If restore Then
                    If _running OrElse _pickingPixel Then Return
                    Dim wasAutoRespawn = _settings.AutoRespawn
                    ProfileBackup.Restore(picker.FileName, _settings)
                    LoadProfileControls()
                    If _boundLauncher IsNot Nothing AndAlso wasAutoRespawn <> _settings.AutoRespawn Then AutoRespawnChanged()
                    If SaveSettings() Then _status.Text = AccountLabel() & " profile restored."
                Else
                    CaptureSettings()
                    ProfileBackup.Export(picker.FileName, _settings)
                    _status.Text = AccountLabel() & " profile exported."
                End If
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is InvalidDataException OrElse
                TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException
                _status.Text = "Profile transfer failed. " & ex.Message
            End Try
        End Using
    End Sub

    Private Function BuildDashboardTab() As TabPage
        Dim page As New TabPage("Dashboard")
        _accountList = New ListView With {.Dock = DockStyle.Fill, .View = View.Details, .FullRowSelect = True, .ShowItemToolTips = True, .AllowColumnReorder = True,
            .MultiSelect = False, .OwnerDraw = True, .AccessibleName = "Account dashboard", .BackColor = UiTheme.Canvas, .ForeColor = UiTheme.Text}
        ' Details view takes its minimum row height from the small image list.
        Dim rowSizer As New ImageList()
        Dim sizeRow As Action = Sub()
                                    rowSizer.ImageSize = New Size(1, Math.Min(256, _accountList.Font.Height + _accountList.LogicalToDeviceUnits(8)))
                                End Sub
        sizeRow()
        _accountList.SmallImageList = rowSizer
        AddHandler _accountList.FontChanged, Sub() sizeRow()
        AddHandler _accountList.DpiChangedAfterParent, Sub() sizeRow()
        AddHandler _accountList.Disposed, Sub() rowSizer.Dispose()
        Dim columns As (Title As String, Width As Integer)() = {
            ("Account", 128), ("Status", 79), ("Health", 84), ("Mana", 84), ("EXP", 84),
            ("EXP / hour", 85), ("Level ETA", 84), ("Oro", 84), ("Oro/hora", 84), ("Runtime", 69), ("Alerts", 180)}
        For Each column In columns
            _accountList.Columns.Add(column.Title, column.Title, column.Width)
        Next
        AddHandler _accountList.ColumnReordered, Sub() QueueSettingsSave()
        AddHandler _accountList.ColumnWidthChanged, Sub(sender, e)
            If _loadingUi OrElse _sizingDashboardColumn OrElse IsDisposed OrElse Disposing Then Return
            Dim header = _accountList.Columns(e.ColumnIndex)
            _settings.DashboardColumnWidths(header.Name) = CInt(header.Width * 96.0 / _accountList.DeviceDpi)
            QueueSettingsSave()
        End Sub
        AddHandler _accountList.DrawColumnHeader, Sub(sender, e) e.DrawDefault = True
        AddHandler _accountList.DrawSubItem, AddressOf DrawDashboardCell
        _flashTimer = New System.Windows.Forms.Timer With {.Interval = 900}
        AddHandler _flashTimer.Tick, Sub()
            _flashLit = Not _flashLit
            For Each item In _inactiveRows
                SetRowFlash(item, _flashLit)
            Next
        End Sub
        AddHandler _accountList.Disposed, Sub() _flashTimer.Dispose()
        _accountSummary = New Label With {.Text = "No game windows open", .AutoSize = True, .Dock = DockStyle.Top,
            .AccessibleName = "Bot totals", .Padding = New Padding(8, 5, 0, 4), .Tag = "accent"}
        Dim actions As New FlowLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True}
        Dim grid As New ModernButton With {.Text = "Tile on this monitor", .AutoSize = True}
        Dim split As New ModernButton With {.Text = "Tile across monitors", .AutoSize = True}
        _jumpToGame = New ModernButton With {.Text = "Go to game", .AutoSize = True, .Enabled = False}
        AddHandler _accountList.SelectedIndexChanged, Sub() _jumpToGame.Enabled = SelectedDashboardTarget() IsNot Nothing
        AddHandler _jumpToGame.Click, AddressOf ActivateDashboardGame
        AddHandler _accountList.ItemActivate, AddressOf ActivateDashboardGame
        actions.Controls.AddRange({_jumpToGame, grid, split})
        _openInventoryForOro = New CheckBox With {.Text = "Press I after 3 min without Oro", .AutoSize = True, .Anchor = AnchorStyles.Left}
        actions.Controls.Add(_openInventoryForOro)
        AddHandler _openInventoryForOro.CheckedChanged, Sub()
            For Each session In _sessions.Values
                session._oroWaitFrom = Environment.TickCount64
            Next
            QueueSettingsSave()
        End Sub
        AddHandler grid.Click, Sub() TileGames(False)
        AddHandler split.Click, Sub() TileGames(True)
        AddHandler page.VisibleChanged, Sub()
                                            If page.Visible Then
                                                RefreshAccountDashboard()
                                            Else
                                                _flashTimer.Stop()
                                            End If
                                        End Sub
        page.Controls.Add(_accountList)
        page.Controls.Add(_oroSummary)
        page.Controls.Add(actions)
        page.Controls.Add(_accountSummary)
        Return page
    End Function

    Private Sub RestoreDashboardColumns()
        Dim index = 0
        For Each key In _settings.DashboardColumnOrder.Distinct(StringComparer.OrdinalIgnoreCase)
            If String.IsNullOrEmpty(key) OrElse Not _accountList.Columns.ContainsKey(key) Then Continue For
            _accountList.Columns(key).DisplayIndex = index
            index += 1
        Next
        For Each column As ColumnHeader In _accountList.Columns
            Dim width As Integer
            If _settings.DashboardColumnWidths.TryGetValue(column.Name, width) AndAlso width >= 0 Then
                column.Width = _accountList.LogicalToDeviceUnits(Math.Min(width, UShort.MaxValue))
            End If
        Next
    End Sub

    Private Sub ActivateDashboardGame(sender As Object, e As EventArgs)
        Dim target = SelectedDashboardTarget()
        If target Is Nothing OrElse Not KeyPresserInput.IsValidTarget(target.Handle, target.ProcessId) Then
            _status.Text = "That game window is no longer open."
            Return
        End If
        If NativeMethods.IsIconic(target.Handle) Then NativeMethods.ShowWindow(target.Handle, NativeMethods.SW_RESTORE)
        If Not NativeMethods.SetForegroundWindow(target.Handle) Then _status.Text = "Windows could not activate the selected game."
    End Sub

    Private Function SelectedDashboardTarget() As WindowChoice
        If _accountList.SelectedItems.Count <> 1 Then Return Nothing
        Dim slot = CLng(_accountList.SelectedItems(0).Tag)
        Dim game = If(slot = 0, Me, _sessions.GetValueOrDefault(slot))
        Return TryCast(game?._targets.SelectedItem, WindowChoice)
    End Function

    Private Sub SetRowFlash(row As ListViewItem, lit As Boolean)
        Dim color = If(lit, IdleFlashColor, _accountList.BackColor)
        If row.BackColor = color Then Return
        row.BackColor = color
        _accountList.Invalidate(row.Bounds)
    End Sub

    Private Sub DrawDashboardCell(sender As Object, e As DrawListViewSubItemEventArgs)
        Dim flashing = e.Item.BackColor = IdleFlashColor
        Dim backgroundColor = If(flashing, If(e.Item.Selected, Color.FromArgb(126, 72, 39), IdleFlashColor),
                                 If(e.Item.Selected, UiTheme.Raised, _accountList.BackColor))
        If e.ColumnIndex < 2 OrElse e.ColumnIndex > 4 OrElse e.SubItem.Tag Is Nothing Then
            If flashing Then
                Using brush As New SolidBrush(backgroundColor)
                    e.Graphics.FillRectangle(brush, e.Bounds)
                End Using
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, e.SubItem.Font, e.Bounds, Color.White,
                    TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix)
            Else
                e.DrawDefault = True
            End If
            Return
        End If
        Dim reading = DirectCast(e.SubItem.Tag, ValueTuple(Of Integer, Integer))
        Dim bounds = e.Bounds
        Dim font = e.SubItem.Font
        Dim pad = Math.Max(2, CInt(e.Graphics.DpiX / 32))
        Dim track = Rectangle.Inflate(bounds, -pad, -pad)
        Using background As New SolidBrush(backgroundColor)
            e.Graphics.FillRectangle(background, bounds)
        End Using
        If track.Width <= 0 OrElse track.Height <= 0 Then Return
        Using empty As New SolidBrush(UiTheme.Border), fill As New SolidBrush(Color.FromArgb(reading.Item2))
            e.Graphics.FillRectangle(empty, track)
            If reading.Item1 > 0 Then
                Dim fillWidth = Math.Max(1, CInt(track.Width * reading.Item1 / 100))
                e.Graphics.FillRectangle(fill, track.Left, track.Top, fillWidth, track.Height)
            End If
        End Using
        Const flags = TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.PreserveGraphicsClipping
        ' A dark outline preserves the threshold color even over a matching sampled fill.
        Dim stroke = Math.Max(1, _accountList.LogicalToDeviceUnits(1))
        Dim state = e.Graphics.Save()
        Try
            e.Graphics.SetClip(track, Drawing2D.CombineMode.Intersect)
            For Each offset In {New Drawing.Point(-stroke, 0), New Drawing.Point(stroke, 0), New Drawing.Point(0, -stroke), New Drawing.Point(0, stroke)}
                Dim outline = track
                outline.Offset(offset)
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, font, outline, Color.Black, flags)
            Next
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, font, track, e.SubItem.ForeColor, flags)
        Finally
            e.Graphics.Restore(state)
        End Try
    End Sub

    Private Sub SetDashboardBar(cell As ListViewItem.ListViewSubItem, rule As PixelTriggerRule, percent As Integer?)
        Dim label = "—"
        Dim ink = UiTheme.Muted
        Dim reading As (Level As Integer, Argb As Integer)? = Nothing
        If rule IsNot Nothing Then
            If rule.Bar Is Nothing Then
                label = If(rule.Enabled, "Mark bar", "OFF")
            ElseIf percent.HasValue Then
                Dim level = percent.Value
                Dim bar = rule.Bar
                reading = (level, If(bar.SampleY.HasValue, bar.FillArgb, bar.FullColors(0)))
                label = $"{level}%"
                ink = If(level > 50, Color.FromArgb(74, 222, 128),
                         If(level >= 10, Color.FromArgb(250, 204, 21), Color.FromArgb(255, 102, 102)))
            End If
        End If
        If Not Object.Equals(cell.Tag, reading) Then
            cell.Tag = reading
            _accountList.Invalidate(cell.Bounds)
        End If
        If cell.Text <> label Then cell.Text = label
        If cell.ForeColor <> ink Then cell.ForeColor = ink
    End Sub

    Private Shared Function DashboardDuration(duration As TimeSpan, Optional roundUp As Boolean = False) As String
        Dim ticks = Math.Max(0L, duration.Ticks)
        Dim minutes = ticks \ TimeSpan.TicksPerMinute
        If roundUp AndAlso ticks Mod TimeSpan.TicksPerMinute <> 0 Then minutes += 1
        Return $"{minutes \ 60:00}:{minutes Mod 60:00}"
    End Function

    Private Sub RefreshAccountDashboard()
        For Each session In _sessions.Values
            session.PollCharacterHud()
        Next
        If _accountList Is Nothing OrElse Not _accountList.Visible Then Return
        Dim slots As New SortedSet(Of Long)(_sessions.Keys)
        slots.UnionWith(_settings.LauncherAccounts.Keys)
        ' Launcher slots start at one. Include General when it controls a manual target.
        Dim manual = _running OrElse TypeOf _targets.SelectedItem Is WindowChoice
        If manual Then slots.Add(0)
        For Each row In _accountList.Items.Cast(Of ListViewItem)().ToArray()
            If Not slots.Contains(CLng(row.Tag)) Then _accountList.Items.Remove(row)
        Next
        Dim runningCount = 0, reconnectCount = 0
        _inactiveRows.Clear()
        Dim dashboardNow = Environment.TickCount64
        Dim oroTotal As Decimal = 0
        Dim balancesRead = 0
        Dim combinedRate As Decimal = 0
        Dim ratesRead = 0
        For Each slot In slots
            Dim id = slot.ToString()
            Dim game As SimpleKeyPresserForm = Nothing
            Dim caption = id
            Dim status = "Closed"
            Dim elapsed = "—"
            If slot = 0 Then
                game = Me
            Else
                _sessions.TryGetValue(slot, game)
            End If
            If game IsNot Nothing Then
                Dim info = game.BuildWidgetInfo()
                caption = game.DashboardAccountLabel()
                status = If(game._disconnectActive, "Reconnect", If(_loginWindows.ContainsKey(slot), "Logging in",
                    If(game._running, If(game._wasReady, "Running", "Waiting"), If(info.Activity = "ERROR", "Error", "Stopped"))))
                If game.FreezePending Then status = "Restarting"
                If status = "Running" Then runningCount += 1
                If game._disconnectActive Then reconnectCount += 1
                elapsed = DashboardDuration(info.Elapsed)
            Else
                If Not _knownNicknames.ContainsKey(slot) Then
                    Dim path = IO.Path.Combine(IO.Path.GetDirectoryName(_settingsPath), "games", id & ".json")
                    Try
                        _knownNicknames(slot) = KeyPresserSettings.Load(path).Nickname
                    Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException
                        _knownNicknames(slot) = ""
                    End Try
                End If
                If _knownNicknames(slot) <> "" Then caption &= " · " & _knownNicknames(slot)
            End If
            Dim row = _accountList.Items(id)
            Dim fresh = game IsNot Nothing AndAlso game._running AndAlso game._clock.ElapsedMilliseconds - game._barsReadAt <= BarReadingLifetimeMs
            Dim rateText = "—", etaText = "—"
            If fresh Then
                Dim rate = game._experience.Rate, eta = game._experience.Eta
                If rate.HasValue Then rateText = $"{rate.Value:0.##}%"
                If eta.HasValue Then etaText = DashboardDuration(eta.Value, roundUp:=True)
                If game._experience.Stalled AndAlso status = "Running" Then status = "No EXP"
            End If
            Dim notes = If(game?.DashboardTextNotice(), "")
            If game IsNot Nothing AndAlso game._map IsNot Nothing AndAlso game._map.BlocksCombat Then
                status = "Combat paused"
                notes = String.Join(" · ", {game._map.RecoveryNotice, notes}.Where(Function(part) part <> ""))
            End If
            Dim idleAlert = ""
            If game IsNot Nothing AndAlso game._running AndAlso game._wasReady AndAlso Not game._disconnectActive AndAlso
                Not _loginWindows.ContainsKey(slot) AndAlso Not (game._map IsNot Nothing AndAlso game._map.BlocksCombat) Then
                idleAlert = game._dashboardBars.AlertText(dashboardNow)
                If idleAlert <> "" Then notes = String.Join(" · ", {idleAlert, notes}.Where(Function(part) part <> ""))
            End If
            Dim oro = "—"
            Dim hourly = "—"
            Dim hasBalance = slot > 0 AndAlso game IsNot Nothing AndAlso game._oro.HasValue AndAlso Environment.TickCount64 - game._oroReadAt < OroProgress.ReadingLifetimeMs
            If hasBalance Then
                Dim balance = game._oro.Value
                oro = balance.ToString("N0", Globalization.CultureInfo.InvariantCulture)
                oroTotal += balance
                balancesRead += 1
                Dim rate = game._oroProgress.Rate
                If rate.HasValue Then
                    hourly = rate.Value.ToString("N0", Globalization.CultureInfo.InvariantCulture)
                    combinedRate += rate.Value
                    ratesRead += 1
                End If
            End If
            Dim values = {caption, status, "", "", "", rateText, etaText, oro, hourly, elapsed, notes}
            If game IsNot Nothing AndAlso game._characterName.Length > 0 AndAlso (row Is Nothing OrElse row.Text <> caption) AndAlso
                Not _settings.DashboardColumnWidths.ContainsKey("Account") Then
                Dim column = _accountList.Columns(0)
                _sizingDashboardColumn = True
                Try
                    column.Width = Math.Max(column.Width, TextRenderer.MeasureText(caption, _accountList.Font).Width + _accountList.LogicalToDeviceUnits(8))
                Finally
                    _sizingDashboardColumn = False
                End Try
            End If
            If row Is Nothing Then
                row = New ListViewItem(values) With {.Name = id, .Tag = slot, .UseItemStyleForSubItems = False}
                _accountList.Items.Insert(slots.TakeWhile(Function(n) n < slot).Count(), row)
            Else
                For i = 0 To values.Length - 1
                    If i >= 2 AndAlso i <= 4 Then Continue For
                    If row.SubItems(i).Text <> values(i) Then row.SubItems(i).Text = values(i)
                Next
            End If
            row.ForeColor = UiTheme.Text
            row.SubItems(1).ForeColor = If(notes.Length > 0 OrElse status = "Reconnect" OrElse status = "Error" OrElse status = "No EXP", UiTheme.Warning, UiTheme.Text)
            If idleAlert <> "" Then
                _inactiveRows.Add(row)
                If Not _flashTimer.Enabled Then _flashLit = True
            End If
            SetRowFlash(row, idleAlert <> "" AndAlso _flashLit)
            Dim hp As Integer? = Nothing, mp As Integer? = Nothing
            If game IsNot Nothing AndAlso (game._running OrElse game._followHud.Checked) Then
                Dim maxAge = If(game._running, DashboardBarActivity.LiveHoldMs, DashboardBarActivity.IdleHudHoldMs)
                hp = game._dashboardBars.Display(0, dashboardNow, maxAge)
                mp = game._dashboardBars.Display(1, dashboardNow, maxAge)
            End If
            SetDashboardBar(row.SubItems(2), game?._settings.HealthPixel, hp)
            SetDashboardBar(row.SubItems(3), game?._settings.ManaPixel, mp)
            SetDashboardBar(row.SubItems(4), game?._settings.ExpPixel, If(fresh, game._expPercent, CType(Nothing, Integer?)))
            row.SubItems(7).ForeColor = If(hasBalance, UiTheme.Warning, UiTheme.Muted)
            row.SubItems(8).ForeColor = If(hourly = "—", UiTheme.Muted, UiTheme.Warning)
            row.SubItems(10).ForeColor = UiTheme.Warning
            row.ToolTipText = If(notes <> "", notes, If(row.SubItems(2).Text = "Mark bar" OrElse row.SubItems(3).Text = "Mark bar",
                "In Auto heal / mana, choose Mark bar area…, drag across the whole bar and click its filled color.", ""))
        Next
        Dim openCount = _sessions.Count + If(manual, 1, 0)
        _flashTimer.Enabled = _inactiveRows.Count > 0
        Dim totalLabel = "Total Oro  " & If(balancesRead = 0, "—", oroTotal.ToString("N0", Globalization.CultureInfo.InvariantCulture))
        If balancesRead < _sessions.Count Then totalLabel &= $"   ·   {balancesRead} of {_sessions.Count} balances visible"
        totalLabel &= "   |   Oro/hora  " & If(ratesRead = 0, "—", combinedRate.ToString("N0", Globalization.CultureInfo.InvariantCulture))
        If ratesRead > 0 AndAlso ratesRead < balancesRead Then totalLabel &= $" ({ratesRead}/{balancesRead})"
        _oroSummary.Text = totalLabel
        _jumpToGame.Enabled = SelectedDashboardTarget() IsNot Nothing
        _accountSummary.Text = If(openCount = 0, "No game windows open",
            $"{openCount} open    ·    {runningCount} running    ·    {reconnectCount} reconnect alerts")
    End Sub

    Friend Shared Function GridBounds(area As Rectangle, count As Integer) As Rectangle()
        If count <= 0 Then Return Array.Empty(Of Rectangle)()
        Dim cols = CInt(Math.Ceiling(Math.Sqrt(count)))
        Dim rows = CInt(Math.Ceiling(count / CDbl(cols)))
        Dim cells(count - 1) As Rectangle
        For index = 0 To count - 1
            Dim col = index Mod cols, row = index \ cols
            Dim x = area.Left + col * area.Width \ cols
            Dim y = area.Top + row * area.Height \ rows
            cells(index) = Rectangle.FromLTRB(x, y, area.Left + (col + 1) * area.Width \ cols, area.Top + (row + 1) * area.Height \ rows)
        Next
        Return cells
    End Function

    Private Sub TileGames(across As Boolean)
        Const SWP_NOSIZE As UInteger = &H1UI
        Const SWP_NOZORDER As UInteger = &H4UI
        Const SWP_NOACTIVATE As UInteger = &H10UI
        Const SWP_ASYNCWINDOWPOS As UInteger = &H4000UI
        Dim monitors = If(across, Screen.AllScreens.OrderByDescending(Function(s) s.Primary).ThenBy(Function(s) s.Bounds.Left).ToArray(),
                          {Screen.FromControl(Me)})
        Dim games = _sessions.Values.Select(Function(g) g._boundLauncher).
            Where(Function(g) KeyPresserInput.IsValidTarget(g.Handle, g.Pid) AndAlso
                  Not NativeMethods.IsIconic(g.Handle) AndAlso Not IsZoomed(g.Handle)).ToArray()
        Dim moved As Integer
        For m = 0 To monitors.Length - 1
            Dim monitorIndex = m
            Dim group = games.Where(Function(g, i) i Mod monitors.Length = monitorIndex).ToArray()
            Dim area = monitors(m).WorkingArea
            Dim cells = GridBounds(area, group.Length)
            For i = 0 To group.Length - 1
                Dim game = group(i), cell = cells(i)
                Dim bounds As NativeMethods.RECT
                If Not NativeMethods.GetWindowRect(game.Handle, bounds) Then Continue For
                Dim x = Math.Clamp(cell.Left, area.Left, Math.Max(area.Left, area.Right - (bounds.Right - bounds.Left)))
                Dim y = Math.Clamp(cell.Top, area.Top, Math.Max(area.Top, area.Bottom - (bounds.Bottom - bounds.Top)))
                If SetWindowPos(game.Handle, IntPtr.Zero, x, y, 0, 0,
                                SWP_NOSIZE Or SWP_NOZORDER Or SWP_NOACTIVATE Or SWP_ASYNCWINDOWPOS) Then moved += 1
            Next
        Next
        _status.Text = $"Arranged {moved} of {_sessions.Count} game windows at their current sizes."
    End Sub

    <DllImport("user32.dll")>
    Private Shared Function IsZoomed(hwnd As IntPtr) As Boolean
    End Function
    <DllImport("user32.dll")>
    Private Shared Function SetWindowPos(hwnd As IntPtr, after As IntPtr, x As Integer, y As Integer,
                                         width As Integer, height As Integer, flags As UInteger) As Boolean
    End Function
End Class
