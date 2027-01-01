Partial Public Class SimpleKeyPresserForm
    Private ReadOnly _autoText As New CheckBox With {.AutoSize = True, .Text = "Auto text", .Anchor = AnchorStyles.Left}
    Private ReadOnly _messages As New TextBox With {.AccessibleName = "Comma-separated chat messages",
        .PlaceholderText = "Hello, How are you, I'm fine", .Anchor = AnchorStyles.Left Or AnchorStyles.Right}
    Private ReadOnly _chatSeconds As New RepeatIntervalEditor With {.AccessibleName = "Seconds between chat messages",
        .Minimum = 1, .Maximum = AutoTextSettings.MaxSeconds, .Value = AutoTextSettings.DefaultSeconds,
        .Width = 80, .Anchor = AnchorStyles.Left}
    Private ReadOnly _chatOnce As New ModernButton With {.Text = "Send once", .AutoSize = True}
    Private ReadOnly _chatStatus As New Label With {.AutoSize = True, .Tag = "muted", .TextAlign = ContentAlignment.MiddleLeft}
    Private _chatCycle As New AutoTextCycle(New AutoTextSettings(), 0)
    Private _autoTextBusy As Boolean
    Private _chatGeneration As Integer
    Private _chatOnceUntil, _nextChatStatus As Long
    Private _chatNote As String = ""

    Private Function BuildAutoTextControls() As Control
        Dim panel As New TableLayoutPanel With {.ColumnCount = 6, .RowCount = 2, .Dock = DockStyle.Top,
            .AutoSize = True, .Padding = New Padding(8, 5, 8, 2), .BackColor = UiTheme.Raised}
        For column = 0 To 5
            panel.ColumnStyles.Add(New ColumnStyle(If(column = 1, SizeType.Percent, SizeType.AutoSize), 100))
        Next
        panel.Controls.Add(_autoText, 0, 0)
        panel.Controls.Add(_messages, 1, 0)
        panel.Controls.Add(New Label With {.Text = "Every", .AutoSize = True, .Anchor = AnchorStyles.Left}, 2, 0)
        panel.Controls.Add(_chatSeconds, 3, 0)
        panel.Controls.Add(New Label With {.Text = "seconds", .AutoSize = True, .Anchor = AnchorStyles.Left}, 4, 0)
        panel.Controls.Add(_chatOnce, 5, 0)
        panel.Controls.Add(_chatStatus, 0, 1)
        panel.SetColumnSpan(_chatStatus, 6)
        _optionTips.SetToolTip(_autoText, "Cycle through this character's messages in local chat. Uncheck to edit the list.")
        _optionTips.SetToolTip(_messages, "Separate messages with commas. The cycle repeats in order.")
        _optionTips.SetToolTip(_chatOnce, "Send the next message to local chat once, with the timer off.")
        AddHandler _autoText.CheckedChanged, AddressOf EditAutoText
        AddHandler _messages.TextChanged, AddressOf EditAutoText
        AddHandler _chatSeconds.ValueChanged, AddressOf EditAutoText
        AddHandler _chatOnce.Click, Sub()
            If _autoTextBusy OrElse _autoText.Checked OrElse Not _running OrElse _chatCycle.Count = 0 Then Return
            _chatOnceUntil = If(_chatOnceUntil = 0, _clock.ElapsedMilliseconds + 10000, 0L)
            _chatNote = ""
            UpdateAutoTextControls()
        End Sub
        Return panel
    End Function

    Private Function ReadAutoText() As AutoTextSettings
        Return New AutoTextSettings With {.Enabled = _autoText.Checked, .Messages = _messages.Text, .IntervalSeconds = CInt(_chatSeconds.Value)}
    End Function

    Private Sub LoadAutoText(config As AutoTextSettings)
        _messages.Text = config.Messages
        _chatSeconds.Value = config.IntervalSeconds
        _autoText.Checked = config.Enabled
        ResetAutoText()
    End Sub

    Private Sub EditAutoText(sender As Object, e As EventArgs)
        If _loadingUi OrElse IsDisposed OrElse Disposing Then Return
        _settings.AutoText = ReadAutoText()
        ResetAutoText()
        QueueSettingsSave()
    End Sub

    Private Sub CancelAutoText()
        _chatGeneration += 1
        _chatOnceUntil = 0
        _chatNote = ""
    End Sub

    Private Sub ResetAutoText()
        If _boundLauncher Is Nothing Then Return
        CancelAutoText()
        _chatCycle = New AutoTextCycle(_settings.AutoText, _clock.ElapsedMilliseconds)
        UpdateAutoTextControls()
    End Sub

    Private Sub UpdateAutoTextControls()
        If _boundLauncher Is Nothing OrElse IsDisposed OrElse Disposing Then Return
        Dim available = Not _pickingPixel AndAlso Not _autoTextBusy AndAlso _chatOnceUntil = 0
        _messages.ReadOnly = Not available OrElse _autoText.Checked
        _chatSeconds.Enabled = available
        _autoText.Enabled = available AndAlso _chatCycle.Count > 0
        _chatOnce.Enabled = _running AndAlso Not GroupPaused AndAlso Not _pickingPixel AndAlso Not _autoTextBusy AndAlso
            Not _autoText.Checked AndAlso _chatCycle.Count > 0
        _chatOnce.Text = If(_chatOnceUntil > 0, "Cancel", "Send once")
        ShowChatStatus(_clock.ElapsedMilliseconds)
    End Sub

    Private Sub ShowChatStatus(now As Long)
        _nextChatStatus = now + 250
        Dim cycle = _chatCycle
        If cycle.Count = 0 Then
            _chatStatus.Text = "Local chat · Separate messages with commas. The list repeats in order."
            Return
        End If
        Dim status As String
        If _autoTextBusy Then
            status = "Checking local chat…"
        ElseIf _chatOnceUntil > 0 Then
            status = "Waiting for a free moment…"
        ElseIf Not _running Then
            status = "Start this character to send"
        ElseIf GroupPaused OrElse _pauseRepeats Then
            status = "Paused"
        ElseIf Not cycle.Enabled Then
            status = "Timer off"
        ElseIf now >= cycle.DueAt Then
            status = "Waiting for this character"
        Else
            status = $"Sending in {Math.Ceiling((cycle.DueAt - now) / 1000)} s"
        End If
        _chatStatus.Text = $"Local chat · Message {cycle.Index + 1} of {cycle.Count} · {status}" & If(_chatNote = "", "", " · " & _chatNote)
    End Sub

    Private Function ChatReady(owner As String) As Boolean
        Return _boundLauncher IsNot Nothing AndAlso _wasReady AndAlso CanSendPotionInput(owner) AndAlso
            _characterName = owner AndAlso Not _mobOwnerMismatch AndAlso Not _map.BlocksCombat AndAlso
            Environment.TickCount64 - _hudReadAt <= DashboardBarActivity.IdleHudHoldMs AndAlso
            Not _mobLootKey.Holding AndAlso Not _bagInputBusy AndAlso Not _potionDragActive AndAlso
            _potionCheck Is Nothing AndAlso Not _capturingTooltip AndAlso
            Not NativeMethods.IsIconic(_boundLauncher.Handle)
    End Function

    Private Function PollAutoText(now As Long) As Boolean
        If _boundLauncher Is Nothing OrElse (Not _chatCycle.Enabled AndAlso _chatOnceUntil = 0) Then Return False
        If _chatOnceUntil <> 0 AndAlso now > _chatOnceUntil Then
            _chatOnceUntil = 0
            _chatNote = "Busy. No message sent."
            UpdateAutoTextControls()
            Return False
        End If
        If now >= _nextChatStatus Then ShowChatStatus(now)
        If (_chatOnceUntil = 0 AndAlso Not _chatCycle.Due(now)) OrElse Not ChatReady(_confirmedWindowName) Then Return False
        SendAutoText(_chatCycle, _confirmedWindowName, _chatGeneration)
        Return _autoTextBusy
    End Function

    Private Async Sub SendAutoText(cycle As AutoTextCycle, owner As String, generation As Integer)
        Dim started = _clock.ElapsedMilliseconds
        _autoTextBusy = True
        _chatOnceUntil = 0
        _chatNote = ""
        UpdateAutoTextControls()
        Dim result = AutoTextResult.CheckChat
        Try
            result = Await GameChat.SubmitAsync(_boundLauncher, owner, cycle.Current,
                Function() generation = _chatGeneration AndAlso ChatReady(owner))
        Catch ex As Exception
            Diagnostics.Debug.WriteLine(ex.Message)
        Finally
            _autoTextBusy = False
            If Not IsDisposed AndAlso Not Disposing Then
                ' A group pause cancels future input, but an Enter already sent
                ' still needs its disposition. A new session owns a new cycle.
                If _running AndAlso cycle Is _chatCycle AndAlso (generation = _chatGeneration OrElse result <> AutoTextResult.Deferred) Then
                    ' Count the time spent checking this send toward the requested interval.
                    cycle.Complete(started, result = AutoTextResult.Submitted)
                    If cycle.Due(_clock.ElapsedMilliseconds) Then cycle.Complete(_clock.ElapsedMilliseconds, False)
                    Select Case result
                        Case AutoTextResult.Submitted
                            _chatNote = $"Last submitted {Date.Now:T}"
                        Case AutoTextResult.Deferred
                            _chatNote = "Skipped. Check local chat and clear any draft."
                        Case AutoTextResult.CheckChat
                            ' Never let combat type into a possibly open chat or retry Enter.
                            _autoText.Checked = False
                            StopPressing("Check the game chat before restarting this character.")
                            _chatNote = "Check chat before restarting."
                    End Select
                End If
                UpdateAutoTextControls()
            End If
        End Try
    End Sub
End Class
