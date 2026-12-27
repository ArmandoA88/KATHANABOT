Imports System.Drawing
Imports System.Windows.Forms

Public Class PixelWatchControl
    Inherits ModernGroupBox

    Private ReadOnly _enabled As New CheckBox With {.Text = "Enable", .AutoSize = True}
    Private ReadOnly _pick As New ModernButton With {.Text = "Pick pixel...", .AutoSize = True}
    Private ReadOnly _sample As New ModernButton With {.Text = "Sample color", .AutoSize = True}
    Private ReadOnly _pixelX As New NumericUpDown With {.Minimum = 0, .Maximum = 8191, .Width = 86}
    Private ReadOnly _pixelY As New NumericUpDown With {.Minimum = 0, .Maximum = 8191, .Width = 86}
    Private ReadOnly _coordinateStatus As New Label With {.AutoSize = True, .Dock = DockStyle.Fill}
    Private ReadOnly _pointLabel As New Label With {.Text = "No sampled color", .AutoSize = True, .Anchor = AnchorStyles.Left}
    Private ReadOnly _swatch As New Panel With {.Size = New Size(24, 20), .BorderStyle = BorderStyle.FixedSingle, .Tag = "color-swatch"}
    Private ReadOnly _key As New ModernComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 62}
    Private ReadOnly _tolerance As New NumericUpDown With {.Minimum = 0, .Maximum = 255, .Value = 45, .Width = 64}
    Private ReadOnly _cooldown As New NumericUpDown With {
        .Minimum = 0.1D, .Maximum = 86400D, .DecimalPlaces = 1, .Increment = 0.5D, .Value = 2D, .Width = 78
    }
    Private ReadOnly _runtimeStatus As New Label With {.Text = "Stopped", .AutoSize = True, .Dock = DockStyle.Fill}
    Private _hasPoint As Boolean
    Private _usePixelCoordinates As Boolean
    Private _targetSize As Size
    Private _updatingCoordinates As Boolean
    Private _loading As Boolean
    Private _selectedPoint As PointF
    Private _referenceColor As Color
    Private _bar As BarCalibration
    Private _icon As BuffIcon
    Private ReadOnly _buff As Boolean
    Public ReadOnly Property AlertMinutes As NumericUpDown
    Private ReadOnly _barActions As FlowLayoutPanel
    Private ReadOnly _barSettings As ModernButton
    Private ReadOnly _manaBar As Boolean
    Private ReadOnly _criticalBar As Boolean
    Private ReadOnly _displayOnly As Boolean
    Private _preview As ModernButton
    Public Event PreviewRequested As EventHandler
    Public Event BarPickRequested As EventHandler
    Public Event BarSettingsChanged As EventHandler

    Public Event PickRequested As EventHandler
    Public Event SampleRequested As EventHandler
    Public Event TimingChanged As EventHandler

    Public Sub New(caption As String, defaultKey As String, referenceColor As Color, Optional alertOnly As Boolean = False,
                   Optional allowBar As Boolean = False, Optional manaBar As Boolean = False, Optional displayOnly As Boolean = False,
                   Optional criticalBar As Boolean = False, Optional buff As Boolean = False)
        Text = caption
        _manaBar = manaBar
        _criticalBar = criticalBar
        _buff = buff
        _displayOnly = displayOnly
        SectionAccent = If(caption.StartsWith("Mana", StringComparison.OrdinalIgnoreCase), UiTheme.Mana, UiTheme.Health)
        Height = 330
        MinimumSize = New Size(420, 330)
        Padding = New Padding(10, 16, 10, 10)
        _referenceColor = Color.FromArgb(referenceColor.R, referenceColor.G, referenceColor.B)
        _swatch.BackColor = _referenceColor
        _enabled.AccessibleName = "Enable " & caption
        _pick.AccessibleName = "Pick pixel for " & caption
        _sample.AccessibleName = "Sample color for " & caption
        _pixelX.AccessibleName = "X pixel for " & caption
        _pixelY.AccessibleName = "Y pixel for " & caption
        _key.AccessibleName = "Key for " & caption
        _tolerance.AccessibleName = "Color tolerance for " & caption
        _cooldown.AccessibleName = "Cooldown seconds for " & caption
        For Each value In KeyPresserSettings.SupportedKeys
            _key.Items.Add(value)
        Next
        _key.SelectedItem = defaultKey
        If _key.SelectedIndex < 0 Then _key.SelectedIndex = 0

        Dim layout As New TableLayoutPanel With {
            .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 7
        }
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        For index = 0 To 5
            layout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        Next
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        layout.Controls.Add(New Label With {
            .Text = If(allowBar, "Drag around the whole bar, then click its filled color.",
                    "X/Y: pixels inside the target; (0, 0) = top-left." & Environment.NewLine &
                    If(alertOnly, "Pick a distinctive color on the disconnect screen.", "Pick a filled threshold point, or enter X/Y and Sample color.")),
            .AutoSize = True, .Dock = DockStyle.Fill, .Margin = New Padding(3, 0, 3, 5)
        }, 0, 0)

        _enabled.Margin = New Padding(3, 7, 18, 3)
        Dim actions As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .AutoSize = True, .WrapContents = False, .Margin = New Padding(0)
        }
        actions.Controls.Add(_enabled)
        actions.Controls.Add(_pick)
        layout.Controls.Add(actions, 0, 1)

        Dim coordinates As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .AutoSize = True, .WrapContents = False, .Margin = New Padding(0)
        }
        coordinates.Controls.Add(OptionLabel("X"))
        coordinates.Controls.Add(_pixelX)
        coordinates.Controls.Add(OptionLabel("Y"))
        coordinates.Controls.Add(_pixelY)
        coordinates.Controls.Add(_sample)
        layout.Controls.Add(coordinates, 0, 2)
        _coordinateStatus.Margin = New Padding(3, 3, 3, 5)
        layout.Controls.Add(_coordinateStatus, 0, 3)

        Dim picked As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .AutoSize = True, .WrapContents = False, .Margin = New Padding(0)
        }
        _swatch.Margin = New Padding(3, 3, 8, 3)
        _pointLabel.Margin = New Padding(3, 4, 3, 3)
        picked.Controls.Add(_swatch)
        picked.Controls.Add(_pointLabel)
        layout.Controls.Add(picked, 0, 4)

        Dim options As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .AutoSize = True, .WrapContents = False, .Margin = New Padding(0)
        }
        If Not alertOnly Then options.Controls.Add(OptionLabel("Key"))
        _key.Visible = Not alertOnly
        options.Controls.Add(_key)
        options.Controls.Add(OptionLabel("Tolerance"))
        options.Controls.Add(_tolerance)
        If Not alertOnly Then options.Controls.Add(OptionLabel("Cooldown (s)"))
        _cooldown.Visible = Not alertOnly
        options.Controls.Add(_cooldown)
        layout.Controls.Add(options, 0, 5)
        If displayOnly Then
            SectionAccent = UiTheme.Success
            DirectCast(layout.GetControlFromPosition(0, 0), Label).Text = "Mark the experience bar to show its percentage on the dashboard."
            For Each item As Control In options.Controls
                item.Visible = item Is _tolerance OrElse item.Text = "Tolerance"
            Next
            options.Controls.Add(OptionLabel("No EXP alert (min, 0 = off)"))
            AlertMinutes = New NumericUpDown With {.Maximum = 1440, .Width = 62, .AccessibleName = "No EXP progress alert in minutes"}
            options.Controls.Add(AlertMinutes)
        End If
        If criticalBar OrElse buff Then
            DirectCast(layout.GetControlFromPosition(0, 0), Label).Text = If(buff,
                "Mark the active buff icon. Recast after one second of confirmed absence.",
                "Uses the area and color marked under Health.")
        End If
        If criticalBar Then
            _tolerance.Visible = False
            options.Controls.Cast(Of Control)().Single(Function(c) c.Text = "Tolerance").Visible = False
        End If
        _runtimeStatus.Margin = New Padding(3, 5, 3, 0)
        If allowBar Then
            MinimumSize = New Size(420, 205)
            Height = MinimumSize.Height
            _enabled.Visible = Not displayOnly
            _pick.Visible = False
            coordinates.Visible = False
            _coordinateStatus.Visible = False
            _barActions = actions
            Dim mark As New ModernButton With {.Text = "Mark bar area…", .AutoSize = True, .AccessibleName = "Mark bar area for " & caption}
            _barSettings = New ModernButton With {.Text = If(displayOnly, "Clear area", If(manaBar, "Thresholds / reserve…", "Thresholds…")), .AutoSize = True, .Enabled = False}
            AddHandler mark.Click, Sub() RaiseEvent BarPickRequested(Me, EventArgs.Empty)
            AddHandler _barSettings.Click, Sub()
                If displayOnly Then
                    LoadRule(New PixelTriggerRule())
                    SetRuntimeStatus("Stopped")
                    RaiseEvent BarSettingsChanged(Me, EventArgs.Empty)
                Else
                    EditBarSettings()
                End If
            End Sub
            _barActions.Controls.AddRange({mark, _barSettings})
            If Not criticalBar AndAlso Not buff Then
                _preview = New ModernButton With {.Text = "Preview", .AutoSize = True, .AccessibleName = "Live sample preview for " & caption}
                picked.Controls.Add(_preview)
                picked.Controls.SetChildIndex(_preview, 0)
                AddHandler _preview.Click, Sub() RaiseEvent PreviewRequested(Me, EventArgs.Empty)
            End If
            mark.Visible = Not criticalBar
            If buff Then
                mark.Text = "Mark buff icon…"
                mark.AccessibleName = "Mark active buff icon"
                _barSettings.Visible = False
            End If
        End If
        layout.Controls.Add(_runtimeStatus, 0, layout.RowCount - 1)
        Controls.Add(layout)
        AddHandler _pick.Click, Sub() RaiseEvent PickRequested(Me, EventArgs.Empty)
        AddHandler _sample.Click, Sub() RaiseEvent SampleRequested(Me, EventArgs.Empty)
        AddHandler _pixelX.ValueChanged, AddressOf CoordinatesChanged
        AddHandler _pixelY.ValueChanged, AddressOf CoordinatesChanged
        AddHandler _cooldown.ValueChanged,
            Sub()
                If Not _loading Then RaiseEvent TimingChanged(Me, EventArgs.Empty)
            End Sub
        UpdatePickedDisplay()
        UiTheme.Apply(Me)
    End Sub

    Private Shared Function OptionLabel(text As String) As Label
        Return New Label With {.Text = text, .AutoSize = True, .Margin = New Padding(3, 6, 3, 3)}
    End Function

    Public Sub LoadRule(rule As PixelTriggerRule)
        If rule Is Nothing Then Throw New ArgumentNullException(NameOf(rule))
        Dim wasLoading = _loading
        _loading = True
        Try
            _enabled.Checked = rule.Enabled
            _bar = rule.Bar?.Copy()
            _icon = If(_buff, rule.Icon?.Copy(), Nothing)
            _hasPoint = rule.HasPoint
            _usePixelCoordinates = rule.UsePixelCoordinates
            _selectedPoint = New PointF(CSng(Math.Clamp(rule.RelativeX, 0.0, 1.0)), CSng(Math.Clamp(rule.RelativeY, 0.0, 1.0)))
            SetCoordinateValues(rule.PixelX, rule.PixelY)
            If Not _usePixelCoordinates Then DisplayLegacyCoordinates()
            _referenceColor = Color.FromArgb(Math.Clamp(rule.Red, 0, 255), Math.Clamp(rule.Green, 0, 255), Math.Clamp(rule.Blue, 0, 255))
            _key.SelectedItem = rule.Key
            If _key.SelectedIndex < 0 Then _key.SelectedIndex = 0
            _tolerance.Value = Math.Clamp(rule.Tolerance, 0, 255)
            _cooldown.Value = Math.Clamp(rule.CooldownSeconds, _cooldown.Minimum, _cooldown.Maximum)
            UpdatePickedDisplay()
        Finally
            _loading = wasLoading
        End Try
    End Sub

    Public Function ReadRule() As PixelTriggerRule
        ' Reading Value commits any coordinate text still being edited. The resulting
        ' ValueChanged event correctly marks user edits as needing a fresh sample.
        Dim x = CInt(_pixelX.Value)
        Dim y = CInt(_pixelY.Value)
        Return New PixelTriggerRule With {
            .Enabled = Not _displayOnly AndAlso _enabled.Checked,
            .Bar = _bar?.Copy(),
            .Icon = _icon?.Copy(),
            .HasPoint = _hasPoint,
            .UsePixelCoordinates = _usePixelCoordinates,
            .PixelX = x,
            .PixelY = y,
            .RelativeX = CDbl(_selectedPoint.X),
            .RelativeY = CDbl(_selectedPoint.Y),
            .Red = CInt(_referenceColor.R),
            .Green = CInt(_referenceColor.G),
            .Blue = CInt(_referenceColor.B),
            .Tolerance = CInt(_tolerance.Value),
            .Key = CStr(_key.SelectedItem),
            .CooldownSeconds = _cooldown.Value
        }
    End Function

    Public Sub SetPickedPixel(point As PointF, color As Color)
        ValidateNormalizedPoint(point)
        _bar = Nothing
        _selectedPoint = point
        _usePixelCoordinates = False
        _referenceColor = Color.FromArgb(color.R, color.G, color.B)
        _hasPoint = True
        DisplayLegacyCoordinates()
        UpdatePickedDisplay()
        SetRuntimeStatus("Pixel selected. Enable this rule to watch it.")
    End Sub

    Public Sub SetPickedPixel(point As PointF, color As Color, sourceSize As Size)
        ValidateNormalizedPoint(point)
        If sourceSize.Width <= 0 OrElse sourceSize.Height <= 0 OrElse
            sourceSize.Width > 8192 OrElse sourceSize.Height > 8192 Then
            Throw New ArgumentOutOfRangeException(NameOf(sourceSize), "The source dimensions must be from 1 to 8192 pixels.")
        End If
        _targetSize = sourceSize
        _selectedPoint = point
        Dim pixel As New System.Drawing.Point(CInt(Math.Round(CDbl(point.X) * (sourceSize.Width - 1))),
                                              CInt(Math.Round(CDbl(point.Y) * (sourceSize.Height - 1))))
        SetSampledPixel(pixel, color)
    End Sub

    Public Sub SetSampledPixel(pixel As System.Drawing.Point, color As Color)
        If pixel.X < 0 OrElse pixel.X > 8191 OrElse pixel.Y < 0 OrElse pixel.Y > 8191 Then
            Throw New ArgumentOutOfRangeException(NameOf(pixel), "The pixel coordinates must be from 0 to 8191.")
        End If
        SetCoordinateValues(pixel.X, pixel.Y)
        _bar = Nothing
        _usePixelCoordinates = True
        _referenceColor = Color.FromArgb(color.R, color.G, color.B)
        _hasPoint = True
        If IsCoordinateValid Then
            _selectedPoint = New PointF(CSng(pixel.X / CDbl(Math.Max(1, _targetSize.Width - 1))),
                                        CSng(pixel.Y / CDbl(Math.Max(1, _targetSize.Height - 1))))
        End If
        UpdatePickedDisplay()
        SetRuntimeStatus("Color sampled. Enable this rule to watch it.")
    End Sub

    Public Sub SetTargetSize(size As Size)
        Dim normalized = If(size.Width > 0 AndAlso size.Height > 0, size, System.Drawing.Size.Empty)
        ' Every captured frame shares the UI thread with the combat timers for all games.
        If _targetSize = normalized Then Return
        _targetSize = normalized
        If Not _usePixelCoordinates Then DisplayLegacyCoordinates()
        ' A resize changes validity, not the stored calibration or coordinate mode.
        UpdatePickedDisplay()
    End Sub

    Public ReadOnly Property IsCoordinateValid As Boolean
        Get
            Return _targetSize.Width > 0 AndAlso _targetSize.Height > 0 AndAlso
                _pixelX.Value < _targetSize.Width AndAlso _pixelY.Value < _targetSize.Height
        End Get
    End Property

    Private Shared Sub ValidateNormalizedPoint(point As PointF)
        If Single.IsNaN(point.X) OrElse Single.IsNaN(point.Y) OrElse
            Single.IsInfinity(point.X) OrElse Single.IsInfinity(point.Y) OrElse
            point.X < 0 OrElse point.X > 1 OrElse point.Y < 0 OrElse point.Y > 1 Then
            Throw New ArgumentOutOfRangeException(NameOf(point), "The picked point must be normalized from 0 to 1.")
        End If
    End Sub

    Private Sub SetCoordinateValues(x As Integer, y As Integer)
        _updatingCoordinates = True
        Try
            _pixelX.Value = Math.Clamp(x, 0, 8191)
            _pixelY.Value = Math.Clamp(y, 0, 8191)
        Finally
            _updatingCoordinates = False
        End Try
    End Sub

    Private Sub DisplayLegacyCoordinates()
        If _targetSize.Width <= 0 OrElse _targetSize.Height <= 0 Then Return
        SetCoordinateValues(CInt(Math.Round(CDbl(_selectedPoint.X) * (_targetSize.Width - 1))),
                            CInt(Math.Round(CDbl(_selectedPoint.Y) * (_targetSize.Height - 1))))
    End Sub

    Private Sub CoordinatesChanged(sender As Object, e As EventArgs)
        If _updatingCoordinates Then Return
        _bar = Nothing
        _usePixelCoordinates = True
        _hasPoint = False
        UpdatePickedDisplay()
        SetRuntimeStatus("Coordinates changed. Sample color to calibrate this point.")
    End Sub

    Private Sub UpdatePickedDisplay()
        If _preview IsNot Nothing Then _preview.Enabled = _bar IsNot Nothing
        If _barSettings IsNot Nothing Then _barSettings.Enabled = _bar IsNot Nothing
        _swatch.BackColor = _referenceColor
        _pointLabel.Text = If(_hasPoint,
            $"{UiTheme.ToHex(_referenceColor)}   RGB {_referenceColor.R}, {_referenceColor.G}, {_referenceColor.B}",
            "No sampled color for these coordinates")
        If _bar IsNot Nothing Then _pointLabel.Text = $"Bar ({_bar.StartX},{_bar.StartY}) to ({_bar.EndX},{_bar.EndY}) · {_bar.StartBelow}% → {_bar.RecoverTo}%"
        If _barActions IsNot Nothing Then
            _swatch.Visible = _bar IsNot Nothing OrElse _hasPoint
            If _bar Is Nothing Then
                _pointLabel.Text = If(_hasPoint, "Saved pixel rule · Mark an area to use percentages", "No bar area selected")
            ElseIf _bar.SampleY.HasValue Then
                Dim fill = Color.FromArgb(_bar.FillArgb)
                _swatch.BackColor = fill
                _pointLabel.Text = $"Area ({_bar.StartX},{_bar.StartY})–({_bar.EndX},{_bar.EndY}) · {UiTheme.ToHex(fill)}"
                If Not _displayOnly Then _pointLabel.Text &= $" · {_bar.StartBelow}% → {_bar.RecoverTo}%"
            End If
        End If
        If _criticalBar AndAlso _bar Is Nothing AndAlso Not _hasPoint Then _pointLabel.Text = "Mark the Health area to set critical thresholds"
        If _buff Then
            _swatch.Visible = False
            _pointLabel.Text = If(_icon Is Nothing, "No buff icon selected", $"Icon at ({_icon?.X},{_icon?.Y}) · {_icon?.Width} × {_icon?.Height}")
        End If
        If _targetSize.Width <= 0 OrElse _targetSize.Height <= 0 Then
            _coordinateStatus.Text = If(_usePixelCoordinates,
                "Target size unavailable. Choose a target before sampling.",
                "Target size unavailable. Saved relative calibration is retained.")
            _coordinateStatus.ForeColor = UiTheme.Muted
        ElseIf Not IsCoordinateValid Then
            _coordinateStatus.Text = $"Outside {_targetSize.Width} × {_targetSize.Height} target. Valid X: 0–{_targetSize.Width - 1}; Y: 0–{_targetSize.Height - 1}."
            _coordinateStatus.ForeColor = UiTheme.Health
        Else
            _coordinateStatus.Text = $"Target {_targetSize.Width} × {_targetSize.Height}. " &
                If(_usePixelCoordinates, "Coordinates are inside the window.", "Showing the saved relative point as pixels.")
            _coordinateStatus.ForeColor = UiTheme.Muted
        End If
    End Sub

    Public Sub SetRuntimeStatus(text As String)
        If _runtimeStatus.Text <> text Then _runtimeStatus.Text = text
        _runtimeStatus.ForeColor = If(text.StartsWith("Color matches", StringComparison.Ordinal), UiTheme.Success,
            If(text.StartsWith("Color changed", StringComparison.Ordinal), SectionAccent, UiTheme.Warning))
    End Sub

    Public ReadOnly Property RuntimeStatus As String
        Get
            Return _runtimeStatus.Text
        End Get
    End Property

    Public Sub SetEditingEnabled(enabled As Boolean, Optional allowLiveTiming As Boolean = False)
        If AlertMinutes IsNot Nothing Then AlertMinutes.Enabled = enabled
        If _barActions IsNot Nothing Then _barActions.Enabled = enabled
        _enabled.Enabled = enabled
        _pick.Enabled = enabled
        _sample.Enabled = enabled
        _pixelX.Enabled = enabled
        _pixelY.Enabled = enabled
        _key.Enabled = enabled
        _tolerance.Enabled = enabled
        _cooldown.Enabled = enabled OrElse allowLiveTiming
    End Sub

    Public Sub UseHealthArea(health As PixelTriggerRule)
        If health.Bar Is Nothing Then Return
        LoadRule(SharedCriticalRule(health, ReadRule()))
    End Sub

    Friend Shared Function SharedCriticalRule(health As PixelTriggerRule, critical As PixelTriggerRule) As PixelTriggerRule
        Dim start = If(critical.Bar?.StartBelow, 15)
        Dim recover = If(critical.Bar?.RecoverTo, 30)
        critical.Bar = health.Bar.Copy()
        critical.Bar.StartBelow = start
        critical.Bar.RecoverTo = recover
        critical.HasPoint = health.HasPoint
        critical.UsePixelCoordinates = health.UsePixelCoordinates
        critical.PixelX = health.PixelX
        critical.PixelY = health.PixelY
        critical.RelativeX = health.RelativeX
        critical.RelativeY = health.RelativeY
        critical.Red = health.Red
        critical.Green = health.Green
        critical.Blue = health.Blue
        critical.Tolerance = health.Tolerance
        Return critical
    End Function

    Public Sub SetIcon(area As Rectangle, preview As Bitmap)
        Dim icon As New BuffIcon With {.X = area.X, .Y = area.Y, .Width = area.Width, .Height = area.Height, .Colors = New Integer(8) {}}
        If Not icon.Fits(preview.Size) Then Throw New ArgumentException("Select an icon at least three pixels wide and tall inside the game.")
        For i = 0 To 8
            Dim p = icon.SamplePoint(i)
            icon.Colors(i) = preview.GetPixel(p.X, p.Y).ToArgb()
        Next
        _icon = icon
        _hasPoint = True
        UpdatePickedDisplay()
        SetRuntimeStatus("Icon ready")
    End Sub

    Public Sub SetBar(area As Rectangle, fill As Drawing.Point, preview As Bitmap)
        SetBar(area, fill, preview.Size, preview.GetPixel(fill.X, fill.Y))
    End Sub

    Friend Sub SetDetectedBar(bar As BarCalibration, clientSize As Size)
        SetBar(Rectangle.FromLTRB(bar.StartX, bar.StartY, bar.EndX + 1, bar.EndY + 1),
               New Drawing.Point(bar.StartX, bar.SampleY.Value), clientSize, Color.FromArgb(bar.FillArgb), bar.AlternateFillArgb)
    End Sub

    Private Sub SetBar(area As Rectangle, fill As Drawing.Point, clientSize As Size, color As Color,
                       Optional alternateFill As Integer? = Nothing)
        Dim bar = If(_bar?.Copy(), New BarCalibration With {
            .StartBelow = If(_criticalBar, 15, If(_manaBar, 25, 40)), .RecoverTo = If(_criticalBar, 30, If(_manaBar, 50, 65))})
        bar.StartX = area.Left
        bar.StartY = area.Top
        bar.EndX = area.Right - 1
        bar.EndY = area.Bottom - 1
        bar.SampleY = fill.Y
        bar.FullColors = Nothing
        If Not area.Contains(fill) OrElse Not bar.Fits(clientSize) Then Throw New ArgumentException("Choose a filled pixel inside the selected bar area.")
        bar.FillArgb = color.ToArgb()
        bar.AlternateFillArgb = alternateFill
        SetTargetSize(clientSize)
        SetSampledPixel(fill, color)
        _bar = bar
        UpdatePickedDisplay()
        SetRuntimeStatus("Percentage mode ready.")
    End Sub

    Private Sub EditBarSettings()
        If _bar Is Nothing Then Return
        Using dialog As New Form With {.Text = Text & " thresholds", .StartPosition = FormStartPosition.CenterParent,
            .FormBorderStyle = FormBorderStyle.FixedDialog, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .Font = Font, .ShowInTaskbar = False, .MinimizeBox = False, .MaximizeBox = False}
            Dim panel As New TableLayoutPanel With {.AutoSize = True, .ColumnCount = 2, .Dock = DockStyle.Fill, .Padding = New Padding(12)}
            Dim low As New NumericUpDown With {.Minimum = 1, .Maximum = 100, .Value = _bar.StartBelow}
            Dim target As New NumericUpDown With {.Minimum = low.Value, .Maximum = 100, .Value = _bar.RecoverTo}
            AddHandler low.ValueChanged, Sub() target.Minimum = low.Value
            panel.Controls.Add(OptionLabel("Start below (%)"), 0, 0)
            panel.Controls.Add(low, 1, 0)
            panel.Controls.Add(OptionLabel("Recover to (%)"), 0, 1)
            panel.Controls.Add(target, 1, 1)
            Using reserve As New NumericUpDown With {.Maximum = 100, .Value = _bar.ReserveBelow},
                  skills As New CheckedListBox With {.CheckOnClick = True, .Height = 112}
                If _manaBar Then
                    panel.Controls.Add(OptionLabel("Reserve below (%, 0 = off)"), 0, 2)
                    panel.Controls.Add(reserve, 1, 2)
                    panel.Controls.Add(OptionLabel("Pause these repeat keys"), 0, 3)
                    panel.Controls.Add(skills, 1, 3)
                    For Each key In KeyPresserSettings.SupportedKeys
                        skills.Items.Add(key, _bar.OffensiveKeys.Contains(key))
                    Next
                End If
                Dim save As New ModernButton With {.Text = "Apply", .DialogResult = DialogResult.OK, .AutoSize = True}
                Dim cancel As New ModernButton With {.Text = "Cancel", .DialogResult = DialogResult.Cancel, .AutoSize = True}
                panel.Controls.Add(save, 0, 4)
                panel.Controls.Add(cancel, 1, 4)
                dialog.Controls.Add(panel)
                dialog.CancelButton = cancel
                UiTheme.Apply(dialog)
                If dialog.ShowDialog(Me) <> DialogResult.OK OrElse IsDisposed Then Return
                _bar.StartBelow = CInt(low.Value)
                _bar.RecoverTo = CInt(target.Value)
                _bar.ReserveBelow = CInt(reserve.Value)
                _bar.OffensiveKeys = skills.CheckedItems.Cast(Of String)().ToArray()
                UpdatePickedDisplay()
                RaiseEvent BarSettingsChanged(Me, EventArgs.Empty)
            End Using
        End Using
    End Sub
End Class
