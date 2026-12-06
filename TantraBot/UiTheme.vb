Imports System.Drawing.Drawing2D
Imports System.Globalization

Public NotInheritable Class UiTheme
    Private Sub New()
    End Sub
    Public Const DefaultAccentHex As String = "#38BDF8"
    Public Shared ReadOnly Canvas As Color = Color.FromArgb(11, 18, 32)
    Public Shared ReadOnly Surface As Color = Color.FromArgb(17, 28, 46)
    Public Shared ReadOnly Raised As Color = Color.FromArgb(27, 42, 65)
    Public Shared ReadOnly Border As Color = Color.FromArgb(45, 63, 88)
    Public Shared ReadOnly Text As Color = Color.FromArgb(241, 245, 249)
    Public Shared ReadOnly Muted As Color = Color.FromArgb(155, 174, 198)
    Public Shared ReadOnly Health As Color = Color.FromArgb(251, 113, 133)
    Public Shared ReadOnly Mana As Color = Color.FromArgb(96, 165, 250)
    Public Shared ReadOnly Success As Color = Color.FromArgb(52, 211, 153)
    Public Shared ReadOnly Warning As Color = Color.FromArgb(251, 191, 36)
    Private Shared _accent As Color = Color.FromArgb(56, 189, 248)

    Public Shared ReadOnly Property Accent As Color
        Get
            Return _accent
        End Get
    End Property

    Public Shared ReadOnly Property AccentInk As Color
        Get
            Return If(ContrastRatio(Accent, Raised) >= 4.5, Accent, Text)
        End Get
    End Property

    Public Shared Function ContrastRatio(first As Color, second As Color) As Double
        Dim a = Luminance(first)
        Dim b = Luminance(second)
        Return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05)
    End Function

    Private Shared Function Luminance(color As Color) As Double
        Dim channels = {color.R / 255.0, color.G / 255.0, color.B / 255.0}
        For index = 0 To channels.Length - 1
            channels(index) = If(channels(index) <= 0.04045, channels(index) / 12.92, Math.Pow((channels(index) + 0.055) / 1.055, 2.4))
        Next
        Return channels(0) * 0.2126 + channels(1) * 0.7152 + channels(2) * 0.0722
    End Function

    Public Shared Sub SetAccent(color As Color)
        _accent = Color.FromArgb(color.R, color.G, color.B)
    End Sub

    Public Shared Function TryParseHex(value As String, ByRef color As Color) As Boolean
        color = Color.Empty
        Dim token = If(value, String.Empty).Trim()
        If token.StartsWith("#", StringComparison.Ordinal) Then token = token.Substring(1)
        Dim rgb As Integer
        If token.Length <> 6 OrElse Not Integer.TryParse(token, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, rgb) Then Return False
        color = Color.FromArgb((rgb >> 16) And 255, (rgb >> 8) And 255, rgb And 255)
        Return True
    End Function

    Public Shared Function ToHex(color As Color) As String
        Return $"#{color.R:X2}{color.G:X2}{color.B:X2}"
    End Function

    Public Shared Function Tint(color As Color, Optional amount As Double = 0.16) As Color
        Return Color.FromArgb(CInt(CInt(Surface.R) + (CInt(color.R) - CInt(Surface.R)) * amount),
                              CInt(CInt(Surface.G) + (CInt(color.G) - CInt(Surface.G)) * amount),
                              CInt(CInt(Surface.B) + (CInt(color.B) - CInt(Surface.B)) * amount))
    End Function

    Public Shared Function RoundedPath(bounds As RectangleF, radius As Single) As GraphicsPath
        Dim result As New GraphicsPath
        Dim diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height))
        If diameter <= 1 Then
            result.AddRectangle(bounds)
            Return result
        End If
        result.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90)
        result.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90)
        result.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90)
        result.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90)
        result.CloseFigure()
        Return result
    End Function

    Public Shared Sub Apply(root As Control)
        Dim tag = TryCast(root.Tag, String)
        Dim inheritedBack = If(root.Parent Is Nothing, Surface, root.Parent.BackColor)
        root.ForeColor = Text
        If TypeOf root Is Form OrElse tag = "canvas" Then
            root.BackColor = Canvas
        ElseIf tag = "color-swatch" Then
            ' The sampled/reference color is user data, not a theme surface.
        ElseIf TypeOf root Is TabPage OrElse TypeOf root Is ModernGroupBox OrElse tag = "card" Then
            root.BackColor = Surface
        ElseIf TypeOf root Is TextBoxBase Then
            root.BackColor = Raised
            Dim textBox = DirectCast(root, TextBoxBase)
            textBox.BorderStyle = BorderStyle.FixedSingle
            If textBox.ReadOnly Then root.ForeColor = Muted
        ElseIf TypeOf root Is NumericUpDown Then
            root.BackColor = Raised
            DirectCast(root, NumericUpDown).BorderStyle = BorderStyle.FixedSingle
        ElseIf TypeOf root Is ComboBox Then
            root.BackColor = Raised
            DirectCast(root, ComboBox).FlatStyle = FlatStyle.Flat
        ElseIf TypeOf root Is Button Then
            Dim button = DirectCast(root, Button)
            button.FlatStyle = FlatStyle.Flat
            button.UseVisualStyleBackColor = False
            button.FlatAppearance.BorderSize = 1
            button.FlatAppearance.BorderColor = Border
            button.BackColor = Raised
            button.Padding = New Padding(7, 3, 7, 3)
            button.Cursor = Cursors.Hand
            If tag = "primary" Then
                button.BackColor = Accent
                button.ForeColor = If(ContrastRatio(Color.Black, Accent) >= ContrastRatio(Color.White, Accent), Color.Black, Color.White)
                button.FlatAppearance.BorderColor = Accent
            ElseIf tag = "danger" Then
                button.BackColor = Tint(Health)
                button.ForeColor = Health
                button.FlatAppearance.BorderColor = Color.FromArgb(113, 51, 69)
            End If
        ElseIf TypeOf root Is CheckBox Then
            Dim check = DirectCast(root, CheckBox)
            check.FlatStyle = FlatStyle.Flat
            check.UseVisualStyleBackColor = False
            root.BackColor = inheritedBack
        Else
            root.BackColor = inheritedBack
        End If
        Select Case tag
            Case "muted" : root.ForeColor = Muted
            Case "accent" : root.ForeColor = AccentInk
            Case "health" : root.ForeColor = Health
            Case "mana" : root.ForeColor = Mana
            Case "success" : root.ForeColor = Success
            Case "warning" : root.ForeColor = Warning
            Case "keycap"
                root.BackColor = Raised
                root.ForeColor = AccentInk
        End Select
        For Each child As Control In root.Controls
            Apply(child)
        Next
        root.Invalidate()
    End Sub
End Class

Public Class ModernTabControl
    Inherits TabControl

    Public Sub New()
        DrawMode = TabDrawMode.OwnerDrawFixed
        Appearance = TabAppearance.FlatButtons
        SizeMode = TabSizeMode.Normal
        ItemSize = New Size(130, 30)
        Padding = New System.Drawing.Point(10, 4)
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer, True)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        e.Graphics.Clear(UiTheme.Canvas)
        For index = 0 To TabPages.Count - 1
            OnDrawItem(New DrawItemEventArgs(e.Graphics, Font, GetTabRect(index), index, If(index = SelectedIndex, DrawItemState.Selected, DrawItemState.Default)))
        Next
    End Sub

    Protected Overrides Sub OnDrawItem(e As DrawItemEventArgs)
        Dim selected = e.Index = SelectedIndex
        Dim bounds = e.Bounds
        Using brush As New SolidBrush(If(selected, UiTheme.Raised, UiTheme.Canvas))
            e.Graphics.FillRectangle(brush, bounds)
        End Using
        If selected Then
            Using line As New Pen(UiTheme.Accent, 3)
                e.Graphics.DrawLine(line, bounds.Left + 8, bounds.Bottom - 3, bounds.Right - 8, bounds.Bottom - 3)
            End Using
        End If
        TextRenderer.DrawText(e.Graphics, TabPages(e.Index).Text, Font, bounds,
                              If(selected, UiTheme.Text, UiTheme.Muted),
                              TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine)
    End Sub
End Class

Public Class ModernComboBox
    Inherits ComboBox

    Public Sub New()
        DrawMode = DrawMode.OwnerDrawFixed
        ItemHeight = 23
        FlatStyle = FlatStyle.Flat
        BackColor = UiTheme.Raised
        ForeColor = UiTheme.Text
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer, True)
        AddHandler SelectedIndexChanged, Sub() Invalidate()
        AddHandler GotFocus, Sub() Invalidate()
        AddHandler LostFocus, Sub() Invalidate()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        e.Graphics.Clear(UiTheme.Raised)
        Using border As New Pen(If(Focused, UiTheme.Accent, UiTheme.Border))
            e.Graphics.DrawRectangle(border, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1))
        End Using
        Dim value = If(SelectedItem Is Nothing, Text, SelectedItem.ToString())
        If String.IsNullOrEmpty(value) Then value = "Select a target window..."
        TextRenderer.DrawText(e.Graphics, value, Font, New Rectangle(8, 0, Math.Max(1, Width - 34), Height),
                              If(Enabled, UiTheme.Text, UiTheme.Muted), TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis)
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
        Using arrow As New Pen(UiTheme.Muted, 1.5F)
            Dim x = Width - 17
            Dim y = Height \ 2 - 1
            e.Graphics.DrawLines(arrow, {New PointF(x - 4, y - 2), New PointF(x, y + 2), New PointF(x + 4, y - 2)})
        End Using
    End Sub

    Protected Overrides Sub OnDrawItem(e As DrawItemEventArgs)
        If e.Bounds.Width <= 0 OrElse e.Bounds.Height <= 0 Then Return
        Dim selected = (e.State And DrawItemState.Selected) <> 0
        Using fill As New SolidBrush(If(selected, UiTheme.Tint(UiTheme.Accent, 0.28), UiTheme.Raised))
            e.Graphics.FillRectangle(fill, e.Bounds)
        End Using
        Dim value = If(e.Index >= 0 AndAlso e.Index < Items.Count, Items(e.Index).ToString(), Text)
        Dim bounds = Rectangle.Inflate(e.Bounds, -5, 0)
        TextRenderer.DrawText(e.Graphics, value, Font, bounds, If(Enabled, UiTheme.Text, UiTheme.Muted),
                              TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis)
    End Sub
End Class

Public Class ModernButton
    Inherits Button

    Private _hovered As Boolean
    Private _pressed As Boolean

    Public Sub New()
        FlatStyle = FlatStyle.Flat
        UseVisualStyleBackColor = False
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer, True)
        Cursor = Cursors.Hand
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
        e.Graphics.Clear(If(Parent Is Nothing, UiTheme.Surface, Parent.BackColor))
        Dim fillColor = If(Enabled, BackColor, UiTheme.Surface)
        If Enabled AndAlso _hovered AndAlso CStr(Tag) <> "primary" Then fillColor = UiTheme.Tint(UiTheme.Accent, If(_pressed, 0.34, 0.2))
        Dim borderColor = If(Focused, UiTheme.Accent, If(Enabled, FlatAppearance.BorderColor, UiTheme.Border))
        Using path = UiTheme.RoundedPath(New RectangleF(0.5F, 0.5F, Math.Max(1, Width - 1), Math.Max(1, Height - 1)), 6),
            fill As New SolidBrush(fillColor), border As New Pen(borderColor)
            e.Graphics.FillPath(fill, path)
            e.Graphics.DrawPath(border, path)
        End Using
        TextRenderer.DrawText(e.Graphics, Text, Font, New Rectangle(4, 2, Math.Max(1, Width - 8), Math.Max(1, Height - 4)),
                              If(Enabled, ForeColor, UiTheme.Muted), TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        MyBase.OnMouseEnter(e)
        _hovered = True
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hovered = False
        _pressed = False
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        _pressed = e.Button = MouseButtons.Left
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        _pressed = False
        Invalidate()
    End Sub
End Class

Public Class ModernGroupBox
    Inherits GroupBox

    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property SectionAccent As Color = UiTheme.Accent

    Public Sub New()
        DoubleBuffered = True
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer, True)
        BackColor = UiTheme.Surface
        ForeColor = UiTheme.Text
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
        Dim bounds As New RectangleF(0.5F, 0.5F, Math.Max(1, Width - 1), Math.Max(1, Height - 1))
        Using path = UiTheme.RoundedPath(bounds, 12), fill As New SolidBrush(UiTheme.Surface), border As New Pen(UiTheme.Border)
            e.Graphics.FillPath(fill, path)
            e.Graphics.DrawPath(border, path)
        End Using
        Using accent As New SolidBrush(SectionAccent)
            e.Graphics.FillRectangle(accent, 12, 8, 3, Math.Max(14, Font.Height))
        End Using
        Using titleFont As New Font(Font, FontStyle.Bold)
            TextRenderer.DrawText(e.Graphics, Text, titleFont, New Rectangle(23, 5, Math.Max(1, Width - 36), Font.Height + 8), UiTheme.Text,
                                  TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine)
        End Using
    End Sub
End Class
