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

    Private Shared Function SameGrid(a As ManaSlotReading, b As ManaSlotReading) As Boolean
        Return a.Inventory = b.Inventory AndAlso a.ExtraInventory = b.ExtraInventory
    End Function

    Friend Async Function RunAsync(settings As KeyPresserSettings, previousAttempts As Integer,
                                   read As Func(Of Task(Of ManaSlotReading)), toggle As Func(Of Boolean),
                                   drag As Func(Of SlotPoint, Task(Of Boolean))) As Task(Of String)
        _Attempts = previousAttempts
        Dim opened As ManaSlotReading = Nothing
        Dim previous As ManaSlotReading = Nothing
        Dim emptyCount = 0, waitingForOpen = 0
        Dim message = ""
        Do
            Dim sample = Await read()
            If sample Is Nothing Then Return Nothing
            If opened IsNot Nothing AndAlso Not SameGrid(sample, opened) Then Return Nothing
            If waitingForOpen > 0 Then
                If sample.Inventory.IsEmpty Then
                    waitingForOpen -= 1
                    If waitingForOpen = 0 Then Return "Mana refill could not confirm inventory opening."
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
                message = Occupied
                Exit Do
            End If
            If previous IsNot Nothing AndAlso Not SameGrid(previous, sample) Then Return Nothing
            emptyCount += 1
            Dim stableBottle = previous IsNot Nothing AndAlso previous.Bottle.Equals(sample.Bottle)
            previous = sample
            If emptyCount < 3 OrElse Not stableBottle Then
                If emptyCount >= 5 Then Return "Mana refill waiting for a stable inventory."
                Continue Do
            End If
            If _Attempts >= settings.ManaRefillMaxAttempts Then
                message = Failed
                Exit Do
            End If
            _Adjusting = True
            If sample.Inventory.IsEmpty Then
                If Not settings.ManaRefillOpenInventory Then Return "Open inventory to refill mana slot 10."
                If Not toggle() Then Return "Mana refill could not open inventory."
                _OpenedInventory = True
                waitingForOpen = 5
                previous = Nothing
                emptyCount = 0
                Continue Do
            End If
            If Not sample.Bottle.HasValue Then
                message = NoStock
                Exit Do
            End If

            _Attempts += 1
            If Not Await drag(sample.Bottle.Value) Then Return "Mana refill interrupted. Check slot 10."
            ' Confirm the result on a new frame. Another attempt requires
            ' three fresh empty readings on the same inventory layout.
            emptyCount = 0
        Loop
        If opened IsNot Nothing AndAlso settings.ManaRefillRestoreInventory AndAlso Not toggle() Then
            message = (message & " Could not restore inventory visibility.").Trim()
        End If
        Return message
    End Function
End Class

Partial Public Class SimpleKeyPresserForm
    Private _manaCheck As ManaRefillCheck
    Private _manaDragActive As Boolean
    Private _manaRefillNotice As String = ""
    Private _nextManaSlotAt, _manaSlotCooldown As Long
    Private _failedManaDrags, _recentManaKeys As Integer
    Private _lastManaAttempt As Long
    Private _lastManaLevel As Integer?

    Private Sub ResetManaRefill()
        _manaCheck = Nothing
        _manaRefillNotice = ""
        _nextManaSlotAt = 0
        _manaSlotCooldown = 0
        _failedManaDrags = 0
        _recentManaKeys = 0
        _lastManaLevel = Nothing
    End Sub

    Private Sub NoteManaAttempt()
        If Not _settings.AutoRefillManaSlot Then Return
        Dim now = Environment.TickCount64
        If now - _lastManaAttempt > 30000 OrElse (_lastManaLevel.HasValue AndAlso _manaPercent.HasValue AndAlso
            _manaPercent.Value > _lastManaLevel.Value) Then _recentManaKeys = 0
        _lastManaAttempt = now
        _lastManaLevel = _manaPercent
        _recentManaKeys += 1
        If _recentManaKeys >= 2 Then
            _recentManaKeys = 0
            _nextManaSlotAt = now
        End If
    End Sub

    Private ReadOnly Property ManaInventoryBusy As Boolean
        Get
            Return _manaCheck IsNot Nothing
        End Get
    End Property

    Private Function CanRefillMana(owner As String) As Boolean
        If Not _running OrElse Not _wasReady OrElse _boundLauncher Is Nothing OrElse _target Is Nothing OrElse
            IsDisposed OrElse Disposing OrElse Not _settings.AutoRefillManaSlot OrElse Not _settings.ManaPixel.Enabled OrElse
            _settings.ManaPixel.Key <> "0" OrElse _target.Handle <> _boundLauncher.Handle OrElse _target.ProcessId <> _boundLauncher.Pid OrElse
            _workspace._sessions.GetValueOrDefault(_boundLauncher.Number) IsNot Me OrElse
            Not KeyPresserSettings.IsCharacterName(owner) OrElse _confirmedWindowName <> owner OrElse
            (_settings.ExpectedCharacterName <> "" AndAlso _settings.ExpectedCharacterName <> owner) OrElse
            (_characterName <> "" AndAlso _characterName <> owner) Then Return False
        Return Not (GroupPaused OrElse _pauseRepeats OrElse _pickingPixel OrElse LoginPending OrElse FreezePending OrElse
            _unresponsive OrElse _disconnectActive OrElse _deathEpisode.Confirmed OrElse _map.BlocksCombat OrElse
            _workspace._livePage.ControlledSlot = _boundLauncher.Number OrElse KeyPresserInput.IsModifierPressed()) AndAlso
            (_settings.BackgroundMode OrElse KeyPresserInput.IsTargetForeground(_target.Handle, _target.ProcessId)) AndAlso
            KeyPresserInput.BackgroundReceiver(_target.Handle, _target.ProcessId) = _target.Handle
    End Function

    Private Function CheckManaRefill() As Boolean
        If _manaDragActive Then Return True
        If _manaCheck IsNot Nothing Then Return _manaCheck.Adjusting
        If _boundLauncher Is Nothing OrElse Not _settings.AutoRefillManaSlot Then Return False
        Dim now = Environment.TickCount64
        If now < _nextManaSlotAt OrElse now < _manaSlotCooldown Then Return False
        _manaSlotCooldown = now + 1000
        Dim owner = _confirmedWindowName
        If Not CanRefillMana(owner) OrElse NativeMethods.IsIconic(_target.Handle) Then Return False
        _nextManaSlotAt = now + _settings.ManaRefillIntervalSeconds * 1000L
        _manaSlotCooldown = now + 2500
        _manaCheck = New ManaRefillCheck()
        InspectManaSlot(_manaCheck, owner)
        Return False
    End Function

    Private Async Sub InspectManaSlot(check As ManaRefillCheck, owner As String)
        Dim window = _boundLauncher
        Try
            Dim plan = _map.DisplayPlan()
            Using input As New PreviewInput(window), capture As New BackgroundPixelCapture(window.Handle, window.Pid)
                Dim ready As Func(Of Boolean) = Function() _manaCheck Is check AndAlso CanRefillMana(owner) AndAlso input.Ready(MapNavigator.GameSize)
                Dim first = True
                Dim read As Func(Of Task(Of ManaSlotReading)) =
                    Async Function()
                        If Not first Then Await Task.Delay(220)
                        first = False
                        If Not ready() Then Return Nothing
                        Dim started = Environment.TickCount64
                        Dim sample = Await Task.Run(Function()
                            Dim frame = CharacterNameReader.CaptureRegion(capture, New Rectangle(SlotPoint.Empty, MapNavigator.GameSize), MapNavigator.GameSize)
                            Return ManaSlotReader.Inspect(frame, owner, plan)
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
                        _manaDragActive = True
                        Try
                            Return Await ManaSlotDrag.TryDragAsync(window, source, ManaSlotReader.Destination, ready)
                        Finally
                            _manaDragActive = False
                        End Try
                    End Function
                Dim notice = Await check.RunAsync(_settings, _failedManaDrags, read, toggle, drag)
                If _manaCheck IsNot check Then Return
                If notice IsNot Nothing Then _manaRefillNotice = notice
                If notice = ManaRefillCheck.NoStock AndAlso check.OpenedInventory Then _manaSlotCooldown = Environment.TickCount64 + 60000
            End Using
        Catch ex As Exception
            If _manaCheck Is check Then _manaRefillNotice = "Mana refill unavailable. " & ex.Message
        Finally
            If _manaCheck Is check Then
                _failedManaDrags = check.Attempts
                _manaCheck = Nothing
            End If
        End Try
    End Sub
End Class
