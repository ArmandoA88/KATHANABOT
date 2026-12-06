Imports System.Drawing
Imports System.Windows.Forms
Imports TantraBot

Friend Module PixelCaptureChecks
    Public Sub Run(check As Action(Of Boolean, String))
        Dim originalForeground = NativeMethods.GetForegroundWindow()
        RejectCapture(IntPtr.Zero, Environment.ProcessId, "missing", check)
        RejectPoint(IntPtr.Zero, Environment.ProcessId, "missing", check)
        Using hidden As New HiddenTarget()
            RejectCapture(hidden.Handle, Environment.ProcessId + 1, "wrong-process", check)
            RejectPoint(hidden.Handle, Environment.ProcessId + 1, "wrong-process", check)
            RejectCapture(hidden.Handle, Environment.ProcessId, "hidden", check)
            RejectPoint(hidden.Handle, Environment.ProcessId, "hidden", check)
            Dim normalizedPoint As New PointF(0.8F, 0.9F)
            Dim sampledColor As Color = Color.Red
            Dim errorMessage As String = Nothing
            check(Not TargetPixelCapture.TryGetClientPoint(hidden.Handle, Environment.ProcessId, Point.Empty, normalizedPoint, sampledColor, errorMessage) AndAlso
                  normalizedPoint = PointF.Empty AndAlso sampledColor = Color.Empty AndAlso Not String.IsNullOrWhiteSpace(errorMessage),
                  "Pixel picker suppresses sampling and clears outputs when the selected target is hidden")
        End Using
        Dim closedHandle As IntPtr
        Using closed As New HiddenTarget()
            closedHandle = closed.Handle
        End Using
        RejectCapture(closedHandle, Environment.ProcessId, "closed", check)
        RejectPoint(closedHandle, Environment.ProcessId, "closed", check)
        Using minimized As New HiddenTarget(minimized:=True)
            check(NativeMethods.IsIconic(minimized.Handle), "Capture fixture is minimized without being shown or activated")
            RejectCapture(minimized.Handle, Environment.ProcessId, "minimized", check)
            RejectPoint(minimized.Handle, Environment.ProcessId, "minimized", check)
            check(NativeMethods.IsIconic(minimized.Handle), "Rejected pixel capture never restores a minimized target")
        End Using
        check(NativeMethods.GetForegroundWindow() = originalForeground, "Unavailable pixel captures preserve the foreground window")
    End Sub

    Private Sub RejectPoint(hwnd As IntPtr, pid As Integer, description As String, check As Action(Of Boolean, String))
        Dim sampledColor As Color = Color.Red
        Dim clientSize As New Size(123, 45)
        Dim errorMessage As String = Nothing
        check(Not TargetPixelCapture.TryReadClientPixel(hwnd, pid, Point.Empty, sampledColor, clientSize, errorMessage) AndAlso
              sampledColor = Color.Empty AndAlso clientSize = Size.Empty AndAlso Not String.IsNullOrWhiteSpace(errorMessage),
              $"Direct pixel reader rejects {description} target before reading desktop pixels and clears outputs")
    End Sub

    Private Sub RejectCapture(hwnd As IntPtr, pid As Integer, description As String, check As Action(Of Boolean, String))
        Dim frame As Bitmap = Nothing
        Dim errorMessage As String = Nothing
        Try
            check(Not TargetPixelCapture.TryCaptureClient(hwnd, pid, frame, errorMessage) AndAlso
                  frame Is Nothing AndAlso Not String.IsNullOrWhiteSpace(errorMessage),
                  $"Pixel capture rejects {description} target with no bitmap and a useful status")
        Finally
            If frame IsNot Nothing Then frame.Dispose()
        End Try
    End Sub

    Private NotInheritable Class HiddenTarget
        Inherits NativeWindow
        Implements IDisposable

        Public Sub New(Optional minimized As Boolean = False)
            Dim parameters As New CreateParams With {
                .Caption = "Hidden pixel capture test receiver", .Width = 100, .Height = 100, .Style = &HCF0000
            }
            If minimized Then parameters.Style = parameters.Style Or &H20000000
            CreateHandle(parameters)
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            DestroyHandle()
        End Sub
    End Class
End Module
