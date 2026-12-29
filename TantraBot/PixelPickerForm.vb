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
    Private ReadOnly _hint As New Label With {.AutoSize = True, .Dock = DockStyle.Fill, .Margin = New Padding(0, 0, 0, 10)}
    Private _dragStart As Drawing.Point?
    Private _hover As Drawing.Point
    Private ReadOnly _icon As Boolean
    Private ReadOnly _rowCount As Integer
    Friend BarArea As Rectangle
    Friend FillPoint As Drawing.Point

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

    Public Sub New(source As Bitmap, caption As String, Optional markBar As Boolean = False, Optional icon As Boolean = False, Optional rowCount As Integer = 0, Optional textArea As Boolean = False,
                   Optional instructions As String = Nothing)
        If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
        _source = DirectCast(source.Clone(), Bitmap)
        _icon = icon OrElse textArea
        _rowCount = rowCount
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
        _hint.Text = If(markBar, "Drag around the entire bar interior, including the empty part. Leave out the border.",
                        "Click the pixel to watch in the game preview. Esc cancels.")
        layout.Controls.Add(_hint, 0, 0)
        If icon Then _hint.Text = "Drag around the artwork inside the active buff icon. Leave out its timer and border."
        If textArea Then _hint.Text = $"Drag around the message line or chat area you want {BotName} to read."
        If rowCount > 0 Then _hint.Text = $"Drag across all {rowCount} active icons, from the first left edge to the last right edge. Select the artwork above the timer numbers."
        If instructions IsNot Nothing Then _hint.Text = instructions
        _preview.Image = _source
        _preview.AccessibleName = _hint.Text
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
        If markBar Then
            AddHandler _preview.MouseDown, AddressOf BeginArea
            AddHandler _preview.MouseMove, AddressOf MoveArea
            AddHandler _preview.MouseUp, AddressOf EndArea
            AddHandler _preview.Paint, AddressOf PaintArea
        Else
            AddHandler _preview.MouseClick, AddressOf SelectPixel
        End If
        UiTheme.Apply(Me)
    End Sub

    ' Matches PictureBox Zoom's centered integer image rectangle, including letterboxes.
    Public Shared Function TryMapImagePoint(viewport As Size, image As Size, click As System.Drawing.Point,
                                           ByRef imagePoint As System.Drawing.Point) As Boolean
        imagePoint = System.Drawing.Point.Empty
        If viewport.Width <= 0 OrElse viewport.Height <= 0 OrElse image.Width <= 0 OrElse image.Height <= 0 Then Return False
        Dim box = ImageBounds(viewport, image)
        If Not box.Contains(click) Then Return False
        Dim pixelX = CInt(Math.Floor(CDbl(click.X - box.Left) * image.Width / box.Width))
        Dim pixelY = CInt(Math.Floor(CDbl(click.Y - box.Top) * image.Height / box.Height))
        imagePoint = New System.Drawing.Point(Math.Clamp(pixelX, 0, image.Width - 1), Math.Clamp(pixelY, 0, image.Height - 1))
        Return True
    End Function

    Private Shared Function ImageBounds(viewport As Size, image As Size) As Rectangle
        Dim scale = Math.Min(CDbl(viewport.Width) / image.Width, CDbl(viewport.Height) / image.Height)
        Dim w = CInt(Math.Floor(image.Width * scale)), h = CInt(Math.Floor(image.Height * scale))
        Return New Rectangle((viewport.Width - w) \ 2, (viewport.Height - h) \ 2, w, h)
    End Function

    Private Sub BeginArea(sender As Object, e As MouseEventArgs)
        Dim p As Drawing.Point
        If e.Button <> MouseButtons.Left OrElse Not TryMapImagePoint(_preview.ClientSize, _source.Size, e.Location, p) Then Return
        If Not _icon AndAlso BarArea.Contains(p) AndAlso Not _dragStart.HasValue Then
            FillPoint = p
            DialogResult = DialogResult.OK
            Close()
            Return
        End If
        _dragStart = p
        _hover = p
        BarArea = Rectangle.Empty
        _preview.Capture = True
        _preview.Invalidate()
    End Sub

    Private Sub MoveArea(sender As Object, e As MouseEventArgs)
        If Not _dragStart.HasValue AndAlso BarArea.IsEmpty Then Return
        Dim p As Drawing.Point
        If Not TryMapImagePoint(_preview.ClientSize, _source.Size, e.Location, p) Then Return
        _hover = p
        If _dragStart.HasValue Then
            Dim start = _dragStart.Value
            BarArea = Rectangle.FromLTRB(Math.Min(start.X, p.X), Math.Min(start.Y, p.Y), Math.Max(start.X, p.X) + 1, Math.Max(start.Y, p.Y) + 1)
        End If
        _preview.Invalidate()
    End Sub

    Private Sub EndArea(sender As Object, e As MouseEventArgs)
        If e.Button <> MouseButtons.Left OrElse Not _dragStart.HasValue Then Return
        MoveArea(sender, e)
        _dragStart = Nothing
        _preview.Capture = False
        If _icon Then
            If BarArea.Width >= 3 * Math.Max(1, _rowCount) AndAlso BarArea.Height >= 3 Then
                DialogResult = DialogResult.OK
                Close()
            Else
                BarArea = Rectangle.Empty
                _hint.Text = "Drag a larger area so each icon has at least three pixels in each direction."
            End If
            Return
        End If
        If BarArea.Width < 3 Then BarArea = Rectangle.Empty
        _hint.Text = If(BarArea.IsEmpty, "Drag across the width of the bar interior.",
            "Click a filled pixel on a row clear of text. The dots show the sampling row. Drag from outside the box to redraw.")
        _preview.Invalidate()
    End Sub

    Private Sub PaintArea(sender As Object, e As PaintEventArgs)
        If BarArea.IsEmpty Then Return
        Dim box = ImageBounds(_preview.ClientSize, _source.Size)
        Dim sx = CSng(box.Width / _source.Width), sy = CSng(box.Height / _source.Height)
        Dim left = box.Left + BarArea.X * sx, top = box.Top + BarArea.Y * sy
        e.Graphics.DrawRectangle(Pens.Cyan, left, top, Math.Max(1.0F, BarArea.Width * sx), Math.Max(1.0F, BarArea.Height * sy))
        If _icon Then
            For i = 1 To _rowCount - 1
                Dim divider = left + BarArea.Width * sx * i / _rowCount
                e.Graphics.DrawLine(Pens.Cyan, divider, top, divider, top + BarArea.Height * sy)
            Next
            Return
        End If
        If _dragStart.HasValue OrElse Not BarArea.Contains(_hover) Then Return
        Dim y = box.Top + (_hover.Y + 0.5F) * sy
        For i = 0 To BarCalibration.SampleCount - 1
            Dim x = left + CSng(Math.Floor((i + 0.5) * BarArea.Width / BarCalibration.SampleCount) + 0.5) * sx
            e.Graphics.FillRectangle(Brushes.White, x, y, 1, 1)
        Next
    End Sub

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
