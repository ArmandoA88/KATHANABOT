Imports DialogPoint = System.Drawing.Point
Imports System.Drawing

Friend Module DeathDialogReader
    ' The native prompt centers a single line above its Aceptar button. Only
    ' the glyph ink is stable as the game world moves behind the translucent dialog.
    Private ReadOnly MessageSize As New Size(279, 13)
    Private ReadOnly ButtonSize As New Size(41, 11)
    Private ReadOnly ButtonOffset As New Size(204, 46)
    Private Const Margin As Integer = 8
    Private ReadOnly Glyphs As New Lazy(Of Boolean(,))(AddressOf LoadGlyphs)

    Private Function LoadGlyphs() As Boolean(,)
        Using stream = GetType(DeathDialogReader).Assembly.GetManifestResourceStream("TantraBot.DeathDialogGlyphs.png"),
              image As New Bitmap(stream)
            Dim mask(image.Width - 1, image.Height - 1) As Boolean
            For y = 0 To image.Height - 1
                For x = 0 To image.Width - 1
                    mask(x, y) = image.GetPixel(x, y).R = 255
                Next
            Next
            Return mask
        End Using
    End Function

    Friend Function CaptureArea(clientSize As Size) As Rectangle
        Return Rectangle.Intersect(New Rectangle(DialogPoint.Empty, clientSize),
            New Rectangle(clientSize.Width \ 2 - 141 - Margin, clientSize.Height \ 2 - 11 - Margin,
                          MessageSize.Width + 2 * Margin, ButtonOffset.Height + ButtonSize.Height + 2 * Margin))
    End Function

    ' Returns client coordinates for either a full frame or the monitor's centered crop.
    Friend Function FindButton(frame As GameTextReading) As DialogPoint?
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse frame.CapturedArea.IsEmpty OrElse
            CLng(frame.CapturedArea.Width) * frame.CapturedArea.Height <> frame.Pixels.LongLength Then Return Nothing
        Dim area = Rectangle.Intersect(frame.CapturedArea, CaptureArea(frame.ClientSize))
        For y = area.Top To area.Bottom - ButtonOffset.Height - ButtonSize.Height
            For x = area.Left To area.Right - MessageSize.Width
                Dim message As New DialogPoint(x, y)
                If Not Matches(frame, message, MessageSize, 0, &HFFFFFF) Then Continue For
                Dim button = DialogPoint.Add(message, ButtonOffset)
                If Matches(frame, button, ButtonSize, MessageSize.Height, &HCCCCCC) OrElse
                    Matches(frame, button, ButtonSize, MessageSize.Height, &HFFFFFF) Then
                    Return New DialogPoint(button.X + ButtonSize.Width \ 2, button.Y + ButtonSize.Height \ 2)
                End If
            Next
        Next
        Return Nothing
    End Function

    Private Function Matches(frame As GameTextReading, origin As DialogPoint, size As Size, templateY As Integer, ink As Integer) As Boolean
        Dim stride = frame.CapturedArea.Width
        Dim start = (origin.Y - frame.CapturedArea.Top) * stride + origin.X - frame.CapturedArea.Left
        Dim mask = Glyphs.Value
        For y = 0 To size.Height - 1
            For x = 0 To size.Width - 1
                If ((frame.Pixels(start + x) And &HFFFFFF) = ink) <> mask(x, y + templateY) Then Return False
            Next
            start += stride
        Next
        Return True
    End Function
End Module
