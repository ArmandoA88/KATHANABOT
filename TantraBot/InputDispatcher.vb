Imports System.Threading
Imports System.Runtime.InteropServices

Public Class InputDispatcher
    Private ReadOnly _rng As New Random()

    Public Sub SendKey(hwnd As IntPtr, key As String, config As AppConfig)
        If hwnd = IntPtr.Zero OrElse String.IsNullOrWhiteSpace(key) Then
            Return
        End If

        Dim vKey As UInteger = HotkeyUtil.VirtualKeyFromText(key)
        If vKey = 0 Then
            Return
        End If

        Dim duration As Integer = BuildDuration(config.Input.KeyPressDurationMs, config.Input.KeyPressJitterMs)

        If config.Input.PrimaryInputMode = InputMode.PostOrSendMessage Then
            SendWindowMessageKey(hwnd, CInt(vKey), duration)
            If config.Input.EnableInputFallback Then
                Thread.Sleep(2)
                SendInputKey(vKey, duration)
            End If
        Else
            SendInputKey(vKey, duration)
            If config.Input.EnableInputFallback Then
                Thread.Sleep(2)
                SendWindowMessageKey(hwnd, CInt(vKey), duration)
            End If
        End If
    End Sub

    Private Function BuildDuration(baseDuration As Integer, jitter As Integer) As Integer
        Dim minValue As Integer = Math.Max(10, baseDuration - Math.Max(0, jitter))
        Dim maxValue As Integer = Math.Max(minValue, baseDuration + Math.Max(0, jitter))
        Return _rng.Next(minValue, maxValue + 1)
    End Function

    Private Sub SendWindowMessageKey(hwnd As IntPtr, vKey As Integer, duration As Integer)
        NativeMethods.PostMessage(hwnd, NativeMethods.WM_KEYDOWN, CType(vKey, IntPtr), IntPtr.Zero)
        Thread.Sleep(duration)
        NativeMethods.PostMessage(hwnd, NativeMethods.WM_KEYUP, CType(vKey, IntPtr), IntPtr.Zero)
    End Sub

    Private Sub SendInputKey(vKey As UInteger, duration As Integer)
        Dim inputDown As New NativeMethods.INPUT()
        inputDown.type = NativeMethods.INPUT_KEYBOARD
        inputDown.ki = New NativeMethods.KEYBDINPUT With {
            .wVk = CUShort(vKey),
            .dwFlags = 0
        }

        Dim inputUp As New NativeMethods.INPUT()
        inputUp.type = NativeMethods.INPUT_KEYBOARD
        inputUp.ki = New NativeMethods.KEYBDINPUT With {
            .wVk = CUShort(vKey),
            .dwFlags = NativeMethods.KEYEVENTF_KEYUP
        }

        NativeMethods.SendInput(1UI, inputDown, Marshal.SizeOf(GetType(NativeMethods.INPUT)))
        Thread.Sleep(duration)
        NativeMethods.SendInput(1UI, inputUp, Marshal.SizeOf(GetType(NativeMethods.INPUT)))
    End Sub
End Class
