Partial Friend NotInheritable Class MapNavigator
    Private Function ClearRouteHealthFrame(sample As NavigationReading) As Boolean
        Return sample.Position.HasValue AndAlso sample.MapPanelVisible AndAlso sample.RouteLayoutVerified AndAlso
            Not sample.HoldForResize AndAlso sample.Prompt.Equals(False) AndAlso Not sample.RespawnButton.HasValue AndAlso
            Not sample.OrdinaryDeathPrompt AndAlso Not sample.OtherPanelOpen AndAlso sample.SkillPanel.IsEmpty AndAlso
            Not _npcEscapeAt.HasValue AndAlso _transit?.MenuOrigin Is Nothing AndAlso Not sample.NpcChatOpen AndAlso
            sample.NoticePanels.Count = 0 AndAlso sample.Portal = PortalView.None AndAlso sample.InventoryInspected AndAlso
            sample.Inventory.IsEmpty AndAlso sample.ExtraInventory.IsEmpty AndAlso Not _inventoryRequestedAt.HasValue AndAlso
            _coveredStep Is Nothing AndAlso _cameraDrag Is Nothing AndAlso Not AwaitingShambalaLanding()
    End Function

    Private Sub HoldForHealthRecheck()
        _cameraDrag?.ReleaseButtons()
        ReleaseGroundClick()
        CancelCoveredGroundStep()
        ResetMapRequest()
        _stepFrom = Nothing
        _transit?.Invalidate()
        BreakPlaybackTrail()
    End Sub

    ' Use one navigation frame for the owner, location, dialogs and both bars.
    ' Never join a current map fix to an earlier combat capture.
    Friend Function TryRouteVitals(owner As String, now As Long, ByRef capturedAt As Long,
                                   ByRef hp As Integer, ByRef mana As Integer) As Boolean
        Dim sample = _latestReading
        If sample Is Nothing OrElse Not _returnState.MatchesWalkingCharacter(owner, sample.MapName) OrElse
            Not ReturnPolling() OrElse _interrupted() OrElse _targets Is Nothing OrElse _targets.Count = 0 OrElse
            RecordingOwner(sample) <> owner OrElse Not ClearRouteHealthFrame(sample) OrElse
            sample.CapturedAt <= 0 OrElse now < sample.CapturedAt OrElse now - sample.CapturedAt > 900 OrElse
            sample.Hp.GetValueOrDefault() <= 0 OrElse Not sample.Mana.HasValue Then Return False
        capturedAt = sample.CapturedAt
        hp = sample.Hp.Value
        mana = sample.Mana.Value
        Return True
    End Function
End Class

Partial Public Class SimpleKeyPresserForm
    Private _routeVitalsAt As Long

    Private Sub ResetRouteRecovery()
        If _routeVitalsAt = 0 Then Return
        _routeVitalsAt = 0
        _manaPending = False
        _criticalState.ResetConfirmation()
        _healthState.ResetConfirmation()
        _manaState.ResetConfirmation()
    End Sub

    Private Function RouteRecoveryAllowed(rule As PixelTriggerRule) As Boolean
        Return rule.Enabled AndAlso rule.Bar IsNot Nothing AndAlso KeyPresserSettings.SupportedKeys.Contains(rule.Key) AndAlso
            Not KeyPresserSettings.LetterKeys.Contains(rule.Key) AndAlso
            Not If(_settings.ManaPixel.Bar?.OffensiveKeys?.Contains(rule.Key), False) AndAlso
            Not _settings.BuffRules().Any(Function(buff) buff.Enabled AndAlso buff.Key = rule.Key)
    End Function

    Private Function RouteRecoveryDue(rule As PixelTriggerRule, state As PixelTriggerState, watch As PixelWatchControl,
                                      percent As Integer, now As Long) As Boolean
        If Not RouteRecoveryAllowed(rule) Then
            state.ResetConfirmation()
            Return False
        End If
        Return RecoveryDue(rule, state, watch, Nothing, now, percent:=percent)
    End Function

    Private Sub CheckRouteRecovery()
        Dim capturedAt As Long, hp, mana As Integer
        If Not _map.TryRouteVitals(_confirmedWindowName, Environment.TickCount64, capturedAt, hp, mana) OrElse
            _bagInputBusy OrElse Not CanSendPotionInput(_confirmedWindowName) OrElse NativeMethods.IsIconic(_target.Handle) Then
            ResetRouteRecovery()
            Return
        End If
        Dim now = _clock.ElapsedMilliseconds
        If capturedAt < _routeVitalsAt Then Return
        If capturedAt - _routeVitalsAt > 900 Then ResetRouteRecovery()
        If capturedAt > _routeVitalsAt Then
            _routeVitalsAt = capturedAt
            Dim critical = RouteRecoveryDue(_settings.CriticalPixel, _criticalState, _criticalWatch, hp, now)
            Dim low = RouteRecoveryDue(_settings.HealthPixel, _healthState, _healthWatch, hp, now)
            _manaPending = RouteRecoveryDue(_settings.ManaPixel, _manaState, _manaWatch, mana, now)
            If critical AndAlso Not SendRecovery(_settings.CriticalPixel, True) Then Return
            If low AndAlso (_settings.HealthPixel.Key <> _settings.CriticalPixel.Key OrElse _criticalState.ChangedSamples < 3) Then
                If Not SendRecovery(_settings.HealthPixel, True) Then Return
            End If
        End If
        If _manaPending AndAlso now >= _deferUntil Then
            _manaPending = False
            If RouteRecoveryAllowed(_settings.ManaPixel) Then SendRecovery(_settings.ManaPixel, False)
        End If
    End Sub
End Class
