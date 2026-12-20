Partial Friend NotInheritable Class MapNavigator
    ' White glyphs in the complete [GM Noticia] header, one 56-pixel row per mask.
    Private Shared ReadOnly GameNoticeTitle As ULong() = {
        &HC04048084208E3UL, &H80000808C31911UL, &H8E4E59C9431A09UL, &H91514A2942A809UL,
        &H9E414A2A42AB89UL, &H91414A2A42AA09UL, &H99514A2C424911UL, &H964E59C84248E1UL,
        &H80000000000001UL, &HC0000000000003UL}

    ' Native Aceptar lettering at the bottom of a GM notice. The message and
    ' scenery behind the translucent panel vary with each announcement.
    Private Shared ReadOnly GameNoticeAccept As ULong() = {
        &H4000008UL, &H4000014UL, &H29CCD38E14UL, &H1A25345114UL, &HBC517C122UL,
        &HA2510413EUL, &HB25345141UL, &HACCD38E41UL, &H100000UL, &H100000UL}
    Private Shared ReadOnly GameNoticeSize As New Size(330, 466)

    Friend Shared Function FindGameNoticeButton(frame As GameTextReading) As Drawing.Point?
        If Not ValidMapFrame(frame) Then Return Nothing
        Dim area = frame.CapturedArea, pixels = frame.Pixels, w = area.Width
        For y = 0 To area.Height - GameNoticeSize.Height
            Dim row = y * w
            For x = 0 To w - GameNoticeSize.Width
                Dim offset = row + x
                If (pixels(offset + 37 * w + 55) And &HFFFFFF) <> &HFFFFFF Then Continue For
                Dim origin As New Drawing.Point(area.Left + x, area.Top + y)
                If GameNoticeBounds(frame, origin).IsEmpty Then Continue For
                If NoticeLettering(pixels, w, offset + 436 * w + 142, 38, GameNoticeAccept) Then
                    Return origin + New Size(162, 440)
                End If
            Next
        Next
        Return Nothing
    End Function

    Private Shared Function GameNoticeBounds(frame As GameTextReading, origin As System.Drawing.Point) As Rectangle
        Dim bounds As New Rectangle(origin, GameNoticeSize)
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
        Return If(NoticeLettering(pixels, w, i + 37 * w + 55, 56, GameNoticeTitle), bounds, Rectangle.Empty)
    End Function

    Private Shared Function NoticeLettering(pixels As Integer(), w As Integer, row As Integer, width As Integer, masks As ULong(),
                                            Optional inkColor As Integer = &HFFFFFF) As Boolean
        For Each expected In masks
            Dim ink As ULong = 0
            For x = 0 To width - 1
                If (pixels(row + x) And &HFFFFFF) = inkColor Then ink = ink Or (1UL << x)
            Next
            If ink <> expected Then Return False
            row += w
        Next
        Return True
    End Function
End Class
