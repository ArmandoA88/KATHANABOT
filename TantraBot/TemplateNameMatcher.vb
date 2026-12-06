Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Text

Public Class TemplateNameMatcher
    Private ReadOnly _cache As New Dictionary(Of String, Boolean(,))(StringComparer.OrdinalIgnoreCase)

    Public Function Match(region As Bitmap, candidates As IEnumerable(Of String), minScore As Double) As OcrResult
        If region Is Nothing Then
            Return New OcrResult()
        End If

        Dim normalized As Boolean(,) = ToBinaryMap(region, 220)
        Dim bestName As String = ""
        Dim bestScore As Double = 0.0

        For Each candidate As String In candidates
            Dim name As String = If(candidate, String.Empty).Trim()
            If name.Length = 0 Then
                Continue For
            End If

            Dim template As Boolean(,) = GetOrCreateTemplate(name, region.Width, region.Height)
            Dim score As Double = Similarity(normalized, template)
            If score > bestScore Then
                bestScore = score
                bestName = name
            End If
        Next

        If bestScore < minScore Then
            Return New OcrResult()
        End If

        Return New OcrResult With {
            .Text = bestName,
            .Confidence = bestScore
        }
    End Function

    Private Function GetOrCreateTemplate(name As String, width As Integer, height As Integer) As Boolean(,)
        Dim key As String = $"{name}::{width}x{height}"
        Dim found As Boolean(,) = Nothing
        If _cache.TryGetValue(key, found) Then
            Return found
        End If

        Using bmp As New Bitmap(Math.Max(16, width), Math.Max(12, height))
            Using g As Graphics = Graphics.FromImage(bmp)
                g.SmoothingMode = SmoothingMode.AntiAlias
                g.InterpolationMode = InterpolationMode.HighQualityBicubic
                g.Clear(Color.White)
                Using font As New Font("Segoe UI", Math.Max(10.0F, height - 2.0F), FontStyle.Bold, GraphicsUnit.Pixel)
                    Dim sf As New StringFormat With {.Alignment = StringAlignment.Center, .LineAlignment = StringAlignment.Center}
                    g.DrawString(name, font, Brushes.Black, New RectangleF(0, 0, bmp.Width, bmp.Height), sf)
                End Using
            End Using
            found = ToBinaryMap(bmp, 220)
        End Using

        _cache(key) = found
        Return found
    End Function

    Private Function ToBinaryMap(image As Bitmap, threshold As Integer) As Boolean(,)
        Dim output(image.Width - 1, image.Height - 1) As Boolean
        For y As Integer = 0 To image.Height - 1
            For x As Integer = 0 To image.Width - 1
                Dim c As Color = image.GetPixel(x, y)
                Dim luma As Integer = CInt((c.R * 0.299) + (c.G * 0.587) + (c.B * 0.114))
                output(x, y) = luma < threshold
            Next
        Next
        Return output
    End Function

    Private Function Similarity(a As Boolean(,), b As Boolean(,)) As Double
        Dim width As Integer = Math.Min(a.GetLength(0), b.GetLength(0))
        Dim height As Integer = Math.Min(a.GetLength(1), b.GetLength(1))

        If width <= 0 OrElse height <= 0 Then
            Return 0.0
        End If

        Dim same As Integer = 0
        Dim total As Integer = width * height
        For y As Integer = 0 To height - 1
            For x As Integer = 0 To width - 1
                If a(x, y) = b(x, y) Then
                    same += 1
                End If
            Next
        Next

        Return same / CDbl(total)
    End Function
End Class
