Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Runtime.InteropServices

' Read only displayed screen pixels. No target repaint or activation is requested.
Public NotInheritable Class TargetPixelCapture
    Private Const MaxPixels As Long = 16777216

    Private Sub New()
    End Sub

    ' The caller owns and must dispose the bitmap returned on success.
    Public Shared Function TryCaptureClient(hwnd As IntPtr, processId As Integer,
                                           ByRef bitmap As Bitmap, ByRef errorMessage As String) As Boolean
        bitmap = Nothing
        errorMessage = String.Empty
        Dim bounds As Rectangle
        If Not TryGetBounds(hwnd, processId, bounds, errorMessage) Then Return False
        If CLng(bounds.Width) * bounds.Height > MaxPixels Then
            errorMessage = "The target client area is too large for a preview. Direct pixel checks remain available."
            Return False
        End If
        If Not IsEntireClientUnobscured(hwnd, processId, bounds) Then
            errorMessage = "Keep the whole game client visible and uncovered to capture its preview."
            Return False
        End If

        Dim candidate As Bitmap = Nothing
        Try
            candidate = New Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb)
            Using graphics As Graphics = Graphics.FromImage(candidate)
                graphics.CopyFromScreen(bounds.Location, System.Drawing.Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy)
            End Using
            Dim afterBounds As Rectangle
            If Not TryGetBounds(hwnd, processId, afterBounds, errorMessage) Then Return False
            If afterBounds <> bounds OrElse Not IsEntireClientUnobscured(hwnd, processId, bounds) Then
                errorMessage = "The target moved or became covered during capture. Pixel detection is waiting."
                Return False
            End If
            If Not IsReadable(candidate) Then
                errorMessage = "The target capture is blank or unreadable. Pixel detection is waiting."
                Return False
            End If

            bitmap = candidate
            candidate = Nothing
            Return True
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse
            TypeOf ex Is System.ComponentModel.Win32Exception OrElse
            TypeOf ex Is ExternalException OrElse TypeOf ex Is OutOfMemoryException
            errorMessage = "Could not capture the selected target: " & ex.Message
            Return False
        Finally
            If candidate IsNot Nothing Then candidate.Dispose()
        End Try
    End Function

    Public Shared Function TryReadClientPixel(hwnd As IntPtr, processId As Integer, clientPoint As System.Drawing.Point,
                                             ByRef sampledColor As Color, ByRef clientSize As Size,
                                             ByRef errorMessage As String) As Boolean
        sampledColor = Color.Empty
        clientSize = Size.Empty
        errorMessage = String.Empty
        Dim bounds As Rectangle
        If Not TryGetBounds(hwnd, processId, bounds, errorMessage) Then Return False
        If clientPoint.X < 0 OrElse clientPoint.Y < 0 OrElse clientPoint.X >= bounds.Width OrElse clientPoint.Y >= bounds.Height Then
            errorMessage = $"Pixel is outside the game client ({bounds.Width} x {bounds.Height}). Correct X/Y."
            Return False
        End If
        Dim screenPoint As New System.Drawing.Point(bounds.Left + clientPoint.X, bounds.Top + clientPoint.Y)
        If Not IsPointUnobscured(hwnd, processId, screenPoint) Then
            errorMessage = "The watched pixel is offscreen or covered. Keep that part of the game visible."
            Return False
        End If

        Dim dc As IntPtr = PixelCaptureNative.GetDC(IntPtr.Zero)
        If dc = IntPtr.Zero Then
            errorMessage = "Windows could not open the screen for a pixel read."
            Return False
        End If
        Dim colorRef As UInteger
        Try
            colorRef = PixelCaptureNative.GetPixel(dc, screenPoint.X, screenPoint.Y)
        Finally
            PixelCaptureNative.ReleaseDC(IntPtr.Zero, dc)
        End Try
        If colorRef = UInteger.MaxValue Then
            errorMessage = "The watched screen pixel is unavailable. Pixel detection is waiting."
            Return False
        End If

        Dim afterBounds As Rectangle
        If Not TryGetBounds(hwnd, processId, afterBounds, errorMessage) Then Return False
        If afterBounds <> bounds OrElse Not IsPointUnobscured(hwnd, processId, screenPoint) Then
            errorMessage = "The target moved, resized or became covered during the pixel read. Pixel detection is waiting."
            Return False
        End If

        sampledColor = Color.FromArgb(CInt(colorRef And &HFFUI), CInt((colorRef >> 8) And &HFFUI),
                                      CInt((colorRef >> 16) And &HFFUI))
        clientSize = bounds.Size
        Return True
    End Function

    Public Shared Function TryGetClientPoint(hwnd As IntPtr, processId As Integer, screenPoint As System.Drawing.Point,
                                            ByRef normalizedPoint As PointF, ByRef sampledColor As Color,
                                            ByRef errorMessage As String) As Boolean
        normalizedPoint = PointF.Empty
        sampledColor = Color.Empty
        Dim bounds As Rectangle
        If Not TryGetBounds(hwnd, processId, bounds, errorMessage) Then Return False
        If Not bounds.Contains(screenPoint) Then
            errorMessage = "Choose a pixel inside the visible client area of the selected target."
            Return False
        End If

        Dim point As New System.Drawing.Point(screenPoint.X - bounds.X, screenPoint.Y - bounds.Y)
        Dim pickedColor As Color
        Dim size As Size
        If Not TryReadClientPixel(hwnd, processId, point, pickedColor, size, errorMessage) Then Return False
        Dim afterBounds As Rectangle
        If Not TryGetBounds(hwnd, processId, afterBounds, errorMessage) Then Return False
        If afterBounds <> bounds OrElse size <> bounds.Size Then
            errorMessage = "The target moved or resized while picking. Choose the pixel again."
            Return False
        End If
        normalizedPoint = New PointF(CSng(point.X / CDbl(Math.Max(1, size.Width - 1))),
                                     CSng(point.Y / CDbl(Math.Max(1, size.Height - 1))))
        sampledColor = pickedColor
        Return True
    End Function

    Private Shared Function TryGetBounds(hwnd As IntPtr, processId As Integer, ByRef bounds As Rectangle,
                                         ByRef errorMessage As String) As Boolean
        bounds = Rectangle.Empty
        If Not KeyPresserInput.IsValidTarget(hwnd, processId) Then
            errorMessage = "The selected target window is no longer available."
            Return False
        End If
        If NativeMethods.IsIconic(hwnd) Then
            errorMessage = "Pixel detection is waiting because the target is minimized."
            Return False
        End If
        If Not NativeMethods.IsWindowVisible(hwnd) Then
            errorMessage = "Pixel detection is waiting because the target is hidden."
            Return False
        End If
        Dim client As NativeMethods.RECT
        If Not NativeMethods.GetClientRect(hwnd, client) Then
            errorMessage = "Windows could not read the target client area."
            Return False
        End If
        Dim width As Long = CLng(client.Right) - client.Left
        Dim height As Long = CLng(client.Bottom) - client.Top
        If width <= 0 OrElse height <= 0 OrElse width > 8192 OrElse height > 8192 Then
            errorMessage = "The target client area is empty or too large for pixel capture."
            Return False
        End If
        Dim origin As New NativeMethods.POINT With {.X = client.Left, .Y = client.Top}
        If Not NativeMethods.ClientToScreen(hwnd, origin) OrElse Not KeyPresserInput.IsValidTarget(hwnd, processId) Then
            errorMessage = "The selected target changed while reading its position."
            Return False
        End If
        bounds = New Rectangle(origin.X, origin.Y, CInt(width), CInt(height))
        Return True
    End Function

    Private Shared Function IsReadable(bitmap As Bitmap) As Boolean
        Dim first As Color = bitmap.GetPixel(0, 0)
        Dim varied As Boolean
        Dim lit As Integer
        For row As Integer = 0 To 16
            For column As Integer = 0 To 16
                Dim color As Color = bitmap.GetPixel(CInt(column * (bitmap.Width - 1L) \ 16),
                                                       CInt(row * (bitmap.Height - 1L) \ 16))
                If Math.Max(CInt(color.R), Math.Max(CInt(color.G), CInt(color.B))) > 20 Then lit += 1
                If Math.Abs(CInt(color.R) - first.R) > 8 OrElse Math.Abs(CInt(color.G) - first.G) > 8 OrElse
                    Math.Abs(CInt(color.B) - first.B) > 8 Then varied = True
            Next
        Next
        Return varied AndAlso lit >= 3
    End Function

    Private Shared Function IsPointUnobscured(hwnd As IntPtr, processId As Integer, point As System.Drawing.Point) As Boolean
        Dim nativePoint As New NativeMethods.POINT With {.X = point.X, .Y = point.Y}
        Return PixelCaptureNative.MonitorFromPoint(nativePoint, 0UI) <> IntPtr.Zero AndAlso
            PointBelongsToTarget(hwnd, processId, point) AndAlso
            Not HasWindowAbove(hwnd, New Rectangle(point.X, point.Y, 1, 1)) AndAlso
            PointBelongsToTarget(hwnd, processId, point)
    End Function

    Private Shared Function PointBelongsToTarget(hwnd As IntPtr, processId As Integer, point As System.Drawing.Point) As Boolean
        Dim hit As IntPtr = PixelCaptureNative.WindowFromPoint(New NativeMethods.POINT With {.X = point.X, .Y = point.Y})
        Return KeyPresserInput.IsValidTarget(hit, processId) AndAlso
            (hit = hwnd OrElse NativeMethods.IsChild(hwnd, hit))
    End Function

    Private Shared Function IsEntireClientUnobscured(hwnd As IntPtr, processId As Integer, bounds As Rectangle) As Boolean
        If Not KeyPresserInput.IsValidTarget(hwnd, processId) OrElse NativeMethods.IsIconic(hwnd) OrElse
            Not NativeMethods.IsWindowVisible(hwnd) OrElse Not IsOnDesktop(bounds) Then Return False

        If HasWindowAbove(hwnd, bounds) Then Return False

        ' Also confirm ownership across the client, including its edges.
        For row As Integer = 0 To 2
            For column As Integer = 0 To 2
                Dim point As New System.Drawing.Point(bounds.Left + CInt(column * (bounds.Width - 1L) \ 2),
                                       bounds.Top + CInt(row * (bounds.Height - 1L) \ 2))
                If Not IsPointUnobscured(hwnd, processId, point) Then Return False
            Next
        Next
        Return KeyPresserInput.IsValidTarget(hwnd, processId)
    End Function

    Private Shared Function IsOnDesktop(bounds As Rectangle) As Boolean
        ' The virtual-screen bounding rectangle can include gaps between monitors.
        Using uncovered As New Region(bounds)
            For Each display In System.Windows.Forms.Screen.AllScreens
                uncovered.Exclude(display.Bounds)
            Next
            Using identity As New System.Drawing.Drawing2D.Matrix()
                Return uncovered.GetRegionScans(identity).Length = 0
            End Using
        End Using
    End Function

    Private Shared Function HasWindowAbove(hwnd As IntPtr, bounds As Rectangle) As Boolean
        ' Reject even disabled/transparent overlays, which hit-testing may skip.
        ' Bounding rectangles are conservative for shaped windows.
        Dim seen As New HashSet(Of IntPtr)()
        Dim above As IntPtr = PixelCaptureNative.GetWindow(hwnd, 3UI) ' GW_HWNDPREV
        While above <> IntPtr.Zero
            If seen.Count >= 4096 OrElse Not seen.Add(above) Then Return True
            If NativeMethods.IsWindowVisible(above) AndAlso Not NativeMethods.IsIconic(above) Then
                Dim rect As NativeMethods.RECT
                If Not PixelCaptureNative.GetWindowRect(above, rect) Then Return True
                If Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom).IntersectsWith(bounds) Then Return True
            End If
            above = PixelCaptureNative.GetWindow(above, 3UI)
        End While
        Return False
    End Function

    Private NotInheritable Class PixelCaptureNative
        <DllImport("user32.dll")>
        Public Shared Function GetDC(hwnd As IntPtr) As IntPtr
        End Function

        <DllImport("user32.dll")>
        Public Shared Function ReleaseDC(hwnd As IntPtr, dc As IntPtr) As Integer
        End Function

        <DllImport("gdi32.dll")>
        Public Shared Function GetPixel(dc As IntPtr, x As Integer, y As Integer) As UInteger
        End Function

        <DllImport("user32.dll")>
        Public Shared Function MonitorFromPoint(point As NativeMethods.POINT, flags As UInteger) As IntPtr
        End Function

        <DllImport("user32.dll")>
        Public Shared Function WindowFromPoint(point As NativeMethods.POINT) As IntPtr
        End Function

        <DllImport("user32.dll")>
        Public Shared Function GetWindow(hwnd As IntPtr, command As UInteger) As IntPtr
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Public Shared Function GetWindowRect(hwnd As IntPtr, ByRef rect As NativeMethods.RECT) As Boolean
        End Function
    End Class
End Class
