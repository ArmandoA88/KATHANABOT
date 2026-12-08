Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading

Friend Module CharacterNameReader
    ' At the native HUD scale the left edge of the frame is 85 pixels left of center.
    Private Const FrameWidth As Integer = 170
    Private Const FrameHeight As Integer = 19
    Private Const TextLeft As Integer = 5
    Private Const TextWidth As Integer = 160
    Private Const TextTop As Integer = 3
    Private Const TextHeight As Integer = 13
    Private ReadOnly Glyphs As New Lazy(Of Dictionary(Of String, String))(AddressOf LoadGlyphs)

    Private Function LoadGlyphs() As Dictionary(Of String, String)
        ' Each four-digit hex column encodes the ink at the HUD baseline in 11-pixel Arial.
        Dim result As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Using reader As New StreamReader(GetType(CharacterNameReader).Assembly.GetManifestResourceStream("TantraBot.CharacterGlyphs.txt"))
            While Not reader.EndOfStream
                Dim fields = reader.ReadLine().Split(" "c)
                result.Add(fields(1), fields(0))
            End While
        End Using
        Return result
    End Function

    Friend Function Read(window As LauncherWindowNumbering.NumberedLauncher) As String
        Dim rect As NativeMethods.RECT
        If Not KeyPresserInput.IsValidTarget(window.Handle, window.Pid) OrElse NativeMethods.IsIconic(window.Handle) OrElse
            Not NativeMethods.GetClientRect(window.Handle, rect) OrElse rect.Right < FrameWidth OrElse rect.Bottom < FrameHeight Then Return Nothing
        Dim area As New Rectangle((rect.Right - FrameWidth) \ 2, 0, FrameWidth, FrameHeight)
        Using capture As New BackgroundPixelCapture(window.Handle, window.Pid)
            For attempt = 1 To 10
                Dim frame = capture.ReadRegion(area)
                If frame.ClientSize <> New Size(rect.Right, rect.Bottom) Then Return Nothing
                If frame.Pixels IsNot Nothing Then Return Decode(frame.Pixels)
                If frame.Status <> "Waiting for a readable game frame." Then Return Nothing
                Thread.Sleep(80)
            Next
        End Using
        Return Nothing
    End Function

    Private Function Decode(pixels As Integer()) As String
        ' The repeated gold frame above and below the name distinguishes the HUD from login screens.
        For Each y In {0, 16}
            If (pixels(y * FrameWidth) And &HFFFFFF) <> &H8D7E64 OrElse
                (pixels((y + 2) * FrameWidth) And &HFFFFFF) <> &H564D46 Then Return ""
        Next
        Dim columns(TextWidth) As Integer ' Trailing blank flushes the last glyph.
        Dim mask(TextWidth * TextHeight - 1) As Integer
        For y = 0 To TextHeight - 1
            For x = 0 To TextWidth - 1
                Dim pixel = pixels((TextTop + y) * FrameWidth + TextLeft + x)
                Dim ink = (pixel And &HFFFFFF) = &HFFFFFF
                If ink Then columns(x) = columns(x) Or (1 << y)
                mask(y * TextWidth + x) = If(ink, Color.Black.ToArgb(), Color.White.ToArgb())
            Next
        Next
        Dim name As New StringBuilder(), glyph As New StringBuilder()
        For Each column In columns
            If column <> 0 Then
                glyph.Append(column.ToString("X4"))
            ElseIf glyph.Length > 0 Then
                Dim letters As String = Nothing
                If Not Glyphs.Value.TryGetValue(glyph.ToString(), letters) Then
                    ' Unusual or touching letters can still be recognized as a whole word.
                    Dim reading As New GameTextReading With {.CapturedArea = New Rectangle(0, 0, TextWidth, TextHeight), .Pixels = mask}
                    BackgroundPixelCapture.Recognize(reading, New TextRegion With {.GoldText = False})
                    Dim word = If(reading.Text, "").Trim()
                    Return If(Regex.IsMatch(word, "^[\p{L}\p{N}_-]{1,32}$"), word, "")
                End If
                name.Append(If(letters.Length = 1, letters(0), "?"c))
                glyph.Clear()
            End If
        Next
        ' Uppercase I and lowercase l use identical pixels. Follow the case of the adjacent letter.
        For i = 0 To name.Length - 1
            If name(i) <> "?"c Then Continue For
            Dim neighbor = If(i > 0, name(i - 1), If(i + 1 < name.Length, name(i + 1), "I"c))
            name(i) = If(Char.IsLower(neighbor), "l"c, "I"c)
        Next
        Return name.ToString()
    End Function
End Module
