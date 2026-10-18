Imports System.Threading
Imports System.Threading.Tasks

Friend Module TextKeywordAlertTests
    Private checks As Integer
    Private ReadOnly Epoch As New DateTime(2026, 10, 17, 12, 0, 0, DateTimeKind.Utc)

    Public Async Function RunAsync() As Task
        checks = 0
        TestSettingsAndTopics()
        TestLocalMatching()
        Await TestDeliveryAndRearmingAsync()
        Await TestCooldownAndMissingCapturesAsync()
        Await TestConfigurationIsolationAsync()
        Await TestFailedDeliveryAsync()
        Await TestCancellationAsync()
        Await TestConcurrentDeliveryAsync()
        Console.WriteLine($"PASS: {checks} offline keyword-alert assertions: settings, exact ntfy destination/message, wrapped OCR phrases, whole words, duplicate suppression, successful clear samples, retry bounds, cancellation and concurrent calls.")
    End Function

    Private Sub Check(condition As Boolean, reason As String)
        checks += 1
        If Not condition Then Throw New InvalidOperationException("Text keyword alert test: " & reason)
    End Sub

    Private Function Settings() As TextKeywordAlertSettings
        Return New TextKeywordAlertSettings With {.Enabled = True, .Keywords = "Shrine of Shiva" & vbCrLf & "Ebb",
            .Topic = "my-private-alerts_123", .Message = "EBB is ready!" & vbCrLf & "Check the game."}
    End Function

    Private Sub TestSettingsAndTopics()
        Dim defaults As New TextKeywordAlertSettings()
        Check(defaults.Enabled, "factory settings must enable keyword alerts")
        Check(defaults.Keywords = "rival gods in Kruma", "factory trigger phrase must match the requested announcement")
        Check(defaults.Topic = "Shivablessing24", "factory ntfy channel must preserve its exact spelling and case")
        Check(defaults.Message = "shiva's blessing activated", "factory notification message must match the requested text")
        Check(defaults.GetValidationError() = "", "enabled factory settings must be ready to use")
        Check(TextKeywordAlertMonitor.IsMatch("followers of rival gods in Kruma while the shrine's blessing is active.", defaults.Keywords), "factory trigger must match the game announcement")

        Dim empty As New TextKeywordAlertSettings With {.Enabled = False, .Keywords = "", .Topic = "", .Message = ""}
        Check(empty.GetValidationError() = "", "explicitly disabled empty settings should remain valid")
        empty.Enabled = True
        Check(empty.GetValidationError().Length > 0, "missing triggers were accepted")
        empty.Keywords = " ; ! ? " & vbCrLf & "..."
        Check(empty.GetValidationError().Length > 0, "punctuation-only triggers were accepted")
        empty.Keywords = "Ebb"
        Check(empty.GetValidationError().Length > 0, "missing explicit topic was accepted")
        empty.Topic = "my-alerts"
        Check(empty.GetValidationError().Length > 0, "missing message was accepted")
        empty.Message = "  " & vbCrLf
        Check(empty.GetValidationError().Length > 0, "whitespace-only message was accepted")
        empty.Message = "My own message"
        Check(empty.GetValidationError() = "", "complete enabled settings were rejected")
        Check(TextKeywordAlertSettings.NormalizeTopic(" my-Topic_42 ") = "my-Topic_42", "bare topic was altered")
        Check(TextKeywordAlertSettings.NormalizeTopic("https://ntfy.sh/my-Topic_42") = "my-Topic_42", "ntfy topic URL was not normalized")
        Check(TextKeywordAlertSettings.NormalizeTopic("HTTPS://NTFY.SH/myTopic") = "myTopic", "URL host/scheme case handling changed topic case")
        Check(TextKeywordAlertSettings.NormalizeTopic(New String("a"c, 64)).Length = 64, "64-character topic was rejected")
        For Each invalid In {Nothing, "", "my channel", "http://ntfy.sh/topic", "https://other.example/topic", "https://ntfy.sh.evil.example/topic",
            "https://ntfy.sh/topic/", "https://ntfy.sh/topic/json", "https://ntfy.sh/topic?poll=1", "https://ntfy.sh/topic#fragment",
            "https://user@ntfy.sh/topic", "https://ntfy.sh:8443/topic", "https://ntfy.sh/a/../topic", "https://ntfy.sh/%74opic",
            "https://ntfy.sh/", "ntfy.sh/topic", "topic/extra", "topic\extra", "café", New String("a"c, 65)}
            Check(TextKeywordAlertSettings.NormalizeTopic(invalid) = "", "invalid topic was accepted: " & invalid)
        Next
    End Sub

    Private Sub TestLocalMatching()
        Dim keywords = Settings().Keywords
        For Each sampleText As String In {"shnayderxd has blessed the Shrine of Shiva with 30438 Master Points.",
            "SHRINE OF SHIVA", "Shrine" & vbCrLf & "of" & vbTab & "Shiva", "Shrine-of:Shiva", "Ebb!", "(ebb)", "ｅｂｂ"}
            Check(TextKeywordAlertMonitor.IsMatch(sampleText, keywords), "whole word/wrapped phrase was missed: " & sampleText)
        Next
        For Each sampleText As String In {Nothing, "", "ebbflow", "webbed", "ebb2", "2ebb", "Shrines of Shiva", "Shrine over Shiva", "Shrine of Shivalingam"}
            Check(Not TextKeywordAlertMonitor.IsMatch(sampleText, keywords), "substring or unrelated text matched: " & sampleText)
        Next
        Check(TextKeywordAlertMonitor.IsMatch("foo BAR baz", "unseen;bar;other"), "semicolon-separated ANY trigger was missed")
        Check(TextKeywordAlertMonitor.IsMatch("holy shrine's blessing", "SHRINE'S BLESSING"), "punctuation separator handling changed between triggers and OCR")
        Check(TextKeywordAlertMonitor.IsMatch("Shiva's blessing", "Shiva"), "a punctuation-delimited word was missed")
        Check(TextKeywordAlertMonitor.FindMatch("hello", ";;;") = "", "empty normalized triggers matched everything")
        Check(TextKeywordAlertMonitor.GetKeywords("ebb;EBB;Shrine-of Shiva").Length = 2, "equivalent normalized triggers were not deduplicated")
    End Sub

    Private Async Function Process(monitor As TextKeywordAlertMonitor, sender As RecordingSender, second As Double, text As String,
        Optional configured As TextKeywordAlertSettings = Nothing, Optional window As String = "window-1") As Task(Of Integer)
        Return Await monitor.ProcessAsync(window, text, If(configured, Settings()), Epoch.AddSeconds(second), AddressOf sender.SendAsync, CancellationToken.None)
    End Function

    Private Async Function TestDeliveryAndRearmingAsync() As Task
        Dim monitor As New TextKeywordAlertMonitor(), sender As New RecordingSender(), configured = Settings()
        configured.Topic = "https://ntfy.sh/my-private-alerts_123"
        Check(Await Process(monitor, sender, 0, "Shrine of Shiva", configured) = 1, "first matching sample did not deliver")
        Check(sender.Topics.Single() = "my-private-alerts_123" AndAlso sender.Messages.Single() = configured.Message, "sender did not receive exactly the explicit channel and unchanged user message")
        Check(Await Process(monitor, sender, 10, "Ebb", configured) = 0, "switching between ANY triggers sent a second notification")
        Check(Await Process(monitor, sender, 600, "Ebb", configured) = 0, "an elapsed time gap was mistaken for clear OCR")
        Await Process(monitor, sender, 610, "unrelated", configured)
        Check(Await Process(monitor, sender, 650, "Ebb", configured) = 0, "one clear sample rearmed the monitor")
        Await Process(monitor, sender, 660, "unrelated", configured)
        Await Process(monitor, sender, 664.9, "", configured)
        Check(Await Process(monitor, sender, 680, "Ebb", configured) = 0, "two clear samples under five seconds rearmed the monitor")
        Await Process(monitor, sender, 690, "", configured)
        Await Process(monitor, sender, 695, "unrelated", configured)
        Check(Await Process(monitor, sender, 696, "Shrine of Shiva", configured) = 1, "two clear samples spanning five seconds did not allow the next event")
        Check(Await Process(monitor, sender, 760, "Ebb", configured) = 0 AndAlso sender.Topics.Count = 2, "continuous second popup was resent")
    End Function

    Private Async Function TestCooldownAndMissingCapturesAsync() As Task
        Dim monitor As New TextKeywordAlertMonitor(), sender As New RecordingSender()
        Await Process(monitor, sender, 0, "Ebb")
        Await Process(monitor, sender, 1, "")
        Await Process(monitor, sender, 6, "")
        Check(Await Process(monitor, sender, 10, "Ebb") = 0, "repeat interval under thirty seconds was accepted")
        Check(Await Process(monitor, sender, 40, "Ebb") = 0, "matching text during cooldown did not reset clear evidence")
        Await Process(monitor, sender, 41, "")
        Await Process(monitor, sender, 46, "")
        Check(Await Process(monitor, sender, 47, "Ebb") = 1, "later confirmed absence failed to rearm")

        monitor = New TextKeywordAlertMonitor()
        Await Process(monitor, sender, 0, "Ebb")
        Await Process(monitor, sender, 1, "")
        Await Process(monitor, sender, 6, "")
        Check(Await Process(monitor, sender, 30, "Ebb") = 1, "confirmed early absence could not allow a new popup after the repeat interval")

        monitor = New TextKeywordAlertMonitor()
        Await Process(monitor, sender, 0, "Ebb")
        Await Process(monitor, sender, 30, "")
        Await Process(monitor, sender, 40, Nothing)
        Check(Await Process(monitor, sender, 1000, "Ebb") = 0, "missing OCR/capture was counted as a second clear observation")
        Await Process(monitor, sender, 1010, "")
        Await Process(monitor, sender, 1015, "")
        Check(Await Process(monitor, sender, 1016, "Ebb") = 1, "valid empty OCR samples were not counted as clear observations")
    End Function

    Private Async Function TestConfigurationIsolationAsync() As Task
        Dim monitor As New TextKeywordAlertMonitor(), sender As New RecordingSender(), configured = Settings()
        Await Process(monitor, sender, 0, "Ebb", configured)
        Check(Await Process(monitor, sender, 1, "Ebb", configured, "window-2") = 1, "separate game windows shared suppression state")
        configured.Topic = "another-topic"
        Check(Await Process(monitor, sender, 2, "Ebb", configured) = 1, "changing the explicit topic did not take effect")
        configured.Message = "A new user message"
        Check(Await Process(monitor, sender, 3, "Ebb", configured) = 1 AndAlso sender.Messages.Last() = "A new user message", "changing the message retained the old configuration")
        configured.Keywords = "Ebb"
        Check(Await Process(monitor, sender, 4, "Ebb", configured) = 1, "changing the trigger set retained old configuration state")
        Check(Await Process(monitor, sender, 5, "Ebb", Settings()) = 0, "returning to an existing configuration lost its suppression state")
        configured = Settings()
        configured.Enabled = False
        Dim attempts = sender.Topics.Count
        Check(Await Process(monitor, sender, 6, "Ebb", configured) = 0 AndAlso sender.Topics.Count = attempts, "disabled settings sent a notification")
        configured.Enabled = True
        configured.Topic = "https://another-host.example/topic"
        Check(Await Process(monitor, sender, 7, "Ebb", configured) = 0 AndAlso sender.Topics.Count = attempts, "invalid settings silently fell back to another channel")
        Check(Await monitor.ProcessAsync("window-1", "Ebb", Nothing, Epoch, AddressOf sender.SendAsync, CancellationToken.None) = 0, "missing settings were not safely ignored")
    End Function

    Private Async Function TestFailedDeliveryAsync() As Task
        Dim monitor As New TextKeywordAlertMonitor(), sender As New RecordingSender With {.Delivered = False}
        Check(Await Process(monitor, sender, 0, "Ebb") = 0 AndAlso sender.Topics.Count = 1, "failed send was marked delivered")
        Await Process(monitor, sender, 59.9, "Ebb")
        Check(sender.Topics.Count = 1, "failed delivery retried within sixty seconds")
        Check(Await Process(monitor, sender, 60, "Ebb") = 0 AndAlso sender.Topics.Count = 2, "failed delivery did not retry at sixty seconds")
        sender.Delivered = True
        Await Process(monitor, sender, 119.9, "Ebb")
        Check(sender.Topics.Count = 2, "second failure retried within sixty seconds")
        Check(Await Process(monitor, sender, 120, "Ebb") = 1, "successful retry did not mark the notification delivered")
        Check(Await Process(monitor, sender, 180, "Ebb") = 0 AndAlso sender.Topics.Count = 3, "successful retry did not suppress later continuous matches")
        monitor = New TextKeywordAlertMonitor()
        sender = New RecordingSender With {.ThrowFailure = True}
        Check(Await Process(monitor, sender, 0, "Ebb") = 0, "sender exception escaped the monitor")
        Await Process(monitor, sender, 30, "Ebb")
        Check(sender.Topics.Count = 1, "sender exception bypassed failed-delivery retry bounds")
        sender.ThrowFailure = False
        Check(Await Process(monitor, sender, 60, "Ebb") = 1, "monitor could not recover after a sender exception")
    End Function

    Private Async Function TestCancellationAsync() As Task
        Dim monitor As New TextKeywordAlertMonitor(), sender As New RecordingSender()
        Using cancelled As New CancellationTokenSource()
            cancelled.Cancel()
            Dim didCancel As Boolean
            Try
                Await monitor.ProcessAsync("window-1", "Ebb", Settings(), Epoch, AddressOf sender.SendAsync, cancelled.Token)
            Catch ex As OperationCanceledException
                didCancel = True
            End Try
            Check(didCancel AndAlso sender.Topics.Count = 0, "pre-cancelled processing attempted delivery")
        End Using
        Using cancellation As New CancellationTokenSource()
            Dim cancelDuringSend As Func(Of String, String, CancellationToken, Task(Of Boolean)) =
                Function(topic, message, token)
                    cancellation.Cancel()
                    Return Task.FromResult(True)
                End Function
            Dim didCancel As Boolean
            Try
                Await monitor.ProcessAsync("window-1", "Ebb", Settings(), Epoch, cancelDuringSend, cancellation.Token)
            Catch ex As OperationCanceledException
                didCancel = True
            End Try
            Check(didCancel, "cancellation during a successful sender result was ignored")
        End Using
        Check(Await Process(monitor, sender, 1, "Ebb") = 1, "cancellation consumed delivery or retry state")
    End Function

    Private Async Function TestConcurrentDeliveryAsync() As Task
        Dim monitor As New TextKeywordAlertMonitor()
        Dim sending As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Dim release As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Dim attempts As Integer
        Dim sender As Func(Of String, String, CancellationToken, Task(Of Boolean)) =
            Async Function(topic, message, token)
                Interlocked.Increment(attempts)
                sending.TrySetResult(True)
                Return Await release.Task
            End Function
        Dim first = monitor.ProcessAsync("window-1", "Ebb", Settings(), Epoch, sender, CancellationToken.None)
        Await sending.Task
        Dim second = monitor.ProcessAsync("window-1", "Ebb", Settings(), Epoch.AddSeconds(1), sender, CancellationToken.None)
        Check(attempts = 1 AndAlso Not second.IsCompleted, "overlapping OCR calls attempted duplicate deliveries")
        release.TrySetResult(True)
        Dim results = Await Task.WhenAll(first, second)
        Check(attempts = 1 AndAlso results.Sum() = 1, "concurrent calls did not share successful-delivery state")
    End Function

    Private NotInheritable Class RecordingSender
        Public ReadOnly Topics As New List(Of String)
        Public ReadOnly Messages As New List(Of String)
        Public Delivered As Boolean = True
        Public ThrowFailure As Boolean

        Public Function SendAsync(topic As String, message As String, cancellation As CancellationToken) As Task(Of Boolean)
            cancellation.ThrowIfCancellationRequested()
            Topics.Add(topic)
            Messages.Add(message)
            If ThrowFailure Then Throw New InvalidOperationException("owned offline sender failure")
            Return Task.FromResult(Delivered)
        End Function
    End Class
End Module
