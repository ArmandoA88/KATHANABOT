Imports System.Runtime.InteropServices
Imports System.Text

Partial Public Class SimpleKeyPresserForm
    Private Enum MobDecision
        Unavailable
        Wait
        Acquire
        Attack
    End Enum

    Private Const MobReadIntervalMs As Long = 220
    Private Const MobReadingLifetimeMs As Long = 650
    Private _mobWindow As LauncherWindowNumbering.NumberedLauncher
    Private _mobTask As Task(Of MobTargetReading)
    Private _mobCapture As BackgroundPixelCapture
    Private _mobGeneration As Long
    Private _mobTaskGeneration As Long
    Private _nextMobRead As Long
    Private _nextMobAcquire As Long
    Private _mobRetries As Integer
    Private _mobReading As MobTargetReading
    Private _mobStable As Boolean
    Private _mobSessionCharacter As String
    Private _mobOwnerMismatch As Boolean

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
        _mobGeneration += 1
        _mobReading = Nothing
        _mobStable = False
        _mobRetries = 0
        _nextMobAcquire = 0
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

    Private Sub PollMobTarget()
        If _mobWindow Is Nothing Then Return
        Dim now = Environment.TickCount64
        If _mobTask IsNot Nothing AndAlso _mobTask.IsCompleted Then
            Dim task = _mobTask
            _mobTask = Nothing
            If _mobGeneration = _mobTaskGeneration Then
                ObserveMobTarget(If(task.IsCompletedSuccessfully, task.Result, Nothing), now)
            End If
            If task.IsFaulted Then Diagnostics.Debug.WriteLine(task.Exception.GetBaseException().Message)
        End If
        If _mobTask Is Nothing AndAlso now >= _nextMobRead Then
            Dim window = _mobWindow
            If _mobCapture Is Nothing Then _mobCapture = New BackgroundPixelCapture(window.Handle, window.Pid)
            Dim capture = _mobCapture
            Dim hud = If(_observedHud Is Nothing, Rectangle.Empty, _observedHud.Frame.CapturedArea)
            _nextMobRead = now + MobReadIntervalMs
            _mobTaskGeneration = _mobGeneration
            _mobTask = Task.Run(Function() MobTargetReader.Capture(window, capture, hud))
        End If
        Dim status As String = Nothing
        Dim decision = CurrentMobDecision(now, status)
        Dim name = If(_mobReading IsNot Nothing AndAlso now - _mobReading.CapturedAt <= MobReadingLifetimeMs, _mobReading.Name, "")
        UpdateMobTargetReading(name, If(MobFilterActive, status, "Target filter off"))
        If decision = MobDecision.Attack Then _mobRetries = 0
    End Sub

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
            previous.Character = reading.Character AndAlso previous.Name = reading.Name AndAlso previous.HasHealthBar = reading.HasHealthBar
        If _mobStable Then _mobSessionCharacter = reading.Character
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
        ElseIf Not reading.IsCombatTarget OrElse If(_workspace, Me)._sessions.Values.Any(
                Function(game) String.Equals(game._confirmedWindowName, reading.Name, StringComparison.OrdinalIgnoreCase)) Then
            status = "Skipping a friendly or noncombat target"
        ElseIf Not _settings.MobFilter.AllowsName(reading.Name) Then
            status = "Skipping target under this character's rules"
        Else
            status = "Attack skills allowed"
            Return MobDecision.Attack
        End If
        Return MobDecision.Acquire
    End Function

    Private Function CanUseAcquisitionKey() As Boolean
        Return _settings.EffectiveRepeatRules().Any(Function(rule) rule.Key = "E" AndAlso rule.Enabled)
    End Function

    Private Sub MobSelectionChanged(now As Long)
        ' A capture already in flight belongs to the previous selection, irrespective of its completion time.
        _mobGeneration += 1
        _mobReading = Nothing
        _mobStable = False
        _nextMobRead = now + 150
        UpdateMobTargetReading("", "Selecting the next target")
    End Sub

    Private Function TryAcquireMob(now As Long) As Boolean
        If now < _nextMobAcquire Then Return True
        If Not SendConfiguredKey("E") Then Return False
        _mobRetries = Math.Min(3, _mobRetries + 1)
        _nextMobAcquire = now + If(_mobRetries < 3, 1200L, 5000L)
        Return True
    End Function

    Private Function PrepareMobRepeats(now As Long, ByRef paused As String()) As Boolean
        If Not MobFilterActive Then Return True
        Dim status As String = Nothing, wall = Environment.TickCount64
        Dim action = CurrentMobDecision(wall, status)
        If _settings.MobFilter.LockRetarget Then
            ' The ordinary repeat schedule owns E, including its deadline. Target OCR gates attacks only.
            If action <> MobDecision.Attack Then
                Dim allowE = action <> MobDecision.Unavailable
                Dim blockedAttacks = KeyPresserSettings.SupportedKeys.Where(Function(key) key <> "F" AndAlso (key <> "E" OrElse Not allowE))
                paused = If(paused, Array.Empty(Of String)()).Concat(blockedAttacks).ToArray()
            End If
            Return True
        End If
        If action = MobDecision.Acquire AndAlso wall >= _nextMobAcquire AndAlso (paused Is Nothing OrElse Not paused.Contains("E")) AndAlso CanUseAcquisitionKey() AndAlso
            _schedule.NextDueKey(now, If(paused, Array.Empty(Of String)()).Append("F").ToArray()) IsNot Nothing Then
            If Not TryAcquireMob(wall) Then Return False
        End If
        ' E changes selection. It must never precede attacks using evidence for the old target.
        Dim blocked = If(action = MobDecision.Attack, {"E"}, KeyPresserSettings.SupportedKeys.Where(Function(key) key <> "F").ToArray())
        paused = If(paused, Array.Empty(Of String)()).Concat(blocked).ToArray()
        Return True
    End Function

    Private Function SendMobTextKey(key As String) As Boolean
        If Not MobFilterActive OrElse key = "F" OrElse
            {_settings.HealthPixel, _settings.ManaPixel, _settings.CriticalPixel}.Concat(_settings.BuffRules()).
                Any(Function(rule) rule.Enabled AndAlso rule.Key = key) Then Return SendConfiguredKey(key)
        Dim status As String = Nothing, now = Environment.TickCount64
        Dim action = CurrentMobDecision(now, status)
        If key = "E" Then
            If _settings.MobFilter.LockRetarget Then Return action = MobDecision.Unavailable OrElse SendConfiguredKey("E")
            If action = MobDecision.Acquire AndAlso now >= _nextMobAcquire Then Return TryAcquireMob(now)
            Return True
        End If
        Return action <> MobDecision.Attack OrElse SendConfiguredKey(key)
    End Function
End Class
