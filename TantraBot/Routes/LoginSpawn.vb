Partial Friend NotInheritable Class MapNavigator
    ' A client can restart in town without ever showing the death dialog to
    ' this process. Keep this check separate from a confirmed death so that
    ' an ordinary login anywhere else cannot enter a waiting/paused return.
    Private NotInheritable Class LoginSpawnCheck
        Friend Owner As String
        Friend Started As Long
        Friend First As NavigationReading
        Friend InventoryRequested As Boolean
    End Class

    Private _loginSpawn As LoginSpawnCheck
    Private Const LoginSpawnTimeoutMs As Long = 15000

    Friend Sub CheckLoginSpawn(character As String)
        If BlocksCombat OrElse Not ReturnPolling() OrElse Not _returnPlan.Ready() OrElse RecordAfterRespawn OrElse
            _interrupted() OrElse Not KeyPresserSettings.IsCharacterName(character) OrElse _recordingCharacter?.Invoke() <> character OrElse
            _pendingCheckpoint IsNot Nothing OrElse _awaitingRecordingRespawn OrElse WantsFullMap Then Return
        _loginSpawn = New LoginSpawnCheck With {.Owner = character, .Started = Environment.TickCount64}
        ResetInventoryClose()
        ResetMapRequest()
        RouteStatus($"Checking {character}'s location after login.")
        _timer.Start()
    End Sub

    Private Sub FinishLoginSpawn(reason As String)
        _loginSpawn = Nothing
        ResetInventoryClose()
        ' Discard partial M confirmations. Leave cleanup pending so the normal
        ' map controller closes the map only after fresh living owner checks.
        ResetMapRequest()
        ResetRouteResize()
        If reason <> "" Then RouteStatus(reason)
    End Sub

    Private Sub ExpireLoginSpawn(now As Long)
        If Not ReturnPolling() OrElse _returnState.Phase <> RespawnPhase.Monitoring OrElse _interrupted() OrElse
            RecordAfterRespawn OrElse _recordingCharacter?.Invoke() <> _loginSpawn.Owner Then
            FinishLoginSpawn("Login location check canceled.")
        ElseIf now - _loginSpawn.Started >= LoginSpawnTimeoutMs Then
            FinishLoginSpawn("Could not verify a saved spawn after login. Continuing without a walk.")
        End If
    End Sub

    Private Function CanReadLoginMap(sample As NavigationReading, now As Long, Optional allowInventory As Boolean = False) As Boolean
        Return sample.CapturedAt > _loginSpawn.Started AndAlso sample.CapturedAt <= now AndAlso now - sample.CapturedAt <= 1500 AndAlso
            now - _loginSpawn.Started < LoginSpawnTimeoutMs AndAlso RecordingOwner(sample) = _loginSpawn.Owner AndAlso sample.Hp.GetValueOrDefault() > 0 AndAlso
            sample.Prompt.Equals(False) AndAlso Not sample.RespawnButton.HasValue AndAlso Not sample.MapLayoutAmbiguous AndAlso
            sample.InventoryInspected AndAlso (allowInventory OrElse (sample.Inventory.IsEmpty AndAlso sample.ExtraInventory.IsEmpty)) AndAlso
            Not sample.OtherPanelOpen AndAlso Not sample.NpcChatOpen AndAlso sample.SkillPanel.IsEmpty AndAlso
            sample.NoticePanels.Count = 0 AndAlso sample.Portal = PortalView.None
    End Function

    Private Function CheckingLoginSpawn(sample As NavigationReading, now As Long) As Boolean
        ExpireLoginSpawn(now)
        Dim pending = _loginSpawn
        If pending Is Nothing Then Return False
        If sample.Prompt.GetValueOrDefault() OrElse sample.OrdinaryDeathPrompt Then
            FinishLoginSpawn("")
            Return False ' Leave a real death to the regular dialog monitor.
        End If
        If sample.Character <> "" AndAlso sample.Character <> pending.Owner Then
            FinishLoginSpawn("The character changed after login. Skipping the walk.")
            Return True
        End If
        If Not CanReadLoginMap(sample, now) OrElse Not ClearExpandedPanel(sample) OrElse sample.HoldForResize OrElse
            Not sample.Position.HasValue OrElse sample.MapName = "" Then
            pending.First = Nothing
            Return True
        End If
        Dim first = pending.First
        If first IsNot Nothing AndAlso sample.CapturedAt <= first.CapturedAt Then Return True
        If first Is Nothing OrElse now - first.CapturedAt > 1500 OrElse sample.MapName <> first.MapName OrElse
            Not sample.Position.Equals(first.Position) Then
            pending.First = sample
            RouteStatus($"Checking {sample.MapName} at {sample.Position.Value.X} / {sample.Position.Value.Y} after login (1/2).")
            Return True
        End If

        Dim path = _returnPlan.ForMap(sample.MapName), position = sample.Position.Value
        If path Is Nothing OrElse Not path.AtSpawn(pending.Owner, sample.MapName, position) OrElse path.AtFarm(position) Then
            FinishLoginSpawn($"Outside the saved {sample.MapName} spawn after login. Continuing without a walk.")
            Return True
        End If
        Dim entry = path.FindStart(pending.Owner, sample.MapName, position)
        If entry Is Nothing OrElse ReturnMap.ContainsManualGap(entry.Points.Take(entry.Index + 1).ToList()) OrElse
            (Not String.IsNullOrEmpty(path.RoadOwner) AndAlso FarmRoadSteering.ForRoute(pending.Owner, sample.MapName, path) Is Nothing) Then
            FinishLoginSpawn("Cannot verify the first walking section after login. Skipping the walk.")
            Return True
        End If

        ' Feed the two distinct observations through the same spawn and route
        ' selection as a normal return. HandleReturn consumes the second one.
        FinishLoginSpawn("")
        _returnState.AwaitOrdinaryRespawn(pending.Owner, first.CapturedAt)
        _returnState.Observe(_returnPlan, now, first.Character, first.Hp, first.Prompt, first.Position, first.MapName, first.CapturedAt)
        Return False
    End Function
End Class
