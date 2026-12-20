Imports DialogPoint = System.Drawing.Point
Imports System.Drawing

Friend Module DeathDialogReader
    ' V2 wraps "guardado" onto the next line at the same left margin.
    ' The glyphs and Aceptar position are unchanged from the single-line prompt.
    Private ReadOnly MessageSize As New Size(279, 13)
    Private ReadOnly FirstLine As New Size(230, MessageSize.Height)
    Private ReadOnly LastWord As New Size(MessageSize.Width - FirstLine.Width, MessageSize.Height)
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
                If Not Matches(frame, message, FirstLine, 0, &HFFFFFF) Then Continue For
                Dim inline As New DialogPoint(x + FirstLine.Width, y)
                Dim wrapped As New DialogPoint(x, y + MessageSize.Height)
                If Not Matches(frame, inline, LastWord, 0, &HFFFFFF, FirstLine.Width) AndAlso
                    Not (Blank(frame, inline, LastWord) AndAlso Matches(frame, wrapped, LastWord, 0, &HFFFFFF, FirstLine.Width) AndAlso
                         Blank(frame, New DialogPoint(x + LastWord.Width, wrapped.Y), FirstLine)) Then Continue For
                Dim button = DialogPoint.Add(message, ButtonOffset)
                If Matches(frame, button, ButtonSize, MessageSize.Height, &HCCCCCC) OrElse
                    Matches(frame, button, ButtonSize, MessageSize.Height, &HFFFFFF) Then
                    Return New DialogPoint(button.X + ButtonSize.Width \ 2, button.Y + ButtonSize.Height \ 2)
                End If
            Next
        Next
        Return Nothing
    End Function

    Private Function Blank(frame As GameTextReading, origin As DialogPoint, size As Size) As Boolean
        Dim stride = frame.CapturedArea.Width
        Dim start = (origin.Y - frame.CapturedArea.Top) * stride + origin.X - frame.CapturedArea.Left
        For y = 0 To size.Height - 1
            For x = 0 To size.Width - 1
                If (frame.Pixels(start + x) And &HFFFFFF) = &HFFFFFF Then Return False
            Next
            start += stride
        Next
        Return True
    End Function

    Private Function Matches(frame As GameTextReading, origin As DialogPoint, size As Size, templateY As Integer, ink As Integer,
                             Optional templateX As Integer = 0) As Boolean
        Dim stride = frame.CapturedArea.Width
        Dim start = (origin.Y - frame.CapturedArea.Top) * stride + origin.X - frame.CapturedArea.Left
        Dim mask = Glyphs.Value
        For y = 0 To size.Height - 1
            For x = 0 To size.Width - 1
                If ((frame.Pixels(start + x) And &HFFFFFF) = ink) <> mask(x + templateX, y + templateY) Then Return False
            Next
            start += stride
        Next
        Return True
    End Function
End Module
