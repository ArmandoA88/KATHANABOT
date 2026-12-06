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
    Private Shared Function ReadWindowPixels(session As CaptureHandle, size As Size, hp As System.Drawing.Point,
                                             mp As System.Drawing.Point, <InAttribute, OutAttribute> colors As Integer()) As Integer
    End Function

    <DllImport(Library, ExactSpelling:=True)>
    Private Shared Sub CloseWindowPixels(session As IntPtr)
    End Sub

    Public Function Read(size As Size, hp As System.Drawing.Point?, mp As System.Drawing.Point?,
                         ByRef health As Color?, ByRef mana As Color?) As String
        health = Nothing
        mana = Nothing
        Dim missing As New System.Drawing.Point(-1, -1)
        Try
            If _session Is Nothing Then
                If Environment.TickCount64 < _retryAt Then Return _failure
                Dim opened = OpenWindowPixels(_window, _pid, _session)
                If opened < 0 Then Return RetryLater(opened)
            End If
            Dim colors As Integer() = {-1, -1}
            Dim status = ReadWindowPixels(_session, size, hp.GetValueOrDefault(missing), mp.GetValueOrDefault(missing), colors)
            If status < 0 Then Return RetryLater(status)
            If status = 0 Then
                If hp.HasValue AndAlso colors(0) >= 0 Then health = Color.FromArgb(colors(0) Or &HFF000000)
                If mp.HasValue AndAlso colors(1) >= 0 Then mana = Color.FromArgb(colors(1) Or &HFF000000)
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
