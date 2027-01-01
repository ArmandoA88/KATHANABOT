Imports System.Runtime.InteropServices
Imports System.Text

' One tracker per game. A missing capture and a verified empty bar are different observations.
Friend NotInheritable Class MobLootTracker
    Private Const RearmPixels As Integer = MobTargetReader.HealthWidth \ 5
    Private Const FinishPixels As Integer = MobTargetReader.HealthWidth \ 2
    Private Const FinishWaitMs As Long = 1200
    Private _last As MobTargetReading
    Private _damaged As Boolean
    Private _looted As Boolean
    Private _finishUntil As Long

    Friend Sub Reset()
        _last = Nothing
        _damaged = False
        _looted = False
        _finishUntil = 0
    End Sub

    ' Give a wounded mob time to die before a timed E discards its HP history.
    ' More samples of the same low bar must never keep extending the wait.
    Friend Function WaitBeforeRetarget(now As Long, capturePending As Boolean, current As MobTargetReading) As Boolean
        If _last Is Nothing OrElse Not _last.IsCombatTarget OrElse now - _last.CapturedAt > MobTargetReading.LifetimeMs Then Return False
        ' A text-triggered E can arrive between polling a zero and processing it.
        Return now < _finishUntil OrElse capturePending OrElse (current IsNot Nothing AndAlso current.HealthPixels.Equals(0))
    End Function

    Friend Function Observe(reading As MobTargetReading) As String
        If reading Is Nothing OrElse Not reading.HealthPixels.HasValue OrElse reading.State = MobTargetState.Unreadable Then
            Reset()
            Return ""
        End If
        Dim previous = _last
        If previous IsNot Nothing Then
            If reading.CapturedAt <= previous.CapturedAt Then Return ""
            If reading.Character <> previous.Character OrElse reading.CapturedAt - previous.CapturedAt > MobTargetReading.LifetimeMs OrElse
                (reading.State = MobTargetState.Named AndAlso previous.Name <> reading.Name) Then
                Reset()
                previous = Nothing
            End If
        End If
        Dim hp = reading.HealthPixels.Value
        If hp > 0 Then
            If Not reading.IsCombatTarget Then
                Reset()
                Return ""
            End If
            ' A few pixels can briefly reappear at zero as the game rounds or regenerates HP.
            If _looted Then
                _last = reading
                If hp > RearmPixels Then _looted = False
                Return ""
            End If
            If hp > FinishPixels Then
                _finishUntil = 0
            ElseIf _finishUntil = 0 Then
                _finishUntil = reading.CapturedAt + FinishWaitMs
            End If
            If previous IsNot Nothing AndAlso previous.IsCombatTarget Then
                ' The game often clears the name on the very frame the HP strip empties.
                ' A reacquired mob can already be below half HP when we first read it.
                Dim priorHp = previous.HealthPixels.Value
                If hp > priorHp + 3 OrElse hp = MobTargetReader.HealthWidth Then
                    _damaged = False
                ElseIf hp < priorHp OrElse (priorHp <= FinishPixels AndAlso hp <= FinishPixels) Then
                    _damaged = True
                End If
            End If
            _last = reading
            Return ""
        End If

        _finishUntil = 0
        Dim namedZero = reading.State = MobTargetState.Named
        Dim killed = Not _looted AndAlso previous IsNot Nothing AndAlso previous.IsCombatTarget AndAlso (namedZero OrElse _damaged)
        If namedZero Then
            _last = reading
            _looted = _looted OrElse killed
            _damaged = False
        Else
            Reset()
        End If
        Return If(killed, previous.Name, "")
    End Function
End Class

' One outstanding F release per character. The release runs independently of
' the UI timer so pixel reads, capture load and other characters cannot block it.
Friend NotInheritable Class MobLootKey
    Friend Const HoldMs As Integer = 1500
    Private Const RepeatMs As Long = 200
    Private ReadOnly _gate As New Object()
    Private _keyUp As Action
    Private _nextRepeat As Long
    Private _hwnd As IntPtr
    Private _pid As Integer
    Private _foregroundOnly As Boolean

    Friend ReadOnly Property Holding As Boolean
        Get
            SyncLock _gate
                Return _keyUp IsNot Nothing
            End SyncLock
        End Get
    End Property

    Friend Function TryHold(hwnd As IntPtr, pid As Integer, foregroundOnly As Boolean, ByRef reason As String) As Boolean
        SyncLock _gate
            Dim receiver, upParam As IntPtr
            ' Pin both messages to the checked game even if focus changes during the hold.
            If Not KeyPresserInput.TryPostBackgroundDown(hwnd, pid, CUInt(Keys.F), receiver, upParam, reason,
                                                        hwnd, foregroundOnly) Then Return False
            Dim onKeyUp As Action = Sub()
                Dim failure As String = Nothing
                If Not KeyPresserInput.TryPostBackgroundUp(hwnd, pid, CUInt(Keys.F), receiver, upParam, failure) Then
                    Diagnostics.Debug.WriteLine(failure)
                End If
            End Sub
            _hwnd = hwnd
            _pid = pid
            _foregroundOnly = foregroundOnly
            _nextRepeat = Environment.TickCount64 + RepeatMs
            _keyUp = onKeyUp
            Task.Delay(HoldMs).ContinueWith(Sub(t) Release(onKeyUp), TaskScheduler.Default)
            Return True
        End SyncLock
    End Function

    ' Posted input has no keyboard auto-repeat. An item can appear several
    ' frames after zero HP, so repeat key-down without releasing or renewing F.
    Friend Function RepeatIfDue() As Boolean
        SyncLock _gate
            Dim now = Environment.TickCount64
            If _keyUp Is Nothing OrElse now < _nextRepeat Then Return True
            Dim receiver, upParam As IntPtr, reason As String = Nothing
            If Not KeyPresserInput.TryPostBackgroundDown(_hwnd, _pid, CUInt(Keys.F), receiver, upParam, reason,
                                                        _hwnd, _foregroundOnly, isRepeat:=True) Then
                Diagnostics.Debug.WriteLine(reason)
                Release()
                Return False
            End If
            _nextRepeat = now + RepeatMs
            Return True
        End SyncLock
    End Function

    Friend Sub Release(Optional expected As Action = Nothing)
        SyncLock _gate
            ' A second kill during pickup extends the hold. An expired delay
            ' must never release the newer key or send another up after a stop.
            If _keyUp Is Nothing OrElse (expected IsNot Nothing AndAlso expected IsNot _keyUp) Then Return
            _keyUp.Invoke()
            _keyUp = Nothing
        End SyncLock
    End Sub
End Class

Partial Public Class SimpleKeyPresserForm
    Private Enum MobDecision
        Unavailable
        Wait
        Acquire
        Blocked
        Attack
    End Enum

    Private Const MobReadIntervalMs As Long = 220
    Private Const MobReadingLifetimeMs As Long = MobTargetReading.LifetimeMs
    Private Const LootReadIntervalMs As Long = 75
    Private Const MobConfirmIntervalMs As Long = 90
    Private Const BlockedRetryMs As Long = 450
    Private _mobWindow As LauncherWindowNumbering.NumberedLauncher
    Private _mobTask As Task(Of MobTargetReading)
    Private _mobCapture As BackgroundPixelCapture
    Private _mobGeneration As Long
    Private _mobTaskGeneration As Long
    Private _nextMobRead As Long
    Private _nextMobAcquire As Long
    Private _blockedRetryAt As Long
    Private _mobRetries As Integer
    Private _mobReading As MobTargetReading
    Private _mobStable As Boolean
    Private _mobSessionCharacter As String
    Private _mobOwnerMismatch As Boolean
    Private ReadOnly _lootTracker As New MobLootTracker()
    Private ReadOnly _mobLootKey As New MobLootKey()
    Private _lastLoot As String = ""
    Private _lootNoticeUntil As Long

    <DllImport("user32.dll", EntryPoint:="GetClassNameW", CharSet:=CharSet.Unicode)>
    Private Shared Function MobWindowClass(hwnd As IntPtr, value As StringBuilder, capacity As Integer) As Integer
    End Function

    Private Sub StartMobFilter()
        _mobWindow = _boundLauncher
        If _mobWindow Is Nothing Then
            _mobWindow = _sessions.Values.Select(Function(game) game._boundLauncher).
                FirstOrDefault(Function(window) window.Handle = _target.Handle AndAlso window.Pid = _target.ProcessId)
        End If
        If _mobWindow Is Nothing Then
            Dim kind As New StringBuilder(96)
            If MobWindowClass(_target.Handle, kind, kind.Capacity) > 0 AndAlso kind.ToString() = "Tantra Launcher" Then
                _mobWindow = New LauncherWindowNumbering.NumberedLauncher With {.Pid = _target.ProcessId, .Handle = _target.Handle}
            End If
        End If
        _mobSessionCharacter = ""
        _mobOwnerMismatch = False
        ResetMobEvidence()
    End Sub

    Private Sub ResetMobEvidence()
        _mobLootKey.Release()
        _mobGeneration += 1
        _lootTracker.Reset()
        _lootNoticeUntil = 0
        _mobReading = Nothing
        _mobStable = False
        _mobRetries = 0
        _nextMobAcquire = 0
        _blockedRetryAt = 0
        _nextMobRead = 0
        UpdateMobTargetReading("", "")
    End Sub

    Private Sub ReleaseMobCapture()
        Dim capture = _mobCapture
        _mobCapture = Nothing
        If capture Is Nothing Then Return
        If _mobTask Is Nothing OrElse _mobTask.IsCompleted Then
            capture.Dispose()
        Else
            _mobTask.ContinueWith(Sub(completed) capture.Dispose(), TaskScheduler.Default)
        End If
    End Sub

    Private ReadOnly Property MobFilterActive As Boolean
        Get
            Return _mobWindow IsNot Nothing AndAlso _settings.MobFilter.IsActive
        End Get
    End Property

    Private ReadOnly Property MobLootActive As Boolean
        Get
            Return _mobWindow IsNot Nothing AndAlso _settings.MobFilter.LootOnDeath
        End Get
    End Property

    Private Function PollMobTarget() As Boolean
        If _mobWindow Is Nothing Then Return False
        Dim updated = False
        Dim now = Environment.TickCount64
        If _mobTask IsNot Nothing AndAlso _mobTask.IsCompleted Then
            Dim task = _mobTask
            _mobTask = Nothing
            If _mobGeneration = _mobTaskGeneration Then
                ObserveMobTarget(If(task.IsCompletedSuccessfully, task.Result, Nothing), now)
                updated = True
            End If
            If task.IsFaulted Then Diagnostics.Debug.WriteLine(task.Exception.GetBaseException().Message)
        ElseIf _mobTask Is Nothing AndAlso now >= _nextMobRead Then
            Dim window = _mobWindow
            If _mobCapture Is Nothing Then _mobCapture = New BackgroundPixelCapture(window.Handle, window.Pid)
            Dim capture = _mobCapture
            Dim hud = If(_observedHud Is Nothing, Rectangle.Empty, _observedHud.Frame.CapturedArea)
            _nextMobRead = now + If(MobLootActive, LootReadIntervalMs, MobReadIntervalMs)
            _mobTaskGeneration = _mobGeneration
            _mobTask = Task.Run(Function() MobTargetReader.Capture(window, capture, hud))
        End If
        Dim status As String = Nothing
        Dim decision = CurrentMobDecision(now, status)
        Dim name = If(_mobReading IsNot Nothing AndAlso now - _mobReading.CapturedAt <= MobReadingLifetimeMs, _mobReading.Name, "")
        If Not MobFilterActive Then status = "Target filter off"
        If MobLootActive Then
            If _mobLootKey.Holding Then
                status = PickupStatus()
            ElseIf now < _lootNoticeUntil Then
                status &= $" · Sent F (1.5 s) for {_lastLoot}"
            ElseIf name <> "" AndAlso _mobReading.IsCombatTarget AndAlso _mobReading.HealthPixels.HasValue Then
                status &= $" · Mob HP {Math.Ceiling(_mobReading.HealthPixels.Value * 100.0 / MobTargetReader.HealthWidth)}%"
            Else
                status &= " · Waiting for mob HP"
            End If
        End If
        UpdateMobTargetReading(name, status)
        If decision = MobDecision.Attack Then
            _mobRetries = 0
            _nextMobAcquire = 0
        End If
        Return updated
    End Function

    Private Sub ObserveMobTarget(reading As MobTargetReading, now As Long)
        Dim previous = _mobReading
        _mobReading = Nothing
        _mobStable = False
        If reading Is Nothing OrElse reading.CapturedAt <= 0 OrElse reading.CapturedAt > now OrElse now - reading.CapturedAt > MobReadingLifetimeMs Then Return
        If KeyPresserSettings.IsCharacterName(reading.Character) Then _mobOwnerMismatch = Not MobCharacterMatches(reading.Character)
        If reading.State = MobTargetState.Unreadable OrElse Not MobCharacterMatches(reading.Character) Then Return
        _mobReading = reading
        _mobStable = previous IsNot Nothing AndAlso previous.CapturedAt < reading.CapturedAt AndAlso
            reading.CapturedAt - previous.CapturedAt <= MobReadingLifetimeMs AndAlso previous.State = reading.State AndAlso
            previous.Character = reading.Character AndAlso previous.HasHealthBar = reading.HasHealthBar AndAlso
            (previous.Name = reading.Name OrElse (MobTargetFilter.IsAvaraKara(previous.Name) AndAlso MobTargetFilter.IsAvaraKara(reading.Name) AndAlso
                _settings.MobFilter.IsBlockedName(reading.Name)))
        If _mobStable Then
            _mobSessionCharacter = reading.Character
        Else
            ' Confirm any changed selection promptly, including the first allowed target after E.
            _nextMobRead = Math.Min(_nextMobRead, now + MobConfirmIntervalMs)
        End If
    End Sub

    Private Function MobCharacterMatches(name As String) As Boolean
        Return KeyPresserSettings.IsCharacterName(name) AndAlso (_confirmedWindowName = "" OrElse name = _confirmedWindowName) AndAlso
            (_boundLauncher Is Nothing OrElse _settings.ExpectedCharacterName = "" OrElse name = _settings.ExpectedCharacterName) AndAlso
            (_mobSessionCharacter = "" OrElse name = _mobSessionCharacter)
    End Function

    Private Function MobWindowReady() As Boolean
        Return _running AndAlso _target IsNot Nothing AndAlso _mobWindow IsNot Nothing AndAlso _target.Handle = _mobWindow.Handle AndAlso
            _target.ProcessId = _mobWindow.Pid AndAlso Not _mobOwnerMismatch AndAlso
            (_confirmedWindowName = "" OrElse MobCharacterMatches(_confirmedWindowName)) AndAlso
            Not _deathEpisode.Confirmed AndAlso Not _disconnectActive AndAlso (_map Is Nothing OrElse Not _map.BlocksCombat) AndAlso
            Not NativeMethods.IsIconic(_target.Handle) AndAlso KeyPresserInput.BackgroundReceiver(_target.Handle, _target.ProcessId) = _target.Handle
    End Function

    Private Function CurrentMobDecision(now As Long, ByRef status As String) As MobDecision
        Dim reading = _mobReading
        If Not MobWindowReady() Then
            status = "Waiting for this character's game window"
            Return MobDecision.Unavailable
        End If
        If reading Is Nothing OrElse Not MobCharacterMatches(reading.Character) OrElse
            reading.CapturedAt > now OrElse now - reading.CapturedAt > MobReadingLifetimeMs Then
            status = "Waiting for a readable living character and target panel"
            Return MobDecision.Wait
        End If
        If Not _mobStable Then
            status = "Confirming target"
            Return MobDecision.Wait
        End If
        If reading.State = MobTargetState.Blank Then
            status = "No target selected"
        ElseIf _settings.MobFilter.IsBlockedName(reading.Name) Then
            status = If(CanUseAcquisitionKey(), "Blocked target · retargeting with E", "Blocked target · enable E under Repeat keys")
            Return MobDecision.Blocked
        ElseIf Not reading.IsCombatTarget OrElse If(_workspace, Me)._sessions.Values.Any(
                Function(game) String.Equals(game._confirmedWindowName, reading.Name, StringComparison.OrdinalIgnoreCase)) Then
            status = "Skipping a friendly or noncombat target"
        ElseIf Not _settings.MobFilter.AllowsName(reading.Name) Then
            status = "Skipping target under this character's rules"
        ElseIf now - reading.CapturedAt > MobReadIntervalMs OrElse _mobTask IsNot Nothing Then
            status = "Refreshing target before attacking"
            Return MobDecision.Wait
        Else
            status = "Attack skills allowed"
            Return MobDecision.Attack
        End If
        Return MobDecision.Acquire
    End Function

    Private Function CanUseAcquisitionKey() As Boolean
        Return _schedule IsNot Nothing AndAlso _schedule.IsScheduled("E")
    End Function

    Private Sub MobSelectionChanged(now As Long)
        ' A capture already in flight belongs to the previous selection, irrespective of its completion time.
        _mobGeneration += 1
        _lootTracker.Reset()
        _mobReading = Nothing
        _mobStable = False
        _nextMobRead = now + 150
        UpdateMobTargetReading("", "Selecting the next target")
    End Sub

    Private Function PickupStatus() As String
        Return $"Holding F (1.5 s) for {_lastLoot} · Retargeting paused"
    End Function

    Private Function CanHoldMobLoot() As Boolean
        Return MobLootActive AndAlso Not _pauseRepeats AndAlso Not GroupPaused AndAlso Not LoginPending AndAlso
            Not FreezePending AndAlso Not _unresponsive AndAlso MobWindowReady()
    End Function

    Private Function WaitForMobLoot() As Boolean
        If _mobLootKey.Holding Then Return True
        If Not MobLootActive OrElse _mobReading Is Nothing Then Return False
        If _mobReading.State = MobTargetState.Named AndAlso Not _settings.MobFilter.AllowsName(_mobReading.Name) Then Return False
        Return _lootTracker.WaitBeforeRetarget(Environment.TickCount64, _mobTask IsNot Nothing, _mobReading)
    End Function

    Private Function CheckMobLoot() As Boolean
        Dim reading = _mobReading, now = Environment.TickCount64
        If reading Is Nothing OrElse Not CanHoldMobLoot() OrElse Not MobCharacterMatches(reading.Character) OrElse
            now < reading.CapturedAt OrElse now - reading.CapturedAt > MobReadingLifetimeMs OrElse
            (reading.State = MobTargetState.Named AndAlso If(_workspace, Me)._sessions.Values.Any(
                Function(game) String.Equals(game._confirmedWindowName, reading.Name, StringComparison.OrdinalIgnoreCase))) Then
            _lootTracker.Reset()
            Return True
        End If
        Dim defeated = _lootTracker.Observe(reading)
        If defeated = "" Then Return True
        If Not SendConfiguredKey("F", holdForLoot:=True) Then Return False
        _lastLoot = defeated
        _lootNoticeUntil = now + MobLootKey.HoldMs + 1500
        UpdateMobTargetReading(reading.Name, PickupStatus())
        Return True
    End Function

    Private Function TryAcquireMob(now As Long) As Boolean
        If now < _nextMobAcquire Then Return True
        If Not SendConfiguredKey("E") Then Return False
        _mobRetries = Math.Min(3, _mobRetries + 1)
        _nextMobAcquire = now + If(_mobRetries < 3, 1200L, 5000L)
        Return True
    End Function

    ' A blocked attack stays due. Charge only E, so its normal timer cannot immediately
    ' change the target again and the skill can fire after two new, allowed readings.
    Private Function SkipBlockedMob(wall As Long, paused As String()) As Boolean
        If wall < _blockedRetryAt OrElse _pauseRepeats OrElse _mobLootKey.Holding OrElse (paused IsNot Nothing AndAlso paused.Contains("E")) OrElse
            Not CanUseAcquisitionKey() Then Return True
        If Not SendConfiguredKey("E") Then Return False
        _schedule.RecordPress("E", _clock.ElapsedMilliseconds)
        _sentRepeat = True
        _blockedRetryAt = Environment.TickCount64 + BlockedRetryMs
        Return True
    End Function

    Private Function PrepareMobRepeats(now As Long, ByRef paused As String(), updated As Boolean) As Boolean
        ' With both name lists off there is no CurrentMobDecision safety check.
        ' Cancelling F on disconnect or character change must not release a queued E.
        If MobLootActive AndAlso Not MobFilterActive AndAlso Not CanHoldMobLoot() Then Return False
        If WaitForMobLoot() Then paused = If(paused, Array.Empty(Of String)()).Append("E").ToArray()
        If Not MobFilterActive Then Return True
        Dim status As String = Nothing, wall = Environment.TickCount64
        Dim action = CurrentMobDecision(wall, status)
        Dim locked = _settings.MobFilter.LockRetarget
        Dim reserved = If(paused, Array.Empty(Of String)())
        If action = MobDecision.Attack Then
            ' A new skill must not reuse an earlier tick's approval if the target just changed.
            If Not updated AndAlso _schedule.NextDueKey(now, reserved.Append("E").Append("F").ToArray()) IsNot Nothing Then
                _nextMobRead = 0
                action = MobDecision.Wait
            Else
                ' Waiting skills get the first safe selection before another due E.
                If Not locked OrElse _blockedRetryAt <> 0 Then paused = reserved.Append("E").ToArray()
                _blockedRetryAt = 0
                Return True
            End If
        End If

        If action = MobDecision.Blocked Then
            If (_blockedRetryAt <> 0 OrElse _schedule.NextDueKey(now, reserved.Append("F").ToArray()) IsNot Nothing) AndAlso
                Not SkipBlockedMob(wall, reserved) Then Return False
        ElseIf Not locked AndAlso action = MobDecision.Acquire AndAlso wall >= _blockedRetryAt AndAlso wall >= _nextMobAcquire AndAlso
            Not reserved.Contains("E") AndAlso CanUseAcquisitionKey() AndAlso _schedule.NextDueKey(now, reserved.Append("F").ToArray()) IsNot Nothing Then
            If Not TryAcquireMob(wall) Then Return False
        End If

        ' Keep loot available. A blocked skip owns E until the new selection has time to settle.
        Dim allowE = locked AndAlso action <> MobDecision.Unavailable AndAlso action <> MobDecision.Blocked AndAlso wall >= _blockedRetryAt
        paused = reserved.Concat(KeyPresserSettings.SupportedKeys.Where(Function(key) key <> "F" AndAlso (key <> "E" OrElse Not allowE))).ToArray()
        Return True
    End Function

    Private Function SendMobTextKey(key As String) As Boolean
        If key = "E" AndAlso WaitForMobLoot() Then Return True
        If Not MobFilterActive OrElse key = "F" OrElse
            {_settings.HealthPixel, _settings.ManaPixel, _settings.CriticalPixel}.Concat(_settings.BuffRules()).
                Any(Function(rule) rule.Enabled AndAlso rule.Key = key) Then Return SendConfiguredKey(key)
        Dim status As String = Nothing, now = Environment.TickCount64
        Dim action = CurrentMobDecision(now, status)
        If key = "E" Then
            If now < _blockedRetryAt Then Return True
            If _settings.MobFilter.LockRetarget Then Return action = MobDecision.Unavailable OrElse SendConfiguredKey("E")
            If action = MobDecision.Blocked Then Return SendConfiguredKey("E")
            If action = MobDecision.Acquire AndAlso now >= _nextMobAcquire Then Return TryAcquireMob(now)
            Return True
        End If
        If action = MobDecision.Blocked Then Return SkipBlockedMob(now, ReservedKeys(_clock.ElapsedMilliseconds))
        Return action <> MobDecision.Attack OrElse SendConfiguredKey(key)
    End Function
End Class
