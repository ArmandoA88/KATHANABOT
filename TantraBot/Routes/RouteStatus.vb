Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class MapNavigator
    ' Display only. A status update must never renew a movement deadline or
    ' count as one of the independent confirmations needed to resume.
    Private _waypointTotal As Integer
    Private _statusRemaining As Integer
    Private _waypointSince As Long
    Private _statusSince As Long
    Private _lastStatus As String = ""
    Private _lastMovement As String = ""
    Private _captureStarted As Long

    Private Sub RouteStatus(message As String)
        If IsDisposed OrElse Disposing Then Return
        Dim now = Environment.TickCount64
        Dim remaining = If(_targets?.Count, 0)
        If remaining <> _statusRemaining Then
            _waypointSince = now
            _statusRemaining = remaining
            _lastStatus = ""
        End If
        If message <> _lastStatus Then
            _lastStatus = message
            _statusSince = now
        End If
        Dim seconds = (now - _statusSince) \ 1000
        If seconds >= 2 Then message &= $" · {seconds}s elapsed"
        If remaining > 0 AndAlso Not WaitingForWaypoint Then
            Dim target = _targets.Peek()
            Dim total = Math.Max(remaining, _waypointTotal)
            message &= $" · {_playbackMap} · Waypoint {total - remaining + 1}/{total} → {target.X} / {target.Y}"
            Dim sample = _latestReading
            If sample IsNot Nothing AndAlso sample.Position.HasValue AndAlso sample.MapName = _playbackMap AndAlso
                sample.Character = _playbackOwner AndAlso sample.CapturedAt > 0 AndAlso now >= sample.CapturedAt AndAlso
                now - sample.CapturedAt <= FreshFarmSampleMs Then
                Dim p = sample.Position.Value
                message &= $" · At {p.X} / {p.Y} ({Distance(p, target):0.0} away)"
            End If
            Dim stepSeconds = (now - _waypointSince) \ 1000
            If stepSeconds >= 5 AndAlso seconds < 2 Then message &= $" · {stepSeconds}s on this waypoint"
            If _farmProgress.Stage > 0 Then message &= $" · {_farmProgress.StalledSeconds}s without confirmed progress (limit 120s)"
        End If
        If ReturnRecoveryActive Then _returnState.Notice = message
        If _notice.Text <> message Then _notice.Text = message
    End Sub

    Private Const ReleaseModifiers As String = "Release Ctrl, Alt, Shift and Win to continue."

    Private Function WindowWait() As String
        If _interrupted IsNot Nothing AndAlso _interrupted() Then Return "Waiting for login or reconnection."
        If Not KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) Then Return "The game window closed or changed. Check the selected account."
        If NativeMethods.IsIconic(_window.Handle) Then Return "The game is minimized. Restore it to read X/Y."
        Dim bounds As NativeMethods.RECT
        If Not NativeMethods.GetClientRect(_window.Handle, bounds) OrElse New Size(bounds.Right, bounds.Bottom) <> GameSize Then
            Return "Set the game window to 1024 × 768 to read the route."
        End If
        If NativeMethods.IsHungAppWindow(_window.Handle) Then Return "Waiting for the game window to respond."
        If Not NativeMethods.IsWindowEnabled(_window.Handle) OrElse KeyPresserInput.BackgroundReceiver(_window.Handle, _window.Pid) <> _window.Handle Then
            Return "The game cannot receive input. Close any dialog or text field."
        End If
        Return ""
    End Function

    ' Report the failed reading, even when several different checks all
    ' produce a missing position. MapWait belongs to this capture only.
    Private Function RouteReadingWait(sample As NavigationReading, now As Long) As String
        If sample Is Nothing OrElse sample.CapturedAt <= 0 Then
            Dim reason = WindowWait()
            Return If(reason <> "", reason, "Could not capture the game window. Retrying.")
        End If
        If sample.CapturedAt > now OrElse now - sample.CapturedAt > FreshFarmSampleMs Then Return "The game image is stale. Waiting for a new frame."
        If _interrupted IsNot Nothing AndAlso _interrupted() Then Return "Waiting for login or reconnection."
        If sample.Prompt.GetValueOrDefault() OrElse sample.OrdinaryDeathPrompt Then Return "Waiting for the respawn prompt to close."
        If sample.Hp.HasValue AndAlso sample.Hp.Value <= 0 Then Return "HP is zero. Waiting for the character to respawn."
        If Not KeyPresserSettings.IsCharacterName(sample.Character) Then Return "Cannot read the character name. Keep the name and HP bar visible."
        Dim confirmed = _recordingCharacter?.Invoke()
        Dim owner = If(_targets IsNot Nothing, _playbackOwner, If(_farmOwner <> "", _farmOwner, confirmed))
        If String.IsNullOrEmpty(owner) OrElse String.IsNullOrEmpty(confirmed) Then Return "Waiting for the account to confirm the character name."
        If sample.Character <> owner Then Return $"Found {sample.Character}. Waiting for {owner} in this window."
        If confirmed <> owner Then Return $"Account shows {confirmed}. Waiting for it to confirm {owner}."
        If Not sample.Hp.HasValue OrElse Not sample.CanRequestMap Then Return "Cannot verify a living character. Uncover the name and HP bar."
        If sample.MapWait <> "" Then Return sample.MapWait
        If sample.MapLayoutAmbiguous Then Return "Cannot identify the map panel. Uncover the map border and X/Y."
        Dim expectedMap = If(_targets IsNot Nothing, _playbackMap, If(_farmDraft IsNot Nothing, _farmMap, ""))
        If sample.MapName <> "" AndAlso expectedMap <> "" AndAlso sample.MapName <> expectedMap Then
            Return $"Found {sample.MapName}. Waiting for {expectedMap}."
        End If
        If sample.Portal <> PortalView.None Then Return "The portal menu obscures the map. Waiting for readable X/Y."
        If Not sample.MapPanelVisible Then Return "Map hidden. Waiting for a clear view before pressing M."
        If sample.CompactMapVisible AndAlso Not sample.CompactRouteConfirmed Then Return "Small map cannot confirm the route. Waiting for the full map."
        If Not sample.DisplayPosition.HasValue AndAlso Not sample.Position.HasValue Then
            If sample.Inventory.IntersectsWith(sample.CoordinateStrip) Then Return "Inventory covers X/Y. Move or close Inventario."
            If sample.CoordinateStrip.IntersectsWith(ChatArea) Then Return "Cannot read X/Y over chat. Move the map above chat."
            Return "Cannot read X/Y. Uncover the coordinates at the bottom of the map."
        End If
        If sample.MapName = "" Then
            If _farmRecording AndAlso _farmDraft Is Nothing AndAlso _setup.Enabled Then
                Return "X/Y visible. Choose Learn map and mark a fixed feature."
            End If
            Return "X/Y visible, map unrecognized. Uncover the landmark or use Learn map with the bot stopped."
        End If
        Return "Waiting for a fresh reading of the same character and map."
    End Function

    Private Function RouteInputWait(sample As NavigationReading) As String
        If _modifierPressed() Then Return ReleaseModifiers
        If _interrupted IsNot Nothing AndAlso _interrupted() Then Return "Waiting for the game to recover from a freeze, login or disconnect."
        Dim now = Environment.TickCount64
        If sample Is Nothing OrElse sample.CapturedAt <= 0 OrElse now - sample.CapturedAt > FreshFarmSampleMs OrElse
            now < sample.CapturedAt OrElse Not sample.Position.HasValue OrElse Not sample.RouteLayoutVerified OrElse
            sample.MapName <> _playbackMap OrElse RecordingOwner(sample) <> _playbackOwner OrElse sample.Hp.GetValueOrDefault() <= 0 Then
            Return RouteReadingWait(sample, now)
        End If
        If Not ReferenceEquals(sample, _latestReading) Then Return "A newer game image arrived. Rechecking X/Y before moving."
        If sample.OtherPanelOpen Then Return "Close the open game panel to clear the next step."
        If sample.Portal <> PortalView.None Then Return "Waiting for the portal menu to clear before moving."
        If Not sample.InventoryInspected Then Return "Waiting for a full game view to check for inventory panels."
        If sample.MapPanel.Size <> If(sample.CompactMapVisible, CompactMapSize, New Size(514, 520)) Then Return "Uncover the map border to verify its size."
        Dim reason = WindowWait()
        Return If(reason <> "", reason, "Rechecking the active route and current X/Y before sending input.")
    End Function

    Private Sub ReportStepWait(current As MapPoint, elapsed As Long)
        If _stepFrom.Equals(current) Then
            RouteStatus($"{_lastMovement} X/Y unchanged for {elapsed / 1000.0:0.0}s. Checking for movement.")
        Else
            RouteStatus($"{_lastMovement} Waiting for X/Y to settle before the next step.")
        End If
    End Sub
End Class
