Imports System.Drawing

Public Class OverlayForm
    Inherits Form

    Private _regions As ResolvedRegions

    Public Sub New()
        FormBorderStyle = FormBorderStyle.None
        ShowInTaskbar = False
        TopMost = True
        DoubleBuffered = True
        StartPosition = FormStartPosition.Manual
        BackColor = Color.Lime
        TransparencyKey = Color.Lime
        Opacity = 0.65
    End Sub

    Public Sub UpdateRegions(region As ResolvedRegions)
        _regions = region
        If region Is Nothing Then
            Return
        End If

        Bounds = region.ClientRect
        Invalidate()
    End Sub

    Protected Overrides ReadOnly Property CreateParams As CreateParams
        Get
            Dim cp As CreateParams = MyBase.CreateParams
            cp.ExStyle = cp.ExStyle Or &H80 Or &H20
            Return cp
        End Get
    End Property

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)

        If _regions Is Nothing Then
            Return
        End If

        DrawBox(e.Graphics, _regions.HpBarRect, Color.Red, "HP")
        DrawBox(e.Graphics, _regions.MpBarRect, Color.DeepSkyBlue, "MP")
        DrawBox(e.Graphics, _regions.TargetNameRect, Color.Gold, "Target Name")
        DrawBox(e.Graphics, _regions.TargetHpRect, Color.OrangeRed, "Target HP")
        DrawBox(e.Graphics, _regions.ChatRect, Color.White, "Chat")
    End Sub

    Private Sub DrawBox(g As Graphics, screenRect As Rectangle, color As Color, label As String)
        Dim local As New Rectangle(
            screenRect.X - Left,
            screenRect.Y - Top,
            screenRect.Width,
            screenRect.Height)

        Using pen As New Pen(color, 2)
            g.DrawRectangle(pen, local)
        End Using

        Using brush As New SolidBrush(color)
            g.DrawString(label, Font, brush, local.Left + 2, Math.Max(0, local.Top - 16))
        End Using
    End Sub
End Class
