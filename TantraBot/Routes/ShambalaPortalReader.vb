Imports System.Drawing

Friend Enum PortalView
    None
    Blocked
    Destination
    MapOverlap ' Clear the map and inspect again. Never select from partial evidence.
End Enum

Friend NotInheritable Class ShambalaPortalReader
    ' Client coordinates. Only the first row of this particular dialog is free.
    Friend Shared ReadOnly Property Bounds As New Rectangle(312, 259, 400, 250)
    ' Inside the free text, beyond the right edge of the left-docked map.
    Friend Shared ReadOnly Property Target As New System.Drawing.Point(538, 353)

    ' One byte per native text column, top pixel in bit zero. Keep the spaces
    ' and the negative space inside letters, including the complete final word.
    Private Shared ReadOnly Title As Byte() = Convert.FromHexString("FF1111110E00788484847800FC080400FF840068949454F800FF")
    Private Shared ReadOnly CiudadAnu As Byte() = Convert.FromHexString(
        "3C428181814200FD007C808040FC0078848448FF0068949454F80078848448FF00000000C0302E212E30C000FC040404F8007C808040FC")
    Private Shared ReadOnly Entrada As Byte() = Convert.FromHexString(
        "FF8989898900FC040404F800FF8400FC08040068949454F80078848448FF0068949454F80000000068949454F800000000" &
        "46898991916200FF080404F80068949454F800FC0804FC0404F800FF488484780068949454F800FF0068949454F8")
    Private Shared ReadOnly PriceEnd As Byte() = Convert.FromHexString("788484847800FC08040078848484780001FF") ' oro]
    Private Const Width As Integer = 1024
    Friend Shared ReadOnly Property LeftDock As New Rectangle(0, 0, 514, 520)

    ' A background drag can finish a few pixels short of the corner.
    ' Keep at least 22 city columns and the click target outside the map.
    Friend Shared Function AtLeftDock(panel As Rectangle) As Boolean
        Return panel.Size = LeftDock.Size AndAlso New Rectangle(0, 0, 4, 4).Contains(panel.Location)
    End Function

    Friend Shared Function Inspect(frame As GameTextReading, Optional mapPanel As Rectangle = Nothing) As PortalView
        If frame Is Nothing OrElse frame.ClientSize <> MapNavigator.GameSize OrElse
            frame.CapturedArea <> New Rectangle(System.Drawing.Point.Empty, MapNavigator.GameSize) OrElse
            frame.Pixels Is Nothing OrElse frame.Pixels.Length <> Width * 768 Then Return PortalView.Blocked

        Dim pixels = frame.Pixels
        ' Contrast pairs in the opaque top corners, independent of translucent terrain.
        Dim start = Bounds.Top * Width + Bounds.Left
        Dim leftCap = Contrast(pixels, start, 10, 2, 11, 5) AndAlso Contrast(pixels, start, 12, 3, 13, 6) AndAlso
                      Contrast(pixels, start, 7, 10, 5, 11)
        Dim rightCap = Contrast(pixels, start, 390, 2, 390, 3) AndAlso Contrast(pixels, start, 391, 9, 395, 6) AndAlso
                       Contrast(pixels, start, 389, 4, 386, 6)
        Dim hasTitle = Matches(pixels, 382, 294, Title)
        Dim hasCity = Matches(pixels, 484, 324, CiudadAnu, yellow:=True)
        Dim hasEntry = Matches(pixels, 464, 349, Entrada)
        ' The four paid rows identify the menu layout. None is a click target.
        Dim fullList = Matches(pixels, 548, 374, PriceEnd) AndAlso Matches(pixels, 547, 399, PriceEnd) AndAlso
                       Matches(pixels, 553, 424, PriceEnd) AndAlso Matches(pixels, 570, 449, PriceEnd)
        If leftCap AndAlso rightCap AndAlso hasTitle AndAlso hasCity AndAlso hasEntry AndAlso fullList AndAlso
            ClearFirstRow(pixels) Then Return PortalView.Destination

        ' Only the two known docks leave enough of both labels visible.
        ' A left dock also leaves every price and the end of the free row exposed.
        Dim coveredLeft = AtLeftDock(mapPanel) AndAlso rightCap
        Dim coveredRight = mapPanel.Size = LeftDock.Size AndAlso New Rectangle(507, 0, 4, 4).Contains(mapPanel.Location) AndAlso
            leftCap AndAlso hasTitle AndAlso Not rightCap
        If coveredLeft OrElse coveredRight Then
            If (coveredRight OrElse fullList) AndAlso
                Matches(pixels, 484, 324, CiudadAnu, yellow:=True, covered:=mapPanel) AndAlso
                Matches(pixels, 464, 349, Entrada, covered:=mapPanel) AndAlso ClearFirstRow(pixels, mapPanel) Then Return PortalView.MapOverlap
            Return PortalView.Blocked
        End If
        If (leftCap AndAlso rightCap) OrElse hasTitle OrElse hasCity OrElse hasEntry OrElse fullList OrElse
            HasPortalTitle(pixels) Then Return PortalView.Blocked
        Return PortalView.None
    End Function

    Private Shared Function Contrast(pixels As Integer(), start As Integer, x1 As Integer, y1 As Integer, x2 As Integer, y2 As Integer) As Boolean
        Return ((pixels(start + y1 * Width + x1) >> 8) And 255) - ((pixels(start + y2 * Width + x2) >> 8) And 255) >= 75
    End Function

    Private Shared Function Matches(pixels As Integer(), left As Integer, top As Integer, glyphs As Byte(),
                                    Optional yellow As Boolean = False, Optional tolerance As Integer = 0,
                                    Optional covered As Rectangle = Nothing) As Boolean
        For x = 0 To glyphs.Length - 1
            If covered.Contains(left + x, top) Then Continue For
            Dim i = top * Width + left + x
            For y = 0 To 7
                Dim pixel = pixels(i), red = (pixel >> 16) And 255, green = (pixel >> 8) And 255, blue = pixel And 255
                Dim ink = (glyphs(x) And (1 << y)) <> 0
                Dim foreground = green > 190 AndAlso red >= 165 AndAlso If(yellow, green - blue >= 30, blue >= 165)
                Dim background = green <= 190 AndAlso red <= 205 AndAlso blue <= 205
                If (ink AndAlso Not foreground) OrElse (Not ink AndAlso Not background) Then
                    tolerance -= 1
                    If tolerance < 0 Then Return False
                End If
                i += Width
            Next
        Next
        Return True
    End Function

    Private Shared Function ClearFirstRow(pixels As Integer(), Optional covered As Rectangle = Nothing) As Boolean
        ' Reject an appended price, colored text or pointer on either side
        ' of the free label, even when the label itself still matches.
        For y = 347 To 358
            For x = Bounds.Left + 7 To Bounds.Right - 8
                If covered.Contains(x, y) Then Continue For
                If x >= 464 AndAlso x < 464 + Entrada.Length AndAlso y >= 349 AndAlso y <= 356 Then Continue For
                Dim p = pixels(y * Width + x)
                If ((p >> 16) And 255) > 190 OrElse ((p >> 8) And 255) > 190 OrElse (p And 255) > 190 Then Return False
            Next
        Next
        Return True
    End Function

    Private Shared Function HasPortalTitle(pixels As Integer()) As Boolean
        ' A moved or partially obscured dialog can block movement, but can
        ' never authorize a click. Look for the vertical stems of P and l.
        For y = 0 To 768 - 8
            For x = 0 To Width - Title.Length
                Dim i = y * Width + x
                If (pixels(i) And &HFF00) <= &HBE00 OrElse (pixels(i + 25) And &HFF00) <= &HBE00 OrElse
                    (pixels(i + 7 * Width) And &HFF00) <= &HBE00 OrElse (pixels(i + 25 + 7 * Width) And &HFF00) <= &HBE00 Then Continue For
                If Matches(pixels, x, y, Title, tolerance:=8) Then Return True
            Next
        Next
        Return False
    End Function
    Private Sub New()
    End Sub
End Class
