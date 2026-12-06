Imports System.Drawing.Imaging

Public Class CaptureService
    Public Function CaptureClient(hwnd As IntPtr) As Bitmap
        Dim clientRect As Rectangle = NativeMethods.ToClientScreenRect(hwnd)
        If clientRect.Width <= 0 OrElse clientRect.Height <= 0 Then
            Return Nothing
        End If

        Dim bitmap As New Bitmap(clientRect.Width, clientRect.Height, PixelFormat.Format24bppRgb)

        Try
            Using g As Graphics = Graphics.FromImage(bitmap)
                Dim hdc As IntPtr = g.GetHdc()
                Try
                    Dim ok As Boolean = NativeMethods.PrintWindow(hwnd, hdc, NativeMethods.PW_CLIENTONLY)
                    If Not ok Then
                        g.ReleaseHdc(hdc)
                        hdc = IntPtr.Zero
                        g.CopyFromScreen(clientRect.Location, Drawing.Point.Empty, clientRect.Size, CopyPixelOperation.SourceCopy)
                        Return bitmap
                    End If
                Finally
                    If hdc <> IntPtr.Zero Then
                        g.ReleaseHdc(hdc)
                    End If
                End Try
            End Using

            Return bitmap
        Catch
            bitmap.Dispose()
            Return Nothing
        End Try
    End Function
End Class
