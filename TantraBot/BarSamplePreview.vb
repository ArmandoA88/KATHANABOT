Friend Class BarSamplePreview
    Inherits Form
    Private ReadOnly _capture As BackgroundPixelCapture
    Private ReadOnly _rule As PixelTriggerRule
    Private ReadOnly _area As Rectangle
    Private ReadOnly _legend As New Label With {.Dock = DockStyle.Bottom, .AutoSize = True, .Padding = New Padding(8)}
    Private ReadOnly _canvas As New PictureBox With {.Dock = DockStyle.Fill}
    Private ReadOnly _timer As New Timer With {.Interval = 400}
    Private _image As Bitmap
    Private _matches As Boolean()
    Private _busy As Boolean

    Public Sub New(title As String, handle As IntPtr, pid As Integer, rule As PixelTriggerRule)
        Text = title & " · Live samples"
        ClientSize = New Size(720, 170)
        MinimumSize = New Size(400, 150)
        StartPosition = FormStartPosition.CenterParent
        _rule = rule
        Dim bar = rule.Bar
        _area = Rectangle.FromLTRB(Math.Min(bar.StartX, bar.EndX), Math.Min(bar.StartY, bar.EndY),
                                   Math.Max(bar.StartX, bar.EndX) + 1, Math.Max(bar.StartY, bar.EndY) + 1)
        _capture = New BackgroundPixelCapture(handle, pid)
        Controls.AddRange({_canvas, _legend})
        UiTheme.Apply(Me)
        AddHandler _canvas.Paint, AddressOf DrawBar
        AddHandler _canvas.Resize, Sub() _canvas.Invalidate()
        AddHandler _timer.Tick, Async Sub() Await RefreshBar()
        AddHandler Shown, Async Sub()
            _timer.Start()
            Await RefreshBar()
        End Sub
    End Sub

    Public Sub OwnerDisposed(sender As Object, e As EventArgs)
        Close()
    End Sub

    Private Async Function RefreshBar() As Task
        If _busy OrElse IsDisposed Then Return
        _busy = True
        Try
            Dim result = Await Task.Run(Function() _capture.ReadRegion(_area))
            If IsDisposed Then Return
            _image?.Dispose()
            _image = Nothing
            If result.Pixels Is Nothing Then
                _legend.Text = result.Status
            Else
                _image = result.CreateBitmap()
                Dim bar = _rule.Bar
                Dim samples(BarCalibration.SampleCount - 1) As Color?
                ReDim _matches(samples.Length - 1)
                For i = 0 To samples.Length - 1
                    Dim p = bar.PointAt(i)
                    samples(i) = Color.FromArgb(result.Pixels((p.Y - _area.Top) * _area.Width + p.X - _area.Left))
                    Dim reference = Color.FromArgb(If(bar.SampleY.HasValue, bar.FillArgb, bar.FullColors(i)))
                    _matches(i) = PixelTriggerState.ColorsMatch(samples(i).Value, reference, _rule.Tolerance)
                Next
                Dim percentage = bar.Estimate(samples, 0, _rule.Tolerance)
                _legend.Text = $"{_matches.Count(Function(m) m)} / {samples.Length} matched · Bar {If(percentage.HasValue, percentage.ToString() & "%", "unknown")} · Green = match · Pink = miss"
            End If
            _canvas.Invalidate()
        Catch ex As Exception
            If Not IsDisposed Then
                _image?.Dispose()
                _image = Nothing
                _legend.Text = ex.Message
                _canvas.Invalidate()
            End If
        Finally
            _busy = False
            If IsDisposed Then _capture.Dispose()
        End Try
    End Function

    Private Sub DrawBar(sender As Object, e As PaintEventArgs)
        If _image Is Nothing OrElse _matches Is Nothing Then Return
        Dim dest = Rectangle.Inflate(_canvas.ClientRectangle, -10, -8)
        If dest.Width <= 0 OrElse dest.Height <= 0 Then Return
        e.Graphics.InterpolationMode = Drawing2D.InterpolationMode.NearestNeighbor
        e.Graphics.PixelOffsetMode = Drawing2D.PixelOffsetMode.Half
        e.Graphics.DrawImage(_image, dest)
        For i = 0 To _matches.Length - 1
            Dim p = _rule.Bar.PointAt(i)
            Dim x = CSng(dest.Left + (p.X - _area.Left + 0.5) * dest.Width / _area.Width)
            Dim y = CSng(dest.Top + (p.Y - _area.Top + 0.5) * dest.Height / _area.Height)
            e.Graphics.FillEllipse(Brushes.Black, x - 3, y - 3, 6, 6)
            e.Graphics.FillEllipse(If(_matches(i), Brushes.Lime, Brushes.HotPink), x - 2, y - 2, 4, 4)
        Next
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _timer.Dispose()
            _image?.Dispose()
            If Not _busy Then _capture.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
