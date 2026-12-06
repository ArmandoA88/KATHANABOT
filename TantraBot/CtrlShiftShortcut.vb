Imports System.Runtime.InteropServices
Imports System.Windows.Forms

Public NotInheritable Class CtrlShiftShortcut
    Public Const InputMessage As Integer = &HFF
    Private Const InputSink As UInteger = &H100UI
    Private Const RemoveDevice As UInteger = 1UI
    Private Const ReadInput As UInteger = &H10000003UI

    <StructLayout(LayoutKind.Sequential)>
    Private Structure RawDevice
        Public UsagePage As UShort
        Public Usage As UShort
        Public Flags As UInteger
        Public Target As IntPtr
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure RawHeader
        Public DeviceType As UInteger
        Public Size As UInteger
        Public Device As IntPtr
        Public Parameter As IntPtr
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure KeyboardPacket
        Public Header As RawHeader
        Public ScanCode As UShort
        Public Flags As UShort
        Public Reserved As UShort
        Public VirtualKey As UShort
        Public Message As UInteger
        Public ExtraInformation As UInteger
    End Structure

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function RegisterRawInputDevices(ByRef device As RawDevice, count As UInteger, size As UInteger) As Boolean
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function GetRawInputData(handle As IntPtr, command As UInteger, ByRef packet As KeyboardPacket,
                                            ByRef size As UInteger, headerSize As UInteger) As UInteger
    End Function

    Private ReadOnly _heldModifiers As New HashSet(Of Keys)
    Private _paired As Boolean
    Private _canceled As Boolean

    Public Function SetTarget(window As IntPtr) As Boolean
        _heldModifiers.Clear()
        _paired = False
        _canceled = False
        Dim device As New RawDevice With {.UsagePage = 1, .Usage = 6, .Target = window,
            .Flags = If(window = IntPtr.Zero, RemoveDevice, InputSink)}
        Return RegisterRawInputDevices(device, 1UI, CUInt(Marshal.SizeOf(Of RawDevice)()))
    End Function

    Public Function HandleInput(handle As IntPtr) As Boolean
        Dim packet As New KeyboardPacket
        Dim size = CUInt(Marshal.SizeOf(Of KeyboardPacket)())
        Dim copied = GetRawInputData(handle, ReadInput, packet, size, CUInt(Marshal.SizeOf(Of RawHeader)()))
        If copied <> CUInt(Marshal.SizeOf(Of KeyboardPacket)()) OrElse packet.Header.DeviceType <> 1 Then Return False
        Dim key = CType(packet.VirtualKey, Keys)
        Select Case key
            Case Keys.ControlKey
                key = If((packet.Flags And 2) <> 0, Keys.RControlKey, Keys.LControlKey)
            Case Keys.ShiftKey
                key = If(packet.ScanCode = &H36, Keys.RShiftKey, Keys.LShiftKey)
            Case Keys.Menu
                key = If((packet.Flags And 2) <> 0, Keys.RMenu, Keys.LMenu)
        End Select
        Return HandleKey(key, (packet.Flags And 1) = 0)
    End Function

    Public Function HandleKey(key As Keys, pressed As Boolean) As Boolean
        Select Case key
            Case Keys.LControlKey, Keys.RControlKey, Keys.LShiftKey, Keys.RShiftKey
            Case Keys.LMenu, Keys.RMenu, Keys.LWin, Keys.RWin
                _canceled = True
            Case Else
                If _heldModifiers.Count > 0 Then _canceled = True
                Return False
        End Select

        If pressed Then
            _heldModifiers.Add(key)
            Dim ctrl = _heldModifiers.Contains(Keys.LControlKey) OrElse _heldModifiers.Contains(Keys.RControlKey)
            Dim shift = _heldModifiers.Contains(Keys.LShiftKey) OrElse _heldModifiers.Contains(Keys.RShiftKey)
            If ctrl AndAlso shift Then _paired = True
        Else
            _heldModifiers.Remove(key)
            If _heldModifiers.Count = 0 Then
                ' Wait for release so longer shortcuts such as Ctrl+Shift+Esc can cancel the toggle.
                Dim toggle = _paired AndAlso Not _canceled
                _paired = False
                _canceled = False
                Return toggle
            End If
        End If
        Return False
    End Function
End Class
