Imports System.Drawing

' Reads target identity and geometry without activating or repainting any window.
Public NotInheritable Class GameOverlayTarget
    Private Sub New()
    End Sub

    Public Shared Function TryGetVisibleClient(hwnd As IntPtr, processId As Integer,
                                              ByRef bounds As Rectangle) As Boolean
        bounds = Rectangle.Empty
        If Not IsEligibleForegroundTarget(hwnd, processId) Then Return False

        Dim first As Rectangle
        If Not TryReadClientBounds(hwnd, first) Then Return False
        If Not IsEligibleForegroundTarget(hwnd, processId) Then Return False

        ' A move/resize or foreground switch during these reads must not leave
        ' the floating control anchored to stale geometry or another app.
        Dim current As Rectangle
        If Not TryReadClientBounds(hwnd, current) OrElse current <> first Then Return False
        If Not IsEligibleForegroundTarget(hwnd, processId) Then Return False

        bounds = current
        Return True
    End Function

    Private Shared Function IsEligibleForegroundTarget(hwnd As IntPtr, processId As Integer) As Boolean
        If Not KeyPresserInput.IsValidTarget(hwnd, processId) OrElse
            Not NativeMethods.IsWindowVisible(hwnd) OrElse NativeMethods.IsIconic(hwnd) Then Return False

        Dim foreground As IntPtr = NativeMethods.GetForegroundWindow()
        If foreground = IntPtr.Zero OrElse (foreground <> hwnd AndAlso Not NativeMethods.IsChild(hwnd, foreground)) Then Return False

        ' A separate owned popup is not a child of the selected game window.
        ' The bot's configuration window and all other foreground apps fail here.
        Return KeyPresserInput.IsValidTarget(foreground, processId)
    End Function

    Private Shared Function TryReadClientBounds(hwnd As IntPtr, ByRef bounds As Rectangle) As Boolean
        bounds = Rectangle.Empty
        Dim client As NativeMethods.RECT
        If Not NativeMethods.GetClientRect(hwnd, client) OrElse
            CLng(client.Right) - client.Left <= 0 OrElse CLng(client.Bottom) - client.Top <= 0 Then Return False

        Dim topLeft As New NativeMethods.POINT With {.X = client.Left, .Y = client.Top}
        Dim bottomRight As New NativeMethods.POINT With {.X = client.Right, .Y = client.Bottom}
        If Not NativeMethods.ClientToScreen(hwnd, topLeft) OrElse
            Not NativeMethods.ClientToScreen(hwnd, bottomRight) Then Return False

        Dim left As Integer = Math.Min(topLeft.X, bottomRight.X)
        Dim top As Integer = Math.Min(topLeft.Y, bottomRight.Y)
        Dim width As Long = Math.Abs(CLng(bottomRight.X) - topLeft.X)
        Dim height As Long = Math.Abs(CLng(bottomRight.Y) - topLeft.Y)
        If width <= 0 OrElse height <= 0 OrElse width > Integer.MaxValue OrElse height > Integer.MaxValue Then Return False

        bounds = New Rectangle(left, top, CInt(width), CInt(height))
        Return True
    End Function
End Class
