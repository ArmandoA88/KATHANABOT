Imports System.Drawing
Imports System.Runtime.InteropServices

Public Module NativeMethods
    Public Const WM_KEYDOWN As Integer = &H100
    Public Const WM_KEYUP As Integer = &H101
    Public Const WM_HOTKEY As Integer = &H312

    Public Const MOD_ALT As Integer = &H1
    Public Const MOD_CONTROL As Integer = &H2
    Public Const MOD_SHIFT As Integer = &H4
    Public Const MOD_WIN As Integer = &H8

    Public Const PW_CLIENTONLY As UInteger = &H1UI

    <StructLayout(LayoutKind.Sequential)>
    Public Structure RECT
        Public Left As Integer
        Public Top As Integer
        Public Right As Integer
        Public Bottom As Integer
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Public Structure POINT
        Public X As Integer
        Public Y As Integer
    End Structure

    <DllImport("user32.dll", SetLastError:=True, CharSet:=CharSet.Unicode)>
    Public Function FindWindow(lpClassName As String, lpWindowName As String) As IntPtr
    End Function

    <DllImport("user32.dll", SetLastError:=True, CharSet:=CharSet.Unicode)>
    Public Function FindWindowEx(hWndParent As IntPtr, hWndChildAfter As IntPtr, lpszClass As String, lpszWindow As String) As IntPtr
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function EnumWindows(lpEnumFunc As EnumWindowsProc, lParam As IntPtr) As Boolean
    End Function

    Public Delegate Function EnumWindowsProc(hWnd As IntPtr, lParam As IntPtr) As Boolean

    <DllImport("user32.dll", SetLastError:=True, CharSet:=CharSet.Unicode)>
    Public Function GetWindowText(hWnd As IntPtr, lpString As System.Text.StringBuilder, nMaxCount As Integer) As Integer
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function IsWindowVisible(hWnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Public Function IsWindowEnabled(hWnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function IsWindow(hWnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Public Function GetForegroundWindow() As IntPtr
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function GetWindowThreadProcessId(hWnd As IntPtr, ByRef processId As UInteger) As UInteger
    End Function

    <DllImport("user32.dll")>
    Public Function IsChild(parentHwnd As IntPtr, hwnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function GetGUIThreadInfo(threadId As UInteger, ByRef info As GUITHREADINFO) As Boolean
    End Function

    <StructLayout(LayoutKind.Sequential)>
    Public Structure GUITHREADINFO
        Public cbSize As UInteger
        Public flags As UInteger
        Public hwndActive As IntPtr
        Public hwndFocus As IntPtr
        Public hwndCapture As IntPtr
        Public hwndMenuOwner As IntPtr
        Public hwndMoveSize As IntPtr
        Public hwndCaret As IntPtr
        Public rcCaret As RECT
    End Structure

    <DllImport("user32.dll")>
    Public Function IsIconic(hWnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Public Function SetForegroundWindow(hWnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Public Function ShowWindowAsync(hWnd As IntPtr, command As Integer) As Boolean
    End Function

    <DllImport("user32.dll")>
    Public Function IsHungAppWindow(hWnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Public Function ShowWindow(hWnd As IntPtr, command As Integer) As Boolean
    End Function

    <DllImport("user32.dll")>
    Public Function GetAsyncKeyState(virtualKey As Integer) As Short
    End Function

    <DllImport("user32.dll")>
    Public Function GetKeyboardLayout(threadId As UInteger) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="MapVirtualKeyExW")>
    Public Function MapVirtualKeyEx(code As UInteger, mapType As UInteger, keyboardLayout As IntPtr) As UInteger
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function GetClientRect(hWnd As IntPtr, ByRef lpRect As RECT) As Boolean
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function GetWindowRect(hwnd As IntPtr, ByRef rect As RECT) As Boolean
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function ClientToScreen(hWnd As IntPtr, ByRef lpPoint As POINT) As Boolean
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function PrintWindow(hWnd As IntPtr, hdcBlt As IntPtr, nFlags As UInteger) As Boolean
    End Function

    <DllImport("user32.dll", EntryPoint:="PostMessageW", ExactSpelling:=True, SetLastError:=True)>
    Public Function PostMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function RegisterHotKey(hWnd As IntPtr, id As Integer, fsModifiers As UInteger, vk As UInteger) As Boolean
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function UnregisterHotKey(hWnd As IntPtr, id As Integer) As Boolean
    End Function

    <StructLayout(LayoutKind.Sequential)>
    Public Structure INPUT
        Public type As UInteger
        Public data As INPUTUNION

        ' The native members share one union. Sequentially storing all three
        ' makes cbSize invalid and puts keyboard data at the wrong offset.
        Public Property mi As MOUSEINPUT
            Get
                Return data.mi
            End Get
            Set(value As MOUSEINPUT)
                data.mi = value
            End Set
        End Property

        Public Property ki As KEYBDINPUT
            Get
                Return data.ki
            End Get
            Set(value As KEYBDINPUT)
                data.ki = value
            End Set
        End Property

        Public Property hi As HARDWAREINPUT
            Get
                Return data.hi
            End Get
            Set(value As HARDWAREINPUT)
                data.hi = value
            End Set
        End Property
    End Structure

    <StructLayout(LayoutKind.Explicit)>
    Public Structure INPUTUNION
        <FieldOffset(0)> Public mi As MOUSEINPUT
        <FieldOffset(0)> Public ki As KEYBDINPUT
        <FieldOffset(0)> Public hi As HARDWAREINPUT
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Public Structure MOUSEINPUT
        Public dx As Integer
        Public dy As Integer
        Public mouseData As UInteger
        Public dwFlags As UInteger
        Public time As UInteger
        Public dwExtraInfo As IntPtr
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Public Structure KEYBDINPUT
        Public wVk As UShort
        Public wScan As UShort
        Public dwFlags As UInteger
        Public time As UInteger
        Public dwExtraInfo As IntPtr
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Public Structure HARDWAREINPUT
        Public uMsg As UInteger
        Public wParamL As UShort
        Public wParamH As UShort
    End Structure

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function SendInput(nInputs As UInteger, ByRef pInputs As INPUT, cbSize As Integer) As UInteger
    End Function

    <DllImport("user32.dll", EntryPoint:="SendInput", SetLastError:=True)>
    Public Function SendInputArray(nInputs As UInteger, <[In](), MarshalAs(UnmanagedType.LPArray, SizeParamIndex:=0)> inputs As INPUT(), cbSize As Integer) As UInteger
    End Function

    Public Const INPUT_KEYBOARD As UInteger = 1UI
    Public Const KEYEVENTF_KEYUP As UInteger = &H2UI
    Public Const KEYEVENTF_SCANCODE As UInteger = &H8UI
    Public Const SW_RESTORE As Integer = 9
    Public Const MOD_NOREPEAT As UInteger = &H4000UI

    Public Function ToRectangle(rect As RECT) As Rectangle
        Return Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom)
    End Function

    Public Function ToClientScreenRect(hwnd As IntPtr) As Rectangle
        Dim client As RECT
        If Not GetClientRect(hwnd, client) Then
            Return Rectangle.Empty
        End If

        Dim origin As New POINT With {.X = client.Left, .Y = client.Top}
        If Not ClientToScreen(hwnd, origin) Then
            Return Rectangle.Empty
        End If

        Return New Rectangle(origin.X, origin.Y, Math.Max(1, client.Right - client.Left), Math.Max(1, client.Bottom - client.Top))
    End Function
End Module
