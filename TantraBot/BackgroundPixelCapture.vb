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

    Public Function Read(size As Size, points As System.Drawing.Point(), samples As Color?()) As String
        If points.Length < 1 OrElse points.Length > 405 OrElse samples.Length <> points.Length Then Throw New ArgumentException("Invalid sample batch.")
        Try
            If _session Is Nothing Then
                If Environment.TickCount64 < _retryAt Then Return _failure
                Dim opened = OpenWindowPixels(_window, _pid, _session)
                If opened < 0 Then Return RetryLater(opened)
            End If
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
