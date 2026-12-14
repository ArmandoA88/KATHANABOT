Imports System.Threading

Partial Public Class SimpleKeyPresserForm
    Private Const MissingGameIntervalMs As Long = 5 * 60 * 1000
    Private _nextMissingGameCheck As Long = Environment.TickCount64 + MissingGameIntervalMs
    Private ReadOnly _expectedGames As New HashSet(Of Long)
    Private _missingCancel As CancellationTokenSource
    Private _stoppedByUser As Boolean

    Private Sub ResetMissingGames()
        CancelRecoveryToken(_missingCancel)
        _expectedGames.Clear()
        _nextMissingGameCheck = Environment.TickCount64 + MissingGameIntervalMs
    End Sub

    ' A missing tab is not evidence of an exit. Only the launcher's fresh
    ' process scan can decide whether a slot is actually free.
    Private Function DueMissingGames(now As Long, paths As Dictionary(Of Long, String)) As Long()
        If _reconnectPaused OrElse Not _launcherLogin.MissingBox.Checked OrElse
            now < _nextMissingGameCheck Then Return Array.Empty(Of Long)()
        _nextMissingGameCheck = now + MissingGameIntervalMs
        Return _expectedGames.Where(Function(slot) paths.ContainsKey(slot) AndAlso _launcherLogin.IsSavedAccount(slot) AndAlso
            Not _loginWindows.ContainsKey(slot)).OrderBy(Function(slot) slot).ToArray()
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
        Next
    End Sub

    ' Only explicit stops opt out. The timer can also stop on its own when
    ' the target disappears, which is exactly when recovery is needed.
    Private Sub StopFromControls(message As String)
        If _boundLauncher IsNot Nothing Then
            _stoppedByUser = True
            _workspace._expectedGames.Remove(_boundLauncher.Number)
        End If
        StopPressing(message)
    End Sub
End Class
