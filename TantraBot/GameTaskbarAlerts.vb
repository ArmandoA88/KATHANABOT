Imports System.Runtime.InteropServices

Partial Public Class SimpleKeyPresserForm
    <Flags>
    Private Enum TaskbarWarning
        None = 0
        Death = 1
        Disconnect = 2
        Unresponsive = 4
        WaitingForExit = 8
    End Enum

    <StructLayout(LayoutKind.Sequential)>
    Private Structure FLASHWINFO
        Public cbSize As UInteger
        Public hwnd As IntPtr
        Public dwFlags, uCount, dwTimeout As UInteger
    End Structure

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function FlashWindowEx(ByRef info As FLASHWINFO) As Boolean
    End Function

    Private _taskbarWarnings As TaskbarWarning
    Private _flashTarget As (Handle As IntPtr, Pid As Integer)
    Private _unresponsive As Boolean

    Private Sub SetGameFlash(warning As TaskbarWarning, active As Boolean)
        Dim updated = If(active, _taskbarWarnings Or warning, _taskbarWarnings And Not warning)
        ' Windows ends a flash on activation, even if the dashboard reminder
        ' remains. A newly confirmed death must still start another flash.
        If Not active AndAlso updated = _taskbarWarnings Then Return
        _taskbarWarnings = updated
        If Not active AndAlso updated <> TaskbarWarning.None Then Return

        ' The tab is bound to a specific game, even when another tab is selected.
        ' General can only flash its running manual target. Never use a bot HWND.
        Dim hwnd = _flashTarget.Handle, pid = _flashTarget.Pid
        If active Then
            hwnd = If(_boundLauncher?.Handle, If(_target?.Handle, IntPtr.Zero))
            pid = If(_boundLauncher?.Pid, If(_target?.ProcessId, 0))
        Else
            _flashTarget = Nothing
        End If
        If pid = Environment.ProcessId OrElse Not KeyPresserInput.IsValidTarget(hwnd, pid) Then Return
        If active Then _flashTarget = (hwnd, pid)
        Const FLASHW_TRAY As UInteger = 2, FLASHW_TIMERNOFG As UInteger = &HC, FLASHW_STOP As UInteger = 0
        Dim info As New FLASHWINFO With {
            .cbSize = CUInt(Marshal.SizeOf(Of FLASHWINFO)()), .hwnd = hwnd,
            .dwFlags = If(active, FLASHW_TRAY Or FLASHW_TIMERNOFG, FLASHW_STOP),
            .uCount = If(active, UInteger.MaxValue, 0UI)}
        ' The return value describes the previous caption state, not success.
        FlashWindowEx(info)
    End Sub

    Private Sub ClearGameFlash()
        SetGameFlash(_taskbarWarnings, False)
    End Sub

    Private Sub CheckGameResponsiveness(monitoring As Boolean)
        ' Alert while the button still exists. Only the separate freeze monitor
        ' can decide whether to close or restart a client.
        Dim hung = monitoring AndAlso KeyPresserInput.IsValidTarget(_boundLauncher.Handle, _boundLauncher.Pid) AndAlso
            (FreezePending OrElse NativeMethods.IsHungAppWindow(_boundLauncher.Handle))
        SetGameUnresponsive(hung)
    End Sub

    Private Sub SetGameUnresponsive(hung As Boolean)
        If _unresponsive = hung Then Return
        _unresponsive = hung
        SetGameFlash(TaskbarWarning.Unresponsive, hung)
    End Sub
End Class
