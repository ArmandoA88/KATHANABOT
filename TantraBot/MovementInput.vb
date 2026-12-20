Imports System.Runtime.InteropServices
Imports System.Threading

Friend Enum MovementPulseStatus
    Sent
    Retry
    Failed
End Enum

Friend Structure MovementPulseResult
    Public ReadOnly Status As MovementPulseStatus
    Public ReadOnly Message As String

    Public Sub New(status As MovementPulseStatus, Optional message As String = "")
        Me.Status = status
        Me.Message = message
    End Sub
End Structure

Friend NotInheritable Class MovementInput
    Private Sub New()
    End Sub

    Friend Shared Function RestoreForReading(hwnd As IntPtr, pid As Integer) As Boolean
        If Not KeyPresserInput.IsValidTarget(hwnd, pid) Then Return False
        Const SW_SHOWNOACTIVATE As Integer = 4
        Return Not NativeMethods.IsIconic(hwnd) OrElse NativeMethods.ShowWindowAsync(hwnd, SW_SHOWNOACTIVATE)
    End Function

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function GetAncestor(hwnd As IntPtr, flags As UInteger) As IntPtr
    End Function

    Private Shared Function MovementWait(hwnd As IntPtr, pid As Integer) As String
        If Not NativeMethods.IsWindowVisible(hwnd) Then Return "Waiting for the game window to become visible."
        If NativeMethods.IsIconic(hwnd) Then Return "Waiting for the minimized game to be restored."
        If Not NativeMethods.IsWindowEnabled(hwnd) Then Return "The game window is disabled. Close any open dialog."
        If NativeMethods.IsHungAppWindow(hwnd) Then Return "Waiting for the game window to respond."
        Dim owner As UInteger
        Dim thread = NativeMethods.GetWindowThreadProcessId(hwnd, owner)
        Dim info As New NativeMethods.GUITHREADINFO With {.cbSize = CUInt(Marshal.SizeOf(Of NativeMethods.GUITHREADINFO)())}
        Const moveOrMenu As UInteger = &H1EUI
        Const rootOwner As UInteger = 3
        ' An inactive game can have no active/focused HWND. Reject dialogs and child editors.
        If thread = 0 OrElse owner <> pid Then Return "The game window closed or changed."
        If Not NativeMethods.GetGUIThreadInfo(thread, info) Then Return "Waiting for Windows to confirm keyboard focus."
        If (info.flags And moveOrMenu) <> 0 Then
            Return If(info.hwndMoveSize <> IntPtr.Zero, "Finish moving or resizing the window to continue.", "Close the active window menu to continue.")
        End If
        If info.hwndActive <> IntPtr.Zero AndAlso info.hwndActive <> hwnd AndAlso GetAncestor(info.hwndActive, rootOwner) = hwnd Then
            Return "Close the active game dialog to continue."
        End If
        If info.hwndFocus <> IntPtr.Zero AndAlso info.hwndFocus <> hwnd AndAlso NativeMethods.IsChild(hwnd, info.hwndFocus) Then
            Return "A game control has keyboard focus. Leave chat or click the game world."
        End If
        Return ""
    End Function

    Friend Shared Async Function PulseAsync(hwnd As IntPtr, pid As Integer, key As Keys, holdMs As Integer,
                                            token As CancellationToken, canStart As Func(Of Boolean)) As Task(Of MovementPulseResult)
        If (key <> Keys.W AndAlso key <> Keys.A AndAlso key <> Keys.S AndAlso key <> Keys.D) OrElse holdMs <= 0 OrElse canStart Is Nothing Then
            Return New MovementPulseResult(MovementPulseStatus.Failed, "Invalid movement request.")
        End If
        token.ThrowIfCancellationRequested()
        If Not KeyPresserInput.IsValidTarget(hwnd, pid) Then Return New MovementPulseResult(MovementPulseStatus.Failed, "The game window closed or changed.")
        If Not canStart() Then Return New MovementPulseResult(MovementPulseStatus.Retry, "Waiting for fresh character and route coordinates.")
        If NativeMethods.IsIconic(hwnd) Then
            Return New MovementPulseResult(MovementPulseStatus.Retry,
                If(RestoreForReading(hwnd, pid), "Restoring the game to verify its map.", "Could not restore the game. Restore the window to continue."))
        End If
        Dim waitReason = MovementWait(hwnd, pid)
        If waitReason <> "" Then Return New MovementPulseResult(MovementPulseStatus.Retry, waitReason)

        Dim receiver, upParam As IntPtr
        Dim reason As String = ""
        token.ThrowIfCancellationRequested()
        If Not KeyPresserInput.TryPostBackgroundDown(hwnd, pid, CUInt(key), receiver, upParam, reason, expectedReceiver:=hwnd) Then
            Return New MovementPulseResult(MovementPulseStatus.Failed, reason)
        End If

        ' Each walk owns its own release. Stop/F10 must work even as the UI loop exits.
        Dim gate As New Object()
        Dim released As Boolean
        Dim release As Action =
            Sub()
                SyncLock gate
                    If Not released Then released = KeyPresserInput.TryPostBackgroundUp(hwnd, pid, CUInt(key), receiver, upParam, reason)
                End SyncLock
            End Sub
        Using registration = token.Register(release)
            Try
                Dim endsAt = Environment.TickCount64 + holdMs
                Do
                    Dim remaining = endsAt - Environment.TickCount64
                    If remaining <= 0 Then Exit Do
                    Await Task.Delay(CInt(Math.Min(40, remaining)), token).ConfigureAwait(False)
                    waitReason = MovementWait(hwnd, pid)
                Loop Until waitReason <> ""
            Finally
                release()
            End Try
        End Using
        token.ThrowIfCancellationRequested()
        If Not released Then Return New MovementPulseResult(MovementPulseStatus.Failed, reason)
        If waitReason <> "" Then Return New MovementPulseResult(MovementPulseStatus.Retry, "Movement interrupted. " & waitReason)
        Return New MovementPulseResult(MovementPulseStatus.Sent)
    End Function
End Class
