Imports System.Drawing
Imports System.Runtime.InteropServices
Imports Microsoft.Win32.SafeHandles

' Owned by one bot run. Its single sampling worker reuses the same capture
' session for both bars. Stop releases it after any pending read completes.
Public NotInheritable Class BackgroundPixelCapture
    Implements IDisposable

    Private Const Library As String = "NeoWindowPixels.dll"
    Private ReadOnly _window As IntPtr
    Private ReadOnly _pid As Integer
    Private _session As CaptureHandle
    Private _retryAt As Long
    Private _failure As String
    Private ReadOnly _textCache As New Dictionary(Of (Rectangle, Integer), GameTextReading)

    Public Sub New(window As IntPtr, pid As Integer)
        _window = window
        _pid = pid
    End Sub

    Private NotInheritable Class CaptureHandle
        Inherits SafeHandleZeroOrMinusOneIsInvalid
        Public Sub New()
            MyBase.New(True)
        End Sub
        Protected Overrides Function ReleaseHandle() As Boolean
            CloseWindowPixels(handle)
            Return True
        End Function
    End Class

    <DllImport(Library, ExactSpelling:=True)>
    Private Shared Function OpenWindowPixels(window As IntPtr, pid As Integer, <OutAttribute> ByRef session As CaptureHandle) As Integer
    End Function

    <DllImport(Library, ExactSpelling:=True)>
    Private Shared Function ReadWindowSampleBatch(session As CaptureHandle, size As Size, <InAttribute> points As System.Drawing.Point(), count As Integer, <InAttribute, OutAttribute> colors As Integer()) As Integer
    End Function

    <DllImport(Library, ExactSpelling:=True)>
    Private Shared Sub CloseWindowPixels(session As IntPtr)
    End Sub

    <DllImport(Library, ExactSpelling:=True)>
    Private Shared Function ReadWindowTextArea(session As CaptureHandle, size As Size, area As NativeMethods.RECT, <OutAttribute> pixels As Integer()) As Integer
    End Function

    <DllImport(Library, ExactSpelling:=True, CharSet:=CharSet.Unicode)>
    Private Shared Function RecognizeWindowText(pixels As Integer(), width As Integer, height As Integer, filters As Integer,
                                               output As System.Text.StringBuilder, capacity As Integer) As Integer
    End Function

    Public Function ReadRegion(area As Rectangle) As GameTextReading
        Dim result As New GameTextReading With {.CapturedArea = area}
        Dim client As NativeMethods.RECT
        If Not NativeMethods.GetClientRect(_window, client) Then Return result
        result.ClientSize = New Size(client.Right, client.Bottom)
        If area.Width < 1 OrElse area.Height < 1 OrElse CLng(area.Width) * area.Height > 2048L * 1024 OrElse Not New Rectangle(System.Drawing.Point.Empty, result.ClientSize).Contains(area) Then
            result.Status = "Select a smaller area inside the current game window."
            Return result
        End If
        Try
            Dim ready = EnsureSession()
            If ready IsNot Nothing Then
                result.Status = ready
                Return result
            End If
            Dim pixels(area.Width * area.Height - 1) As Integer
            Dim rect As New NativeMethods.RECT With {.Left = area.Left, .Top = area.Top, .Right = area.Right, .Bottom = area.Bottom}
            Dim status = ReadWindowTextArea(_session, result.ClientSize, rect, pixels)
            If status < 0 Then result.Status = RetryLater(status)
            If status <> 0 Then Return result
            result.Pixels = pixels
        Catch ex As Exception When TypeOf ex Is ExternalException OrElse TypeOf ex Is DllNotFoundException OrElse TypeOf ex Is EntryPointNotFoundException
            result.Status = RetryLater(ex.HResult)
        End Try
        Return result
    End Function

    Public Shared Sub Recognize(result As GameTextReading, settings As TextRegion, Optional inventory As Boolean = False)
        If result.Pixels Is Nothing Then Return
        Dim output As New System.Text.StringBuilder(8192)
        Dim filters = If(settings.GoldText, 1, 0) Or If(settings.GreenText, 2, 0)
        Dim status = RecognizeWindowText(result.Pixels, result.CapturedArea.Width, result.CapturedArea.Height, filters, output, output.Capacity)
        If status = 0 Then
            result.Text = output.ToString()
            If inventory AndAlso Not Integer.TryParse(result.Text, Nothing) AndAlso filters = 0 Then
                Dim digits = ReadIsolatedDigits(result)
                If digits IsNot Nothing Then result.Text = digits
            End If
        Else
            result.Text = Nothing
            result.Status = If(status = &H80070490, "Install a Windows OCR language under Settings → Language options.", $"Windows OCR unavailable (0x{status:X8}).")
        End If
    End Sub

    ' Windows OCR can discard an isolated short number. Supply word context on a
    ' synthetic line, then accept only digits between both recognized markers.
    Private Shared Function ReadIsolatedDigits(frame As GameTextReading) As String
        Dim size = frame.CapturedArea.Size
        If size.Width > 512 OrElse size.Height > 256 Then Return Nothing
        Dim gray(frame.Pixels.Length - 1) As Byte
        For i = 0 To gray.Length - 1
            Dim c = Color.FromArgb(frame.Pixels(i))
            gray(i) = CByte((77 * CInt(c.R) + 150 * CInt(c.G) + 29 * CInt(c.B)) \ 256)
        Next
        Dim darkest = CInt(gray.Min()), brightest = CInt(gray.Max())
        If brightest - darkest < 35 Then Return Nothing
        Dim dark = gray.Average(Function(v) CDbl(v)) < (brightest + darkest) / 2
        Dim cutoff = If(dark, darkest + (brightest - darkest) \ 6, brightest - (brightest - darkest) \ 6)
        Dim left = size.Width, top = size.Height, right = -1, bottom = -1
        For i = 0 To gray.Length - 1
            If If(dark, gray(i) <= cutoff, gray(i) >= cutoff) Then Continue For
            Dim x = i Mod size.Width, y = i \ size.Width
            left = Math.Min(left, x)
            top = Math.Min(top, y)
            right = Math.Max(right, x)
            bottom = Math.Max(bottom, y)
        Next
        If bottom <= top OrElse right < left Then Return Nothing
        Dim width = Math.Max(1, CInt(18 * (right - left + 1) / (bottom - top + 1)))
        If width > 180 Then Return Nothing
        Using glyph As New Bitmap(right - left + 1, bottom - top + 1)
            For y = top To bottom
                For x = left To right
                    Dim v = CInt(gray(y * size.Width + x))
                    Dim ink = If(dark, v > cutoff, v < cutoff)
                    glyph.SetPixel(x - left, y - top, If(ink, Color.Black, Color.White))
                Next
            Next
            Using line As New Bitmap(width + 160, 42, Imaging.PixelFormat.Format32bppRgb),
                  font As New Font("Arial", 24, FontStyle.Regular, GraphicsUnit.Pixel), g = Graphics.FromImage(line)
                g.Clear(Color.White)
                g.DrawString("Count", font, Brushes.Black, 0, 2)
                g.InterpolationMode = Drawing2D.InterpolationMode.NearestNeighbor
                g.PixelOffsetMode = Drawing2D.PixelOffsetMode.Half
                g.DrawImage(glyph, New Rectangle(74, 8, width, 18))
                g.DrawString("items", font, Brushes.Black, 77 + width, 2)
                g.Flush()
                Dim pixels(line.Width * line.Height - 1) As Integer
                Dim bits = line.LockBits(New Rectangle(Drawing.Point.Empty, line.Size), Imaging.ImageLockMode.ReadOnly, line.PixelFormat)
                Try
                    Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length)
                Finally
                    line.UnlockBits(bits)
                End Try
                Dim output As New System.Text.StringBuilder(128)
                If RecognizeWindowText(pixels, line.Width, line.Height, 0, output, output.Capacity) <> 0 Then Return Nothing
                Dim match = System.Text.RegularExpressions.Regex.Match(output.ToString().Trim(), "^count\s+([0-9]+)\s+items$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                Return If(match.Success, match.Groups(1).Value, Nothing)
            End Using
        End Using
    End Function

    Public Function ReadText(settings As TextRegion, Optional inventory As Boolean = False) As GameTextReading
        Dim result = ReadRegion(settings.Area)
        If result.Pixels Is Nothing Then Return result
        Dim cacheKey = (settings.Area, If(settings.GoldText, 1, 0) Or If(settings.GreenText, 2, 0) Or If(inventory, 4, 0))
        Dim previous As GameTextReading = Nothing
        If _textCache.TryGetValue(cacheKey, previous) AndAlso previous.Pixels.SequenceEqual(result.Pixels) Then
            result.Text = previous.Text
        Else
            Recognize(result, settings, inventory)
            If result.Text IsNot Nothing Then _textCache(cacheKey) = result
        End If
        Return result
    End Function

    Private Function EnsureSession() As String
        If _session IsNot Nothing Then Return Nothing
        If Environment.TickCount64 < _retryAt Then Return _failure
        Dim opened = OpenWindowPixels(_window, _pid, _session)
        If opened < 0 Then Return RetryLater(opened)
        Return Nothing
    End Function

    Public Function Read(size As Size, points As System.Drawing.Point(), samples As Color?()) As String
        If points.Length < 1 OrElse points.Length > 405 OrElse samples.Length <> points.Length Then Throw New ArgumentException("Invalid sample batch.")
        Try
            Dim ready = EnsureSession()
            If ready IsNot Nothing Then Return ready
            Dim colors = Enumerable.Repeat(-1, points.Length).ToArray()
            Dim status = ReadWindowSampleBatch(_session, size, points, points.Length, colors)
            If status < 0 Then Return RetryLater(status)
            If status = 0 Then
                For i = 0 To points.Length - 1
                    If colors(i) >= 0 Then samples(i) = Color.FromArgb(colors(i) Or &HFF000000)
                Next
            End If
            Return "Waiting for a fresh, readable game frame."
        Catch ex As Exception When TypeOf ex Is ExternalException OrElse TypeOf ex Is DllNotFoundException OrElse
                                   TypeOf ex Is NotSupportedException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is BadImageFormatException OrElse TypeOf ex Is ArgumentException
            Return RetryLater(ex.HResult)
        End Try
    End Function

    Private Function RetryLater(status As Integer) As String
        Dispose()
        _retryAt = Environment.TickCount64 + 3000
        _failure = $"Background game capture unavailable (0x{status:X8})."
        Return _failure
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        _session?.Dispose()
        _session = Nothing
    End Sub
End Class
