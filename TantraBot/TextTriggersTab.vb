Partial Public Class SimpleKeyPresserForm
    Private _textArea As Rectangle
    Private ReadOnly _textRegionLabel As New Label With {.AutoSize = True}
    Private ReadOnly _textOutput As New TextBox With {.ReadOnly = True, .Multiline = True, .Dock = DockStyle.Fill, .ScrollBars = ScrollBars.Vertical, .AccessibleName = "Latest OCR reading"}
    Private ReadOnly _textGrid As New DataGridView With {.Dock = DockStyle.Fill, .AllowUserToResizeRows = False, .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, .AccessibleName = "Text trigger rules"}
    Private ReadOnly _goldText As New CheckBox With {.Text = "Gold text filter", .AutoSize = True, .Checked = True}
    Private ReadOnly _greenText As New CheckBox With {.Text = "Green text filter", .AutoSize = True}
    Private ReadOnly _markText As New ModernButton With {.Text = "Mark text area…", .AutoSize = True}
    Private ReadOnly _testText As New ModernButton With {.Text = "Freeze / read once", .AutoSize = True}
    Private _textSession As BackgroundPixelCapture
    Private _textTask As Task(Of GameTextReading)
    Private _textStarted, _nextTextAt As Long
    Private _discardText As Boolean
    Private ReadOnly _areaSelect As New ModernComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 145}
    Private ReadOnly _tryFrozen As New ModernButton With {.Text = "Test frozen rules", .AutoSize = True}
    Private ReadOnly _inventoryControls As New FlowLayoutPanel With {.AutoSize = True, .Dock = DockStyle.Top}
    Private ReadOnly _inventoryEnabled As New CheckBox With {.Text = "Warn below", .AutoSize = True}
    Private ReadOnly _inventoryLimit As New NumericUpDown With {.Minimum = 1, .Maximum = 999999, .Value = 10}
    Private ReadOnly _ruleHint As New Label With {.AutoSize = True, .Tag = "muted", .Text = "Use # for a number, e.g. Gano # oro."}
    Private ReadOnly _acknowledge As New ModernButton With {.Text = "Clear alert / resume", .AutoSize = True, .Visible = False}
    Private _editedAreas As New TextWatchSettings()
    Private _shownArea As Integer
    Private ReadOnly _frozenPicture As New PictureBox With {.Dock = DockStyle.Left, .Width = 170, .SizeMode = PictureBoxSizeMode.Zoom, .Visible = False, .AccessibleName = "Frozen game text"}
    Private _frozen As GameTextReading
    Private _regionRuns As RegionRun() = {}
    Private _readingIndex As Integer
    Private _inventoryState As New InventoryReading()
    Private _inventoryWarningAcknowledged As Boolean
    Private _textNotice As String = ""
    Private _pauseRepeats, _pauseBuffs As Boolean

    Private Class RegionRun
        Public Index As Integer
        Public Region As TextRegion
        Public Actions As GameTextRule()
        Public States As TextMatchState()
        Public Latest As String = "Waiting for a reading."
    End Class

    Private Function BuildTextTab() As TabPage
        Dim page As New TabPage("Text triggers")
        Dim layout As New TableLayoutPanel With {.ColumnCount = 1, .RowCount = 4, .Padding = New Padding(8), .Dock = DockStyle.Fill, .AutoScroll = True}
        For Each sizing In {SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.Absolute}
            layout.RowStyles.Add(New RowStyle(sizing, If(sizing = SizeType.Percent, 100, 57)))
        Next
        Dim tools As New FlowLayoutPanel With {.AutoSize = True, .Dock = DockStyle.Fill}
        Dim match As New ModernButton With {.Text = "Match to tabs…", .AutoSize = True}
        AddHandler match.Click, Sub() ShowMatchDialog("Match text triggers from " & AccountLabel(), "Copy settings for", {"Text triggers"},
            Sub(index, games) MatchRecoveryRules(RecoveryRules.TextTriggers, "text triggers", games))
        _areaSelect.Items.AddRange(TextWatchSettings.AreaNames)
        _areaSelect.SelectedIndex = 0
        tools.Controls.AddRange({_areaSelect, _markText, _testText, _tryFrozen, _goldText, _greenText, match, _acknowledge})
        If _workspace IsNot Nothing Then
            Dim loot As New ModernButton With {.Text = "Valuable Loot…", .AutoSize = True}
            AddHandler loot.Click, Sub()
                _workspace._gameTabs.SelectedIndex = 0
                DirectCast(_workspace._lootPage.Parent, TabControl).SelectedTab = _workspace._lootPage
            End Sub
            tools.Controls.Add(loot)
        End If
        layout.Controls.Add(tools, 0, 0)
        Dim hints As New FlowLayoutPanel With {.AutoSize = True, .Dock = DockStyle.Fill, .Margin = Padding.Empty}
        hints.Controls.AddRange({_textRegionLabel, _ruleHint})
        layout.Controls.Add(hints, 0, 1)
        _inventoryControls.Controls.AddRange({_inventoryEnabled, _inventoryLimit, New Label With {.Text = "items. Mark just the stack digits.", .AutoSize = True}})
        _inventoryControls.Visible = False
        Dim editor As New Panel With {.Dock = DockStyle.Fill, .MinimumSize = New Size(0, 62)}
        editor.Controls.AddRange({_textGrid, _inventoryControls})
        _textGrid.Columns.Add(New DataGridViewCheckBoxColumn With {.Name = "Use", .FillWeight = 14})
        _textGrid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Phrase", .FillWeight = 75})
        Dim keys As New DataGridViewComboBoxColumn With {.Name = "Key", .FillWeight = 20}
        keys.Items.AddRange(KeyPresserSettings.SupportedKeys.Cast(Of Object)().ToArray())
        Dim actions As New DataGridViewComboBoxColumn With {.Name = "Action", .FillWeight = 44}
        actions.Items.AddRange(GameTextRule.Actions)
        _textGrid.Columns.Add(actions)
        _textGrid.Columns.Add(keys)
        _textGrid.BackgroundColor = UiTheme.Surface
        _textGrid.DefaultCellStyle.BackColor = UiTheme.Raised
        _textGrid.DefaultCellStyle.ForeColor = UiTheme.Text
        AddHandler _textGrid.DefaultValuesNeeded, Sub(sender, e)
            e.Row.Cells("Key").Value = "1"
            e.Row.Cells("Action").Value = GameTextRule.SendKey
        End Sub
        AddHandler _textGrid.CurrentCellDirtyStateChanged, Sub()
            If TypeOf _textGrid.CurrentCell Is DataGridViewCheckBoxCell Then _textGrid.CommitEdit(DataGridViewDataErrorContexts.Commit)
        End Sub
        AddHandler _textGrid.CellEndEdit, Sub() QueueSettingsSave()
        AddHandler _textGrid.UserDeletedRow, Sub() QueueSettingsSave()
        AddHandler _goldText.CheckedChanged, Sub() QueueSettingsSave()
        AddHandler _greenText.CheckedChanged, Sub() QueueSettingsSave()
        AddHandler _markText.Click, Async Sub() Await PickPixelAsync(Nothing, "Mark game text", markBar:=True)
        AddHandler _testText.Click, Async Sub() Await TestTextArea()
        AddHandler _areaSelect.SelectedIndexChanged, Sub()
            SaveShownRegion()
            _shownArea = _areaSelect.SelectedIndex
            ShowRegion()
        End Sub
        AddHandler _tryFrozen.Click, Async Sub() Await EvaluateFrozen()
        AddHandler _acknowledge.Click, Sub()
            Dim resumeRepeats = _pauseRepeats
            ResetTextActions()
            If resumeRepeats Then _schedule?.Reset(_clock.ElapsedMilliseconds)
        End Sub
        AddHandler _inventoryEnabled.CheckedChanged, Sub() QueueSettingsSave()
        AddHandler _inventoryLimit.ValueChanged, Sub() QueueSettingsSave()
        layout.Controls.Add(editor, 0, 2)
        Dim readingPanel As New Panel With {.Dock = DockStyle.Fill}
        readingPanel.Controls.AddRange({_textOutput, _frozenPicture})
        layout.Controls.Add(readingPanel, 0, 3)
        AddHandler _frozenPicture.Disposed, Sub() _frozenPicture.Image?.Dispose()
        page.Controls.Add(layout)
        If _boundLauncher IsNot Nothing Then page.Controls.Add(BuildAutoTextControls())
        SetTextArea(Rectangle.Empty)
        Return page
    End Function

    Private Sub SetTextArea(area As Rectangle)
        SetFrozen(Nothing)
        _textArea = area
        _textRegionLabel.Text = If(area.IsEmpty, "Choose the game message area.", $"Game area ({area.X}, {area.Y}) · {area.Width} × {area.Height}")
    End Sub

    Private Sub LoadTextControls(settings As TextWatchSettings)
        _editedAreas = settings.Copy()
        ShowRegion()
    End Sub

    Private Sub ShowRegion()
        Dim region = _editedAreas.Regions()(_shownArea)
        SetTextArea(region.Area)
        _goldText.Checked = region.GoldText
        _greenText.Checked = region.GreenText
        _textGrid.Rows.Clear()
        For Each rule In region.Rules
            _textGrid.Rows.Add(rule.Enabled, rule.Phrase, rule.Action, rule.Key)
        Next
        _inventoryControls.Visible = _shownArea = 3
        _textGrid.Visible = _shownArea <> 3
        _ruleHint.Visible = _shownArea <> 3
        _inventoryEnabled.Checked = _editedAreas.WatchInventory
        _inventoryLimit.Value = _editedAreas.WarnBelow
        Dim run = _regionRuns.FirstOrDefault(Function(r) r.Index = _shownArea)
        _textOutput.Text = If(_running, run?.Latest, "")
    End Sub

    Private Sub SaveShownRegion()
        _textGrid.EndEdit()
        Dim region = _editedAreas.Regions()(_shownArea)
        region.Area = _textArea
        region.GoldText = _goldText.Checked
        region.GreenText = _greenText.Checked
        region.Rules.Clear()
        For Each row As DataGridViewRow In _textGrid.Rows
            If row.IsNewRow Then Continue For
            region.Rules.Add(New GameTextRule With {.Enabled = CBool(If(row.Cells("Use").Value, False)),
                .Phrase = CStr(If(row.Cells("Phrase").Value, "")).Trim(), .Action = CStr(If(row.Cells("Action").Value, GameTextRule.SendKey)),
                .Key = CStr(If(row.Cells("Key").Value, "1"))})
        Next
        _editedAreas.WatchInventory = _inventoryEnabled.Checked
        _editedAreas.WarnBelow = CInt(_inventoryLimit.Value)
    End Sub

    Private Function ReadTextControls() As TextWatchSettings
        SaveShownRegion()
        Return _editedAreas.Copy()
    End Function

    Private Function DryRun(region As TextRegion, result As GameTextReading) As String
        Dim lines As New List(Of String) From {ReadingLabel(result)}
        If _shownArea = 3 Then
            Dim stack As New InventoryReading()
            stack.Observe(result.Text, CInt(_inventoryLimit.Value))
            lines.Add(If(stack.Count.HasValue, $"Count {stack.Count} · " & If(stack.Count < _inventoryLimit.Value, "below limit", "above or at limit"), "Count unknown"))
        Else
            Dim matched As Boolean
            For Each rule In region.Rules.Where(Function(r) r.Enabled AndAlso TextMatchState.ValidPhrase(r.Phrase))
                For Each line In New TextMatchState(rule.Phrase).MatchingLines(result.Text)
                    lines.Add($"{rule.Phrase} → {rule.Description()} (matched {line.Trim()})")
                    matched = True
                Next
            Next
            If Not matched Then lines.Add("No enabled rule matched.")
        End If
        Return String.Join(Environment.NewLine, lines)
    End Function

    Private Sub SetFrozen(frame As GameTextReading)
        _frozen = frame
        Dim old = _frozenPicture.Image
        _frozenPicture.Image = frame?.CreateBitmap()
        old?.Dispose()
        _frozenPicture.Visible = frame IsNot Nothing
    End Sub

    Private Async Function EvaluateFrozen() As Task
        If _running OrElse _pickingPixel Then Return
        If _frozen Is Nothing Then
            _textOutput.Text = "Freeze a message first."
            Return
        End If
        Dim region = ReadTextControls().Regions()(_shownArea)
        Dim frame = _frozen
        Dim inventory = _shownArea = 3
        _pickingPixel = True
        SetEditingEnabled(False)
        Try
            Await Task.Run(Sub() BackgroundPixelCapture.Recognize(frame, region, inventory))
            If Not IsDisposed Then _textOutput.Text = DryRun(region, frame)
        Catch ex As Exception
            If Not IsDisposed Then _textOutput.Text = ex.Message
        Finally
            _pickingPixel = False
            If Not IsDisposed Then SetEditingEnabled(True)
        End Try
    End Function

    Private Async Function TestTextArea() As Task
        Dim selected = TryCast(_targets.SelectedItem, WindowChoice)
        If _running OrElse _pickingPixel Then Return
        If selected Is Nothing OrElse _textArea.IsEmpty Then
            _textOutput.Text = "Choose a game window and mark its message area first."
            Return
        End If
        Dim settings = ReadTextControls().Regions()(_shownArea)
        Dim inventory = _shownArea = 3
        _pickingPixel = True
        SetEditingEnabled(False)
        Try
            _textOutput.Text = "Reading game text…"
            Dim result = Await Task.Run(Function()
                Using capture As New BackgroundPixelCapture(selected.Handle, selected.ProcessId)
                    Dim reading = capture.ReadText(settings, inventory)
                    For attempt = 1 To 10
                        If reading.Text IsNot Nothing OrElse reading.Status <> "Waiting for a readable game frame." Then Exit For
                        Threading.Thread.Sleep(100)
                        reading = capture.ReadText(settings, inventory)
                    Next
                    Return reading
                End Using
            End Function)
            If Not IsDisposed Then
                SetFrozen(If(result.Pixels Is Nothing, Nothing, result))
                _textOutput.Text = DryRun(settings, result)
            End If
        Catch ex As Exception
            If Not IsDisposed Then _textOutput.Text = "OCR failed. " & ex.Message
        Finally
            _pickingPixel = False
            If Not IsDisposed Then SetEditingEnabled(True)
        End Try
    End Function

    Private Shared Function ReadingLabel(result As GameTextReading) As String
        If result.Text Is Nothing Then Return result.Status
        Return If(result.Text.Length = 0, "No words recognized.", result.Text)
    End Function

    Private Sub ConfigureTextRun()
        ReleaseTextSession()
        SetFrozen(Nothing)
        Dim runs As New List(Of RegionRun)
        For i = 0 To 3
            If Not _settings.TextWatch.Active(i) Then Continue For
            Dim region = _settings.TextWatch.Regions()(i)
            Dim actions = region.Rules.Where(Function(r) r.Enabled).ToArray()
            runs.Add(New RegionRun With {.Index = i, .Region = region, .Actions = actions,
                .States = actions.Select(Function(r) New TextMatchState(r.Phrase)).ToArray()})
        Next
        _regionRuns = runs.ToArray()
        _readingIndex = 0
        _nextTextAt = 0
        _inventoryState = New InventoryReading()
        _inventoryWarningAcknowledged = False
        If runs.Count > 0 Then _textSession = New BackgroundPixelCapture(_target.Handle, _target.ProcessId)
    End Sub

    Private Sub ResetTextActions()
        _textNotice = ""
        _pauseRepeats = False
        _pauseBuffs = False
        _acknowledge.Visible = False
    End Sub

    Private Function DashboardTextNotice() As String
        Dim notes As New List(Of String)
        If _textNotice <> "" Then notes.Add(_textNotice)
        If _running AndAlso _settings.TextWatch.WatchInventory AndAlso Not _inventoryWarningAcknowledged Then
            If Not _inventoryState.Count.HasValue Then
                notes.Add("Stack unknown")
            ElseIf _inventoryState.Low Then
                notes.Add($"Low stack ({_inventoryState.Count})")
            End If
        End If
        Return String.Join(" · ", notes)
    End Function

    Friend Sub AcknowledgeDashboardTextAlerts()
        _textNotice = ""
        _acknowledge.Visible = _pauseRepeats OrElse _pauseBuffs
        _inventoryWarningAcknowledged = _running AndAlso _settings.TextWatch.WatchInventory AndAlso
            (Not _inventoryState.Count.HasValue OrElse _inventoryState.Low)
    End Sub

    Private Sub ObserveInventory(value As String)
        Dim wasKnown = _inventoryState.Count.HasValue, wasLow = _inventoryState.Low
        _inventoryState.Observe(value, _settings.TextWatch.WarnBelow)
        If wasKnown <> _inventoryState.Count.HasValue OrElse wasLow <> _inventoryState.Low Then _inventoryWarningAcknowledged = False
    End Sub

    Private Sub InterruptText()
        ResetLoot()
        _discardText = True
        ObserveInventory(Nothing)
        For Each run In _regionRuns
            For Each state In run.States
                state.Interrupt()
            Next
        Next
    End Sub

    Private Sub ReleaseTextSession()
        InterruptText()
        Dim capture = _textSession
        _textSession = Nothing
        If capture Is Nothing Then Return
        If _textTask Is Nothing OrElse _textTask.IsCompleted Then
            capture.Dispose()
        Else
            _textTask.ContinueWith(Sub(t) capture.Dispose(), TaskScheduler.Default)
        End If
        _textTask = Nothing
    End Sub

    Private Function CheckTextTriggers(now As Long) As Boolean
        If _textSession Is Nothing Then Return True
        If _disconnectActive OrElse NativeMethods.IsIconic(_target.Handle) Then
            InterruptText()
            _textOutput.Text = "Waiting for the game window."
            Return True
        End If
        If _textTask IsNot Nothing Then
            If Not _textTask.IsCompleted Then
                If now - _textStarted > 4000 Then InterruptText()
                Return True
            End If
            Dim result As GameTextReading
            Try
                result = _textTask.GetAwaiter().GetResult()
            Catch ex As Exception
                result = New GameTextReading With {.Status = "OCR failed. " & ex.Message}
            End Try
            _textTask = Nothing
            If Not _discardText AndAlso now - _textStarted <= 4000 Then
                If result.Text IsNot Nothing AndAlso Not IsPixelCaptureCurrent(_target, result.ClientSize) Then
                    result = New GameTextReading With {.Status = "Game size changed. Waiting for a fresh reading."}
                End If
                Dim run = _regionRuns(_readingIndex)
                If run.Index = 0 Then OfferLootText(result, run.Region)
                run.Latest = ReadingLabel(result)
                If run.Index = 3 Then
                    Dim wasLow = _inventoryState.Low
                    ObserveInventory(result.Text)
                    If _inventoryState.Low AndAlso Not wasLow Then Media.SystemSounds.Exclamation.Play()
                    run.Latest = If(_inventoryState.Count.HasValue, $"Stack {_inventoryState.Count} · warn below {_settings.TextWatch.WarnBelow}", "Stack unknown · " & run.Latest)
                Else
                    Dim matched As New List(Of GameTextRule)
                    For i = 0 To run.States.Length - 1
                        If run.States(i).Observe(result.Text) Then matched.Add(run.Actions(i))
                    Next
                    If Not ApplyTextActions(matched) Then Return False
                    If matched.Count > 0 Then run.Latest &= Environment.NewLine & String.Join(", ", matched.Select(Function(r) r.Description()))
                End If
                If run.Index = _shownArea Then _textOutput.Text = run.Latest
            Else
                InterruptText()
            End If
            _readingIndex = (_readingIndex + 1) Mod _regionRuns.Length
        End If
        If now >= _nextTextAt Then
            Dim capture = _textSession, settings = _regionRuns(_readingIndex).Region
            Dim inventory = _regionRuns(_readingIndex).Index = 3
            _nextTextAt = now + 450 \ _regionRuns.Length
            _textStarted = now
            _discardText = False
            _textTask = Task.Run(Function() capture.ReadText(settings, inventory))
        End If
        Return True
    End Function
    Private Function ApplyTextActions(matched As List(Of GameTextRule)) As Boolean
        Dim stopRule = matched.FirstOrDefault(Function(r) r.Action = GameTextRule.StopAccount)
        If stopRule IsNot Nothing Then
            _textNotice = "Stopped · " & stopRule.Phrase
            _acknowledge.Visible = True
            StopPressing(_textNotice)
            Return False
        End If
        Dim keys As New HashSet(Of String)
        For Each rule In matched
            Select Case rule.Action
                Case GameTextRule.SendKey
                    If keys.Add(rule.Key) AndAlso Not SendMobTextKey(rule.Key) Then Return False
                Case GameTextRule.Sound
                    Media.SystemSounds.Exclamation.Play()
                Case Else
                    If rule.Action = GameTextRule.PauseRepeats Then _pauseRepeats = True
                    If rule.Action = GameTextRule.PauseBuffs Then _pauseBuffs = True
                    _textNotice = rule.Action & " · " & rule.Phrase
                    _acknowledge.Visible = True
            End Select
        Next
        Return True
    End Function
End Class
