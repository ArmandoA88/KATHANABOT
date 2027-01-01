Imports GameWindow = TantraBot.LauncherWindowNumbering.NumberedLauncher
Imports Pixel = System.Drawing.Point

' Only the native 1024x768 two-button item prompt is eligible. The frame,
' both captions and the full white question are required, including the item.
Friend Module BagDropDialog
    Private ReadOnly AcceptRows As ULong() = {
        0, &H400000000UL, &H18C830C1400UL, &H180430001400UL, &HB8517C10000UL,
        &HA0510413E00UL, &HA2530410000UL, &HA8C930C4100UL, &H10000000UL, &H10000000UL}
    Private ReadOnly CancelRows As ULong() = {
        &H600UL, &H2000000000UL, &H62618718000UL, &H602000080040UL, &H2E2F828B8040UL,
        &H2820828A0040UL, &H28A0828A2000UL, &H2A26188A8600UL, 0, 0}

    Private Function Button(frame As GameTextReading, x As Integer, rows As ULong()) As Boolean
        For row = 0 To rows.Length - 1
            Dim bits As ULong = 0
            Dim offset = (419 + row) * frame.ClientSize.Width + x
            For col = 0 To 55
                If (frame.Pixels(offset + col) And &HFFFFFF) = &HCCCCCC Then bits = bits Or (1UL << col)
            Next
            If bits <> rows(row) Then Return False
        Next
        Return True
    End Function

    Friend Function HasFrame(frame As GameTextReading) As Boolean
        If Not SecondBagDrop.FullFrame(frame) Then Return False
        Dim w = frame.ClientSize.Width
        Return (frame.Pixels(328 * w + 353) And &HFFFFFF) = &HC08B59 AndAlso
            (frame.Pixels(329 * w + 355) And &HFFFFFF) = &H855320
    End Function

    Friend Function HasButtons(frame As GameTextReading) As Boolean
        Return HasFrame(frame) AndAlso Button(frame, 466, AcceptRows) AndAlso Button(frame, 569, CancelRows)
    End Function

    Friend Function IsDropQuestion(frame As GameTextReading) As Boolean
        If Not HasButtons(frame) Then Return False
        Dim body = LootInventory.Crop(frame, New Rectangle(363, 349, 297, 13))
        Return LootTooltip.ReadLine(body, 148, 0).StartsWith("Desea tirar ", StringComparison.Ordinal)
    End Function

    Friend Function AcceptFor(frame As GameTextReading, item As String) As Pixel?
        If String.IsNullOrWhiteSpace(item) OrElse Not HasButtons(frame) Then Return Nothing
        If LootTooltip.HasValueMarker(frame, New Rectangle(347, 321, 329, 125)) Then Return Nothing
        Dim body = LootInventory.Crop(frame, New Rectangle(363, 349, 297, 13))
        If LootTooltip.ReadLine(body, 148, 0) <> $"Desea tirar {item}?" Then Return Nothing
        Return New Pixel(493, 422)
    End Function
End Module

Friend Enum BagDropResult
    Deferred
    Removed
    CheckGame
    Kept
End Enum

' A short-lived record of a drag that this running game actually completed.
' Never reconstruct it from a dialog that happens to be open at startup.
Friend NotInheritable Class BagDropRecovery
    Friend ReadOnly Window As GameWindow
    Friend ReadOnly Owner As String
    Friend ReadOnly Slot As LootSlot
    Private _gear As SecondBagGear
    Private _options As LootOptions
    Private _until As Long

    Friend Sub New(window As GameWindow, owner As String, slot As LootSlot)
        Me.Window = window
        Me.Owner = owner
        Me.Slot = slot
    End Sub

    Friend Sub Dragged(gear As SecondBagGear, options As LootOptions)
        _gear = gear
        _options = options
        _until = Environment.TickCount64 + 45000
    End Sub

    Friend Sub Disarm()
        _gear = Nothing
        _options = Nothing
    End Sub

    Friend Function CanCancel(options As LootOptions) As Boolean
        Return _gear IsNot Nothing AndAlso options Is _options AndAlso options.DropEnabled AndAlso Environment.TickCount64 <= _until
    End Function

    Friend Function Matches(frame As GameTextReading, options As LootOptions) As Boolean
        Return CanCancel(options) AndAlso SecondBagDrop.CheckPrompt(frame, Owner, Slot, _gear, options).HasValue
    End Function
End Class

Friend Module SecondBagDrop
    Private ReadOnly Destination As New Pixel(MapNavigator.GameSize.Width \ 2, MapNavigator.GameSize.Height \ 2)
    Private ReadOnly Bounds As New Rectangle(Pixel.Empty, MapNavigator.GameSize)

    Friend Function FullFrame(frame As GameTextReading) As Boolean
        Return frame IsNot Nothing AndAlso frame.ClientSize = Bounds.Size AndAlso frame.CapturedArea = Bounds AndAlso
            frame.Pixels IsNot Nothing AndAlso frame.Pixels.Length = Bounds.Width * Bounds.Height
    End Function

    Private Function VerifiedCell(frame As GameTextReading, owner As String, slot As LootSlot, Optional dropPrompt As Boolean = False) As Rectangle
        If Not FullFrame(frame) OrElse Not SecondBagGear.IsSecond(slot) OrElse String.IsNullOrEmpty(owner) OrElse
            LootHover.Owner(frame) <> owner OrElse DeathDialogReader.FindButton(frame).HasValue Then Return Rectangle.Empty
        Dim cells = LootInventory.Cells(frame, dropPrompt)
        Return If(cells.Count = 48, cells(slot.Index), Rectangle.Empty)
    End Function

    Private Function SameCell(frame As GameTextReading, owner As String, slot As LootSlot, Optional dropPrompt As Boolean = False) As Boolean
        Dim box = VerifiedCell(frame, owner, slot, dropPrompt)
        Return Not box.IsEmpty AndAlso box = slot.Box
    End Function

    Private Function SameSource(frame As GameTextReading, owner As String, slot As LootSlot, Optional dropPrompt As Boolean = False) As Boolean
        Return SameCell(frame, owner, slot, dropPrompt) AndAlso Not ManaSlotReader.IsBagPotion(frame, slot.Box) AndAlso
            slot.Icon.Matches(LootInventory.Crop(frame, slot.Box))
    End Function

    ' A lifted icon can linger at the end of the drag while the game is
    ' processing it. Other fixed icons elsewhere on the HUD are unrelated.
    Friend Function HeldAtDestination(frame As GameTextReading) As Boolean
        If Not FullFrame(frame) Then Return True
        Dim w = frame.ClientSize.Width, edge = LootIcon.Side - 1
        For y = Destination.Y - edge To Destination.Y
            For x = Destination.X - edge To Destination.X
                Dim i = y * w + x
                If (frame.Pixels(i) And &HFFFFFF) = &HFFFFC1 AndAlso
                    (frame.Pixels(i + edge) And &HFFFFFF) = &HFFFFC1 AndAlso
                    (frame.Pixels(i + edge * w) And &HFFFFFF) = &HFFFFC1 AndAlso
                    (frame.Pixels(i + edge * w + edge) And &HFFFFFF) = &HFFFFC1 Then Return True
            Next
        Next
        Return False
    End Function

    Private Function ClearPanels(frame As GameTextReading, panel As Rectangle, extra As Rectangle) As Boolean
        Dim area As New Rectangle(347, 321, 329, 125)
        Dim hud = HudBarProposal.Find(frame)
        If hud Is Nothing OrElse area.IntersectsWith(panel) OrElse area.IntersectsWith(extra) OrElse
            area.IntersectsWith(hud.Frame.CapturedArea) Then Return False
        Dim view As New ManaSlotReading With {.Inventory = panel, .ExtraInventory = extra}
        Return MapNavigator.ClearManaPanels(frame, view, area)
    End Function

    Friend Function ClearSource(frame As GameTextReading, owner As String, slot As LootSlot) As Boolean
        If Not SameSource(frame, owner, slot) OrElse BagDropDialog.HasFrame(frame) OrElse HeldAtDestination(frame) OrElse
            SecondBagGear.Read(frame, slot) IsNot Nothing Then Return False
        Dim panel = MapNavigator.FindReturnInventory(frame)
        Return ClearPanels(frame, panel, ManaSlotReader.ExpandedInventory(frame, panel))
    End Function

    ' Only expose the verified II tab of an already open inventory. Never
    ' toggle the primary inventory or click an item to expose a hidden bag.
    Friend Function OpenTab(frame As GameTextReading, owner As String) As Pixel?
        If Not FullFrame(frame) OrElse owner = "" OrElse LootHover.Owner(frame) <> owner OrElse
            BagDropDialog.HasFrame(frame) OrElse HeldAtDestination(frame) OrElse DeathDialogReader.FindButton(frame).HasValue OrElse
            LootInventory.Cells(frame).Count <> 24 Then Return Nothing
        Dim panel = MapNavigator.FindReturnInventory(frame)
        Dim extra As New Rectangle(panel.X, panel.Bottom - 1, panel.Width, 180)
        If Not Bounds.Contains(extra) OrElse Not ClearPanels(frame, panel, Rectangle.Empty) Then Return Nothing
        Return ManaSlotReader.ExtraTabAt(frame, panel)
    End Function

    Private Function Fresh(window As GameWindow) As Task(Of GameTextReading)
        Return Task.Run(Function()
            Using capture As New BackgroundPixelCapture(window.Handle, window.Pid)
                Return CharacterNameReader.CaptureRegion(capture, Bounds, Bounds.Size)
            End Using
        End Function)
    End Function

    Private Function SendClick(window As GameWindow, location As Pixel) As Boolean
        Dim p As New NativeMethods.POINT With {.X = location.X, .Y = location.Y}
        Return KeyPresserInput.MouseReceiver(window.Handle, window.Pid, p) = window.Handle AndAlso
            KeyPresserInput.TryClickBackground(window.Handle, window.Pid, location)
    End Function

    ' A potion tooltip may obscure even the first grid. The inventory title
    ' alone permits a hover on its header, never a click.
    Friend Function NeutralHover(frame As GameTextReading, owner As String) As Pixel?
        If Not FullFrame(frame) OrElse String.IsNullOrEmpty(owner) OrElse LootHover.Owner(frame) <> owner OrElse
            BagDropDialog.HasFrame(frame) OrElse DeathDialogReader.FindButton(frame).HasValue OrElse
            HeldAtDestination(frame) Then Return Nothing
        Dim panel = MapNavigator.FindReturnInventory(frame)
        If panel.IsEmpty OrElse Not Bounds.Contains(panel) OrElse LootInventory.Cells(frame).Count = 48 Then Return Nothing
        Return New Pixel(panel.X + 140, panel.Y + 18)
    End Function

    Friend Async Function ExpandAsync(window As GameWindow, owner As String, allowed As Func(Of Boolean)) As Task(Of Boolean)
        Using pointer As New PreviewInput(window)
            Dim ready As Func(Of Boolean) = Function() LootHover.Ready(window, pointer, allowed)
            If Not ready() Then Return False
            ' A tooltip left open by an interrupted hover can cover only the
            ' lower grid. Move off the cells first so we never collapse bag II.
            Dim header = NeutralHover(Await Fresh(window), owner)
            If Not header.HasValue OrElse Not ready() OrElse Not pointer.Pointer(PreviewInput.MouseMove, IntPtr.Zero, header.Value) Then Return False
            Await Task.Delay(180)
            If Not ready() Then Return False
            Dim first = OpenTab(Await Fresh(window), owner)
            If Not first.HasValue OrElse Not ready() Then Return False
            Dim second = OpenTab(Await Fresh(window), owner)
            Return first.Equals(second) AndAlso ready() AndAlso SendClick(window, first.Value)
        End Using
    End Function

    Friend Function CheckPrompt(frame As GameTextReading, owner As String, slot As LootSlot, gear As SecondBagGear,
                                options As LootOptions) As Pixel?
        If gear Is Nothing OrElse Not gear.CanDrop(options, slot) OrElse Not SameSource(frame, owner, slot, dropPrompt:=True) OrElse
            HeldAtDestination(frame) Then Return Nothing
        Return BagDropDialog.AcceptFor(frame, gear.PromptName())
    End Function

    ' A desktop click during a capture invalidates both samples. Keep observing
    ' the original dialog, but require two new matches after button release.
    Friend Function MatchedTwice(target As Pixel?, idle As Boolean, ByRef previous As Pixel?) As Boolean
        Dim matched = idle AndAlso target.HasValue AndAlso previous.Equals(target)
        previous = If(idle, target, Nothing)
        Return matched
    End Function

    Private Function ReleasedCell(frame As GameTextReading, owner As String, slot As LootSlot) As Rectangle
        If BagDropDialog.HasFrame(frame) OrElse HeldAtDestination(frame) Then Return Rectangle.Empty
        Dim cell = VerifiedCell(frame, owner, slot)
        If cell.IsEmpty Then Return Rectangle.Empty
        Dim panel = MapNavigator.FindReturnInventory(frame)
        If Not ClearPanels(frame, panel, ManaSlotReader.ExpandedInventory(frame, panel)) Then Return Rectangle.Empty
        Return cell
    End Function

    Friend Function Released(frame As GameTextReading, owner As String, slot As LootSlot) As Boolean
        Return Not ReleasedCell(frame, owner, slot).IsEmpty
    End Function

    ' A read-only check after a missed frame, failed drag or cancellation.
    ' Any new drop attempt starts with a fresh hover.
    Friend Async Function IsClearAsync(window As GameWindow, owner As String, slot As LootSlot, allowed As Func(Of Boolean)) As Task(Of Boolean)
        If Not allowed() Then Return False
        Dim first = ReleasedCell(Await Fresh(window), owner, slot)
        If first.IsEmpty OrElse Not allowed() Then Return False
        Await Task.Delay(350)
        ' The user may have moved Inventario after closing the dialog. This
        ' only releases the hold, never authorizes input at a different cell.
        Return allowed() AndAlso ReleasedCell(Await Fresh(window), owner, slot) = first AndAlso allowed()
    End Function

    ' A missed Aceptar can leave a modal question indefinitely. Only cancel
    ' our own recent, still-matching drag. Never accept from recovery or send
    ' a second click if the first cancellation was slow to take effect.
    Friend Async Function CancelStalledAsync(pending As BagDropRecovery, options As LootOptions,
                                            allowed As Func(Of Boolean)) As Task(Of Boolean)
        Dim window = pending.Window
        Using pointer As New PreviewInput(window)
            Dim ready As Func(Of Boolean) = Function() LootHover.Ready(window, pointer, allowed)
            For pass = 1 To 2
                If Not ready() Then Return False
                Dim frame = Await Fresh(window)
                If Not ready() Then Return False
                If Not pending.Matches(frame, options) Then
                    If BagDropDialog.HasFrame(frame) Then pending.Disarm()
                    Return False
                End If
                If pass = 1 Then Await Task.Delay(350)
            Next
            If Not ready() OrElse Not pending.CanCancel(options) Then Return False
            pending.Disarm()
            Return SendClick(window, New Pixel(596, 422))
        End Using
    End Function

    Friend Async Function TryRemoveAsync(window As GameWindow, owner As String, slot As LootSlot, gear As SecondBagGear,
                                         options As LootOptions, allowed As Func(Of Boolean),
                                         Optional reserveInput As Action = Nothing,
                                         Optional recovery As BagDropRecovery = Nothing) As Task(Of BagDropResult)
        If window Is Nothing OrElse gear Is Nothing OrElse Not gear.CanDrop(options, slot) Then Return BagDropResult.Deferred
        Using pointer As New PreviewInput(window)
            Dim ready As Func(Of Boolean) = Function() LootHover.Ready(window, pointer, allowed)
            If Not ready() Then Return BagDropResult.Deferred
            ' The first hover belongs to the ordinary loot scan. Require a clean
            ' frame between hovers, and a fresh matching title AND equipment type.
            Await Task.Delay(180)
            Dim second = Await LootHover.InspectAsync(window, owner, slot.Box, slot.Icon, ready, verifySecond:=slot)
            If Not ready() OrElse LootHover.Owner(second) <> owner Then Return BagDropResult.Deferred
            Dim confirmed = SecondBagGear.Read(second, slot)
            If confirmed Is Nothing OrElse confirmed.Name <> gear.Name OrElse confirmed.Kind <> gear.Kind Then Return BagDropResult.Deferred
            ' A value marker on the second reading protects this same item
            ' until its cell changes or the user edits the protection rules.
            If Not confirmed.CanDrop(options, slot) Then Return BagDropResult.Kept
            Await Task.Delay(180)
            If Not ready() OrElse Not ClearSource(Await Fresh(window), owner, slot) OrElse Not ready() Then Return BagDropResult.Deferred
            ' Keep combat running during both tooltip reads. Reserve the mouse
            ' and suspend competing keys only for the actual drag and dialog.
            reserveInput?.Invoke()
            Dim source As New Pixel(slot.Box.X + 16, slot.Box.Y + 16)
            ' Losing input before mouse-down cannot have lifted the item.
            ' Leave this cell for a fresh scan without blocking the whole bag.
            Dim lifted = False
            If Not Await ManaSlotDrag.TryDragAsync(window, source, Destination, ready, Sub() lifted = True) Then
                Return If(lifted, BagDropResult.CheckGame, BagDropResult.Deferred)
            End If
            If recovery IsNot Nothing AndAlso recovery.Window Is window AndAlso recovery.Owner = owner AndAlso
                recovery.Slot Is slot Then recovery.Dragged(gear, options)

            ' Never accept a pre-existing prompt, an unrelated Aceptar, a different
            ' item's prompt or a prompt that only appeared in one capture.
            ' A fresh capture for each check can take several hundred milliseconds
            ' with nine games running. Allow a slow HUD to settle, still requiring
            ' consecutive matches and never resending an Aceptar click.
            Dim deadline = Environment.TickCount64 + 6000
            Dim previous As Pixel? = Nothing
            Do
                Await Task.Delay(160)
                If Environment.TickCount64 > deadline OrElse Not LootHover.WindowReady(window, pointer, allowed) Then Return BagDropResult.CheckGame
                Dim idle = LootHover.MouseIdle()
                Dim frame = Await Fresh(window)
                Dim target = CheckPrompt(frame, owner, slot, gear, options)
                If Not LootHover.WindowReady(window, pointer, allowed) OrElse Environment.TickCount64 > deadline Then Return BagDropResult.CheckGame
                If MatchedTwice(target, idle AndAlso LootHover.MouseIdle(), previous) Then
                    If Not SendClick(window, target.Value) Then Return BagDropResult.CheckGame
                    Exit Do
                End If
                If BagDropDialog.HasFrame(frame) AndAlso Not target.HasValue Then
                    ' Never accept a different question. A transient unreadable
                    ' HUD during a matching prompt still needs two fresh matches.
                    If Not BagDropDialog.AcceptFor(frame, gear.PromptName()).HasValue Then
                        recovery?.Disarm()
                        Return BagDropResult.CheckGame
                    End If
                End If
            Loop
            For attempt = 1 To 5
                Await Task.Delay(240)
                ' Observation only. A click elsewhere after Aceptar cannot
                ' invalidate a verified change to this same character's cell.
                If Not allowed() Then Return BagDropResult.CheckGame
                Dim after = Await Fresh(window)
                If SameCell(after, owner, slot) AndAlso Not BagDropDialog.HasFrame(after) AndAlso Not HeldAtDestination(after) AndAlso
                    Not slot.Icon.Matches(LootInventory.Crop(after, slot.Box)) Then Return BagDropResult.Removed
            Next
            Return BagDropResult.CheckGame
        End Using
    End Function
End Module
