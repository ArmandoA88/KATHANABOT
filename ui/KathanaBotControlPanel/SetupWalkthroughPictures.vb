Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.Windows.Forms
Imports DrawingPoint = System.Drawing.Point

' Images stay in memory. Capture never edits a live control or invokes its actions.
' Labels are private by default: even an unnamed label can contain OCR/chat output.
Public NotInheritable Class SetupWalkthroughPictures
    Private Const HeaderHeight As Integer = 52
    Private Const FooterHeight As Integer = 30
    Private Shared ReadOnly Gold As Color = Color.FromArgb(255, 205, 75)
    Private Shared ReadOnly HiddenBackground As Color = Color.FromArgb(35, 43, 55)
    Private Shared ReadOnly CanvasBackground As Color = Color.FromArgb(20, 24, 32)

    Private Sub New()
    End Sub

    Public Shared Function Capture(surface As Control, target As Control, caption As String,
                                   Optional trustedLabelCaptions As IEnumerable(Of String) = Nothing) As Bitmap
        If surface Is Nothing OrElse target Is Nothing OrElse surface.IsDisposed OrElse target.IsDisposed OrElse
            surface.InvokeRequired OrElse Not surface.Visible OrElse Not target.Visible OrElse Not IsWithin(target, surface) Then
            Return CreateOverview("Find this control", caption, "")
        End If
        Dim width = surface.ClientSize.Width
        Dim height = surface.ClientSize.Height
        If width < 20 OrElse height < 20 OrElse width > 4096 OrElse height > 4096 OrElse CLng(width) * height > 12000000 Then
            Return CreateOverview("Find this control", caption, "")
        End If
        Dim output As Bitmap = Nothing
        Try
            Dim trusted As New HashSet(Of String)(StringComparer.Ordinal)
            If trustedLabelCaptions IsNot Nothing Then
                For Each value In trustedLabelCaptions
                    If Not String.IsNullOrWhiteSpace(value) Then trusted.Add(value)
                Next
            End If
            If Not String.IsNullOrWhiteSpace(caption) Then trusted.Add(caption)
            Using source As New Bitmap(width, height, PixelFormat.Format32bppArgb)
                surface.DrawToBitmap(source, New Rectangle(0, 0, width, height))
                Dim matchingGridRow As Boolean = False
                Dim targetBounds = HighlightBounds(target, surface, caption, matchingGridRow)
                If targetBounds.Width < 2 OrElse targetBounds.Height < 2 Then Return CreateOverview("Find this control", caption, "")
                Using graphics = System.Drawing.Graphics.FromImage(source)
                    ' Redact the original pixels before resizing, so downsampling cannot
                    ' retain fragments of a private value around a placeholder.
                    RedactTree(graphics, surface, surface, trusted)
                    If matchingGridRow Then
                        ' Only the supplied compiled guide caption is restored, never
                        ' the matching row's other cells or formatted live values.
                        Mask(graphics, targetBounds, "")
                        DrawText(graphics, SafeCaption(caption), Rectangle.Inflate(targetBounds, -8, -2), Gold, 9.0F, FontStyle.Bold)
                    End If
                    If TypeOf target Is ButtonBase AndAlso Not trusted.Contains(target.Text) Then
                        Mask(graphics, targetBounds, "")
                        DrawText(graphics, SafeCaption(caption), Rectangle.Inflate(targetBounds, -8, -3), Gold, 9.0F, FontStyle.Bold)
                    End If
                    DrawHighlight(graphics, targetBounds, source.Size)
                End Using
                Dim scale = Math.Min(1.0R, Math.Min(1280.0R / width, 850.0R / height))
                Dim outputWidth = Math.Max(320, CInt(Math.Ceiling(width * scale)))
                Dim imageHeight = Math.Max(1, CInt(Math.Ceiling(height * scale)))
                output = New Bitmap(outputWidth, HeaderHeight + imageHeight + FooterHeight, PixelFormat.Format32bppArgb)
                Using graphics = System.Drawing.Graphics.FromImage(output)
                    graphics.Clear(CanvasBackground)
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic
                    graphics.DrawImage(source, New Rectangle(0, HeaderHeight, CInt(Math.Ceiling(width * scale)), imageHeight))
                    DrawHeading(graphics, outputWidth, "1  " & SafeCaption(caption), "Current app view - private values hidden")
                    DrawText(graphics, "Private values and game images are hidden. Settings are unchanged.",
                             New Rectangle(10, HeaderHeight + imageHeight + 3, outputWidth - 20, FooterHeight - 6),
                             Color.FromArgb(185, 194, 207), 8.0F)
                End Using
                Dim result = output
                output = Nothing
                Return result
            End Using
        Catch
            ' A failed/disposed native handle must never return a partly redacted image.
            If output IsNot Nothing Then output.Dispose()
            Return CreateOverview("Find this control", caption, "")
        End Try
    End Function

    Public Shared Function CreateOverview(stepTitle As String, targetCaption As String, topicKey As String) As Bitmap
        Dim image As New Bitmap(920, 510, PixelFormat.Format32bppArgb)
        Using graphics = System.Drawing.Graphics.FromImage(image)
            graphics.Clear(CanvasBackground)
            DrawHeading(graphics, image.Width, SafeCaption(stepTitle), "ILLUSTRATION / EXAMPLE - not a live app or game capture")
            Using panel As New SolidBrush(Color.FromArgb(29, 35, 46)), border As New Pen(Color.FromArgb(76, 87, 106))
                graphics.FillRectangle(panel, New Rectangle(18, 70, 184, 375))
                graphics.DrawRectangle(border, New Rectangle(18, 70, 184, 375))
                graphics.FillRectangle(panel, New Rectangle(218, 70, 684, 375))
                graphics.DrawRectangle(border, New Rectangle(218, 70, 684, 375))
            End Using
            Dim rowY = 90
            For Each label In {"Home", "Combat Full", "Vision", "Quiz", "Raffles", "Regular Betting", "Help / Ayuda / Gabay"}
                DrawText(graphics, label, New Rectangle(31, rowY, 160, 35), Color.Gainsboro, 10.0F)
                rowY += 45
            Next
            DrawText(graphics, "Feature settings", New Rectangle(243, 91, 620, 32), Color.Gainsboro, 14.0F, FontStyle.Bold)
            Dim targetArea As New Rectangle(269, 180, 574, 80)
            Using brush As New SolidBrush(Color.FromArgb(49, 59, 75))
                graphics.FillRectangle(brush, targetArea)
            End Using
            DrawText(graphics, SafeCaption(targetCaption), Rectangle.Inflate(targetArea, -16, -12), Gold, 13.0F, FontStyle.Bold)
            DrawHighlight(graphics, targetArea, image.Size)
            DrawText(graphics, "Find the matching control in your app. Follow this step's text before using it.",
                     New Rectangle(250, 301, 620, 60), Color.Gainsboro, 12.0F)
            DrawText(graphics, "This diagram contains example positions only. It does not save calibration or perform an action.",
                     New Rectangle(238, 376, 640, 49), Color.FromArgb(185, 194, 207), 10.0F)
            DrawText(graphics, "ILLUSTRATION / EXAMPLE", New Rectangle(18, 462, 884, 28), Gold, 10.0F, FontStyle.Bold)
        End Using
        Return image
    End Function

    Public Shared Function CreateVisionExample(Optional stepTitle As String = "Vision regions") As Bitmap
        Dim image As New Bitmap(920, 510, PixelFormat.Format32bppArgb)
        Using graphics = System.Drawing.Graphics.FromImage(image)
            graphics.Clear(CanvasBackground)
            DrawHeading(graphics, image.Width, SafeCaption(stepTitle), "ILLUSTRATION / EXAMPLE - not real gameplay or saved calibration")
            Dim gameArea As New Rectangle(30, 77, 860, 350)
            Using brush As New SolidBrush(Color.FromArgb(37, 47, 42))
                graphics.FillRectangle(brush, gameArea)
            End Using
            DrawExampleRegion(graphics, New Rectangle(49, 96, 210, 31), Color.IndianRed, "HP bar example")
            DrawExampleRegion(graphics, New Rectangle(49, 139, 210, 31), Color.CornflowerBlue, "MP bar example")
            DrawExampleRegion(graphics, New Rectangle(390, 96, 276, 60), Color.Goldenrod, "Target name / HP example")
            DrawExampleRegion(graphics, New Rectangle(50, 324, 695, 74), Color.MediumTurquoise, "Unreachable Text Rect / announcements example")
            DrawText(graphics, "Use the actual regions in YOUR game window; these coordinates are only a diagram.",
                     New Rectangle(48, 451, 825, 38), Color.Gainsboro, 11.0F)
        End Using
        Return image
    End Function

    Private Shared Sub RedactTree(graphics As Graphics, control As Control, surface As Control, trusted As HashSet(Of String))
        If control.IsDisposed OrElse Not control.Visible Then Return
        Dim area = VisibleBounds(control, surface)
        If area.IsEmpty Then Return
        Dim placeholder As String = Nothing
        If IsRuntimePaintedControl(control) Then
            placeholder = "runtime display hidden"
        ElseIf control.BackgroundImage IsNot Nothing Then
            placeholder = "image hidden"
        ElseIf TypeOf control Is PictureBox Then
            placeholder = "game / image hidden"
        ElseIf TypeOf control Is TextBoxBase Then
            If Not IsNumericEditor(control) Then placeholder = "your value hidden"
        ElseIf TypeOf control Is LinkLabel Then
            placeholder = "link / result hidden"
        ElseIf TypeOf control Is Label Then
            If DirectCast(control, Label).Image IsNot Nothing Then
                placeholder = "image hidden"
            ElseIf Not trusted.Contains(control.Text) Then
                placeholder = "private text hidden"
            End If
        ElseIf TypeOf control Is NumericUpDown Then
            If IsSecretSetting(control) Then placeholder = "private value hidden"
        ElseIf TypeOf control Is ComboBox OrElse TypeOf control Is ListBox OrElse TypeOf control Is ListView OrElse
            TypeOf control Is TreeView OrElse TypeOf control Is DomainUpDown OrElse TypeOf control Is WebBrowser OrElse
            TypeOf control Is ToolStrip Then
            placeholder = "your selection hidden"
        ElseIf TypeOf control Is DataGridView Then
            Dim grid = DirectCast(control, DataGridView)
            Dim fullBounds = BoundsInSurface(control, surface)
            Dim headerHeight = If(grid.ColumnHeadersVisible, grid.ColumnHeadersHeight, 0)
            area = Rectangle.Intersect(area, New Rectangle(fullBounds.Left, fullBounds.Top + headerHeight,
                                                          fullBounds.Width, Math.Max(0, fullBounds.Height - headerHeight)))
            placeholder = "row values hidden"
        ElseIf TypeOf control Is ButtonBase Then
            If DirectCast(control, ButtonBase).Image IsNot Nothing Then
                placeholder = "image hidden"
            ElseIf Not trusted.Contains(control.Text) Then
                placeholder = "private caption hidden"
            End If
        End If
        If placeholder IsNot Nothing Then Mask(graphics, area, placeholder)
        For Each child As Control In control.Controls
            RedactTree(graphics, child, surface, trusted)
        Next
    End Sub

    Private Shared Function IsRuntimePaintedControl(control As Control) As Boolean
        Select Case control.GetType().Name
            Case "DashboardCard", "VitalsCard", "DashboardSummaryBar", "DashboardProgressMeter", "DashboardSparkline"
                Return True
        End Select
        ' Unknown application-painted leaf widgets can draw data outside Text.
        ' Standard WinForms controls retain their dedicated redaction above.
        Return control.GetType().Assembly IsNot GetType(Control).Assembly AndAlso Not control.HasChildren AndAlso
            Not TypeOf control Is ButtonBase AndAlso Not TypeOf control Is Label AndAlso
            Not TypeOf control Is TextBoxBase AndAlso Not TypeOf control Is NumericUpDown AndAlso
            Not TypeOf control Is DataGridView AndAlso Not TypeOf control Is PictureBox
    End Function

    Private Shared Function IsNumericEditor(control As Control) As Boolean
        Dim ancestor = control.Parent
        While ancestor IsNot Nothing
            If TypeOf ancestor Is NumericUpDown Then Return Not IsSecretSetting(ancestor)
            If Not TypeOf ancestor Is UpDownBase Then Exit While
            ancestor = ancestor.Parent
        End While
        Return False
    End Function

    Private Shared Function IsSecretSetting(control As Control) As Boolean
        Dim name = If(control.Name, "").Replace("_", "").Replace(" ", "").ToLowerInvariant()
        Return {"apikey", "password", "token", "secret", "webhook", "credential"}.Any(Function(term) name.Contains(term, StringComparison.Ordinal))
    End Function

    Private Shared Sub Mask(graphics As Graphics, area As Rectangle, text As String)
        If area.Width <= 0 OrElse area.Height <= 0 Then Return
        Using brush As New SolidBrush(HiddenBackground)
            graphics.FillRectangle(brush, area)
        End Using
        If area.Width >= 65 AndAlso area.Height >= 15 Then
            DrawText(graphics, text, Rectangle.Inflate(area, -4, -1), Color.FromArgb(166, 177, 194), 8.0F)
        End If
    End Sub

    Private Shared Function IsWithin(control As Control, surface As Control) As Boolean
        Dim current = control
        While current IsNot Nothing
            If current Is surface Then Return True
            current = current.Parent
        End While
        Return False
    End Function

    Private Shared Function BoundsInSurface(control As Control, surface As Control) As Rectangle
        If control Is surface Then Return surface.ClientRectangle
        Return New Rectangle(surface.PointToClient(control.PointToScreen(DrawingPoint.Empty)), control.Size)
    End Function

    Private Shared Function VisibleBounds(control As Control, surface As Control) As Rectangle
        Dim bounds = Rectangle.Intersect(BoundsInSurface(control, surface), surface.ClientRectangle)
        Dim parent = control.Parent
        While parent IsNot Nothing AndAlso control IsNot surface
            Dim parentBounds As New Rectangle(surface.PointToClient(parent.PointToScreen(DrawingPoint.Empty)), parent.ClientSize)
            bounds = Rectangle.Intersect(bounds, parentBounds)
            If parent Is surface Then Exit While
            parent = parent.Parent
        End While
        Return bounds
    End Function

    Private Shared Function HighlightBounds(target As Control, surface As Control, caption As String, ByRef matchingGridRow As Boolean) As Rectangle
        matchingGridRow = False
        Dim page = TryCast(target, TabPage)
        If page IsNot Nothing Then
            Dim tabs = TryCast(page.Parent, TabControl)
            If tabs IsNot Nothing Then
                Dim index = tabs.TabPages.IndexOf(page)
                If index >= 0 Then
                    Dim tabBounds = tabs.GetTabRect(index)
                    Dim origin = surface.PointToClient(tabs.PointToScreen(tabBounds.Location))
                    Return Rectangle.Intersect(New Rectangle(origin, tabBounds.Size), VisibleBounds(tabs, surface))
                End If
            End If
        End If
        Dim grid = TryCast(target, DataGridView)
        If grid IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(caption) Then
            For Each row As DataGridViewRow In grid.Rows
                If row.IsNewRow OrElse Not row.Visible Then Continue For
                If row.Cells.Cast(Of DataGridViewCell)().Any(Function(cell) String.Equals(Convert.ToString(cell.Value, Globalization.CultureInfo.InvariantCulture), caption, StringComparison.OrdinalIgnoreCase)) Then
                    Dim rowBounds = grid.GetRowDisplayRectangle(row.Index, True)
                    If rowBounds.Width > 0 AndAlso rowBounds.Height > 0 Then
                        Dim origin = surface.PointToClient(grid.PointToScreen(rowBounds.Location))
                        matchingGridRow = True
                        Return Rectangle.Intersect(New Rectangle(origin, rowBounds.Size), VisibleBounds(grid, surface))
                    End If
                End If
            Next
        End If
        Return VisibleBounds(target, surface)
    End Function

    Private Shared Sub DrawHighlight(graphics As Graphics, target As Rectangle, size As Size)
        Dim area = Rectangle.Intersect(Rectangle.Inflate(target, 3, 3), New Rectangle(2, 2, size.Width - 4, size.Height - 4))
        graphics.SmoothingMode = SmoothingMode.AntiAlias
        Using pen As New Pen(Gold, 3.0F)
            graphics.DrawRectangle(pen, area)
        End Using
        Dim bubble As New DrawingPoint(Math.Clamp(area.Left + 13, 15, size.Width - 15), Math.Clamp(area.Top - 22, 15, size.Height - 15))
        Dim endpoint As New DrawingPoint(Math.Clamp(area.Left + area.Width \ 2, 0, size.Width - 1), area.Top)
        If Math.Abs(endpoint.Y - bubble.Y) > 15 Then
            Using pen As New Pen(Gold, 3.0F), arrow As New AdjustableArrowCap(4, 5)
                pen.CustomEndCap = arrow
                graphics.DrawLine(pen, bubble, endpoint)
            End Using
        End If
        Using brush As New SolidBrush(Gold)
            graphics.FillEllipse(brush, bubble.X - 13, bubble.Y - 13, 26, 26)
        End Using
        DrawText(graphics, "1", New Rectangle(bubble.X - 10, bubble.Y - 11, 20, 22), Color.Black, 11.0F, FontStyle.Bold, True)
    End Sub

    Private Shared Sub DrawHeading(graphics As Graphics, width As Integer, caption As String, subtitle As String)
        DrawText(graphics, caption, New Rectangle(12, 3, width - 24, 26), Gold, 12.0F, FontStyle.Bold)
        DrawText(graphics, subtitle, New Rectangle(12, 29, width - 24, 20), Color.FromArgb(192, 201, 214), 8.5F)
    End Sub

    Private Shared Function SafeCaption(value As String) As String
        If String.IsNullOrWhiteSpace(value) Then Return "Follow this setup step"
        Dim plain = value.Replace(vbCr, " ").Replace(vbLf, " ")
        Return If(plain.Length > 180, plain.Substring(0, 177) & "...", plain)
    End Function

    Private Shared Sub DrawExampleRegion(graphics As Graphics, area As Rectangle, color As Color, caption As String)
        Using pen As New Pen(color, 3.0F), brush As New SolidBrush(Color.FromArgb(42, color))
            graphics.FillRectangle(brush, area)
            graphics.DrawRectangle(pen, area)
        End Using
        DrawText(graphics, caption, Rectangle.Inflate(area, -6, -3), Color.WhiteSmoke, 10.0F)
    End Sub

    Private Shared Sub DrawText(graphics As Graphics, text As String, area As Rectangle, color As Color,
                               size As Single, Optional style As FontStyle = FontStyle.Regular, Optional centered As Boolean = False)
        If area.Width <= 0 OrElse area.Height <= 0 Then Return
        Using font As New Font("Segoe UI", size, style), brush As New SolidBrush(color), format As New StringFormat()
            format.Trimming = StringTrimming.EllipsisCharacter
            format.Alignment = If(centered, StringAlignment.Center, StringAlignment.Near)
            format.LineAlignment = If(centered, StringAlignment.Center, StringAlignment.Near)
            graphics.DrawString(text, font, brush, area, format)
        End Using
    End Sub
End Class
