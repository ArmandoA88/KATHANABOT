Imports System.Drawing.Drawing2D

Friend NotInheritable Class HudBarProposal
    Friend Const PanelHeight As Integer = 52
    ' Fixed metal frame pixels on both sides of the HUD, independent of bar fill.
    Friend Shared ReadOnly Markers As (X As Integer, Y As Integer, Rgb As Integer)() = {
        (0, 0, &H8D7E64), (0, 2, &H564D46), (0, 16, &H8D7E64), (0, 18, &H564D46),
        (167, 0, &H7E9D9A), (167, 18, &H799692), (0, 50, &H30100), (167, 50, &H9F8B85)}
    Public ReadOnly Frame As GameTextReading
    Public ReadOnly Health As BarCalibration
    Public ReadOnly Mana As BarCalibration

    Private Sub New(frame As GameTextReading)
        Me.Frame = frame
        Health = MakeBar(20, 34, 23)
        Mana = MakeBar(35, 49, 37)
    End Sub

    Private Function MakeBar(top As Integer, bottom As Integer, sampleY As Integer) As BarCalibration
        Dim origin = Frame.CapturedArea.Location
        ' Both bars fill from the left. These rows run above the overlaid numbers.
        Dim fill = Color.FromArgb(Frame.Pixels(sampleY * Frame.CapturedArea.Width + 3))
        ' Imperio V2 shifts the fill texture by one row as the meter changes. Keep
        ' the same calibration through both shades so a redraw cannot reset recovery.
        Dim isHp = top = 20
        Dim hasFill = If(isHp, CInt(fill.R) - Math.Max(fill.G, fill.B), CInt(fill.B) - Math.Max(fill.R, fill.G)) >= 80
        Dim normal = If(isHp, &HFFB40C04, &HFF3636C0)
        Dim shifted = If(isHp, &HFF940A03, &HFF110E9F)
        Dim native = Not hasFill OrElse PixelTriggerState.ColorsMatch(fill, Color.FromArgb(normal), 1) OrElse
            PixelTriggerState.ColorsMatch(fill, Color.FromArgb(shifted), 1)
        Return New BarCalibration With {.StartX = origin.X + 3, .EndX = origin.X + 166,
            .StartY = origin.Y + top, .EndY = origin.Y + bottom, .SampleY = origin.Y + sampleY,
            .FillArgb = If(native, normal, fill.ToArgb() Or &HFF000000),
            .AlternateFillArgb = If(native, shifted, CType(Nothing, Integer?))}
    End Function

    Friend Shared Function Find(frame As GameTextReading) As HudBarProposal
        Dim width = frame.CapturedArea.Width, panelWidth = CharacterNameReader.FrameWidth
        For y = 0 To frame.CapturedArea.Height - panelHeight
            For x = 0 To width - panelWidth
                Dim start = y * width + x
                If (frame.Pixels(start) And &HFFFFFF) <> Markers(0).Rgb Then Continue For
                If Not MatchesFrame(frame.Pixels, width, start) Then Continue For
                Dim pixels(panelWidth * panelHeight - 1) As Integer
                For row = 0 To panelHeight - 1
                    Array.Copy(frame.Pixels, start + row * width, pixels, row * panelWidth, panelWidth)
                Next
                Return New HudBarProposal(New GameTextReading With {.Pixels = pixels, .ClientSize = frame.ClientSize,
                    .CapturedArea = New Rectangle(frame.CapturedArea.X + x, frame.CapturedArea.Y + y, panelWidth, panelHeight)})
            Next
        Next
        Return Nothing
    End Function

    Private Shared Function MatchesFrame(pixels As Integer(), width As Integer, start As Integer) As Boolean
        For Each marker In Markers
            If (pixels(start + marker.Y * width + marker.X) And &HFFFFFF) <> marker.Rgb Then Return False
        Next
        Return True
    End Function

    Friend Shared Function Capture(hwnd As IntPtr, pid As Integer) As HudBarProposal
        Dim rect As NativeMethods.RECT
        If Not KeyPresserInput.IsValidTarget(hwnd, pid) OrElse NativeMethods.IsIconic(hwnd) OrElse Not NativeMethods.GetClientRect(hwnd, rect) Then Return Nothing
        Dim size As New Size(rect.Right, rect.Bottom)
        If size.Width < CharacterNameReader.FrameWidth OrElse size.Height < panelHeight Then Return Nothing
        Dim center As New Rectangle((size.Width - CharacterNameReader.FrameWidth) \ 2, 0, CharacterNameReader.FrameWidth, panelHeight)
        Using captureSession As New BackgroundPixelCapture(hwnd, pid)
            Dim frame = CharacterNameReader.CaptureRegion(captureSession, center, size)
            If frame Is Nothing Then Return Nothing
            Dim proposal = Find(frame)
            If proposal IsNot Nothing Then Return proposal
        End Using
        Dim stripHeight = Math.Min(size.Height, 2048 * 1024 \ size.Width)
        If stripHeight < panelHeight Then Return Nothing
        For y = 0 To size.Height - panelHeight Step Math.Max(1, stripHeight - panelHeight + 1)
            Dim area As New Rectangle(0, y, size.Width, Math.Min(stripHeight, size.Height - y))
            Using captureSession As New BackgroundPixelCapture(hwnd, pid)
                Dim frame = CharacterNameReader.CaptureRegion(captureSession, area, size)
                If frame Is Nothing Then Return Nothing
                Dim proposal = Find(frame)
                If proposal IsNot Nothing Then Return proposal
            End Using
            If area.Bottom = size.Height Then Exit For
        Next
        Return Nothing
    End Function

    Friend Function Percent(bar As BarCalibration, tolerance As Integer) As Integer
        Dim samples(BarCalibration.SampleCount - 1) As Color?
        For i = 0 To samples.Length - 1
            Dim p = bar.PointAt(i)
            samples(i) = Color.FromArgb(Frame.Pixels((p.Y - Frame.CapturedArea.Top) * Frame.CapturedArea.Width + p.X - Frame.CapturedArea.Left))
        Next
        Return bar.Estimate(samples, 0, tolerance).Value
    End Function

    Friend Function Confirm(owner As Form, title As String, hpTolerance As Integer, mpTolerance As Integer) As Boolean
        Using dialog As New Form With {.Text = title & " · Detected bars", .StartPosition = FormStartPosition.CenterParent,
                  .FormBorderStyle = FormBorderStyle.FixedDialog, .MinimizeBox = False, .MaximizeBox = False, .ShowInTaskbar = False,
                  .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink},
              screenshot = Frame.CreateBitmap()
            Dim layout As New FlowLayoutPanel With {.FlowDirection = FlowDirection.TopDown, .WrapContents = False,
                .AutoSize = True, .Padding = New Padding(12)}
            Dim canvas As New Panel With {.Size = New Size(screenshot.Width * 3, screenshot.Height * 3)}
            AddHandler canvas.Paint, Sub(sender, e)
                Dim scaleX = canvas.Width / CSng(screenshot.Width), scaleY = canvas.Height / CSng(screenshot.Height)
                e.Graphics.ScaleTransform(scaleX, scaleY)
                e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor
                e.Graphics.PixelOffsetMode = PixelOffsetMode.Half
                e.Graphics.DrawImage(screenshot, New Rectangle(Drawing.Point.Empty, screenshot.Size))
                For Each bar In {Health, Mana}
                    Using pen As New Pen(If(bar Is Health, Color.LightPink, Color.Aqua), 0.7F)
                        e.Graphics.DrawRectangle(pen, bar.StartX - Frame.CapturedArea.X, bar.StartY - Frame.CapturedArea.Y,
                                                 bar.EndX - bar.StartX, bar.EndY - bar.StartY)
                    End Using
                Next
            End Sub
            Dim caption As New Label With {.AutoSize = True, .Text = $"HP {Percent(Health, hpTolerance)}%     MP {Percent(Mana, mpTolerance)}%"}
            Dim buttons As New FlowLayoutPanel With {.AutoSize = True}
            Dim apply As New ModernButton With {.AutoSize = True, .Text = "Use both bars", .DialogResult = DialogResult.OK}
            Dim cancel As New ModernButton With {.AutoSize = True, .Text = "Cancel", .DialogResult = DialogResult.Cancel}
            buttons.Controls.AddRange({apply, cancel})
            layout.Controls.AddRange({canvas, caption, buttons})
            dialog.Controls.Add(layout)
            dialog.AcceptButton = apply
            dialog.CancelButton = cancel
            UiTheme.Apply(dialog)
            Return dialog.ShowDialog(owner) = DialogResult.OK
        End Using
    End Function
End Class
