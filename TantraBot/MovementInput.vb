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

    Private Shared Function CanMove(hwnd As IntPtr, pid As Integer) As Boolean
        If Not NativeMethods.IsWindowVisible(hwnd) OrElse NativeMethods.IsIconic(hwnd) OrElse
            Not NativeMethods.IsWindowEnabled(hwnd) OrElse NativeMethods.IsHungAppWindow(hwnd) Then Return False
        Dim owner As UInteger
        Dim thread = NativeMethods.GetWindowThreadProcessId(hwnd, owner)
        Dim info As New NativeMethods.GUITHREADINFO With {.cbSize = CUInt(Marshal.SizeOf(Of NativeMethods.GUITHREADINFO)())}
        Const moveOrMenu As UInteger = &H1EUI
        Const rootOwner As UInteger = 3
        ' An inactive game can have no active/focused HWND. Reject dialogs and child editors.
        Return thread <> 0 AndAlso owner = pid AndAlso NativeMethods.GetGUIThreadInfo(thread, info) AndAlso
            (info.flags And moveOrMenu) = 0 AndAlso
            (info.hwndActive = IntPtr.Zero OrElse info.hwndActive = hwnd OrElse GetAncestor(info.hwndActive, rootOwner) <> hwnd) AndAlso
            (info.hwndFocus = IntPtr.Zero OrElse info.hwndFocus = hwnd OrElse Not NativeMethods.IsChild(hwnd, info.hwndFocus))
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
            RestoreForReading(hwnd, pid)
            Return New MovementPulseResult(MovementPulseStatus.Retry, "Restoring the game to verify its map.")
        End If
        If Not CanMove(hwnd, pid) Then Return New MovementPulseResult(MovementPulseStatus.Retry, "Waiting for the game world to accept movement.")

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
        Dim interrupted As Boolean
        Using registration = token.Register(release)
            Try
                Dim endsAt = Environment.TickCount64 + holdMs
                Do
                    Dim remaining = endsAt - Environment.TickCount64
                    If remaining <= 0 Then Exit Do
                    Await Task.Delay(CInt(Math.Min(40, remaining)), token).ConfigureAwait(False)
                    interrupted = Not CanMove(hwnd, pid)
                Loop Until interrupted
            Finally
                release()
            End Try
        End Using
        token.ThrowIfCancellationRequested()
        If Not released Then Return New MovementPulseResult(MovementPulseStatus.Failed, reason)
        If interrupted Then Return New MovementPulseResult(MovementPulseStatus.Retry, "Movement interrupted. Rechecking the game window and coordinates.")
        Return New MovementPulseResult(MovementPulseStatus.Sent)
    End Function
End Class
