Imports System.Drawing
Imports System.Threading

Partial Public Class BotEngine
    Private Function IsBuffWatchSlotDue(slot As BuffWatchSlot, index As Integer, now As DateTime) As Boolean
        If slot Is Nothing OrElse Not slot.Enabled OrElse Not IsSupportedKeyName(slot.KeyName) OrElse
           String.IsNullOrWhiteSpace(slot.IconRelativePath) Then Return False
        Dim cooldownMs = Math.Max(500D, Math.Max(0.5D, slot.CooldownSec) * 1000D)
        Dim lastAttempt As DateTime
        Return Not _lastBuffWatchAttemptBySlot.TryGetValue(index, lastAttempt) OrElse
            (now - lastAttempt).TotalMilliseconds >= cooldownMs
    End Function

    Private Function HasDueBuffWatchSlot(cfg As BotConfig, hwnd As IntPtr, now As DateTime) As Boolean
        If cfg Is Nothing OrElse hwnd = IntPtr.Zero OrElse Not cfg.BuffWatchEnabled OrElse
           cfg.BuffAreaRect Is Nothing OrElse cfg.BuffAreaRect.W <= 0 OrElse cfg.BuffAreaRect.H <= 0 OrElse
           cfg.BuffWatchSlots Is Nothing Then Return False
        For i = 0 To cfg.BuffWatchSlots.Count - 1
            If IsBuffWatchSlotDue(cfg.BuffWatchSlots(i), i, now) Then Return True
        Next
        Return False
    End Function

    Private Function TryHandleBuffWatch(cfg As BotConfig, hwnd As IntPtr, now As DateTime, token As CancellationToken) As Boolean
        If token.IsCancellationRequested OrElse Not HasDueBuffWatchSlot(cfg, hwnd, now) Then Return False

        ' Revoke any older E/R permit before scanning. A pending pair checks this before R;
        ' the shared sequence lock then keeps E/R outside the self-target/recast pair.
        Interlocked.Exchange(_directKpAllowedUntil, 0)
        Dim generation = _runGeneration
        Dim allowed As Func(Of Boolean) =
            Function()
                Dim current = Volatile.Read(_config)
                Return Not token.IsCancellationRequested AndAlso generation = _runGeneration AndAlso
                    Object.ReferenceEquals(current, cfg) AndAlso current.BuffWatchEnabled AndAlso
                    Not current.ResuHoldPlaceOnlyModeEnabled AndAlso _status.Running AndAlso _status.WindowFound AndAlso
                    Not IsChatInputPaused() AndAlso Not _combatPausedForDeath AndAlso Not _status.GameDisconnected AndAlso
                    Not NativeMethods.IsIconic(hwnd) AndAlso ResolveGameWindow(current) = hwnd
            End Function
        Dim emitted As Boolean = False
        Dim send As Func(Of String, Boolean) =
            Function(key)
                Dim complete = SendKey(hwnd, key, FastKeyPressMs, cancellationToken:=token)
                ' A key-down followed by focus loss still reserves this turn, but a failed
                ' self-target receipt must never authorize the following buff key.
                emitted = emitted OrElse complete OrElse WindowsInput.LastKeyWasEmitted
                Return complete
            End Function
        Using BackgroundCapture.BeginDecision()
            Dim sent = TryHandleBuffWatchCore(cfg, hwnd, now, token,
                Function() CaptureBuffWatchArea(hwnd, cfg), AddressOf GetBuffWatchReferenceIcon,
                send, allowed, Function() WindowsInput.BeginFocusBurst(hwnd))
            Return sent OrElse emitted
        End Using
    End Function

    Private Shared Function CaptureBuffWatchArea(hwnd As IntPtr, cfg As BotConfig) As Bitmap
        Using frame = CaptureClient(hwnd)
            If frame Is Nothing Then Return Nothing
            ' Lite can have no enabled resource scans. Validate the full capture here as well,
            ' so a black capture cannot be mistaken for an empty bar with every buff expired.
            If cfg.BlackScreenProtectionEnabled AndAlso IsLikelyBlackFrame(frame) Then
                ClearCachedCaptureMethod(hwnd)
                Return Nothing
            End If
            Return CropFrameRegion(frame, cfg.BuffAreaRect.Clamp(frame.Width, frame.Height))
        End Using
    End Function

    ' The same capture/matching/cooldown path serves Full, Direct KP and Lite. Delegates keep
    ' the decisions verifiable without capturing a game window or emitting real input.
    Private Function TryHandleBuffWatchCore(cfg As BotConfig, hwnd As IntPtr, now As DateTime, token As CancellationToken,
        captureArea As Func(Of Bitmap), loadReference As Func(Of String, Bitmap), send As Func(Of String, Boolean),
        allowed As Func(Of Boolean), beginRecast As Func(Of IDisposable)) As Boolean
        If token.IsCancellationRequested OrElse Not HasDueBuffWatchSlot(cfg, hwnd, now) OrElse Not allowed() Then Return False
        Using areaCrop = captureArea()
            If areaCrop Is Nothing OrElse token.IsCancellationRequested OrElse Not allowed() Then Return False
            For i = 0 To cfg.BuffWatchSlots.Count - 1
                Dim slot = cfg.BuffWatchSlots(i)
                If Not IsBuffWatchSlotDue(slot, i, now) Then Continue For
                If token.IsCancellationRequested OrElse Not allowed() Then Return False
                Dim referenceIcon = loadReference(slot.IconRelativePath.Trim())
                If referenceIcon Is Nothing Then Continue For
                If referenceIcon.Width > areaCrop.Width OrElse referenceIcon.Height > areaCrop.Height Then Continue For
                Dim found = FindIconWithinArea(areaCrop, referenceIcon, Math.Max(1, slot.Tolerance))
                If token.IsCancellationRequested OrElse Not allowed() Then Return False
                _lastBuffWatchAttemptBySlot(i) = now
                If found Then Continue For

                Dim result = BuffWatchSequence.SendRecast(send, allowed, slot.KeyName.Trim(),
                    slot.SelfClickBeforeCast AndAlso cfg.BuffWatchSelfClickEnabled, token, beginRecast)
                Dim slotLabel = If(String.IsNullOrWhiteSpace(slot.Name), $"slot {i + 1}", slot.Name)
                If result.RecastSent Then
                    SetLastAction($"Buff watch recast ""{slotLabel}"" ({slot.KeyName.Trim()})")
                    RaiseEvent LogLine($"Buff watch: ""{slotLabel}"" icon not found in buff area - sent {slot.KeyName.Trim()} to recast.")
                Else
                    RaiseEvent LogLine($"Buff watch: ""{slotLabel}"" icon missing; recast paused or input was not confirmed.")
                End If
                ' At most one missing buff per turn lets HP/MP recovery run again between slots.
                Return result.AnyKeySent
            Next
        End Using
        Return False
    End Function
End Class
