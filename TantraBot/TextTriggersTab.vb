Partial Public Class SimpleKeyPresserForm
    Private _textArea As Rectangle
    Private ReadOnly _textRegionLabel As New Label With {.AutoSize = True}
    Private ReadOnly _textOutput As New TextBox With {.ReadOnly = True, .Multiline = True, .Dock = DockStyle.Fill, .ScrollBars = ScrollBars.Vertical, .AccessibleName = "Latest OCR reading"}
    Private ReadOnly _textGrid As New DataGridView With {.Dock = DockStyle.Fill, .AllowUserToResizeRows = False, .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, .AccessibleName = "Text trigger rules"}
    Private ReadOnly _goldText As New CheckBox With {.Text = "Gold text filter", .AutoSize = True, .Checked = True}
    Private ReadOnly _greenText As New CheckBox With {.Text = "Green text filter", .AutoSize = True}
    Private ReadOnly _markText As New ModernButton With {.Text = "Mark text area…", .AutoSize = True}
    Private ReadOnly _testText As New ModernButton With {.Text = "Read once", .AutoSize = True}
    Private _textSession As BackgroundPixelCapture
    Private _textTask As Task(Of GameTextReading)
    Private _textStarted, _nextTextAt As Long
    Private _discardText As Boolean
    Private _textActions As GameTextRule() = {}
    Private _matchStates As TextMatchState() = {}

    Private Function BuildTextTab() As TabPage
        Dim page As New TabPage("Text triggers")
        Dim layout As New TableLayoutPanel With {.ColumnCount = 1, .RowCount = 5, .Padding = New Padding(8), .Dock = DockStyle.Fill}
        For Each sizing In {SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.Absolute}
            layout.RowStyles.Add(New RowStyle(sizing, If(sizing = SizeType.Percent, 100, 57)))
        Next
        Dim tools As New FlowLayoutPanel With {.AutoSize = True, .Dock = DockStyle.Fill}
        Dim match As New ModernButton With {.Text = "Match to tabs…", .AutoSize = True}
        AddHandler match.Click, Sub() ShowMatchDialog("Match text triggers from " & AccountLabel(), "Copy settings for", {"Text triggers"},
            Sub(index, games) MatchRecoveryRules(RecoveryRules.TextTriggers, "text triggers", games))
        tools.Controls.AddRange({_markText, _testText, _goldText, _greenText, match})
        layout.Controls.Add(tools, 0, 0)
        layout.Controls.Add(_textRegionLabel, 0, 1)
        layout.Controls.Add(New Label With {.AutoSize = True, .Text = "Add a phrase and key in the blank row. Use # for a number, e.g. Gano # oro. Select a row and press Delete to remove it."}, 0, 2)
        _textGrid.Columns.Add(New DataGridViewCheckBoxColumn With {.Name = "Use", .FillWeight = 14})
        _textGrid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Phrase", .FillWeight = 75})
        Dim keys As New DataGridViewComboBoxColumn With {.Name = "Key", .FillWeight = 20}
        keys.Items.AddRange(KeyPresserSettings.SupportedKeys.Cast(Of Object)().ToArray())
        _textGrid.Columns.Add(keys)
        _textGrid.BackgroundColor = UiTheme.Surface
        _textGrid.DefaultCellStyle.BackColor = UiTheme.Raised
        _textGrid.DefaultCellStyle.ForeColor = UiTheme.Text
        AddHandler _textGrid.DefaultValuesNeeded, Sub(sender, e) e.Row.Cells("Key").Value = "1"
        AddHandler _textGrid.CurrentCellDirtyStateChanged, Sub()
            If TypeOf _textGrid.CurrentCell Is DataGridViewCheckBoxCell Then _textGrid.CommitEdit(DataGridViewDataErrorContexts.Commit)
        End Sub
        AddHandler _textGrid.CellEndEdit, Sub() QueueSettingsSave()
        AddHandler _textGrid.UserDeletedRow, Sub() QueueSettingsSave()
        AddHandler _goldText.CheckedChanged, Sub() QueueSettingsSave()
        AddHandler _greenText.CheckedChanged, Sub() QueueSettingsSave()
        AddHandler _markText.Click, Async Sub() Await PickPixelAsync(Nothing, "Mark game text", markBar:=True)
        AddHandler _testText.Click, Async Sub() Await TestTextArea()
        layout.Controls.Add(_textGrid, 0, 3)
        layout.Controls.Add(_textOutput, 0, 4)
        page.Controls.Add(layout)
        SetTextArea(Rectangle.Empty)
        Return page
    End Function

    Private Sub SetTextArea(area As Rectangle)
        _textArea = area
        _textRegionLabel.Text = If(area.IsEmpty, "Choose the game message area.", $"Game area ({area.X}, {area.Y}) · {area.Width} × {area.Height}")
    End Sub

    Private Sub LoadTextControls(settings As TextWatchSettings)
        SetTextArea(settings.Area)
        _goldText.Checked = settings.GoldText
        _greenText.Checked = settings.GreenText
        _textGrid.Rows.Clear()
        For Each rule In settings.Rules
            _textGrid.Rows.Add(rule.Enabled, rule.Phrase, rule.Key)
        Next
    End Sub

    Private Function ReadTextControls() As TextWatchSettings
        _textGrid.EndEdit()
        Dim settings As New TextWatchSettings With {.Area = _textArea, .GoldText = _goldText.Checked, .GreenText = _greenText.Checked}
        For Each row As DataGridViewRow In _textGrid.Rows
            If row.IsNewRow Then Continue For
            settings.Rules.Add(New GameTextRule With {.Enabled = CBool(If(row.Cells(0).Value, False)), .Phrase = CStr(If(row.Cells(1).Value, "")).Trim(), .Key = CStr(If(row.Cells(2).Value, "1"))})
        Next
        Return settings
    End Function

    Private Async Function TestTextArea() As Task
        Dim selected = TryCast(_targets.SelectedItem, WindowChoice)
        If _running OrElse _pickingPixel Then Return
        If selected Is Nothing OrElse _textArea.IsEmpty Then
            _textOutput.Text = "Choose a game window and mark its message area first."
            Return
        End If
        Dim settings = ReadTextControls()
        _pickingPixel = True
        SetEditingEnabled(False)
        Try
            _textOutput.Text = "Reading game text…"
            Dim result = Await Task.Run(Function()
                Using capture As New BackgroundPixelCapture(selected.Handle, selected.ProcessId)
                    Dim reading = capture.ReadText(settings)
                    For attempt = 1 To 10
                        If reading.Text IsNot Nothing OrElse reading.Status <> "Waiting for a readable game frame." Then Exit For
                        Threading.Thread.Sleep(100)
                        reading = capture.ReadText(settings)
                    Next
                    Return reading
                End Using
            End Function)
            If Not IsDisposed Then _textOutput.Text = ReadingLabel(result)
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
        _textActions = _settings.TextWatch.Rules.Where(Function(r) r.Enabled).ToArray()
        _matchStates = _textActions.Select(Function(r) New TextMatchState(r.Phrase)).ToArray()
        _nextTextAt = 0
        If _textActions.Length > 0 Then _textSession = New BackgroundPixelCapture(_target.Handle, _target.ProcessId)
    End Sub

    Private Sub InterruptText()
        _discardText = True
        For Each state In _matchStates
            state.Interrupt()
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
    End Sub

    Private Function CheckTextTriggers(now As Long) As Boolean
        If _textSession Is Nothing Then Return True
        If _disconnectActive OrElse NativeMethods.IsIconic(_target.Handle) Then
            InterruptText()
            _textOutput.Text = "Waiting for the game window."
            Return True
        End If
        If _textTask IsNot Nothing Then
            If Not _textTask.IsCompleted Then Return True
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
                Dim keys As New HashSet(Of String)
                For i = 0 To _matchStates.Length - 1
                    If _matchStates(i).Observe(result.Text) Then keys.Add(_textActions(i).Key)
                Next
                _textOutput.Text = ReadingLabel(result)
                For Each key In keys
                    If Not SendConfiguredKey(key) Then Return False
                Next
                If keys.Count > 0 Then _textOutput.AppendText(Environment.NewLine & "Queued " & String.Join(", ", keys))
            Else
                InterruptText()
            End If
        End If
        If now >= _nextTextAt Then
            Dim capture = _textSession, settings = _settings.TextWatch
            _nextTextAt = now + 450
            _textStarted = now
            _discardText = False
            _textTask = Task.Run(Function() capture.ReadText(settings))
        End If
        Return True
    End Function
End Class
