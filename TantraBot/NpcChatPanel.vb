Partial Friend NotInheritable Class MapNavigator
    ' Black lettering of "NPC Chatting" at (45, 6), independent of the NPC and dialogue.
    Private Shared ReadOnly NpcChatTitle As ULong() = {
        &H124004E0387A1UL, &H2400510448A3UL, &H163D6CE3408028A5UL, &H19452514C08028A5UL,
        &H114525E4408027A9UL, &H11452514408020A9UL, &H19452594510440B1UL, &H16456D644E0380A1UL,
        &H1000000000000000UL, &HF00000000000000UL}

    Friend Shared Function IsNpcChatPanel(frame As GameTextReading, origin As System.Drawing.Point) As Boolean
        If Not ValidMapFrame(frame) Then Return False
        Dim area = frame.CapturedArea, pixels = frame.Pixels, w = area.Width
        If Not New Rectangle(System.Drawing.Point.Empty, GameSize).Contains(area) OrElse
            Not area.Contains(New Rectangle(origin.X, origin.Y, 330, 16)) Then Return False
        Dim i = (origin.Y - area.Y) * w + origin.X - area.X
        Return NearMapColor(pixels(i + 7 * w + 6), &HC08B59) AndAlso NearMapColor(pixels(i + 8 * w + 8), &H855320) AndAlso
            NearMapColor(pixels(i + 327), &H8F7C75) AndAlso NearMapColor(pixels(i + 329), &HA0938D) AndAlso
            NearMapColor(pixels(i + 4 * w + 329), &H816F65) AndAlso
            NoticeLettering(pixels, w, i + 6 * w + 45, 61, NpcChatTitle, inkColor:=0)
    End Function

    Private _npcChatRead As NavigationReading
    Private _npcEscapeAt As Long?
    Private _skillUnderMap As Rectangle

    ' The localized V2 skill book has four tabs and an independent skill
    ' point counter. The corner ornament alone belongs to many other menus.
    Friend Shared Function FindRouteSkillPanel(frame As GameTextReading, origin As System.Drawing.Point) As Rectangle
        Dim panel As New Rectangle(origin, New Size(330, 466))
        If Not ValidMapFrame(frame) OrElse frame.CapturedArea <> New Rectangle(System.Drawing.Point.Empty, GameSize) OrElse
            Not frame.CapturedArea.Contains(panel) Then Return Rectangle.Empty
        Dim i = origin.Y * GameSize.Width + origin.X
        If Not NearMapColor(frame.Pixels(i + 7 * GameSize.Width + 6), &HC08B59) OrElse
            Not NearMapColor(frame.Pixels(i + 8 * GameSize.Width + 8), &H855320) Then Return Rectangle.Empty
        Dim footer As New Rectangle(origin.X + 6, origin.Y + 437, 100, 26)
        If Not CharacterSelectionReader.FindName(frame, "Puntos", footer).HasValue OrElse
            Not CharacterSelectionReader.FindName(frame, "habilidad", footer).HasValue Then Return Rectangle.Empty
        Dim labels As New Rectangle(origin.X + 28, origin.Y + 27, 295, 35)
        Dim matches = 0
        For Each caption As String In {"Ataque", "Defensa", "Apoyo", "Dios"}
            If CharacterSelectionReader.FindName(frame, caption, labels).HasValue Then matches += 1
        Next
        Return If(matches >= 2, panel, Rectangle.Empty)
    End Function

    ' Check before camera setup, map requests and covered clicks. Keep the current waypoint
    ' queued until the game has shown two clear frames after Escape.
    Private Function HoldForNpcChat(sample As NavigationReading, now As Long) As Boolean
        ' Obscured lettering is not evidence that the dialog closed.
        Dim skills = Not sample.SkillPanel.IsEmpty
        Dim panel = If(skills, "Skill panel", "NPC chat")
        If Not skills AndAlso Not sample.NpcChatOpen AndAlso (Not _npcEscapeAt.HasValue OrElse sample.OtherPanelOpen) Then
            _npcChatRead = Nothing
            Return False
        End If
        Dim walking = If(_returnState.Phase = RespawnPhase.Walking, ReturnPolling(),
                         _returnState.Phase = RespawnPhase.Monitoring AndAlso _manualWalkOwner <> "" AndAlso _canWalk())
        If Not walking OrElse _targets Is Nothing OrElse _targets.Count = 0 OrElse
            (_interrupted IsNot Nothing AndAlso _interrupted()) OrElse String.IsNullOrEmpty(_playbackOwner) OrElse
            RecordingOwner(sample) <> _playbackOwner OrElse sample.Hp.GetValueOrDefault() <= 0 OrElse
            sample.Prompt.GetValueOrDefault() OrElse sample.OrdinaryDeathPrompt OrElse sample.RespawnButton.HasValue OrElse
            sample.MapLayoutAmbiguous OrElse (sample.MapName <> "" AndAlso sample.MapName <> _playbackMap) OrElse
            Not sample.InventoryInspected OrElse sample.Portal <> PortalView.None OrElse _transit?.MenuOrigin IsNot Nothing OrElse
            sample.CapturedAt <= 0 OrElse sample.CapturedAt > now OrElse now - sample.CapturedAt > FreshFarmSampleMs Then
            _npcChatRead = Nothing
            Return False
        End If

        Dim previous = _npcChatRead
        If previous IsNot Nothing AndAlso sample.CapturedAt <= previous.CapturedAt Then Return True
        _npcChatRead = sample
        Dim confirmed = previous IsNot Nothing AndAlso previous.NpcChatOpen = sample.NpcChatOpen AndAlso
            previous.SkillPanel = sample.SkillPanel AndAlso (Not skills OrElse previous.MapPanelVisible = sample.MapPanelVisible) AndAlso
            sample.CapturedAt - previous.CapturedAt <= FreshFarmSampleMs
        If Not skills AndAlso Not sample.NpcChatOpen Then
            If Not confirmed Then
                RouteStatus("Panel closed (1/2). Rechecking before moving.")
                Return True
            End If
            _npcChatRead = Nothing
            _npcEscapeAt = Nothing
            _skillUnderMap = Rectangle.Empty
            _returnState.RenewWalkAfterPanel(now)
            Return False
        End If

        _transit?.Invalidate()
        If _coveredStep IsNot Nothing Then _coveredStep.ClearSamples = 0
        ' On V2 Escape sometimes closes the topmost map first. Permit exactly
        ' one more Escape only after two new images of that same uncovered book.
        Dim mapClosed = skills AndAlso _skillUnderMap = sample.SkillPanel AndAlso Not sample.MapPanelVisible AndAlso
            sample.MapPanel.IsEmpty AndAlso confirmed AndAlso previous.CapturedAt > _npcEscapeAt.GetValueOrDefault()
        If skills AndAlso (sample.NoticePanels.Count > 0 OrElse Not sample.Prompt.Equals(False) OrElse
            Not sample.CanRequestMap OrElse AwaitingShambalaLanding()) Then
            _npcChatRead = Nothing
            RouteStatus("Waiting for a clear skill panel before Escape.")
        ElseIf _npcEscapeAt.HasValue AndAlso Not mapClosed Then
            ' A second Escape can open the game menu while the client is closing the dialog.
            RouteStatus(If(now - _npcEscapeAt.Value < 3000, $"Sent Escape. Waiting for {panel} to close.",
                           $"{panel} is still open after Escape. Close it to continue this waypoint."))
        ElseIf Not confirmed Then
            RouteStatus($"{panel} blocks movement. Confirming before Escape (1/2).")
        ElseIf _modifierPressed() Then
            RouteStatus(ReleaseModifiers)
        Else
            Dim reason = WindowWait()
            If reason = "" AndAlso KeyPresserInput.TryPressBackgroundKey(_window.Handle, _window.Pid, CUInt(Keys.Escape),
                                                                         reason, expectedReceiver:=_window.Handle) Then
                _npcEscapeAt = now
                _skillUnderMap = If(skills AndAlso sample.MapPanelVisible, sample.SkillPanel, Rectangle.Empty)
                _npcChatRead = Nothing
                RouteStatus($"Sent Escape. Waiting for {panel} to close.")
            Else
                RouteStatus($"Cannot close {panel} yet. " & reason)
            End If
        End If
        Return True
    End Function
End Class
