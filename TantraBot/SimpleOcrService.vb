Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Text

Public Interface IOcrService
    Function Recognize(image As Bitmap) As OcrResult
End Interface

Public Class SimpleOcrService
    Implements IOcrService

    Private ReadOnly _templates As Dictionary(Of Char, Boolean(,))
    Private Const TemplateWidth As Integer = 20
    Private Const TemplateHeight As Integer = 28

    Public Sub New()
        _templates = BuildTemplates()
    End Sub

    Public Function Recognize(image As Bitmap) As OcrResult Implements IOcrService.Recognize
        If image Is Nothing OrElse image.Width < 2 OrElse image.Height < 2 Then
            Return New OcrResult()
        End If

        Using normalized As Bitmap = NormalizeForOcr(image)
            Dim glyphs As List(Of Rectangle) = SegmentGlyphs(normalized)
            If glyphs.Count = 0 Then
                Return New OcrResult With {.Text = String.Empty, .Confidence = 0.0}
            End If

            Dim text As New StringBuilder()
            Dim totalConfidence As Double = 0.0

            For i As Integer = 0 To glyphs.Count - 1
                Dim glyphRect As Rectangle = glyphs(i)
                Using glyph As Bitmap = normalized.Clone(glyphRect, normalized.PixelFormat)
                    Dim classified As Tuple(Of Char, Double) = ClassifyGlyph(glyph)
                    text.Append(classified.Item1)
                    totalConfidence += classified.Item2
                End Using

                If i < glyphs.Count - 1 Then
                    Dim gap As Integer = glyphs(i + 1).Left - glyphRect.Right
                    If gap >= 6 Then
                        text.Append(" "c)
                    End If
                End If
            Next

            Dim raw As String = text.ToString().Trim()
            Dim cleaned As String = CleanOcrText(raw)
            Return New OcrResult With {
                .Text = cleaned,
                .Confidence = totalConfidence / glyphs.Count
            }
        End Using
    End Function

    Private Function BuildTemplates() As Dictionary(Of Char, Boolean(,))
        Dim map As New Dictionary(Of Char, Boolean(,))()
        Dim charset As String = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_%/:."

        For Each ch As Char In charset
            Using bmp As New Bitmap(TemplateWidth, TemplateHeight)
                Using g As Graphics = Graphics.FromImage(bmp)
                    g.SmoothingMode = SmoothingMode.HighQuality
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic
                    g.Clear(Color.White)
                    Using font As New Font("Segoe UI", 15.0F, FontStyle.Bold, GraphicsUnit.Pixel)
                        g.DrawString(ch, font, Brushes.Black, New PointF(0, 2))
                    End Using
                End Using
                map(ch) = BitmapToBooleanMatrix(bmp)
            End Using
        Next

        Return map
    End Function

    Private Function NormalizeForOcr(source As Bitmap) As Bitmap
        Dim gray As New Bitmap(source.Width, source.Height)
        For y As Integer = 0 To source.Height - 1
            For x As Integer = 0 To source.Width - 1
                Dim c As Color = source.GetPixel(x, y)
                Dim luma As Integer = CInt((c.R * 0.299) + (c.G * 0.587) + (c.B * 0.114))
                Dim bw As Color = If(luma < 150, Color.Black, Color.White)
                gray.SetPixel(x, y, bw)
            Next
        Next

        Return gray
    End Function

    Private Function SegmentGlyphs(image As Bitmap) As List(Of Rectangle)
        Dim inkColumns As New List(Of Integer)()
        For x As Integer = 0 To image.Width - 1
            Dim ink As Integer = 0
            For y As Integer = 0 To image.Height - 1
                Dim c As Color = image.GetPixel(x, y)
                If c.R < 64 Then
                    ink += 1
                End If
            Next
            inkColumns.Add(ink)
        Next

        Dim glyphs As New List(Of Rectangle)()
        Dim start As Integer = -1

        For x As Integer = 0 To inkColumns.Count - 1
            If inkColumns(x) > 0 Then
                If start < 0 Then
                    start = x
                End If
            ElseIf start >= 0 Then
                Dim [end] As Integer = x - 1
                AddGlyphRect(image, glyphs, start, [end])
                start = -1
            End If
        Next

        If start >= 0 Then
            AddGlyphRect(image, glyphs, start, inkColumns.Count - 1)
        End If

        Return glyphs
    End Function

    Private Sub AddGlyphRect(image As Bitmap, glyphs As List(Of Rectangle), xStart As Integer, xEnd As Integer)
        If xEnd - xStart < 1 Then
            Return
        End If

        Dim top As Integer = image.Height - 1
        Dim bottom As Integer = 0

        For x As Integer = xStart To xEnd
            For y As Integer = 0 To image.Height - 1
                Dim c As Color = image.GetPixel(x, y)
                If c.R < 64 Then
                    top = Math.Min(top, y)
                    bottom = Math.Max(bottom, y)
                End If
            Next
        Next

        If bottom <= top Then
            Return
        End If

        glyphs.Add(New Rectangle(xStart, top, (xEnd - xStart) + 1, (bottom - top) + 1))
    End Sub

    Private Function ClassifyGlyph(glyph As Bitmap) As Tuple(Of Char, Double)
        Using scaled As New Bitmap(TemplateWidth, TemplateHeight)
            Using g As Graphics = Graphics.FromImage(scaled)
                g.InterpolationMode = InterpolationMode.HighQualityBicubic
                g.DrawImage(glyph, New Rectangle(0, 0, TemplateWidth, TemplateHeight))
            End Using

            Dim matrix As Boolean(,) = BitmapToBooleanMatrix(scaled)
            Dim bestChar As Char = "?"c
            Dim bestScore As Double = Double.MinValue

            For Each kvp As KeyValuePair(Of Char, Boolean(,)) In _templates
                Dim score As Double = CompareMatrices(matrix, kvp.Value)
                If score > bestScore Then
                    bestScore = score
                    bestChar = kvp.Key
                End If
            Next

            Dim confidence As Double = Math.Max(0.0, Math.Min(1.0, bestScore))
            Return New Tuple(Of Char, Double)(bestChar, confidence)
        End Using
    End Function

    Private Function BitmapToBooleanMatrix(bitmap As Bitmap) As Boolean(,)
        Dim output(TemplateWidth - 1, TemplateHeight - 1) As Boolean

        For y As Integer = 0 To TemplateHeight - 1
            For x As Integer = 0 To TemplateWidth - 1
                Dim c As Color = bitmap.GetPixel(x, y)
                Dim luma As Integer = CInt((c.R * 0.299) + (c.G * 0.587) + (c.B * 0.114))
                output(x, y) = luma < 150
            Next
        Next

        Return output
    End Function

    Private Function CompareMatrices(a As Boolean(,), b As Boolean(,)) As Double
        Dim same As Integer = 0
        Dim total As Integer = TemplateWidth * TemplateHeight

        For y As Integer = 0 To TemplateHeight - 1
            For x As Integer = 0 To TemplateWidth - 1
                If a(x, y) = b(x, y) Then
                    same += 1
                End If
            Next
        Next

        Return same / CDbl(total)
    End Function

    Private Function CleanOcrText(text As String) As String
        If String.IsNullOrWhiteSpace(text) Then
            Return String.Empty
        End If

        Dim sb As New StringBuilder(text.Length)
        For Each ch As Char In text
            If Char.IsLetterOrDigit(ch) OrElse ch = " "c OrElse ch = "-"c OrElse ch = "_"c Then
                sb.Append(ch)
            End If
        Next

        Return sb.ToString().Trim()
    End Function
End Class
