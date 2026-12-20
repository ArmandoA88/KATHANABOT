Imports SlotPoint = System.Drawing.Point

' One short inspection per numbered client. Never issue a second I or drag on
' the assumption that a previously posted input reached the game.
Friend NotInheritable Class ManaRefillCheck
    Friend Const NoStock As String = "No matching blue mana bottles in visible inventory."
    Friend Const Failed As String = "Mana refill failed. Check slot 10 and restart this bot to retry."
    Friend Const Occupied As String = "Mana slot 10 is occupied or unclear. Left unchanged."
    Friend ReadOnly Property Adjusting As Boolean
    Friend ReadOnly Property Attempts As Integer
    Friend ReadOnly Property OpenedInventory As Boolean
    Friend ReadOnly Property HpSlot As Integer
    Friend ReadOnly Property OutOfStock As Boolean
    Friend ReadOnly Property Potion As String
    Private ReadOnly _slot As Integer

    ' Key 0 is mana on shortcut 10. HP uses the selected health rule's number key.
    Friend Sub New(Optional hpSlot As Integer = 0)
        If hpSlot < 0 OrElse hpSlot > 9 Then Throw New ArgumentOutOfRangeException(NameOf(hpSlot))
        Me.HpSlot = hpSlot
        Potion = If(hpSlot = 0, "Mana", "HP")
        _slot = If(hpSlot = 0, 10, hpSlot)
    End Sub

    Private Shared Function SameGrid(a As ManaSlotReading, b As ManaSlotReading) As Boolean
        Return a.Inventory = b.Inventory AndAlso a.ExtraInventory = b.ExtraInventory
    End Function

    Friend Async Function RunAsync(settings As KeyPresserSettings, previousAttempts As Integer,
                                   read As Func(Of Task(Of ManaSlotReading)), toggle As Func(Of Boolean),
                                   drag As Func(Of SlotPoint, Task(Of Boolean)),
                                   Optional toggleExtra As Func(Of SlotPoint, Boolean) = Nothing) As Task(Of String)
        _Attempts = previousAttempts
        Dim hp = HpSlot <> 0
        Dim maxAttempts = If(hp, settings.HpRefillMaxAttempts, settings.ManaRefillMaxAttempts)
        Dim canOpen = If(hp, settings.HpRefillOpenInventory, settings.ManaRefillOpenInventory)
        Dim restore = If(hp, settings.HpRefillRestoreInventory, settings.ManaRefillRestoreInventory)
        Dim opened As ManaSlotReading = Nothing
        Dim previous As ManaSlotReading = Nothing
        Dim expandedFrom As ManaSlotReading = Nothing
        Dim waitingForExtra = 0
        Dim emptyCount = 0, waitingForOpen = 0
        Dim message = ""
        Dim sample As ManaSlotReading
        Do
            sample = Await read()
            If sample Is Nothing Then Return Nothing
            If waitingForExtra > 0 Then
                ' A single, verified II click may add a second grid below this exact bag.
                If sample.Inventory <> expandedFrom.Inventory Then Return Nothing
                If sample.ExtraInventory.IsEmpty Then
                    waitingForExtra -= 1
                    If waitingForExtra > 0 Then Continue Do
                    message = $"{Potion} refill could not confirm inventory II."
                    Exit Do
                End If
                waitingForExtra = 0
                If opened IsNot Nothing Then opened = sample
            End If
            If opened IsNot Nothing AndAlso Not SameGrid(sample, opened) Then Return Nothing
            If expandedFrom IsNot Nothing AndAlso (sample.Inventory <> expandedFrom.Inventory OrElse
                sample.ExtraInventory.IsEmpty) Then Return Nothing
            If waitingForOpen > 0 Then
                If sample.Inventory.IsEmpty Then
                    waitingForOpen -= 1
                    If waitingForOpen = 0 Then Return $"{Potion} refill could not confirm inventory opening."
                    Continue Do
                End If
                opened = sample
                waitingForOpen = 0
            End If

            If sample.Slot = ManaSlotState.Bottle Then
                _Attempts = 0
                Exit Do
            End If
            If sample.Slot <> ManaSlotState.Empty Then
                message = If(hp, $"HP slot {_slot} is occupied or unclear. Left unchanged.", Occupied)
                Exit Do
            End If
            If previous IsNot Nothing AndAlso Not SameGrid(previous, sample) Then Return Nothing
            emptyCount += 1
            Dim stableBottle = previous IsNot Nothing AndAlso previous.Bottle.Equals(sample.Bottle) AndAlso
                previous.BottleKind = sample.BottleKind
            Dim stableTab = previous IsNot Nothing AndAlso sample.ExtraTab.HasValue AndAlso
                sample.ExtraTab.Equals(previous.ExtraTab)
            previous = sample
            If emptyCount < 3 OrElse Not stableBottle Then
                If emptyCount >= 5 Then Return $"{Potion} refill waiting for a stable inventory."
                Continue Do
            End If
            If _Attempts >= maxAttempts Then
                message = If(hp, $"HP refill failed. Check slot {_slot} and restart this bot to retry.", Failed)
                Exit Do
            End If
            _Adjusting = True
            If sample.Inventory.IsEmpty Then
                If Not canOpen Then Return $"Open inventory to refill {Potion} slot {_slot}."
                If Not toggle() Then Return $"{Potion} refill could not open inventory."
                _OpenedInventory = True
                waitingForOpen = 5
                previous = Nothing
                emptyCount = 0
                Continue Do
            End If
            If Not sample.Bottle.HasValue Then
                If sample.ExtraInventory.IsEmpty AndAlso sample.ExtraTab.HasValue Then
                    If Not canOpen OrElse toggleExtra Is Nothing Then Return $"Open inventory II to check {Potion} stock."
                    If Not stableTab Then Return Nothing
                    If Not toggleExtra(sample.ExtraTab.Value) Then Return $"{Potion} refill could not open inventory II."
                    _OpenedInventory = True
                    expandedFrom = sample
                    waitingForExtra = 5
                    previous = Nothing
                    emptyCount = 0
                    Continue Do
                End If
                _OutOfStock = True
                If sample.ExtraInventory.IsEmpty Then
                    message = If(hp, $"No matching red HP potions in visible inventory for slot {_slot}.", NoStock)
                Else
                    message = If(hp, $"No matching red HP potions in inventory I or II for slot {_slot}.",
                                     "No matching blue mana bottles in inventory I or II.")
                End If
                Exit Do
            End If

            _Attempts += 1
            If Not Await drag(sample.Bottle.Value) Then Return $"{Potion} refill interrupted. Check slot {_slot}."
            ' Confirm the result on a new frame. Another attempt requires
            ' three fresh empty readings on the same inventory layout.
            emptyCount = 0
        Loop
        If restore Then
            ' I closes both grids. If the player had the main inventory open,
            ' only collapse the extra grid we opened, using a fresh button match.
            If opened IsNot Nothing Then
                If Not toggle() Then message = (message & " Could not restore inventory visibility.").Trim()
            ElseIf expandedFrom IsNot Nothing AndAlso Not sample.ExtraInventory.IsEmpty AndAlso
                sample.ExtraTab.Equals(expandedFrom.ExtraTab) Then
                If Not toggleExtra(sample.ExtraTab.Value) Then message = (message & " Could not close inventory II.").Trim()
            End If
        End If
        Return message
    End Function
End Class

' HP and mana share the inventory and pointer, but a failure or depleted
' supply of one potion must never put the other one on cooldown.
Friend NotInheritable Class PotionRefillSchedule
    Friend Notice As String = ""
    Friend NextCheckAt, CooldownUntil As Long
    Friend FailedDrags As Integer
    Private _recentKeys As Integer
    Private _lastAttempt As Long
    Private _lastLevel As Integer?

    Friend Function Due(now As Long) As Boolean
        Return now >= NextCheckAt AndAlso now >= CooldownUntil
    End Function

    Friend Sub NoteAttempt(now As Long, level As Integer?)
        If now - _lastAttempt > 30000 OrElse (_lastLevel.HasValue AndAlso level.HasValue AndAlso
            level.Value > _lastLevel.Value) Then _recentKeys = 0
        _lastAttempt = now
        _lastLevel = level
        _recentKeys += 1
        If _recentKeys >= 2 Then
            _recentKeys = 0
            NextCheckAt = now
        End If
    End Sub
End Class

Partial Public Class SimpleKeyPresserForm
    Private _manaRefill As New PotionRefillSchedule()
    Private _hpRefill As New PotionRefillSchedule()
    Private _potionCheck As ManaRefillCheck
    Private _potionDragActive As Boolean

    Private Sub ResetManaRefill()
        If _potionCheck?.HpSlot = 0 Then _potionCheck = Nothing
        _manaRefill = New PotionRefillSchedule()
    End Sub

    Private Sub ResetHpRefill()
        If _potionCheck?.HpSlot > 0 Then _potionCheck = Nothing
        _hpRefill = New PotionRefillSchedule()
    End Sub

    Private Sub ResetPotionRefills()
        ResetManaRefill()
        ResetHpRefill()
    End Sub

    Private ReadOnly Property HpRefillRule As PixelTriggerRule
        Get
            Return If(_settings.HpRefillUseHealth, _settings.HealthPixel, _settings.CriticalPixel)
        End Get
    End Property

    Private Sub NotePotionAttempt(rule As PixelTriggerRule, heal As Boolean)
        If heal Then
            If _settings.AutoRefillHpSlot AndAlso rule.Key = HpRefillRule.Key Then
                _hpRefill.NoteAttempt(Environment.TickCount64, _healthPercent)
            End If
        ElseIf _settings.AutoRefillManaSlot Then
            _manaRefill.NoteAttempt(Environment.TickCount64, _manaPercent)
        End If
    End Sub

    Private Function CanRefillPotion(owner As String, hpSlot As Integer) As Boolean
        If hpSlot = 0 Then
            If Not _settings.AutoRefillManaSlot OrElse Not _settings.ManaPixel.Enabled OrElse _settings.ManaPixel.Key <> "0" Then Return False
        ElseIf hpSlot < 1 OrElse Not _settings.AutoRefillHpSlot OrElse KeyPresserSettings.HpRefillSlot(HpRefillRule) <> hpSlot Then
            Return False
        End If
        Return _wasReady AndAlso CanSendPotionInput(owner) AndAlso Not _map.BlocksCombat
    End Function

    Private Function CanSendPotionInput(owner As String) As Boolean
        If Not _running OrElse _boundLauncher Is Nothing OrElse _target Is Nothing OrElse
            IsDisposed OrElse Disposing OrElse _target.Handle <> _boundLauncher.Handle OrElse _target.ProcessId <> _boundLauncher.Pid OrElse
            _workspace._sessions.GetValueOrDefault(_boundLauncher.Number) IsNot Me OrElse
            Not KeyPresserSettings.IsCharacterName(owner) OrElse _confirmedWindowName <> owner OrElse
            (_settings.ExpectedCharacterName <> "" AndAlso _settings.ExpectedCharacterName <> owner) OrElse
            (_characterName <> "" AndAlso _characterName <> owner) Then Return False
        Return Not (GroupPaused OrElse _pauseRepeats OrElse _pickingPixel OrElse LoginPending OrElse FreezePending OrElse
            _unresponsive OrElse _disconnectActive OrElse _deathEpisode.Confirmed OrElse
            _workspace._livePage.ControlledSlot = _boundLauncher.Number OrElse KeyPresserInput.IsModifierPressed()) AndAlso
            (_settings.BackgroundMode OrElse KeyPresserInput.IsTargetForeground(_target.Handle, _target.ProcessId)) AndAlso
            KeyPresserInput.BackgroundReceiver(_target.Handle, _target.ProcessId) = _target.Handle
    End Function

    Private Function DuePotionSlot(now As Long) As Integer
        Dim manaDue = _settings.AutoRefillManaSlot AndAlso _settings.ManaPixel.Enabled AndAlso
            _settings.ManaPixel.Key = "0" AndAlso _manaRefill.Due(now)
        If _settings.AutoRefillHpSlot AndAlso _hpRefill.Due(now) Then
            Dim slot = KeyPresserSettings.HpRefillSlot(HpRefillRule)
            If slot < 1 Then
                Dim rule = If(_settings.HpRefillUseHealth, "Health", "Critical health")
                _hpRefill.Notice = $"HP refill paused. Enable {rule} with a number key from 1 to 9."
                _hpRefill.CooldownUntil = now + 1000
            ElseIf Not manaDue OrElse _hpRefill.NextCheckAt <= _manaRefill.NextCheckAt Then
                Return slot
            End If
        End If
        Return If(manaDue, 0, -1)
    End Function

    Private Function CheckPotionRefill() As Boolean
        If _potionDragActive Then Return True
        If _potionCheck IsNot Nothing Then Return _potionCheck.Adjusting
        If Not _running OrElse Not _wasReady OrElse _boundLauncher Is Nothing Then Return False
        Dim now = Environment.TickCount64
        Dim slot = DuePotionSlot(now)
        If slot < 0 Then Return False
        Dim schedule = If(slot = 0, _manaRefill, _hpRefill)
        schedule.CooldownUntil = now + 1000
        Dim owner = _confirmedWindowName
        If Not CanRefillPotion(owner, slot) OrElse NativeMethods.IsIconic(_target.Handle) Then Return False
        schedule.NextCheckAt = now + If(slot = 0, _settings.ManaRefillIntervalSeconds, _settings.HpRefillIntervalSeconds) * 1000L
        schedule.CooldownUntil = now + 2500
        _potionCheck = New ManaRefillCheck(slot)
        InspectPotionSlot(_potionCheck, schedule, owner)
        Return False
    End Function

    Private Async Sub InspectPotionSlot(check As ManaRefillCheck, schedule As PotionRefillSchedule, owner As String)
        Dim window = _boundLauncher
        Try
            Dim plan = _map.DisplayPlan()
            Dim destination = ManaSlotReader.DestinationFor(check.HpSlot)
            If destination.IsEmpty Then Return
            Using input As New PreviewInput(window), capture As New BackgroundPixelCapture(window.Handle, window.Pid)
                Dim ready As Func(Of Boolean) = Function() _potionCheck Is check AndAlso CanRefillPotion(owner, check.HpSlot) AndAlso input.Ready(MapNavigator.GameSize)
                Dim first = True
                Dim read As Func(Of Task(Of ManaSlotReading)) =
                    Async Function()
                        If Not first Then Await Task.Delay(220)
                        first = False
                        If Not ready() Then Return Nothing
                        Dim started = Environment.TickCount64
                        Dim sample = Await Task.Run(Function()
                            Dim frame = CharacterNameReader.CaptureRegion(capture, New Rectangle(SlotPoint.Empty, MapNavigator.GameSize), MapNavigator.GameSize)
                            Return ManaSlotReader.Inspect(frame, owner, plan, check.HpSlot)
                        End Function)
                        If Not ready() OrElse Environment.TickCount64 - started > 1200 Then Return Nothing
                        Return sample
                    End Function
                Dim toggle As Func(Of Boolean) =
                    Function()
                        Dim reason As String = Nothing
                        If Not ready() OrElse Not KeyPresserInput.TryPressBackgroundKey(window.Handle, window.Pid,
                            CUInt(Keys.I), reason, expectedReceiver:=window.Handle) Then Return False
                        _oroWaitFrom = Environment.TickCount64
                        Return True
                    End Function
                Dim drag As Func(Of SlotPoint, Task(Of Boolean)) =
                    Async Function(source)
                        _potionDragActive = True
                        Try
                            Return Await ManaSlotDrag.TryDragAsync(window, source, destination, ready)
                        Finally
                            _potionDragActive = False
                        End Try
                    End Function
                Dim toggleExtra As Func(Of SlotPoint, Boolean) =
                    Function(point)
                        Return ready() AndAlso KeyPresserInput.TryClickBackground(window.Handle, window.Pid, point)
                    End Function
                Dim notice = Await check.RunAsync(_settings, schedule.FailedDrags, read, toggle, drag, toggleExtra)
                If _potionCheck IsNot check Then Return
                If notice IsNot Nothing Then schedule.Notice = notice
                If check.OutOfStock AndAlso check.OpenedInventory Then schedule.CooldownUntil = Environment.TickCount64 + 60000
            End Using
        Catch ex As Exception
            If _potionCheck Is check Then schedule.Notice = check.Potion & " refill unavailable. " & ex.Message
        Finally
            If _potionCheck Is check Then
                schedule.FailedDrags = check.Attempts
                _potionCheck = Nothing
            End If
        End Try
    End Sub
End Class
