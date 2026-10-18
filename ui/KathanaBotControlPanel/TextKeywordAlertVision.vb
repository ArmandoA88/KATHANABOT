Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging

' Keep this crop identical to Vision's exact client-pixel calibration.
Friend NotInheritable Class TextKeywordAlertVision
    Private Sub New()
    End Sub

    Friend Shared Function ReadText(frame As Bitmap, region As RectRegion) As String
        If frame Is Nothing OrElse region Is Nothing OrElse region.W <= 1 OrElse region.H <= 1 OrElse
            region.X < 0 OrElse region.Y < 0 OrElse CLng(region.X) + region.W > frame.Width OrElse CLng(region.Y) + region.H > frame.Height Then Return Nothing
        Dim rect As New Rectangle(region.X, region.Y, region.W, region.H)
        Dim scale = Math.Min(3.0R, CDbl(Windows.Media.Ocr.OcrEngine.MaxImageDimension) / Math.Max(region.W, region.H))
        Using enlarged As New Bitmap(Math.Max(1, CInt(region.W * scale)), Math.Max(1, CInt(region.H * scale)), PixelFormat.Format24bppRgb)
            Using canvas = Graphics.FromImage(enlarged)
                canvas.InterpolationMode = InterpolationMode.HighQualityBicubic
                canvas.DrawImage(frame, New Rectangle(0, 0, enlarged.Width, enlarged.Height), rect, GraphicsUnit.Pixel)
            End Using
            Return OcrReader.ReadScreenTextForKeywordAlert(enlarged)
        End Using
    End Function
End Class
