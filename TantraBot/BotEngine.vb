Imports System.Collections.Concurrent
Imports System.Drawing
Imports System.Media
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks

Public Enum BotState
    Stopped
    Running
    Paused
End Enum

Public Class BotEngine
    Private ReadOnly _windowService As New GameWindowService()
    Private ReadOnly _captureService As New CaptureService()
    Private ReadOnly _calibrator As New RegionCalibrator()
    Private ReadOnly _analyzer As New FrameAnalyzer(New SimpleOcrService(), New TemplateNameMatcher())
    Private ReadOnly _input As New InputDispatcher()
    Private ReadOnly _logger As New BotLogger()
    Private ReadOnly _knownMobNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _skillLastUse As New Dictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _sync As New Object()

    Private _cts As CancellationTokenSource
    Private _loopTask As Task
    Private _config As AppConfig
    Private _state As BotState = BotState.Stopped

    Private _ocrFailureStreak As Integer
    Private _blackScreenStreak As Integer
    Private _noTargetRetries As Integer
    Private _lastNoTargetActionUtc As DateTime = DateTime.MinValue
    Private _lastCombatActionUtc As DateTime = DateTime.MinValue
    Private _lastTargetSeenUtc As DateTime = DateTime.MinValue

    Public Event StateChanged(newState As BotState)
    Public Event Heartbeat(message As String)
    Public Event SnapshotUpdated(snapshot As FrameSnapshot)
    Public Event AlertTriggered(reason As String, screenshotPath As String)

    Public ReadOnly Property State As BotState
        Get
            SyncLock _sync
                Return _state
            End SyncLock
        End Get
    End Property

    Public Sub Start(config As AppConfig)
        SyncLock _sync
            _config = config
            If _state = BotState.Running Then
                Return
            End If

            If _cts Is Nothing OrElse _cts.IsCancellationRequested Then
                _cts = New CancellationTokenSource()
                _loopTask = Task.Run(Function() LoopAsync(_cts.Token))
            End If

            SetState(BotState.Running)
        End SyncLock
    End Sub

    Public Sub Pause()
        SyncLock _sync
            If _state <> BotState.Running Then
                Return
            End If
            SetState(BotState.Paused)
        End SyncLock
    End Sub

    Public Sub ResumeBot(config As AppConfig)
        SyncLock _sync
            _config = config
            If _state <> BotState.Paused Then
                Return
            End If
            SetState(BotState.Running)
        End SyncLock
    End Sub

    Public Sub StopBot()
        Dim ctsToCancel As CancellationTokenSource = Nothing

        SyncLock _sync
            If _state = BotState.Stopped Then
                Return
            End If

            ctsToCancel = _cts
            _cts = Nothing
            SetState(BotState.Stopped)
        End SyncLock

        Try
            If ctsToCancel IsNot Nothing Then
                ctsToCancel.Cancel()
            End If
        Catch
        End Try
    End Sub

    Private Async Function LoopAsync(token As CancellationToken) As Task
        Do While Not token.IsCancellationRequested
            Dim stateSnapshot As BotState = State
            Dim configSnapshot As AppConfig = _config

            If configSnapshot Is Nothing Then
                Await Task.Delay(100, token)
                Continue Do
            End If

            If stateSnapshot <> BotState.Running Then
                Await Task.Delay(100, token)
                Continue Do
            End If

            Try
                Dim hwnd As IntPtr = _windowService.TryGetWindowHandle(configSnapshot)
                If hwnd = IntPtr.Zero OrElse Not _windowService.IsValidHandle(hwnd) Then
                    RaiseEvent Heartbeat("Game window not found")
                    _logger.Write(configSnapshot, "WARN", "Game window not found.")
                    Await Task.Delay(Math.Max(50, configSnapshot.Input.LoopTickMs), token)
                    Continue Do
                End If

                Dim clientRect As Rectangle = _windowService.GetClientRectOnScreen(hwnd)
                If clientRect.Width <= 0 OrElse clientRect.Height <= 0 Then
                    RaiseEvent Heartbeat("Invalid game client rect")
                    Await Task.Delay(Math.Max(50, configSnapshot.Input.LoopTickMs), token)
                    Continue Do
                End If

                Using frame As Bitmap = _captureService.CaptureClient(hwnd)
                    If frame Is Nothing Then
                        RaiseEvent Heartbeat("Capture failed")
                        _logger.Write(configSnapshot, "WARN", "Capture failed.")
                        Await Task.Delay(Math.Max(50, configSnapshot.Input.LoopTickMs), token)
                        Continue Do
                    End If

                    Dim regions As ResolvedRegions = _calibrator.ResolveRegions(frame, clientRect, configSnapshot)
                    Dim snapshot As FrameSnapshot = _analyzer.Analyze(frame, regions, configSnapshot, _knownMobNames)
                    RaiseEvent SnapshotUpdated(snapshot)

                    If Not String.IsNullOrWhiteSpace(snapshot.TargetName) Then
                        _knownMobNames.Add(snapshot.TargetName)
                        _lastTargetSeenUtc = DateTime.UtcNow
                    End If

                    ProcessFailureSignals(snapshot, frame, configSnapshot)
                    If State <> BotState.Running Then
                        Await Task.Delay(Math.Max(50, configSnapshot.Input.LoopTickMs), token)
                        Continue Do
                    End If

                    If configSnapshot.Safety.DryRunDetectionOnly Then
                        RaiseEvent Heartbeat(BuildHeartbeat(snapshot, "Dry-run"))
                        Await Task.Delay(Math.Max(50, configSnapshot.Input.LoopTickMs), token)
                        Continue Do
                    End If

                    Dim decision As ActionDecision = DecideNextAction(snapshot, configSnapshot)
                    If Not String.IsNullOrWhiteSpace(decision.KeyToPress) Then
                        _input.SendKey(hwnd, decision.KeyToPress, configSnapshot)
                        _lastCombatActionUtc = DateTime.UtcNow
                        _skillLastUse(decision.KeyToPress) = DateTime.UtcNow
                        If configSnapshot.Logging.LogKeyPresses Then
                            _logger.Write(configSnapshot, "ACT", $"Key={decision.KeyToPress} Reason={decision.Reason}")
                        End If
                    End If

                    If configSnapshot.Logging.LogHpMpValues Then
                        _logger.Write(configSnapshot, "STAT", $"HP={snapshot.HpPercent} MP={snapshot.MpPercent} THP={snapshot.TargetHpPercent} Target='{snapshot.TargetName}'")
                    End If

                    RaiseEvent Heartbeat(BuildHeartbeat(snapshot, decision.Reason))
                End Using
            Catch ex As TaskCanceledException
                Exit Do
            Catch ex As Exception
                _logger.Write(configSnapshot, "ERR", ex.Message)
                RaiseEvent Heartbeat($"Error: {ex.Message}")
            End Try

            Await Task.Delay(Math.Max(25, configSnapshot.Input.LoopTickMs), token)
        Loop
    End Function

    Private Sub ProcessFailureSignals(snapshot As FrameSnapshot, frame As Bitmap, config As AppConfig)
        If snapshot.IsBlackScreen Then
            _blackScreenStreak += 1
        Else
            _blackScreenStreak = 0
        End If

        If snapshot.OcrFailuresInRow > 0 Then
            _ocrFailureStreak = snapshot.OcrFailuresInRow
        Else
            _ocrFailureStreak = 0
        End If

        If config.Safety.AutoPauseOnWhisperOrGm AndAlso snapshot.GmOrWhisperDetected Then
            TriggerAlertPause(config, frame, "Whisper/GM message detected")
            Return
        End If

        If config.Safety.FullStopOnBlackScreen AndAlso _blackScreenStreak >= Math.Max(1, config.Detection.BlackScreenFrameLimit) Then
            TriggerAlertStop(config, frame, "Black screen detected")
            Return
        End If

        If config.Safety.FullStopOnDeath AndAlso snapshot.HpPercent >= 0 AndAlso snapshot.HpPercent <= 1 Then
            TriggerAlertStop(config, frame, "Character death detected")
            Return
        End If

        If config.Detection.OcrFailureMode = OcrFailureMode.PauseSafely AndAlso _ocrFailureStreak >= Math.Max(1, config.Detection.OcrFailureLimit) Then
            TriggerAlertPause(config, frame, "OCR failures exceeded limit")
            Return
        End If
    End Sub

    Private Function DecideNextAction(snapshot As FrameSnapshot, config As AppConfig) As ActionDecision
        Dim hasTarget As Boolean = HasValidTarget(snapshot, config)

        If Not hasTarget Then
            Return HandleNoTarget(config)
        End If

        _noTargetRetries = 0

        If config.Input.UseGlobalCooldown AndAlso _lastCombatActionUtc <> DateTime.MinValue Then
            If (DateTime.UtcNow - _lastCombatActionUtc).TotalMilliseconds < Math.Max(0, config.Input.GlobalCooldownMs) Then
                Return New ActionDecision With {.Reason = "Global cooldown"}
            End If
        End If

        Dim orderedRules As IEnumerable(Of SkillRule) = config.Skills.
            Where(Function(rule) rule IsNot Nothing AndAlso rule.Enabled).
            OrderBy(Function(rule) rule.Priority)

        For Each rule As SkillRule In orderedRules
            If Not IsSkillAllowed(rule, snapshot, hasTarget) Then
                Continue For
            End If

            Dim lastUsed As DateTime = DateTime.MinValue
            If _skillLastUse.TryGetValue(rule.SlotKey, lastUsed) Then
                If (DateTime.UtcNow - lastUsed).TotalMilliseconds < Math.Max(0, rule.CooldownMs) Then
                    Continue For
                End If
            End If

            Return New ActionDecision With {
                .KeyToPress = rule.SlotKey,
                .Reason = $"Skill {rule.SlotKey} ({rule.ActionName})"
            }
        Next

        Return New ActionDecision With {.Reason = "No eligible skill"}
    End Function

    Private Function IsSkillAllowed(rule As SkillRule, snapshot As FrameSnapshot, hasTarget As Boolean) As Boolean
        If rule.RequiresTarget AndAlso Not hasTarget Then
            Return False
        End If

        If Not hasTarget AndAlso Not rule.AllowWhenNoTarget Then
            Return False
        End If

        If snapshot.HpPercent >= 0 Then
            If snapshot.HpPercent < rule.MinHpPercent Then
                Return False
            End If
            If snapshot.HpPercent > rule.TriggerWhenHpBelowPercent Then
                Return False
            End If
        End If

        If snapshot.MpPercent >= 0 Then
            If snapshot.MpPercent < rule.MinMpPercent Then
                Return False
            End If
            If snapshot.MpPercent > rule.TriggerWhenMpBelowPercent Then
                Return False
            End If
        End If

        Return True
    End Function

    Private Function HandleNoTarget(config As AppConfig) As ActionDecision
        Dim waitMs As Integer = Math.Max(0, config.Combat.NoTargetWaitSeconds) * 1000
        Dim elapsed As Double = (DateTime.UtcNow - _lastNoTargetActionUtc).TotalMilliseconds

        If _lastNoTargetActionUtc = DateTime.MinValue OrElse elapsed >= waitMs Then
            If config.Combat.MaxNoTargetRetries > 0 AndAlso _noTargetRetries >= config.Combat.MaxNoTargetRetries Then
                Return New ActionDecision With {.Reason = "No target retries exceeded"}
            End If

            _lastNoTargetActionUtc = DateTime.UtcNow
            _noTargetRetries += 1

            Select Case config.Combat.NoTargetAction
                Case NoTargetAction.PressEAgain
                    Return New ActionDecision With {.KeyToPress = "E", .Reason = "Acquire target"}
                Case NoTargetAction.MoveThenRetry
                    Return New ActionDecision With {.KeyToPress = "W", .Reason = "Move to find target"}
                Case Else
                    Return New ActionDecision With {.Reason = "No target idle"}
            End Select
        End If

        Return New ActionDecision With {.Reason = "Waiting for target"}
    End Function

    Private Function HasValidTarget(snapshot As FrameSnapshot, config As AppConfig) As Boolean
        If String.IsNullOrWhiteSpace(snapshot.TargetName) Then
            Return False
        End If

        If snapshot.TargetHpPercent <= 0 Then
            Return False
        End If

        If IsNeverAttack(snapshot.TargetName, config) Then
            Return False
        End If

        If IsBlacklisted(snapshot.TargetName, config) Then
            Return False
        End If

        Return config.Targeting.AttackAllByDefault
    End Function

    Private Function IsNeverAttack(name As String, config As AppConfig) As Boolean
        If NameInList(name, config.Targeting.NeverAttackNames, NameMatchMode.ExactOrContains, config.Targeting.CaseSensitive) Then
            Return True
        End If

        If NameInList(name, config.Targeting.SafeNpcNames, NameMatchMode.ExactOrContains, config.Targeting.CaseSensitive) Then
            Return True
        End If

        Return False
    End Function

    Private Function IsBlacklisted(name As String, config As AppConfig) As Boolean
        Return NameInList(name, config.Targeting.BlacklistedNames, config.Targeting.BlacklistMode, config.Targeting.CaseSensitive)
    End Function

    Private Function NameInList(name As String, source As IEnumerable(Of String), mode As NameMatchMode, caseSensitive As Boolean) As Boolean
        If String.IsNullOrWhiteSpace(name) OrElse source Is Nothing Then
            Return False
        End If

        Dim comparison As StringComparison = If(caseSensitive, StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase)

        For Each item As String In source
            Dim token As String = If(item, String.Empty).Trim()
            If token.Length = 0 Then
                Continue For
            End If

            Select Case mode
                Case NameMatchMode.Exact
                    If String.Equals(name, token, comparison) Then
                        Return True
                    End If
                Case NameMatchMode.Contains
                    If name.IndexOf(token, comparison) >= 0 Then
                        Return True
                    End If
                Case NameMatchMode.ExactOrContains
                    If String.Equals(name, token, comparison) OrElse name.IndexOf(token, comparison) >= 0 Then
                        Return True
                    End If
                Case NameMatchMode.Regex
                    Dim options As RegexOptions = If(caseSensitive, RegexOptions.None, RegexOptions.IgnoreCase)
                    If Regex.IsMatch(name, token, options) Then
                        Return True
                    End If
            End Select
        Next

        Return False
    End Function

    Private Sub TriggerAlertPause(config As AppConfig, frame As Bitmap, reason As String)
        Pause()
        Dim screenshot As String = SaveAlertScreenshot(config, frame)
        PlayAlertSound(config)
        _logger.Write(config, "ALERT", reason)
        RaiseEvent AlertTriggered(reason, screenshot)
    End Sub

    Private Sub TriggerAlertStop(config As AppConfig, frame As Bitmap, reason As String)
        Dim screenshot As String = SaveAlertScreenshot(config, frame)
        PlayAlertSound(config)
        _logger.Write(config, "ALERT", reason)
        RaiseEvent AlertTriggered(reason, screenshot)
        StopBot()
    End Sub

    Private Sub PlayAlertSound(config As AppConfig)
        If Not config.Alerts.PlaySoundOnPauseEvents Then
            Return
        End If

        Try
            If Not String.IsNullOrWhiteSpace(config.Alerts.SoundPath) AndAlso IO.File.Exists(config.Alerts.SoundPath) Then
                Using player As New SoundPlayer(config.Alerts.SoundPath)
                    player.Play()
                End Using
            Else
                Console.Beep(Math.Max(37, config.Alerts.AlertSoundFrequencyHz), Math.Max(50, config.Alerts.AlertSoundDurationMs))
            End If
        Catch
        End Try
    End Sub

    Private Function SaveAlertScreenshot(config As AppConfig, frame As Bitmap) As String
        If Not config.Alerts.TakeScreenshotOnPauseEvents Then
            Return String.Empty
        End If

        Try
            Dim folder As String = IO.Path.Combine(AppContext.BaseDirectory, config.Alerts.ScreenshotFolder)
            IO.Directory.CreateDirectory(folder)
            Dim path As String = IO.Path.Combine(folder, $"alert-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png")
            frame.Save(path, Imaging.ImageFormat.Png)
            Return path
        Catch
            Return String.Empty
        End Try
    End Function

    Private Function BuildHeartbeat(snapshot As FrameSnapshot, reason As String) As String
        Dim hp As String = If(snapshot.HpPercent >= 0, snapshot.HpPercent.ToString(), "?")
        Dim mp As String = If(snapshot.MpPercent >= 0, snapshot.MpPercent.ToString(), "?")
        Dim thp As String = If(snapshot.TargetHpPercent >= 0, snapshot.TargetHpPercent.ToString(), "?")
        Dim tgt As String = If(String.IsNullOrWhiteSpace(snapshot.TargetName), "<none>", snapshot.TargetName)
        Dim why As String = If(String.IsNullOrWhiteSpace(reason), "idle", reason)
        Return $"HP={hp}% MP={mp}% TGT={tgt} THP={thp}% | {why}"
    End Function

    Private Sub SetState(newState As BotState)
        _state = newState
        RaiseEvent StateChanged(newState)
    End Sub
End Class
