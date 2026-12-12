Partial Friend NotInheritable Class MapNavigator
    ' White glyphs in the complete [GM Noticia] header, one 56-pixel row per mask.
    Private Shared ReadOnly GameNoticeTitle As ULong() = {
        &HC04048084208E3UL, &H80000808C31911UL, &H8E4E59C9431A09UL, &H91514A2942A809UL,
        &H9E414A2A42AB89UL, &H91414A2A42AA09UL, &H99514A2C424911UL, &H964E59C84248E1UL,
        &H80000000000001UL, &HC0000000000003UL}

    Private Shared Function GameNoticeBounds(frame As GameTextReading, origin As System.Drawing.Point) As Rectangle
        Dim bounds As New Rectangle(origin, New Size(330, 466))
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse frame.ClientSize <> GameSize OrElse
            Not New Rectangle(System.Drawing.Point.Empty, GameSize).Contains(frame.CapturedArea) OrElse
            Not frame.CapturedArea.Contains(bounds) OrElse frame.Pixels.LongLength < CLng(frame.CapturedArea.Width) * frame.CapturedArea.Height Then Return Rectangle.Empty
        Dim w = frame.CapturedArea.Width, pixels = frame.Pixels
        Dim i = (origin.Y - frame.CapturedArea.Y) * w + origin.X - frame.CapturedArea.X
        ' Only the metal frame is opaque. The right ornament ends at x=328 while the right
        ' vertical rail extends through x=329; the left foot reaches y=465.
        If Not NearMapColor(pixels(i + 7 * w + 6), &HC08B59) OrElse Not NearMapColor(pixels(i + 8 * w + 8), &H855320) OrElse
            Not NearMapColor(pixels(i + 326), &H8F7C75) OrElse Not NearMapColor(pixels(i + 328), &HA0938D) OrElse
            Not NearMapColor(pixels(i + 4 * w + 328), &H816F65) OrElse
            Not NearMapColor(pixels(i + 462 * w), &H8D7E64) OrElse Not NearMapColor(pixels(i + 465 * w), &H564D46) OrElse
            Not NearMapColor(pixels(i + 464 * w + 328), &H0B0000) OrElse Not NearMapColor(pixels(i + 459 * w + 321), &HC4A681) OrElse
            Not NearMapColor(pixels(i + 457 * w + 323), &H9A875A) Then Return Rectangle.Empty
        Dim row = i + 37 * w + 55
        For Each expected In GameNoticeTitle
            Dim ink As ULong = 0
            For x = 0 To 55
                If (pixels(row + x) And &HFFFFFF) = &HFFFFFF Then ink = ink Or (1UL << x)
            Next
            If ink <> expected Then Return Rectangle.Empty
            row += w
        Next
        Return bounds
    End Function
End Class
