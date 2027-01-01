Imports System.ComponentModel
Imports System.Runtime.InteropServices

Public NotInheritable Class KeyPresserInput
    Private Sub New()
    End Sub

    Public Shared Function IsValidTarget(hwnd As IntPtr, processId As Integer) As Boolean
        If hwnd = IntPtr.Zero OrElse processId <= 0 OrElse Not NativeMethods.IsWindow(hwnd) Then
            Return False
        End If

        Dim actualProcessId As UInteger
        Return NativeMethods.GetWindowThreadProcessId(hwnd, actualProcessId) <> 0UI AndAlso
            actualProcessId = CUInt(processId)
    End Function

    Public Shared Function TryPressBackground(hwnd As IntPtr, processId As Integer, key As String,
                                             ByRef errorMessage As String) As Boolean
        Dim virtualKey = SkillVirtualKey(key, errorMessage)
        Return virtualKey <> 0 AndAlso TryPressBackgroundKey(hwnd, processId, virtualKey, errorMessage)
    End Function

    Private Shared Function SkillVirtualKey(key As String, ByRef errorMessage As String) As UInteger
        Dim token = If(key, String.Empty).Trim().ToUpperInvariant()
        If Not KeyPresserSettings.SupportedKeys.Contains(token) Then
            errorMessage = "Choose a supported key (1–0, E, R, F, or F1–F10)."
            Return 0UI
        End If
        errorMessage = String.Empty
        If token.Length = 1 Then Return CUInt(AscW(token(0)))
        Return CUInt([Enum].Parse(Of Keys)(token))
    End Function

    Friend Shared Function BackgroundReceiver(hwnd As IntPtr, processId As Integer) As IntPtr
        Dim actualProcessId As UInteger
        Dim threadId = NativeMethods.GetWindowThreadProcessId(hwnd, actualProcessId)
        If threadId = 0 OrElse actualProcessId <> processId Then Return IntPtr.Zero
        Dim info As New NativeMethods.GUITHREADINFO With {.cbSize = CUInt(Marshal.SizeOf(Of NativeMethods.GUITHREADINFO)())}
        If NativeMethods.GetGUIThreadInfo(threadId, info) AndAlso info.hwndFocus <> IntPtr.Zero Then
            If NativeMethods.IsChild(hwnd, info.hwndFocus) AndAlso IsValidTarget(info.hwndFocus, processId) Then Return info.hwndFocus
        End If
        Return hwnd
    End Function

    <DllImport("user32.dll")>
    Private Shared Function ChildWindowFromPointEx(parent As IntPtr, point As NativeMethods.POINT, flags As UInteger) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function MapWindowPoints(source As IntPtr, destination As IntPtr, ByRef point As NativeMethods.POINT, count As UInteger) As Integer
    End Function

    Friend Shared Function MouseReceiver(hwnd As IntPtr, pid As Integer, ByRef p As NativeMethods.POINT) As IntPtr
        Dim receiver = hwnd
        Do
            Dim child = ChildWindowFromPointEx(receiver, p, 7UI)
            If child = receiver OrElse child = IntPtr.Zero Then Exit Do
            If Not IsValidTarget(child, pid) Then Return IntPtr.Zero
            MapWindowPoints(receiver, child, p, 1UI)
            receiver = child
        Loop
        If Not IsValidTarget(receiver, pid) OrElse (receiver <> hwnd AndAlso Not NativeMethods.IsChild(hwnd, receiver)) Then Return IntPtr.Zero
        Return receiver
    End Function

    Friend Shared Function TryClickBackground(hwnd As IntPtr, pid As Integer, button As Drawing.Point) As Boolean
        Dim client As NativeMethods.RECT
        If Not IsValidTarget(hwnd, pid) OrElse NativeMethods.IsIconic(hwnd) OrElse Not NativeMethods.GetClientRect(hwnd, client) OrElse
            button.X < 0 OrElse button.X >= client.Right OrElse button.Y < 0 OrElse button.Y >= client.Bottom Then Return False
        Dim p As New NativeMethods.POINT With {.X = button.X, .Y = button.Y}
        Dim receiver = MouseReceiver(hwnd, pid, p)
        If receiver = IntPtr.Zero Then Return False
        Dim location As New IntPtr((p.Y << 16) Or (p.X And &HFFFF))
        Return NativeMethods.PostMessage(receiver, &H201, New IntPtr(1), location) AndAlso NativeMethods.PostMessage(receiver, &H202, IntPtr.Zero, location)
    End Function

    Friend Shared Function TryPressBackgroundKey(hwnd As IntPtr, processId As Integer, virtualKey As UInteger,
                                                 ByRef errorMessage As String, Optional expectedReceiver As IntPtr = Nothing,
                                                 Optional foregroundOnly As Boolean = False) As Boolean
        Dim receiver, upParam As IntPtr
        Return TryPostBackgroundDown(hwnd, processId, virtualKey, receiver, upParam, errorMessage, expectedReceiver, foregroundOnly) AndAlso
            TryPostBackgroundUp(hwnd, processId, virtualKey, receiver, upParam, errorMessage)
    End Function

    ' A held key must return to the original receiver with the original scan code.
    Friend Shared Function TryPostBackgroundDown(hwnd As IntPtr, processId As Integer, virtualKey As UInteger,
                                                  ByRef receiver As IntPtr, ByRef upParam As IntPtr, ByRef errorMessage As String,
                                                  expectedReceiver As IntPtr, Optional foregroundOnly As Boolean = False,
                                                  Optional isRepeat As Boolean = False) As Boolean
        If Not IsValidTarget(hwnd, processId) Then
            errorMessage = "The selected target window is no longer available. Select it again."
            Return False
        End If

        receiver = BackgroundReceiver(hwnd, processId)
        If expectedReceiver <> IntPtr.Zero AndAlso receiver <> expectedReceiver Then
            errorMessage = "The target input field changed."
            Return False
        End If
        Dim actualProcessId As UInteger
        Dim receiverThreadId As UInteger = NativeMethods.GetWindowThreadProcessId(receiver, actualProcessId)
        If receiverThreadId = 0UI OrElse actualProcessId <> CUInt(processId) Then
            errorMessage = "The target input window is no longer available. Select the target again."
            Return False
        End If
        Dim scanCode As UInteger = NativeMethods.MapVirtualKeyEx(virtualKey, 0UI, NativeMethods.GetKeyboardLayout(receiverThreadId))
        If scanCode = 0UI Then
            errorMessage = "Windows could not map the key for the target keyboard layout."
            Return False
        End If

        Dim downBits As UInteger = 1UI Or ((scanCode And &HFFUI) << 16)
        If isRepeat Then downBits = downBits Or &H40000000UI ' Previous key state is down.
        Dim upBits As UInteger = downBits Or &HC0000000UI
        Dim downParam As IntPtr = ToMessageLParam(downBits)
        upParam = ToMessageLParam(upBits)
        Dim keyParam As New IntPtr(CLng(virtualKey))

        ' PostMessage targets this HWND directly. Do not activate the target or
        ' alter global keyboard state while the user works in another window.
        If Not IsValidTarget(hwnd, processId) OrElse Not IsValidTarget(receiver, processId) OrElse
            (receiver <> hwnd AndAlso Not NativeMethods.IsChild(hwnd, receiver)) Then
            errorMessage = "The target input window changed before the key could be queued. Select the target again."
            Return False
        End If
        If foregroundOnly AndAlso (Not IsTargetForeground(hwnd, processId) OrElse IsModifierPressed() OrElse IsPressed(CInt(virtualKey))) Then
            errorMessage = "Waiting for the selected target window and released keys."
            Return False
        End If

        Marshal.SetLastPInvokeError(0)
        If Not NativeMethods.PostMessage(receiver, NativeMethods.WM_KEYDOWN, keyParam, downParam) Then
            errorMessage = BackgroundFailure("key-down", Marshal.GetLastWin32Error())
            Return False
        End If
        Return True
    End Function

    Friend Shared Function TryPostBackgroundUp(hwnd As IntPtr, processId As Integer, virtualKey As UInteger,
                                                receiver As IntPtr, upParam As IntPtr, ByRef errorMessage As String) As Boolean
        ' Recheck identity before the release as handles may be destroyed/reused.
        If Not IsValidTarget(hwnd, processId) OrElse Not IsValidTarget(receiver, processId) OrElse
            (receiver <> hwnd AndAlso Not NativeMethods.IsChild(hwnd, receiver)) Then
            errorMessage = "The target input window closed before key-up could be queued."
            Return False
        End If
        Marshal.SetLastPInvokeError(0)
        If Not NativeMethods.PostMessage(receiver, NativeMethods.WM_KEYUP, New IntPtr(CLng(virtualKey)), upParam) Then
            errorMessage = BackgroundFailure("key-up", Marshal.GetLastWin32Error())
            Return False
        End If

        ' Success means queued, not proof that the target supports these messages.
        Return True
    End Function

    Friend Shared Function ToMessageLParam(bits As UInteger) As IntPtr
        If IntPtr.Size = 8 Then
            Return New IntPtr(CLng(bits))
        End If
        Return New IntPtr(BitConverter.ToInt32(BitConverter.GetBytes(bits), 0))
    End Function

    Private Shared Function BackgroundFailure(phase As String, nativeError As Integer) As String
        Dim detail As String = If(nativeError = 0, "Windows blocked the message.", New Win32Exception(nativeError).Message)
        Return $"Background {phase} failed. {detail} If the target runs as administrator, run {BotName} at the same permission level."
    End Function

    Public Shared Function IsTargetForeground(hwnd As IntPtr, processId As Integer) As Boolean
        If hwnd = IntPtr.Zero OrElse processId <= 0 OrElse Not NativeMethods.IsWindow(hwnd) Then
            Return False
        End If

        Dim actualProcessId As UInteger
        NativeMethods.GetWindowThreadProcessId(hwnd, actualProcessId)
        Return actualProcessId = CUInt(processId) AndAlso
            NativeMethods.IsWindowVisible(hwnd) AndAlso
            Not NativeMethods.IsIconic(hwnd) AndAlso
            NativeMethods.GetForegroundWindow() = hwnd
    End Function

    Public Shared Function IsModifierPressed() As Boolean
        ' Do not turn a scheduled key into an unintended system/application shortcut.
        Return IsPressed(&H10) OrElse IsPressed(&H11) OrElse IsPressed(&H12) OrElse
            IsPressed(&H5B) OrElse IsPressed(&H5C)
    End Function

    Public Shared Function TryPress(hwnd As IntPtr, processId As Integer, key As String,
                                   ByRef errorMessage As String) As Boolean
        Dim virtualKey = SkillVirtualKey(key, errorMessage)
        Return virtualKey <> 0 AndAlso TryPressForegroundKey(hwnd, processId, virtualKey, errorMessage)
    End Function

    Friend Shared Function TryPressForegroundKey(hwnd As IntPtr, processId As Integer, virtualKey As UInteger,
                                                ByRef errorMessage As String) As Boolean
        If Not IsTargetForeground(hwnd, processId) Then
            errorMessage = "Waiting for the selected target window to be in the foreground."
            Return False
        End If
        If IsModifierPressed() Then
            errorMessage = "Waiting for Ctrl, Alt, Shift and Windows keys to be released."
            Return False
        End If

        Dim keyName = If(virtualKey >= CUInt(Keys.F1) AndAlso virtualKey <= CUInt(Keys.F10),
                         CType(virtualKey, Keys).ToString(), ChrW(CInt(virtualKey)).ToString())
        If IsPressed(CInt(virtualKey)) Then
            errorMessage = $"Waiting for key {keyName} to be released."
            Return False
        End If
        ' These two physical keys are global bot shortcuts. A skill press goes directly
        ' to the game so Windows leaves the physical toggle and emergency stop available.
        If virtualKey = CUInt(Keys.F8) OrElse virtualKey = CUInt(Keys.F10) Then
            Return TryPressBackgroundKey(hwnd, processId, virtualKey, errorMessage, foregroundOnly:=True)
        End If

        Dim actualProcessId As UInteger
        Dim threadId As UInteger = NativeMethods.GetWindowThreadProcessId(hwnd, actualProcessId)
        Dim scanCode As UInteger = NativeMethods.MapVirtualKeyEx(virtualKey, 0UI, NativeMethods.GetKeyboardLayout(threadId))
        If scanCode = 0 Then
            errorMessage = $"Windows could not map key {keyName} for the target keyboard layout."
            Return False
        End If

        Dim inputs As NativeMethods.INPUT() = {
            New NativeMethods.INPUT With {
                .type = NativeMethods.INPUT_KEYBOARD,
                .ki = New NativeMethods.KEYBDINPUT With {
                    .wScan = CUShort(scanCode), .dwFlags = NativeMethods.KEYEVENTF_SCANCODE
                }
            },
            New NativeMethods.INPUT With {
                .type = NativeMethods.INPUT_KEYBOARD,
                .ki = New NativeMethods.KEYBDINPUT With {
                    .wScan = CUShort(scanCode),
                    .dwFlags = NativeMethods.KEYEVENTF_SCANCODE Or NativeMethods.KEYEVENTF_KEYUP
                }
            }
        }

        ' Recheck after constructing the batch. SendInput has no process parameter:
        ' it delivers to the foreground input queue, so never send to a stale target.
        If Not IsTargetForeground(hwnd, processId) OrElse IsModifierPressed() Then
            errorMessage = "Waiting for the selected target window and released modifier keys."
            Return False
        End If

        Marshal.SetLastPInvokeError(0)
        Dim sent As UInteger = NativeMethods.SendInputArray(2UI, inputs, Marshal.SizeOf(Of NativeMethods.INPUT)())
        Dim nativeError As Integer = Marshal.GetLastWin32Error()
        If sent = 2UI Then
            Return True
        End If

        ' If Windows accepted only key-down, make a best effort to release it.
        If sent = 1UI Then
            Dim release As NativeMethods.INPUT = inputs(1)
            NativeMethods.SendInput(1UI, release, Marshal.SizeOf(Of NativeMethods.INPUT)())
        End If
        Dim detail As String = If(nativeError = 0, "Windows blocked the input.", New Win32Exception(nativeError).Message)
        errorMessage = $"SendInput failed ({sent}/2 events). {detail} If the target runs as administrator, run {BotName} at the same permission level."
        Return False
    End Function

    Private Shared Function IsPressed(virtualKey As Integer) As Boolean
        Return (CInt(NativeMethods.GetAsyncKeyState(virtualKey)) And &H8000) <> 0
    End Function
End Class
