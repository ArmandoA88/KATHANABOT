Imports System.Threading

Partial Public Class SimpleKeyPresserForm
    ' Shared settings and ledger belong to the workspace. In-flight reads and scroll
    ' history belong to a particular verified character in one game window.
    Private _lootPage As LootPage
    Private _lootStore As LootStore
    Private _lootOptions As New LootOptions()
    Private _watchedLoot As LootItem() = {}
    Private _markedLoot As LootItem() = {}
    Private _lootActive, _autoHover As Boolean
    Private ReadOnly _bagScans As New Dictionary(Of String, LootBagScan)()
    Private _currentScan As LootBagScan
    Private _hoverBusy, _capturingTooltip As Boolean
    Private _bagInputBusy As Boolean
    Private _pendingDrop As BagDropRecovery
    Private _bagQuestion As Boolean
    Private _nextBagOpen, _nextBagCheck As Long
    Private _bagsVisible As Integer = -1
    Private _nextHover As Long
    Private Shared ReadOnly HoverWorkers As New SemaphoreSlim(2)
    Private _lootAlert As Label
    Private _lootAlertUntil As Long
    Private _valuableLootTracker As LootTracker
    Private _lootOwner As String = ""
    Private _lootTask As Task(Of String)
    Private _lootCapture As BackgroundPixelCapture
    Private _lootStarted, _nextLootRead As Long
    Private _lootSince As Long
    Private _lootArea As Rectangle
    Private Shared ReadOnly LootWorkers As New SemaphoreSlim(2)

    Private Sub LoadLoot()
        _lootStore = New LootStore(_settingsPath)
        Try
            ApplyLootSettings(_lootStore.Load())
            _lootPage.Initialize(_lootStore, _lootOptions)
        Catch ex As Exception
            _lootPage.LoadFailed(ex.Message)
        End Try
    End Sub

    Private Sub ApplyLootSettings(config As LootOptions)
        _lootOptions = config
        _watchedLoot = config.Items.ToArray()
        _lootActive = config.Track AndAlso (config.DropEnabled OrElse config.MinimumUpgrade > 0 OrElse config.EnabledItems().Length > 0)
        _autoHover = config.DropEnabled OrElse (config.Track AndAlso config.MinimumUpgrade > 0 AndAlso config.VerifyInventory AndAlso config.CheckTooltips)
        _markedLoot = If(config.VerifyInventory, config.EnabledItems().Where(Function(i) i.Icon IsNot Nothing).ToArray(), Array.Empty(Of LootItem)())
        For Each game In _sessions.Values
            game.ResetLoot()
            If Not config.DropEnabled Then
                game._pendingDrop = Nothing
                game._bagQuestion = False
            End If
            For Each scan In game._bagScans.Values
                scan.RecheckSecondBag()
            Next
        Next
    End Sub

    Private Function LootWindows() As LauncherWindowNumbering.NumberedLauncher()
        Return _sessions.Values.Where(Function(g) Not g.LoginPending AndAlso Not g._disconnectActive AndAlso
            Not g.FreezePending AndAlso Not g._unresponsive AndAlso g._confirmedWindowName <> "" AndAlso
            g._confirmedWindowName = g._characterName).Select(Function(g) g._boundLauncher).ToArray()
    End Function

    Private Sub RecordLoot(entry As LootEntry, isNew As Boolean, sound As Boolean)
        _lootStore.Record(entry, isNew)
        If Not isNew Then Return
        _statistics.AddLoot(entry)
        If _lootOptions.ShowAlerts AndAlso _lootAlert IsNot Nothing Then
            _lootAlertUntil = Environment.TickCount64 + 12000
            _lootAlert.Text = $"Valuable loot   ·   {entry.Slot}  {entry.Character}   ·   {entry.Item}  ×{entry.Quantity}"
            _lootAlert.Visible = True
        End If
        If sound Then Media.SystemSounds.Asterisk.Play()
    End Sub

    Private Sub RefreshLoot()
        If _lootStore Is Nothing Then Return
        _lootStore.Pump()
        If _lootAlertUntil <> 0 AndAlso Environment.TickCount64 >= _lootAlertUntil Then
            _lootAlertUntil = 0
            _lootAlert.Visible = False
        End If
        _lootPage.RefreshHistory()
    End Sub

    Private Function CanTrackLoot() As Boolean
        Return _boundLauncher IsNot Nothing AndAlso _workspace._lootActive AndAlso
            _running AndAlso _wasReady AndAlso Not _disconnectActive AndAlso Not _unresponsive AndAlso
            Not LoginPending AndAlso Not FreezePending AndAlso Not _deathEpisode.Confirmed AndAlso
            Not _map.BlocksCombat AndAlso Not GroupPaused AndAlso
            _confirmedWindowName <> "" AndAlso _confirmedWindowName = _characterName AndAlso
            (_settings.ExpectedCharacterName = "" OrElse _settings.ExpectedCharacterName = _confirmedWindowName) AndAlso
            Environment.TickCount64 - _hudReadAt <= 12000 AndAlso Not _mobOwnerMismatch AndAlso
            Not NativeMethods.IsIconic(_boundLauncher.Handle)
    End Function

    Private Sub ResetLoot()
        _pendingDrop?.Disarm()
        _valuableLootTracker = Nothing
        _currentScan?.Hide()
        _currentScan = Nothing
        _bagsVisible = -1
        _lootOwner = ""
        _nextLootRead = 0
        Dim capture = _lootCapture
        _lootCapture = Nothing
        If capture IsNot Nothing Then
            If _lootTask Is Nothing OrElse _lootTask.IsCompleted Then
                capture.Dispose()
            Else
                _lootTask.ContinueWith(Sub(t) capture.Dispose(), TaskScheduler.Default)
            End If
        End If
        _lootTask = Nothing
    End Sub

    Private Sub PollLoot()
        If Not CanTrackLoot() Then
            If _valuableLootTracker IsNot Nothing Then ResetLoot()
            Return
        End If
        Dim now = Environment.TickCount64
        Dim area = _settings.TextWatch.Area
        If area.IsEmpty Then area = New Rectangle(8, 505, 301, 95)
        If _lootOwner <> _confirmedWindowName OrElse _lootArea <> area Then
            ResetLoot()
            _lootOwner = _confirmedWindowName
            _lootArea = area
            _lootSince = now
            _lootRunClock = _clock.ElapsedMilliseconds
            _valuableLootTracker = New LootTracker(_boundLauncher.Number, _lootOwner, _workspace._watchedLoot,
                AddressOf _workspace.RecordLoot, _workspace._lootOptions.MinimumUpgrade)
            If _workspace._autoHover Then
                If Not _bagScans.TryGetValue(_lootOwner, _currentScan) Then
                    _currentScan = New LootBagScan()
                    _bagScans.Add(_lootOwner, _currentScan)
                End If
            End If
        End If
        If _currentScan IsNot Nothing AndAlso Not _hoverBusy AndAlso now >= _nextHover AndAlso LootHover.MouseIdle() Then
            _nextHover = now + 500
            Dim cleanup = _workspace._lootOptions.DropEnabled
            If cleanup AndAlso _pendingDrop IsNot Nothing Then
                If _lootOwner <> _pendingDrop.Owner OrElse _boundLauncher IsNot _pendingDrop.Window Then
                    _pendingDrop = Nothing
                    _workspace._lootPage.ForgetDropWarning(_boundLauncher.Number)
                ElseIf now >= _nextBagCheck AndAlso MayHover(_valuableLootTracker) Then
                    _nextBagCheck = now + 3000
                    InspectLootSlot(Nothing, _valuableLootTracker, _currentScan)
                End If
            ElseIf cleanup AndAlso _bagQuestion Then
                ' A pre-existing drop dialog has no verified drag in this session.
                ' Only passive HUD readings can release this hold.
            ElseIf cleanup AndAlso _bagsVisible >= 0 AndAlso _bagsVisible < 2 AndAlso now >= _nextBagOpen AndAlso MayDrop(_valuableLootTracker) Then
                _nextBagOpen = now + 6000
                InspectLootSlot(Nothing, _valuableLootTracker, _currentScan)
            Else
                Dim slot = _currentScan.NextSlot(now, cleanup, _workspace._lootOptions.MinimumUpgrade = 0)
                If slot IsNot Nothing AndAlso MayHover(_valuableLootTracker) Then InspectLootSlot(slot, _valuableLootTracker, _currentScan)
            End If
        End If
        If _lootTask IsNot Nothing AndAlso _lootTask.IsCompleted Then
            If _lootTask.IsCompletedSuccessfully AndAlso now - _lootStarted <= 4000 Then
                _valuableLootTracker.ObserveMessages(_lootTask.Result, now)
            ElseIf _lootTask.IsFaulted Then
                Diagnostics.Debug.WriteLine(_lootTask.Exception.GetBaseException().Message)
            End If
            _lootTask = Nothing
        End If
        ' When there are no standard rules in Loot / messages, still monitor the
        ' marked region without creating a dummy rule or sending any key.
        If _lootTask Is Nothing AndAlso now >= _nextLootRead AndAlso (_regionRuns.Length = 0 OrElse _regionRuns(0).Index <> 0) Then
            If _lootCapture Is Nothing Then _lootCapture = New BackgroundPixelCapture(_boundLauncher.Handle, _boundLauncher.Pid)
            Dim capture = _lootCapture
            _nextLootRead = now + 450
            _lootStarted = now
            _lootTask = Task.Run(Function() ReadGoldAsync(Nothing, capture, area))
        End If
    End Sub

    Private Sub OfferLootText(frame As GameTextReading, source As TextRegion)
        If _valuableLootTracker Is Nothing OrElse _lootTask IsNot Nothing OrElse _textStarted < _lootRunClock OrElse
            frame.Pixels Is Nothing OrElse frame.CapturedArea <> _lootArea Then Return
        _lootStarted = Environment.TickCount64
        If source.GoldText AndAlso Not source.GreenText AndAlso frame.Text IsNot Nothing Then
            If frame.Text.Contains("+"c) OrElse frame.Text.Contains("＋"c) Then
                _lootTask = Task.Run(Function() LootTooltip.CheckGoldUpgrades(frame))
            Else
                _valuableLootTracker.ObserveMessages(frame.Text, _lootStarted)
            End If
        Else
            ' Never change the existing trigger's color filter, output, or actions.
            _lootTask = Task.Run(Function() ReadGoldAsync(frame, Nothing, frame.CapturedArea))
        End If
    End Sub

    Private _lootRunClock As Long

    Private Shared Async Function ReadGoldAsync(frame As GameTextReading, capture As BackgroundPixelCapture, area As Rectangle) As Task(Of String)
        Await LootWorkers.WaitAsync().ConfigureAwait(False)
        Try
            If frame Is Nothing Then frame = capture.ReadRegion(area)
            If frame.Pixels Is Nothing Then Return Nothing
            Dim ink = 0
            For Each p In frame.Pixels
                If Math.Min((p >> 16) And 255, (p >> 8) And 255) - (p And 255) > 30 Then ink += 1
                If ink >= 12 Then Exit For
            Next
            If ink < 12 Then Return ""
            Dim copy As New GameTextReading With {.Pixels = frame.Pixels, .CapturedArea = area, .ClientSize = frame.ClientSize}
            BackgroundPixelCapture.Recognize(copy, New TextRegion With {.Area = area, .GoldText = True})
            Return LootTooltip.CheckGoldUpgrades(copy)
        Finally
            LootWorkers.Release()
        End Try
    End Function

    Private Sub OfferLootBags(reading As CharacterNameReader.HudReading, now As Long)
        If _valuableLootTracker Is Nothing OrElse reading Is Nothing OrElse reading.ObservedAt < _lootSince OrElse
            Not reading.LootChecked OrElse _lootOwner <> reading.CharacterName OrElse Not CanTrackLoot() OrElse
            now - reading.ObservedAt > 5000 OrElse _potionDragActive OrElse _capturingTooltip Then Return
        _bagsVisible = If(reading.LootBags?.Bags, 0)
        If _workspace._lootOptions.DropEnabled AndAlso _pendingDrop Is Nothing AndAlso reading.BagQuestion <> _bagQuestion Then
            _bagQuestion = reading.BagQuestion
            _workspace._lootPage.ShowDrop(_boundLauncher.Number, _lootOwner, "",
                                         If(_bagQuestion, BagDropResult.CheckGame, BagDropResult.Deferred))
        End If
        _currentScan?.Refresh(reading.LootBags, now, _valuableLootTracker)
        _valuableLootTracker.ObserveBags(reading.LootBags, now)
    End Sub

    Private Function MayHover(tracker As LootTracker, Optional cleanup As Boolean = False) As Boolean
        Return Not IsDisposed AndAlso Not Disposing AndAlso Not _autoTextBusy AndAlso _valuableLootTracker Is tracker AndAlso
            _workspace._autoHover AndAlso CanTrackLoot() AndAlso Not _potionDragActive AndAlso
            (cleanup OrElse (_potionCheck Is Nothing AndAlso Not _mobLootKey.Holding)) AndAlso
            Not _pickingPixel AndAlso (Not _workspace._livePage.Visible OrElse
                (_workspace._lootOptions.DropEnabled AndAlso Not _workspace._livePage.UsingBagPointer(_boundLauncher.Number))) AndAlso
            Not KeyPresserInput.IsTargetForeground(_boundLauncher.Handle, _boundLauncher.Pid) AndAlso
            _workspace._sessions.GetValueOrDefault(_boundLauncher.Number) Is Me
    End Function

    Private Function MayDrop(tracker As LootTracker, Optional recovery As BagDropRecovery = Nothing) As Boolean
        Return MayHover(tracker) AndAlso _workspace._lootOptions.DropEnabled AndAlso _pendingDrop Is recovery AndAlso
            Not _bagQuestion AndAlso _settings.BackgroundMode AndAlso CanSendPotionInput(_lootOwner)
    End Function

    Private Async Function RemoveSecondBagGear(gear As SecondBagGear, slot As LootSlot, tracker As LootTracker, scan As LootBagScan) As Task
        Dim options = _workspace._lootOptions
        If Not MayDrop(tracker) Then
            scan.FinishDrop(slot, BagDropResult.Deferred, Environment.TickCount64)
            Return
        End If
        Dim owner = _lootOwner, window = _boundLauncher
        Dim recovery As New BagDropRecovery(window, owner, slot)
        Dim result = BagDropResult.CheckGame
        Try
            result = Await SecondBagDrop.TryRemoveAsync(window, owner, slot, gear, options,
                Function() MayDrop(tracker) AndAlso _boundLauncher Is window AndAlso _workspace._lootOptions Is options,
                Sub() _bagInputBusy = True, recovery)
            _workspace._lootStore.RecordDrop(window.Number, owner, gear.Name, result)
        Finally
            _bagInputBusy = False
            scan.FinishDrop(slot, result, Environment.TickCount64)
            ' A capture can finish after the game has disconnected. Do not
            ' reattach an old prompt warning to the new window in this slot.
            Dim current = Not _workspace.IsDisposed AndAlso _workspace._sessions.GetValueOrDefault(window.Number) Is Me
            If current AndAlso result = BagDropResult.CheckGame AndAlso _workspace._lootOptions.DropEnabled Then
                If _valuableLootTracker IsNot tracker Then recovery.Disarm()
                _pendingDrop = recovery
                _nextBagCheck = Environment.TickCount64 + 1500
            End If
            If current AndAlso (result = BagDropResult.Removed OrElse result = BagDropResult.CheckGame) Then
                _workspace._lootPage.ShowDrop(window.Number, owner, gear.Name, result)
            End If
        End Try
    End Function

    Private Async Function RecoverBagDrop(pending As BagDropRecovery, tracker As LootTracker, scan As LootBagScan) As Task
        Dim window = pending.Window, owner = pending.Owner, options = _workspace._lootOptions
        Dim current As Func(Of Boolean) = Function() MayHover(tracker) AndAlso _boundLauncher Is window AndAlso
            _pendingDrop Is pending AndAlso _lootOwner = owner AndAlso _workspace._lootOptions Is options
        Dim allowed As Func(Of Boolean) = Function() current() AndAlso MayDrop(tracker, pending)
        If Not current() Then Return
        If Await SecondBagDrop.IsClearAsync(window, owner, pending.Slot, current) Then
            _pendingDrop = Nothing
            scan.FinishDrop(pending.Slot, BagDropResult.Deferred, Environment.TickCount64)
            _workspace._lootPage.ShowDrop(window.Number, owner, "", BagDropResult.Deferred)
            Return
        End If
        If Not allowed() Then Return
        If pending.CanCancel(options) Then
            _bagInputBusy = True
            Try
                If Await SecondBagDrop.CancelStalledAsync(pending, options, allowed) Then
                    _nextBagCheck = Environment.TickCount64 + 500
                    Return
                End If
            Finally
                _bagInputBusy = False
            End Try
        End If
        ' Returning an interrupted drag to its source can leave a tooltip
        ' over either grid. Clear it from the verified inventory header.
        ' Expansion still requires two clear views and no open question.
        If _bagsVisible >= 0 AndAlso _bagsVisible < 2 AndAlso Environment.TickCount64 >= _nextBagOpen AndAlso allowed() Then
            _nextBagOpen = Environment.TickCount64 + 6000
            Await SecondBagDrop.ExpandAsync(window, owner, allowed)
        End If
    End Function

    Private Async Sub InspectLootSlot(slot As LootSlot, tracker As LootTracker, scan As LootBagScan)
        _hoverBusy = True
        Try
            Await HoverWorkers.WaitAsync()
            Try
                If Not MayHover(tracker) OrElse Not LootHover.MouseIdle() Then Return
                Dim owner = _lootOwner
                If _pendingDrop IsNot Nothing Then
                    Await RecoverBagDrop(_pendingDrop, tracker, scan)
                    Return
                End If
                _capturingTooltip = True
                If slot Is Nothing Then
                    If Not MayDrop(tracker) OrElse _bagsVisible < 0 OrElse _bagsVisible >= 2 Then Return
                    Await SecondBagDrop.ExpandAsync(_boundLauncher, owner, Function() MayDrop(tracker) AndAlso _bagsVisible < 2)
                    Return
                End If
                Dim image = Await LootHover.InspectAsync(_boundLauncher, owner, slot.Box, slot.Icon, Function() MayHover(tracker),
                                                         Function() MayHover(tracker, cleanup:=True))
                If Not MayHover(tracker) Then Return
                Dim checkGear = _workspace._lootOptions.DropEnabled AndAlso SecondBagGear.IsSecond(slot)
                Dim gear As SecondBagGear = Nothing
                Dim title = Await Task.Run(Function()
                    If LootHover.Owner(image) <> owner Then Return ""
                    If checkGear Then gear = SecondBagGear.Read(image, slot)
                    If gear IsNot Nothing Then Return gear.Name
                    Return LootTooltip.Read(image, slot.Box)
                End Function)
                If Not MayHover(tracker) OrElse Not scan.Complete(slot, title, Environment.TickCount64, tracker,
                    checkedDrop:=checkGear, incompleteCard:=checkGear AndAlso gear Is Nothing) Then Return
                If gear IsNot Nothing AndAlso gear.CanDrop(_workspace._lootOptions, slot) Then
                    Await RemoveSecondBagGear(gear, slot, tracker, scan)
                End If
            Finally
                _bagInputBusy = False
                _capturingTooltip = False
                HoverWorkers.Release()
            End Try
        Catch ex As Exception
            Diagnostics.Debug.WriteLine(ex.Message)
        Finally
            _nextHover = Environment.TickCount64 + 450
            _hoverBusy = False
        End Try
    End Sub
End Class
