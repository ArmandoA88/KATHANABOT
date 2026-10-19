Imports System.Threading
Imports System.Threading.Tasks

Partial Public Class Form1
    Private _keywordAlertsEnabled As CheckBox
    Private _keywordAlertTriggers As TextBox
    Private _keywordAlertTopic As TextBox
    Private _keywordAlertMessage As TextBox
    Private _keywordAlertStatus As Label
    Private _keywordAlertTest As Button
    Private _keywordAlertTimer As System.Windows.Forms.Timer
    Private ReadOnly _keywordAlertMonitor As New TextKeywordAlertMonitor()
    Private _keywordAlertCancellation As New CancellationTokenSource()
    Private _keywordAlertSettingsLoading As Boolean
    Private _keywordAlertStarted As Boolean
    Private _keywordAlertBusy As Boolean
    Private _keywordAlertLastDelivery As String = ""
    Private _keywordAlertLastErrorUtc As DateTime = DateTime.MinValue

    Private Function BuildKeywordAlertControls() As Control
        Dim defaults As New TextKeywordAlertSettings()
        Dim card As New TableLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .ColumnCount = 1,
            .BackColor = ThemeCard, .Padding = New Padding(16), .Margin = New Padding(0, 0, 0, 18)}
        card.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        card.Controls.Add(New Label With {.Text = "VISION KEYWORD PHONE ALERTS", .AutoSize = True,
            .Font = New Font("Segoe UI", 12, FontStyle.Bold), .ForeColor = ThemeTextPrimary})
        card.Controls.Add(New Label With {.Text = "Watches the selected Full game window's Unreachable Text Rect from Vision, even with combat stopped. Set that rectangle over the game announcements you want to watch.",
            .AutoSize = True, .MaximumSize = New Size(900, 0), .Margin = New Padding(0, 8, 0, 8)})
        _keywordAlertsEnabled = New CheckBox With {.Name = "ExtrasKeywordAlertsEnabled", .Text = "Enable keyword phone alerts", .Checked = defaults.Enabled, .AutoSize = True}
        card.Controls.Add(_keywordAlertsEnabled)
        card.Controls.Add(New Label With {.Text = "Trigger words or phrases (one per line; ANY match sends an alert)", .AutoSize = True, .Margin = New Padding(0, 10, 0, 4)})
        _keywordAlertTriggers = New TextBox With {.Name = "ExtrasKeywordTriggers", .Dock = DockStyle.Top, .Multiline = True,
            .Height = 70, .ScrollBars = ScrollBars.Vertical, .AcceptsReturn = True, .Text = defaults.Keywords,
            .PlaceholderText = "blessed the Shrine of Shiva" & Environment.NewLine & "shrine's blessing"}
        card.Controls.Add(_keywordAlertTriggers)
        card.Controls.Add(New Label With {.Text = "ntfy channel (subscribe to this same channel in the ntfy app)", .AutoSize = True, .Margin = New Padding(0, 10, 0, 4)})
        _keywordAlertTopic = New TextBox With {.Name = "ExtrasKeywordTopic", .Dock = DockStyle.Top, .Text = defaults.Topic, .PlaceholderText = "your-channel or https://ntfy.sh/your-channel"}
        card.Controls.Add(_keywordAlertTopic)
        card.Controls.Add(New Label With {.Text = "Notification message", .AutoSize = True, .Margin = New Padding(0, 10, 0, 4)})
        _keywordAlertMessage = New TextBox With {.Name = "ExtrasKeywordMessage", .Dock = DockStyle.Top, .Multiline = True,
            .Height = 54, .ScrollBars = ScrollBars.Vertical, .AcceptsReturn = True, .Text = defaults.Message, .PlaceholderText = "Shiva blessing is available!"}
        card.Controls.Add(_keywordAlertMessage)
        card.Controls.Add(New Label With {.Text = "Matching ignores case and punctuation. Phrases can wrap across lines. One alert while matching text stays visible; a new event can alert after 5 seconds clear and a 30-second minimum gap. Settings save automatically.",
            .AutoSize = True, .MaximumSize = New Size(900, 0), .ForeColor = ThemeTextSecondary, .Margin = New Padding(0, 8, 0, 4)})
        _keywordAlertTest = CreateExtrasButton("Test notification")
        _keywordAlertTest.Name = "ExtrasKeywordTest"
        card.Controls.Add(_keywordAlertTest)
        _keywordAlertStatus = New Label With {.Name = "ExtrasKeywordStatus", .Text = "On - waiting for a game window.",
            .AutoSize = True, .MaximumSize = New Size(900, 0), .ForeColor = ThemeAccent, .Margin = New Padding(0, 6, 0, 0)}
        card.Controls.Add(_keywordAlertStatus)
        AddHandler _keywordAlertsEnabled.CheckedChanged, AddressOf KeywordAlertSettingsChanged
        For Each textControl As TextBox In {_keywordAlertTriggers, _keywordAlertTopic, _keywordAlertMessage}
            AddHandler textControl.TextChanged, AddressOf KeywordAlertSettingsChanged
        Next
        AddHandler _keywordAlertTest.Click, Async Sub() Await TestKeywordAlertAsync()
        Return card
    End Function

    Private Function BuildKeywordAlertSettings() As TextKeywordAlertSettings
        Return New TextKeywordAlertSettings With {
            .Enabled = _keywordAlertsEnabled IsNot Nothing AndAlso _keywordAlertsEnabled.Checked,
            .Keywords = If(_keywordAlertTriggers?.Text, ""),
            .Topic = If(_keywordAlertTopic?.Text, ""),
            .Message = If(_keywordAlertMessage?.Text, "")}
    End Function

    Private Sub LoadKeywordAlertSettings(settings As TextKeywordAlertSettings)
        _keywordAlertSettingsLoading = True
        Try
            Dim value = If(settings, New TextKeywordAlertSettings())
            ' Upgrade only the previous enabled factory preset; retain custom channels/messages and off choices.
            If value.Enabled AndAlso String.Equals(value.Keywords?.Trim(), "rival gods in Kruma", StringComparison.OrdinalIgnoreCase) AndAlso
                value.Topic = "Shivablessing24" AndAlso value.Message = "shiva's blessing activated" Then
                value = New TextKeywordAlertSettings With {.Topic = value.Topic, .Message = value.Message}
            End If
            _keywordAlertsEnabled.Checked = value.Enabled
            _keywordAlertTriggers.Text = If(value.Keywords, "")
            _keywordAlertTopic.Text = If(value.Topic, "")
            _keywordAlertMessage.Text = If(value.Message, "")
        Finally
            _keywordAlertSettingsLoading = False
        End Try
        ResetKeywordAlertCancellation()
        UpdateKeywordAlertMonitoring()
    End Sub

    Private Sub KeywordAlertSettingsChanged(sender As Object, e As EventArgs)
        If _keywordAlertSettingsLoading OrElse _applyingSettings Then Return
        ResetKeywordAlertCancellation()
        _keywordAlertLastDelivery = ""
        UpdateKeywordAlertMonitoring()
        SavePersistedListState(False)
    End Sub

    Private Sub ResetKeywordAlertCancellation()
        _keywordAlertCancellation?.Cancel()
        _keywordAlertCancellation?.Dispose()
        _keywordAlertCancellation = New CancellationTokenSource()
    End Sub

    Private Sub StartKeywordAlertMonitoring()
        _keywordAlertStarted = True
        _keywordAlertTimer = New System.Windows.Forms.Timer With {.Interval = 750}
        AddHandler _keywordAlertTimer.Tick, Async Sub() Await RunKeywordAlertScanAsync()
        UpdateKeywordAlertMonitoring()
    End Sub

    Private Sub UpdateKeywordAlertMonitoring()
        Dim settings = BuildKeywordAlertSettings()
        Dim validation = settings.GetValidationError()
        If _keywordAlertStarted AndAlso settings.Enabled AndAlso validation.Length = 0 Then
            _keywordAlertTimer?.Start()
        Else
            _keywordAlertTimer?.Stop()
        End If
        If _keywordAlertStatus IsNot Nothing Then
            _keywordAlertStatus.Text = If(Not settings.Enabled, "Keyword alerts are off.",
                If(validation.Length > 0, validation, "On - watching the selected Full game's Unreachable Text Rect."))
        End If
    End Sub

    Private Async Function RunKeywordAlertScanAsync() As Task
        If Not _keywordAlertStarted OrElse _keywordAlertBusy OrElse _applyingSettings Then Return
        Dim settings = BuildKeywordAlertSettings()
        If Not settings.Enabled OrElse settings.GetValidationError().Length > 0 Then Return
        Dim selected = GetSelectedProcessWindowForEdition(BotEdition.Full)
        If selected Is Nothing OrElse Not IsUsableQuizWindow(selected.MainWindowHandle) Then
            _keywordAlertStatus.Text = "On - waiting for a visible, non-minimized Full game window."
            Return
        End If
        Dim hwnd = selected.MainWindowHandle
        Dim processId = selected.ProcessId
        Dim configuredRegion = BuildRect("unreachable_text_rect")
        Dim region As New RectRegion(configuredRegion.X, configuredRegion.Y, configuredRegion.W, configuredRegion.H)
        Dim cancellation = _keywordAlertCancellation.Token
        _keywordAlertBusy = True
        Try
            Dim text = Await Task.Run(Function() As String
                                          cancellation.ThrowIfCancellationRequested()
                                          Using frame = BotEngine.CaptureClient(hwnd)
                                              Return TextKeywordAlertVision.ReadText(frame, region)
                                          End Using
                                      End Function, cancellation)
            cancellation.ThrowIfCancellationRequested()
            If IsDisposed OrElse Not _keywordAlertStarted Then Return
            Dim current = GetSelectedProcessWindowForEdition(BotEdition.Full)
            If current Is Nothing OrElse current.ProcessId <> processId OrElse current.MainWindowHandle <> hwnd Then Return
            Dim currentRegion = BuildRect("unreachable_text_rect")
            If currentRegion.X <> region.X OrElse currentRegion.Y <> region.Y OrElse currentRegion.W <> region.W OrElse currentRegion.H <> region.H Then Return
            If text Is Nothing Then
                _keywordAlertStatus.Text = "On - waiting for a readable image and valid Unreachable Text Rect."
                Return
            End If
            Dim key = processId.ToString() & ":" & hwnd.ToInt64().ToString() & $":{region.X},{region.Y},{region.W},{region.H}"
            Dim sent = Await _keywordAlertMonitor.ProcessAsync(key, text, settings, DateTime.UtcNow, AddressOf SendKeywordAlertAsync, cancellation)
            cancellation.ThrowIfCancellationRequested()
            _keywordAlertStatus.Text = If(sent > 0, "Alert sent at " & _keywordAlertLastDelivery & ". Watching for the next event.",
                If(TextKeywordAlertMonitor.FindMatch(text, settings.Keywords).Length > 0,
                    "Matching text visible. Repeats are suppressed; failed delivery retries once per minute.",
                    "On - watching the Unreachable Text Rect." & If(_keywordAlertLastDelivery.Length > 0, " Last alert: " & _keywordAlertLastDelivery, "")))
        Catch ex As OperationCanceledException
        Catch ex As Exception
            If Not IsDisposed AndAlso _keywordAlertStarted Then
                _keywordAlertStatus.Text = "Keyword scan will retry: " & ex.Message
                If DateTime.UtcNow - _keywordAlertLastErrorUtc >= TimeSpan.FromMinutes(1) Then
                    _keywordAlertLastErrorUtc = DateTime.UtcNow
                    AppendLog("Extras keyword alert: " & ex.Message)
                End If
            End If
        Finally
            _keywordAlertBusy = False
        End Try
    End Function

    Private Async Function SendKeywordAlertAsync(topic As String, message As String, cancellation As CancellationToken) As Task(Of Boolean)
        Dim sent = Await SendPhoneNotificationToTopicAsync("KathanaBot keyword alert", message, topic,
            priority:="high", tags:="bell,gamepad", forceNtfy:=True, cancellationToken:=cancellation)
        cancellation.ThrowIfCancellationRequested()
        If sent Then
            _keywordAlertLastDelivery = DateTime.Now.ToString("HH:mm:ss")
            AppendLog("Extras keyword notification sent to the configured ntfy channel.")
        End If
        Return sent
    End Function

    Private Async Function TestKeywordAlertAsync() As Task
        If Not _quizUnlocked Then
            _keywordAlertStatus.Text = "Enter 126974 on Home to unlock Extras."
            Return
        End If
        If _keywordAlertBusy Then Return
        Dim settings = BuildKeywordAlertSettings()
        settings.Enabled = True
        Dim validation = settings.GetValidationError()
        If validation.Length > 0 Then
            _keywordAlertStatus.Text = validation
            Return
        End If
        Dim cancellation = _keywordAlertCancellation.Token
        _keywordAlertBusy = True
        _keywordAlertTest.Enabled = False
        _keywordAlertStatus.Text = "Sending test notification..."
        Try
            Dim sent = Await SendKeywordAlertAsync(TextKeywordAlertSettings.NormalizeTopic(settings.Topic), settings.Message, cancellation)
            cancellation.ThrowIfCancellationRequested()
            If Not IsDisposed Then _keywordAlertStatus.Text = If(sent, "Test sent. Check this channel in your ntfy app.", "Test failed. Check the channel and connection; see the log for details.")
        Catch ex As OperationCanceledException
        Catch ex As Exception
            If Not IsDisposed Then _keywordAlertStatus.Text = "Test failed: " & ex.Message
        Finally
            _keywordAlertBusy = False
            If Not IsDisposed Then _keywordAlertTest.Enabled = True
        End Try
    End Function

    Private Sub ShutdownKeywordAlertMonitoring()
        _keywordAlertStarted = False
        _keywordAlertTimer?.Stop()
        _keywordAlertTimer?.Dispose()
        _keywordAlertCancellation?.Cancel()
        _keywordAlertCancellation?.Dispose()
    End Sub
End Class
