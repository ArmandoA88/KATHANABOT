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
    Private _previousTextPixels As Integer()
    Private _previousTextArea As Rectangle
    Private _previousTextFilters As Integer
    Private _previousText As String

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

    Public Function ReadText(settings As TextWatchSettings) As GameTextReading
        Dim result As New GameTextReading()
        Dim client As NativeMethods.RECT
        If Not NativeMethods.GetClientRect(_window, client) Then Return result
        result.ClientSize = New Size(client.Right, client.Bottom)
        If Not settings.Fits(result.ClientSize) Then
            result.Status = "Mark a text area inside the current game window (up to 2048 × 1024)."
            Return result
        End If
        Dim area = settings.Area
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
            Dim filters = If(settings.GoldText, 1, 0) Or If(settings.GreenText, 2, 0)
            If _previousTextPixels IsNot Nothing AndAlso area = _previousTextArea AndAlso filters = _previousTextFilters AndAlso
                pixels.SequenceEqual(_previousTextPixels) Then
                result.Text = _previousText
                Return result
            End If
            Dim output As New System.Text.StringBuilder(8192)
            status = RecognizeWindowText(pixels, area.Width, area.Height, filters, output, output.Capacity)
            If status = 0 Then
                result.Text = output.ToString()
                _previousTextPixels = pixels
                _previousTextArea = area
                _previousTextFilters = filters
                _previousText = result.Text
            Else
                result.Status = If(status = &H80070490, "Install a Windows OCR language under Settings → Language options.", $"Windows OCR unavailable (0x{status:X8}).")
            End If
        Catch ex As Exception When TypeOf ex Is ExternalException OrElse TypeOf ex Is DllNotFoundException OrElse TypeOf ex Is EntryPointNotFoundException
            result.Status = RetryLater(ex.HResult)
        End Try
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
