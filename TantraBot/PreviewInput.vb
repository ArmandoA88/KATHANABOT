Imports System.Diagnostics

' One instance belongs to one preview for the lifetime of that exact game window.
' Windows sends real keyboard repeats to the tile. Forward their original scan codes
' and let the receiving game translate its own characters.
Friend NotInheritable Class PreviewInput
    Implements IDisposable

    Friend Const MouseMove As Integer = &H200, LeftDown As Integer = &H201, LeftUp As Integer = &H202,
        LeftDouble As Integer = &H203, RightDown As Integer = &H204, RightUp As Integer = &H205,
        RightDouble As Integer = &H206, MiddleDown As Integer = &H207, MiddleUp As Integer = &H208,
        MiddleDouble As Integer = &H209, Wheel As Integer = &H20A, HorizontalWheel As Integer = &H20E
    Private Const LeftMask As Integer = 1, RightMask As Integer = 2, MiddleMask As Integer = 16
    Private ReadOnly _hwnd As IntPtr
    Private ReadOnly _pid As Integer
    Private ReadOnly _started As Long
    Private _client As Process
    Private _buttons As Integer
    Private _dragReceiver, _lastPosition As IntPtr
    Private ReadOnly _keys As New Dictionary(Of Integer, (Receiver As IntPtr, Release As IntPtr))

    Friend Sub New(window As LauncherWindowNumbering.NumberedLauncher)
        _hwnd = window.Handle
        _pid = window.Pid
        _started = window.Started
    End Sub

    Friend ReadOnly Property Dragging As Boolean
        Get
            Return _buttons <> 0
        End Get
    End Property

    Friend ReadOnly Property Holding As Boolean
        Get
            Return Dragging OrElse _keys.Count > 0
        End Get
    End Property

    Private Function SameGame() As Boolean
        If Not KeyPresserInput.IsValidTarget(_hwnd, _pid) Then Return False
        Try
            If _client Is Nothing Then
                _client = Process.GetProcessById(_pid)
            End If
            Return Not _client.HasExited AndAlso _client.StartTime.ToUniversalTime().Ticks = _started
        Catch ex As Exception When TypeOf ex Is ComponentModel.Win32Exception OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
            Return False
        End Try
    End Function

    Friend Function Ready(size As Size) As Boolean
        Dim client As NativeMethods.RECT
        Return size.Width > 0 AndAlso size.Height > 0 AndAlso SameGame() AndAlso
            NativeMethods.IsWindowVisible(_hwnd) AndAlso NativeMethods.IsWindowEnabled(_hwnd) AndAlso
            Not NativeMethods.IsIconic(_hwnd) AndAlso Not NativeMethods.IsHungAppWindow(_hwnd) AndAlso
            NativeMethods.GetClientRect(_hwnd, client) AndAlso client.Right = size.Width AndAlso client.Bottom = size.Height
    End Function

    Private Function Post(receiver As IntPtr, msg As Integer, wp As IntPtr, lp As IntPtr) As Boolean
        Return SameGame() AndAlso (receiver = _hwnd OrElse
            (KeyPresserInput.IsValidTarget(receiver, _pid) AndAlso NativeMethods.IsChild(_hwnd, receiver))) AndAlso
            NativeMethods.PostMessage(receiver, msg, wp, lp)
    End Function

    Friend Function KeyDown(key As Integer, data As IntPtr) As Boolean
        Dim receiver = KeyPresserInput.BackgroundReceiver(_hwnd, _pid)
        Dim prior = _keys.GetValueOrDefault(key)
        If prior.Receiver <> IntPtr.Zero AndAlso prior.Receiver <> receiver Then Return False
        ' Never transfer an auto-repeat to a newly selected tile.
        If prior.Receiver = IntPtr.Zero AndAlso (data.ToInt64() And &H40000000L) <> 0 Then Return False
        If Not Post(receiver, NativeMethods.WM_KEYDOWN, New IntPtr(key), data) Then Return False
        Dim release = (data.ToInt64() And &H1FFF0000L) Or &HC0000001L
        _keys(key) = (receiver, New IntPtr(release))
        Return True
    End Function

    Friend Sub KeyUp(key As Integer)
        Dim held As (Receiver As IntPtr, Release As IntPtr)
        If _keys.Remove(key, held) Then Post(held.Receiver, NativeMethods.WM_KEYUP, New IntPtr(key), held.Release)
    End Sub

    Friend Shared Function MapPoint(location As Drawing.Point, image As Rectangle, size As Size) As Drawing.Point
        Dim x = Math.Clamp(location.X - image.X, 0, image.Width - 1)
        Dim y = Math.Clamp(location.Y - image.Y, 0, image.Height - 1)
        Return New Drawing.Point(CInt(x * CDbl(size.Width - 1) / Math.Max(1, image.Width - 1)),
                         CInt(y * CDbl(size.Height - 1) / Math.Max(1, image.Height - 1)))
    End Function

    Friend Function Pointer(msg As Integer, wp As IntPtr, point As Drawing.Point) As Boolean
        Dim p As New NativeMethods.POINT With {.X = point.X, .Y = point.Y}
        Dim receiver = _dragReceiver
        Dim buttons = _buttons
        Dim flags = wp.ToInt64() And &HCL ' MK_SHIFT and MK_CONTROL
        If msg = Wheel OrElse msg = HorizontalWheel Then
            ' Wheel coordinates are screen pixels even when the client is covered.
            If Not NativeMethods.ClientToScreen(_hwnd, p) Then Return False
            receiver = _hwnd
            flags = flags Or (wp.ToInt64() And &HFFFF0000L)
        Else
            If Not Dragging Then
                receiver = KeyPresserInput.MouseReceiver(_hwnd, _pid, p)
            ElseIf receiver <> _hwnd Then
                KeyPresserInput.MapWindowPoints(_hwnd, receiver, p, 1UI)
            End If
            Select Case msg
                Case LeftDown
                    buttons = buttons Or LeftMask
                Case RightDown
                    buttons = buttons Or RightMask
                Case MiddleDown
                    buttons = buttons Or MiddleMask
                Case LeftUp
                    buttons = buttons And Not LeftMask
                Case RightUp
                    buttons = buttons And Not RightMask
                Case MiddleUp
                    buttons = buttons And Not MiddleMask
            End Select
            If buttons = _buttons AndAlso msg <> MouseMove Then Return False
        End If
        Dim position As New IntPtr((p.Y << 16) Or (p.X And &HFFFF))
        If Not Post(receiver, msg, New IntPtr(flags Or buttons), position) Then Return False
        If msg <> Wheel AndAlso msg <> HorizontalWheel Then
            _buttons = buttons
            _lastPosition = position
            _dragReceiver = If(Dragging, receiver, IntPtr.Zero)
        End If
        Return True
    End Function

    Friend Sub ReleaseButtons()
        For Each mask In {LeftMask, RightMask, MiddleMask}
            If (_buttons And mask) = 0 Then Continue For
            _buttons = _buttons And Not mask
            Dim msg = If(mask = LeftMask, LeftUp, If(mask = RightMask, RightUp, MiddleUp))
            Post(_dragReceiver, msg, New IntPtr(_buttons), _lastPosition)
        Next
        _dragReceiver = IntPtr.Zero
    End Sub

    Friend Sub ReleaseAll()
        ReleaseButtons()
        For Each key In _keys.Keys.ToArray()
            KeyUp(key)
        Next
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        ReleaseAll()
        _client?.Dispose()
        _client = Nothing
    End Sub
End Class
