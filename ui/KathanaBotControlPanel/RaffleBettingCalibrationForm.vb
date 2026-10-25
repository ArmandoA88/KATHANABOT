Imports System.Drawing.Drawing2D
Imports DrawingPoint = System.Drawing.Point

' This editor only draws on an owned screenshot; it sends no game input.
Friend Class RaffleBettingCalibrationForm
    Inherits Form

    Private ReadOnly _source As Bitmap
    Private ReadOnly _profile As RaffleBettingProfile
    Private ReadOnly _picture As PictureBox
    Private ReadOnly _language As ComboBox
    Private ReadOnly _stepButtons(0) As Button
    Private ReadOnly _fullWindow As Button
    Private ReadOnly _instructions As Label
    Private ReadOnly _status As Label
    Private ReadOnly _save As Button
    Private ReadOnly _cancel As Button
    Private ReadOnly _legend As Label
    Private ReadOnly _topPanel As Panel
    Private ReadOnly _bottomPanel As Panel
    Private ReadOnly _tips As New ToolTip With {.AutoPopDelay = 20000}
    Private ReadOnly _areas(0) As Rectangle
    Private ReadOnly _colors As Color() = {Color.Gold}
    Private _activeStage As Integer
    Private _start As DrawingPoint
    Private _current As DrawingPoint
    Private _dragging As Boolean
    Private _result As RaffleBettingProfile

    Public ReadOnly Property ResultProfile As RaffleBettingProfile
        Get
            Return If(_result Is Nothing, Nothing, _result.Clone())
        End Get
    End Property

    Public Sub New(snapshot As Bitmap, profile As RaffleBettingProfile, Optional workflowCaption As String = "Raffles & Betting")
        If snapshot Is Nothing Then Throw New ArgumentNullException(NameOf(snapshot))
        If profile Is Nothing Then Throw New ArgumentNullException(NameOf(profile))
        _source = New Bitmap(snapshot)
        _profile = profile.Clone()
        If profile.UseCalibratedAreas Then
            Dim bound = _profile.Clone()
            bound.AutomaticLayoutEnabled = True
            If RaffleBettingRules.TryBindAutomaticFrame(bound, _source.Width, _source.Height) Then _areas(0) = ReadArea(bound.PanelRegion)
        End If

        Text = If(String.IsNullOrWhiteSpace(workflowCaption), "Raffles & Betting", workflowCaption.Trim()) & " Overlay Calibration"
        StartPosition = FormStartPosition.CenterParent
        MinimumSize = New Size(900, 650)
        Size = New Size(1180, 790)
        BackColor = Color.FromArgb(9, 13, 24)
        ForeColor = Color.FromArgb(222, 233, 250)

        _topPanel = New Panel With {.Name = "CalibrationToolbar", .Dock = DockStyle.Top, .Height = 126, .Padding = New Padding(16, 12, 16, 8), .BackColor = Color.FromArgb(15, 21, 38)}
        _instructions = New Label With {.Name = "CalibrationInstructions", .Dock = DockStyle.Top, .Height = 36, .Font = New Font("Segoe UI", 10.0F, FontStyle.Bold), .ForeColor = Color.White}
        _language = New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Location = New DrawingPoint(16, 94), .Size = New Size(130, 24), .Name = "CalibrationLanguage"}
        _language.Items.AddRange({"English", "Español", "Tagalog"})
        _fullWindow = New Button With {.Name = "UseAutomaticDetection", .Location = New DrawingPoint(154, 92), .Size = New Size(215, 26), .BackColor = Color.FromArgb(30, 42, 62), .ForeColor = Color.White, .FlatStyle = FlatStyle.Flat}
        _stepButtons(0) = New Button With {.Name = "CalibrationArea0", .Location = New DrawingPoint(16, 52), .Size = New Size(210, 34), .BackColor = Color.FromArgb(180, 125, 35), .ForeColor = Color.White, .FlatStyle = FlatStyle.Flat}
        AddHandler _stepButtons(0).Click, Sub() SelectStage(0)
        _topPanel.Controls.Add(_stepButtons(0))
        _status = New Label With {.Name = "CalibrationValidation", .Location = New DrawingPoint(384, 91), .Size = New Size(730, 30), .ForeColor = Color.Gold, .Font = New Font("Segoe UI", 8.25F), .AutoEllipsis = True}
        AddHandler _topPanel.SizeChanged, Sub() _status.Width = Math.Max(120, _topPanel.ClientSize.Width - 400)
        _topPanel.Controls.AddRange({_instructions, _language, _fullWindow, _status})

        _picture = New PictureBox With {.Name = "CalibrationImage", .Dock = DockStyle.Fill, .BackColor = Color.Black, .SizeMode = PictureBoxSizeMode.Zoom, .Image = _source, .Cursor = Cursors.Cross, .TabStop = False}
        AddHandler _picture.MouseDown, AddressOf PictureDown
        AddHandler _picture.MouseMove, AddressOf PictureMove
        AddHandler _picture.MouseUp, AddressOf PictureUp
        AddHandler _picture.Paint, AddressOf PicturePaint
        AddHandler _picture.MouseCaptureChanged, Sub()
            If _picture.Capture OrElse Not _dragging Then Return
            _dragging = False
            _picture.Invalidate()
        End Sub

        _bottomPanel = New Panel With {.Name = "CalibrationFooter", .Dock = DockStyle.Bottom, .Height = 58, .Padding = New Padding(12), .BackColor = Color.FromArgb(15, 21, 38)}
        _save = New Button With {.Name = "SaveCalibration", .Dock = DockStyle.Right, .Width = 145, .BackColor = Color.FromArgb(35, 145, 100), .ForeColor = Color.White, .FlatStyle = FlatStyle.Flat}
        _cancel = New Button With {.Name = "CancelCalibration", .Dock = DockStyle.Right, .Width = 100, .DialogResult = DialogResult.Cancel}
        _legend = New Label With {.Name = "CalibrationLegend", .Dock = DockStyle.Left, .Width = 480, .TextAlign = ContentAlignment.MiddleLeft, .ForeColor = Color.FromArgb(170, 190, 220)}
        _bottomPanel.Controls.AddRange({_save, _cancel, _legend})
        Controls.Add(_picture)
        Controls.Add(_bottomPanel)
        Controls.Add(_topPanel)
        CancelButton = _cancel
        AddHandler _save.Click, AddressOf SaveClicked
        AddHandler _fullWindow.Click, AddressOf UseAutomaticDetectionClicked
        AddHandler _language.SelectedIndexChanged, AddressOf LanguageChanged
        _language.SelectedIndex = 0
    End Sub

    Private Function ReadArea(region As RectRegion) As Rectangle
        If region Is Nothing Then Return Rectangle.Empty
        Dim area As New Rectangle(region.X, region.Y, region.W, region.H)
        Return If(Inside(New Rectangle(DrawingPoint.Empty, _source.Size), area), area, Rectangle.Empty)
    End Function

    Private Shared Function Inside(outer As Rectangle, inner As Rectangle) As Boolean
        Return inner.Width > 0 AndAlso inner.Height > 0 AndAlso inner.X >= outer.X AndAlso inner.Y >= outer.Y AndAlso CLng(inner.X) + inner.Width <= CLng(outer.X) + outer.Width AndAlso CLng(inner.Y) + inner.Height <= CLng(outer.Y) + outer.Height
    End Function

    Private Function Localized(english As String, spanish As String, tagalog As String) As String
        Select Case _language.SelectedIndex
            Case 1 : Return spanish
            Case 2 : Return tagalog
            Case Else : Return english
        End Select
    End Function

    Private Sub LanguageChanged(sender As Object, e As EventArgs)
        _stepButtons(0).Text = Localized("1  Set Search Area", "1  Área de búsqueda", "1  Itakda ang Search Area")
        _fullWindow.Text = Localized("Use automatic detection", "Usar detección automática", "Gamitin ang automatic detection")
        _save.Text = Localized("Save Calibration", "Guardar calibración", "I-save ang calibration")
        _cancel.Text = Localized("Cancel", "Cancelar", "Kanselahin")
        _legend.Text = Localized(
            "Gold = broad search area; clipped dialogs are skipped." & Environment.NewLine & "Preview Mapping before enabling; controls are found automatically.",
            "Dorado = búsqueda amplia; se omiten diálogos cortados." & Environment.NewLine & "Revisa Preview Mapping antes de activar; los controles son automáticos.",
            "Gold = malawak na search area; nilalaktawan ang putol na dialog." & Environment.NewLine & "Preview Mapping bago i-enable; awtomatikong hanapin ang controls.")
        SelectStage(_activeStage)
    End Sub

    Private Sub SelectStage(stage As Integer)
        _activeStage = 0
        _dragging = False
        _picture.Capture = False
        _instructions.Text = Localized(
            "Draw ONE broad area for ALL possible dialog positions, even when no event is visible. Each scan finds the live number and Enter / Enter raffle / Place bet buttons.",
            "Dibuja UNA zona amplia para TODAS las posiciones, aunque no haya evento visible. Cada lectura localiza los números y Enter / Enter raffle / Place bet.",
            "Gumuhit ng ISANG malawak na area para sa LAHAT ng puwesto kahit walang event. Bawat scan ay hahanap ng numero at Enter / Enter raffle / Place bet.")
        _tips.SetToolTip(_instructions, Localized(
            "Include every possible position of the full dialog, its header/Entry fee, all number boxes and submit button. Their positions, sizes and counts may change; no inner rectangles are saved. Dialogs cut off by the search edge are skipped. The area scales with the game client; inspect Preview Mapping before enabling. Save keeps both workflows OFF. Use automatic detection resets to the whole game window. Cancel or Back buttons are never submit buttons; this screenshot editor sends no game clicks.",
            "Incluye todas las posiciones posibles del diálogo completo, cabecera/coste Entry, números y botón de entrada. Pueden cambiar posición, tamaño y cantidad; no se guardan rectángulos internos. Se omiten diálogos cortados por el borde. El área se escala con el juego; revisa Preview Mapping antes de activar. Guardar deja ambos modos OFF. Usar detección automática vuelve a toda la ventana. Cancel o Back nunca envían una entrada; este editor no pulsa el juego.",
            "Isama ang lahat ng posibleng puwesto ng buong dialog, header/Entry fee, number boxes at submit. Puwedeng magbago ang puwesto, laki at dami; walang nakapirming inner rectangle. Nilalaktawan ang dialog na putol sa search edge. Sumasabay sa client resize ang area; suriin ang Preview Mapping bago i-enable. Naka-OFF ang parehong workflow sa Save. Gamitin ang automatic detection para sa buong game window. Hindi submit ang Cancel o Back; walang game click ang editor."))
        RefreshValidation()
        _picture.Invalidate()
    End Sub

    Friend Shared Function ZoomDisplayRectangle(imageSize As Size, viewportSize As Size) As RectangleF
        If imageSize.Width <= 0 OrElse imageSize.Height <= 0 OrElse viewportSize.Width <= 0 OrElse viewportSize.Height <= 0 Then Return RectangleF.Empty
        Dim scale = Math.Min(viewportSize.Width / CDbl(imageSize.Width), viewportSize.Height / CDbl(imageSize.Height))
        Dim width = CSng(imageSize.Width * scale), height = CSng(imageSize.Height * scale)
        Return New RectangleF((viewportSize.Width - width) / 2.0F, (viewportSize.Height - height) / 2.0F, width, height)
    End Function

    Friend Shared Function ClientToImagePoint(point As DrawingPoint, imageSize As Size, viewportSize As Size, Optional clampToImage As Boolean = False) As DrawingPoint?
        Dim display = ZoomDisplayRectangle(imageSize, viewportSize)
        If display.IsEmpty OrElse (Not clampToImage AndAlso Not display.Contains(point)) Then Return Nothing
        Dim relativeX = Math.Clamp((CDbl(point.X) - display.X) / display.Width, 0.0R, 1.0R)
        Dim relativeY = Math.Clamp((CDbl(point.Y) - display.Y) / display.Height, 0.0R, 1.0R)
        Return New DrawingPoint(Math.Clamp(CInt(Math.Floor(relativeX * imageSize.Width)), 0, imageSize.Width - 1), Math.Clamp(CInt(Math.Floor(relativeY * imageSize.Height)), 0, imageSize.Height - 1))
    End Function

    Private Function ShownRectangle(area As Rectangle) As RectangleF
        Dim display = ZoomDisplayRectangle(_source.Size, _picture.ClientSize)
        Return New RectangleF(display.X + area.X * display.Width / _source.Width, display.Y + area.Y * display.Height / _source.Height, area.Width * display.Width / _source.Width, area.Height * display.Height / _source.Height)
    End Function

    Private Sub PictureDown(sender As Object, e As MouseEventArgs)
        If e.Button <> MouseButtons.Left Then Return
        Dim point = ClientToImagePoint(e.Location, _source.Size, _picture.ClientSize)
        If Not point.HasValue Then Return
        _start = point.Value : _current = _start : _dragging = True
        _picture.Capture = True
        _picture.Invalidate()
    End Sub

    Private Sub PictureMove(sender As Object, e As MouseEventArgs)
        If Not _dragging Then Return
        Dim point = ClientToImagePoint(e.Location, _source.Size, _picture.ClientSize, True)
        If point.HasValue Then _current = point.Value
        _picture.Invalidate()
    End Sub

    Private Sub PictureUp(sender As Object, e As MouseEventArgs)
        If Not _dragging OrElse e.Button <> MouseButtons.Left Then Return
        PictureMove(sender, e)
        _dragging = False
        _picture.Capture = False
        Dim area = SelectionRectangle()
        If area.Width >= 8 AndAlso area.Height >= 8 Then
            _areas(_activeStage) = area
            SelectStage(0)
        Else
            RefreshValidation()
            _picture.Invalidate()
        End If
    End Sub

    Private Function SelectionRectangle() As Rectangle
        Return New Rectangle(Math.Min(_start.X, _current.X), Math.Min(_start.Y, _current.Y), Math.Abs(_start.X - _current.X) + 1, Math.Abs(_start.Y - _current.Y) + 1)
    End Function

    Private Sub PicturePaint(sender As Object, e As PaintEventArgs)
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
        DrawArea(e.Graphics, _areas(0), Color.Gold, Localized("SEARCH AREA", "ÁREA DE BÚSQUEDA", "SEARCH AREA"))
        If _dragging Then DrawArea(e.Graphics, SelectionRectangle(), _colors(_activeStage), "NEW")
    End Sub

    Private Sub DrawArea(graphics As Graphics, area As Rectangle, color As Color, label As String)
        If area.IsEmpty Then Return
        Dim shown = ShownRectangle(area)
        Using pen As New Pen(color, 3.0F), fill As New SolidBrush(Color.FromArgb(32, color)), background As New SolidBrush(Color.FromArgb(220, 0, 0, 0)), font As New Font("Segoe UI", 9.0F, FontStyle.Bold)
            graphics.FillRectangle(fill, shown)
            graphics.DrawRectangle(pen, shown.X, shown.Y, shown.Width, shown.Height)
            Dim measured = graphics.MeasureString(label, font)
            graphics.FillRectangle(background, shown.X + 3, shown.Y + 3, measured.Width + 8, measured.Height + 3)
            graphics.DrawString(label, font, Brushes.White, shown.X + 7, shown.Y + 4)
        End Using
    End Sub

    Private Function GeometryError() As String
        Dim bounds As New Rectangle(DrawingPoint.Empty, _source.Size)
        If _areas(0).Width < 8 OrElse _areas(0).Height < 8 OrElse Not Inside(bounds, _areas(0)) Then Return Localized("Draw one broad search area, at least 8 × 8 pixels, fully inside the game image; or use automatic detection.", "Dibuja una zona amplia, de al menos 8 × 8 píxeles, dentro de la imagen; o usa detección automática.", "Iguhit ang isang malawak na search area, hindi bababa sa 8 × 8 pixel, sa loob ng larawan; o gamitin ang automatic detection.")
        Return ""
    End Function

    Private Sub RefreshValidation()
        If _save Is Nothing Then Return
        Dim problem = GeometryError()
        _save.Enabled = problem.Length = 0
        _status.ForeColor = If(_save.Enabled, Color.LightGreen, Color.Gold)
        _status.Text = If(problem.Length > 0, problem, Localized($"Ready at {_source.Width} × {_source.Height}. Save keeps automation OFF.", $"Listo a {_source.Width} × {_source.Height}. Guardar deja la automatización apagada.", $"Handa sa {_source.Width} × {_source.Height}. Naka-OFF pa rin pagkatapos mag-save."))
        _tips.SetToolTip(_status, _status.Text)
    End Sub

    Private Sub SaveClicked(sender As Object, e As EventArgs)
        RefreshValidation()
        If Not _save.Enabled Then Return
        Dim result = _profile.Clone()
        result.Enabled = False
        result.AutomaticLayoutEnabled = True
        result.UseCalibratedAreas = True
        result.ReferenceWidth = _source.Width : result.ReferenceHeight = _source.Height
        result.PanelRegion = ToRegion(_areas(0))
        result.GridRegion = New RectRegion()
        result.SubmitRegion = New RectRegion()
        _result = result
        DialogResult = DialogResult.OK
        Close()
    End Sub

    Private Sub UseAutomaticDetectionClicked(sender As Object, e As EventArgs)
        Dim result = _profile.Clone()
        result.Enabled = False
        result.AutomaticLayoutEnabled = True
        result.UseCalibratedAreas = False
        result.ReferenceWidth = _source.Width : result.ReferenceHeight = _source.Height
        result.PanelRegion = New RectRegion(0, 0, _source.Width, _source.Height)
        result.GridRegion = New RectRegion() : result.SubmitRegion = New RectRegion()
        _result = result
        DialogResult = DialogResult.OK
        Close()
    End Sub

    Private Shared Function ToRegion(area As Rectangle) As RectRegion
        Return New RectRegion(area.X, area.Y, area.Width, area.Height)
    End Function

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            If _picture IsNot Nothing Then _picture.Image = Nothing
            _source?.Dispose()
            _tips?.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
