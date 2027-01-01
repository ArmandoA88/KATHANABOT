Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading

Friend Module CharacterNameReader
    ' Native HUD dimensions in client pixels.
    Friend Const FrameWidth As Integer = 170
    Private Const FrameHeight As Integer = 19
    Private Const TextLeft As Integer = 5
    Private Const TextWidth As Integer = 160
    Private Const TextTop As Integer = 3
    Private Const TextHeight As Integer = 13
    Friend ReadOnly Glyphs As New Lazy(Of Dictionary(Of String, String))(AddressOf LoadGlyphs)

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

    Friend Class HudReading
        Public ObservedAt As Long
        Public CharacterName As String = ""
        Public MapName As String = ""
        Public Panel As HudBarProposal
        Public Oro As Long?
        Friend LootBags As LootBagReading
        Friend LootChecked As Boolean
        Friend BagQuestion As Boolean
    End Class

    Friend Function CaptureRegion(capture As BackgroundPixelCapture, area As Rectangle, size As Size) As GameTextReading
        For attempt = 1 To 10
            Dim frame = capture.ReadRegion(area)
            If frame.ClientSize <> size Then Return Nothing
            If frame.Pixels IsNot Nothing Then Return frame
            If frame.Status <> "Waiting for a readable game frame." Then Return Nothing
            Thread.Sleep(80)
        Next
        Return Nothing
    End Function

    Friend Function Read(window As LauncherWindowNumbering.NumberedLauncher, Optional mapPlan As RespawnPlan = Nothing,
                         Optional loot As LootItem() = Nothing, Optional inspect As Boolean = False) As HudReading
        Dim rect As NativeMethods.RECT
        If Not KeyPresserInput.IsValidTarget(window.Handle, window.Pid) OrElse NativeMethods.IsIconic(window.Handle) OrElse
            Not NativeMethods.GetClientRect(window.Handle, rect) OrElse rect.Right < FrameWidth OrElse rect.Bottom < FrameHeight Then Return Nothing
        Dim size As New Size(rect.Right, rect.Bottom)
        Dim result As New HudReading
        ' Scan both panels independently, with enough overlap for a HUD spanning two strips.
        Dim stripHeight = Math.Min(size.Height, 2048 * 1024 \ size.Width)
        If stripHeight < HudBarProposal.PanelHeight Then Return Nothing
        Using capture As New BackgroundPixelCapture(window.Handle, window.Pid)
            For y = 0 To size.Height - 1 Step stripHeight - HudBarProposal.PanelHeight + 1
                Dim area As New Rectangle(0, y, size.Width, Math.Min(stripHeight, size.Height - y))
                Dim frame = CaptureRegion(capture, area, size)
                If frame Is Nothing Then Return If(y = 0, Nothing, result)
                result.ObservedAt = Environment.TickCount64
                InspectStrip(result, frame)
                If loot IsNot Nothing AndAlso (loot.Length > 0 OrElse inspect) AndAlso result.CharacterName <> "" AndAlso size = MapNavigator.GameSize Then
                    result.LootChecked = True
                    Try
                        result.BagQuestion = inspect AndAlso BagDropDialog.IsDropQuestion(frame)
                        result.LootBags = LootInventory.Read(frame, loot, inspect)
                    Catch ex As Exception
                        ' Losing optional stack OCR must never invalidate the character or bar readings.
                        Diagnostics.Debug.WriteLine(ex.Message)
                    End Try
                End If
                If mapPlan IsNot Nothing AndAlso result.CharacterName <> "" AndAlso size = MapNavigator.GameSize Then
                    Dim ambiguous As Boolean
                    Dim readout = MapNavigator.FindMapReadout(frame, ambiguousLayout:=ambiguous)
                    If Not ambiguous AndAlso readout.Size = MapNavigator.MapArea.Size Then
                        result.MapName = MapNavigator.IdentifyMap(frame, MapNavigator.Crop(frame, readout), mapPlan)
                    End If
                End If
                If (result.Oro.HasValue AndAlso result.Panel IsNot Nothing) OrElse area.Bottom = size.Height Then Exit For
            Next
        End Using
        Return result
    End Function

    Friend Sub InspectStrip(result As HudReading, frame As GameTextReading)
        If result.Panel Is Nothing Then
            result.Panel = HudBarProposal.Find(frame)
            If result.Panel IsNot Nothing Then result.CharacterName = Decode(result.Panel.Frame.Pixels, FrameWidth, 0)
        End If
        If Not result.Oro.HasValue Then result.Oro = FindOro(frame.Pixels, frame.CapturedArea.Size)
    End Sub

    Friend Function HasNameplate(pixels As Integer(), stride As Integer, offset As Integer) As Boolean
        ' The repeated gold frame above and below the name distinguishes the HUD from login screens.
        For Each y In {0, 16}
            If (pixels(offset + y * stride) And &HFFFFFF) <> &H8D7E64 OrElse
                (pixels(offset + (y + 2) * stride) And &HFFFFFF) <> &H564D46 Then Return False
        Next
        Return True
    End Function

    Friend Function Decode(pixels As Integer(), stride As Integer, offset As Integer) As String
        If Not HasNameplate(pixels, stride, offset) Then Return ""
        Dim columns(TextWidth) As Integer ' Trailing blank flushes the last glyph.
        Dim mask(TextWidth * TextHeight - 1) As Integer
        For y = 0 To TextHeight - 1
            For x = 0 To TextWidth - 1
                Dim pixel = pixels(offset + (TextTop + y) * stride + TextLeft + x)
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

    Friend Function ReadHudText(pixels As Integer(), stride As Integer, start As Integer, width As Integer) As String
        Dim word As New StringBuilder(), glyph As New StringBuilder()
        For x = 0 To width
            Dim column = 0
            If x < width Then
                For y = 0 To TextHeight - 1
                    If (pixels(start + y * stride + x) And &HFFFFFF) = &HFFFFFF Then column = column Or (1 << y)
                Next
            End If
            If column <> 0 Then
                glyph.Append(column.ToString("X4"))
            ElseIf glyph.Length > 0 Then
                Dim key = glyph.ToString(), letters As String = Nothing
                If key = "1C00" Then
                    word.Append(","c)
                ElseIf key = "060001E00018" Then
                    word.Append("/"c)
                ElseIf Glyphs.Value.TryGetValue(key, letters) Then
                    word.Append(letters(0))
                Else
                    Return ""
                End If
                glyph.Clear()
            End If
        Next
        Return word.ToString()
    End Function

    Friend Function FindOro(pixels As Integer(), size As Size) As Long?
        Const labelWidth = 17, amountOffset = 42, amountWidth = 79
        For y = 0 To size.Height - TextHeight
            Dim line = y * size.Width
            For x = 0 To size.Width - amountOffset - amountWidth
                Dim pos = line + x
                ' Two invariant pixels from the wallet frame, above the O and the cell divider.
                If (pixels(pos) And &HFFFFFF) <> &HA08757 OrElse (pixels(pos + 38) And &HFFFFFF) <> &H6F5838 Then Continue For
                If ReadHudText(pixels, size.Width, pos, labelWidth) <> "Oro" Then Continue For
                Dim digits = ReadHudText(pixels, size.Width, pos + amountOffset, amountWidth)
                If Not Regex.IsMatch(digits, "^(?:[0-9]{1,3}(?:,[0-9]{3})+|[0-9]+)$") Then Continue For
                Dim value As Long
                If Long.TryParse(digits.Replace(",", ""), value) Then Return value
            Next
        Next
        Return Nothing
    End Function
End Module
