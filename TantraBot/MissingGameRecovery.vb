Imports System.Threading

Partial Public Class SimpleKeyPresserForm
    Private Const MissingGameIntervalMs As Long = 5 * 60 * 1000
    Private _nextMissingGameCheck As Long = Environment.TickCount64 + MissingGameIntervalMs
    Private ReadOnly _expectedGames As New HashSet(Of Long)
    Private _previousVersionSlots As New Dictionary(Of Long, Long)
    Private ReadOnly _retries As New Dictionary(Of Long, (After As Long, Delay As Integer, Reason As String))
    Private _missingCancel As CancellationTokenSource
    Private _stoppedByUser As Boolean

    Private Sub ResetMissingGames()
        CancelRecoveryToken(_missingCancel)
        _expectedGames.Clear()
        _retries.Clear()
        _nextMissingGameCheck = Environment.TickCount64 + MissingGameIntervalMs
    End Sub

    ' A missing tab requests a process check on the next scan. Only the scanner
    ' may establish that the old process has gone and the slot is free.
    Private Function DueMissingGames(now As Long, paths As Dictionary(Of Long, String)) As Long()
        If _reconnectPaused OrElse Not _launcherLogin.MissingBox.Checked Then Return Array.Empty(Of Long)()
        Dim sweep = now >= _nextMissingGameCheck
        If sweep Then _nextMissingGameCheck = now + MissingGameIntervalMs
        Return _expectedGames.Where(Function(slot) paths.ContainsKey(slot) AndAlso _launcherLogin.IsSavedAccount(slot) AndAlso
            (sweep OrElse Not _sessions.ContainsKey(slot)) AndAlso Not _loginWindows.ContainsKey(slot) AndAlso
            now >= _retries.GetValueOrDefault(slot).After).OrderBy(Function(slot) slot).ToArray()
    End Function

    Private Sub ForgetGame(slot As Long)
        If _expectedGames.Remove(slot) Then CancelRecoveryToken(_missingCancel)
        _retries.Remove(slot)
    End Sub

    Private Sub NoteLaunchResult(slot As Long, status As String, now As Long)
        If Not _expectedGames.Contains(slot) OrElse _sessions.ContainsKey(slot) Then Return
        ' A process can die before ever creating a window. Keep retrying, but
        ' back off independently for each broken launcher or rapid crash loop.
        If status = "Starting" OrElse status.StartsWith("Launch failed", StringComparison.Ordinal) Then
            Dim delay = Math.Clamp(_retries.GetValueOrDefault(slot).Delay * 2, 5, 60)
            _retries(slot) = (now + delay * 1000L, delay, status)
        ElseIf status = "Closed before ready" Then
            Dim prior = _retries.GetValueOrDefault(slot)
            _retries(slot) = (prior.After, prior.Delay, status)
        End If
    End Sub

    Private Function MissingStatus(slot As Long, now As Long) As String
        If _previousVersionSlots.ContainsKey(slot) Then Return "Previous game version still open. The launcher will update after exit."
        If Not _expectedGames.Contains(slot) OrElse _reconnectPaused OrElse Not _launcherLogin.MissingBox.Checked Then Return ""
        If Not _launcherLogin.IsSavedAccount(slot) Then Return "Check the saved login for this account."
        If Not IO.File.Exists(_settings.LoginLauncherPath) Then Return "Launcher missing. Check the saved game path."
        If _recoveries.ContainsKey(slot) Then Return "Waiting for the previous game to exit or reopen."
        Dim attempt = _retries.GetValueOrDefault(slot)
        If attempt.After > now Then
            If attempt.Reason = "Starting" Then Return "Reopening game…"
            Return $"{attempt.Reason} · Retry in {Math.Ceiling((attempt.After - now) / 1000.0)}s"
        End If
        Return "Checking for an existing game before reopening…"
    End Function

    Private Sub RememberOpenGames(windows As IEnumerable(Of LauncherWindowNumbering.NumberedLauncher),
                                  paths As Dictionary(Of Long, String))
        If _reconnectPaused OrElse Not _launcherLogin.MissingBox.Checked Then Return
        For Each window In windows
            Dim slot = window.Number
            If Not paths.ContainsKey(slot) OrElse Not _launcherLogin.IsSavedAccount(slot) Then Continue For
            If window.LaunchedPath IsNot Nothing AndAlso
                Not String.Equals(window.LaunchedPath, paths(slot), StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim game = _sessions.GetValueOrDefault(slot)
            If game IsNot Nothing AndAlso (game._stoppedByUser OrElse
                (window.Started <= _entryStoppedThrough AndAlso Not game._running)) Then Continue For
            _expectedGames.Add(slot)
            If _retries.ContainsKey(slot) AndAlso game IsNot Nothing AndAlso
                Environment.TickCount64 >= _retries(slot).After Then _retries.Remove(slot)
        Next
    End Sub

    ' Only explicit stops opt out. The timer can also stop on its own when
    ' the target disappears, which is exactly when recovery is needed.
    Private Sub StopFromControls(message As String)
        If _boundLauncher IsNot Nothing Then
            _map?.ClearReturnCheckpoint()
            _stoppedByUser = True
            _workspace.ForgetGame(_boundLauncher.Number)
        End If
        StopPressing(message)
    End Sub
End Class
