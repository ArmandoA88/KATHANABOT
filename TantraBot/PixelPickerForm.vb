Imports System.Drawing
Imports System.Windows.Forms

Public Class PixelPickerForm
    Inherits Form

    Private ReadOnly _source As Bitmap
    Private ReadOnly _preview As New PictureBox With {
        .Dock = DockStyle.Fill, .SizeMode = PictureBoxSizeMode.Zoom,
        .BackColor = Color.FromArgb(36, 36, 36), .Cursor = Cursors.Cross
    }
    Private _selectedPoint As PointF
    Private _selectedColor As Color

    Public ReadOnly Property SelectedPoint As PointF
        Get
            Return _selectedPoint
        End Get
    End Property

    Public ReadOnly Property SelectedColor As Color
        Get
            Return _selectedColor
        End Get
    End Property

    Public Sub New(source As Bitmap, caption As String)
        If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
        _source = DirectCast(source.Clone(), Bitmap)
        Text = caption
        Font = New Font("Segoe UI", 10.0F)
        AutoScaleMode = AutoScaleMode.Dpi
        StartPosition = FormStartPosition.CenterParent
        MinimizeBox = False
        MaximizeBox = True
        ShowInTaskbar = False
        MinimumSize = New Size(460, 300)

        Dim previewScale = Math.Min(1.0, Math.Min(1000.0 / source.Width, 650.0 / source.Height))
        Dim desiredWidth = Math.Max(460, CInt(Math.Ceiling(source.Width * previewScale)) + 24)
        Dim desiredHeight = Math.Max(300, CInt(Math.Ceiling(source.Height * previewScale)) + 112)
        Dim workArea = Screen.PrimaryScreen.WorkingArea
        ClientSize = New Size(Math.Min(desiredWidth, Math.Max(460, workArea.Width - 80)),
                              Math.Min(desiredHeight, Math.Max(300, workArea.Height - 100)))

        Dim layout As New TableLayoutPanel With {
            .Dock = DockStyle.Fill, .Padding = New Padding(12), .ColumnCount = 1, .RowCount = 3
        }
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        layout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        layout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        layout.Controls.Add(New Label With {
            .Text = "Click a filled red/blue bar point at your desired threshold (for example, 30% along the bar). Click inside the image; Esc cancels.",
            .AutoSize = True, .Dock = DockStyle.Fill, .Margin = New Padding(0, 0, 0, 10)
        }, 0, 0)
        _preview.Image = _source
        _preview.AccessibleName = "Target screenshot. Click the bar pixel to watch."
        _preview.Margin = New Padding(0)
        layout.Controls.Add(_preview, 0, 1)
        Dim cancel As New ModernButton With {.Text = "Cancel", .DialogResult = DialogResult.Cancel, .AutoSize = True}
        Dim footer As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .AutoSize = True, .FlowDirection = FlowDirection.RightToLeft,
            .Margin = New Padding(0, 8, 0, 0)
        }
        footer.Controls.Add(cancel)
        layout.Controls.Add(footer, 0, 2)
        CancelButton = cancel
        Controls.Add(layout)
        AddHandler _preview.MouseClick, AddressOf SelectPixel
        UiTheme.Apply(Me)
    End Sub

    ' Matches PictureBox Zoom's centered integer image rectangle, including letterboxes.
    Public Shared Function TryMapImagePoint(viewport As Size, image As Size, click As System.Drawing.Point,
                                           ByRef imagePoint As System.Drawing.Point) As Boolean
        imagePoint = System.Drawing.Point.Empty
        If viewport.Width <= 0 OrElse viewport.Height <= 0 OrElse image.Width <= 0 OrElse image.Height <= 0 Then Return False
        Dim scale = Math.Min(CDbl(viewport.Width) / image.Width, CDbl(viewport.Height) / image.Height)
        Dim renderedWidth = CInt(Math.Floor(image.Width * scale))
        Dim renderedHeight = CInt(Math.Floor(image.Height * scale))
        If renderedWidth <= 0 OrElse renderedHeight <= 0 Then Return False
        Dim left = (viewport.Width - renderedWidth) \ 2
        Dim top = (viewport.Height - renderedHeight) \ 2
        If click.X < left OrElse click.X >= left + renderedWidth OrElse click.Y < top OrElse click.Y >= top + renderedHeight Then Return False
        Dim pixelX = CInt(Math.Floor(CDbl(click.X - left) * image.Width / renderedWidth))
        Dim pixelY = CInt(Math.Floor(CDbl(click.Y - top) * image.Height / renderedHeight))
        imagePoint = New System.Drawing.Point(Math.Clamp(pixelX, 0, image.Width - 1), Math.Clamp(pixelY, 0, image.Height - 1))
        Return True
    End Function

    Private Sub SelectPixel(sender As Object, e As MouseEventArgs)
        If e.Button <> MouseButtons.Left Then Return
        Dim pixel As System.Drawing.Point
        If Not TryMapImagePoint(_preview.ClientSize, _source.Size, e.Location, pixel) Then Return
        _selectedPoint = New PointF(If(_source.Width = 1, 0.0F, CSng(pixel.X / CDbl(_source.Width - 1))),
                                    If(_source.Height = 1, 0.0F, CSng(pixel.Y / CDbl(_source.Height - 1))))
        _selectedColor = _source.GetPixel(pixel.X, pixel.Y)
        DialogResult = DialogResult.OK
        Close()
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing AndAlso _source IsNot Nothing Then
            _preview.Image = Nothing
            _source.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
