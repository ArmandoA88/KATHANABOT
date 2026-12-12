Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module PixelTriggerChecks
    Public Sub Run(check As Action(Of Boolean, String))
        Dim reference = Color.FromArgb(200, 120, 80)
        Dim changed = Color.FromArgb(20, 20, 20)
        check(PixelTriggerState.ColorsMatch(reference, reference, 0), "Pixel exact equality matches at zero tolerance")
        check(PixelTriggerState.ColorsMatch(Color.FromArgb(245, 75, 125), reference, 45), "Pixel tolerance includes every exact channel boundary")
        check(Not PixelTriggerState.ColorsMatch(Color.FromArgb(246, 120, 80), reference, 45), "Red channel tolerance plus one is a mismatch")
        check(Not PixelTriggerState.ColorsMatch(Color.FromArgb(200, 74, 80), reference, 45), "Green channel tolerance plus one is a mismatch")
        check(Not PixelTriggerState.ColorsMatch(Color.FromArgb(200, 120, 126), reference, 45), "Blue channel tolerance plus one is a mismatch")
        check(PixelTriggerState.ColorsMatch(Color.Black, Color.White, 255), "Maximum tolerance accepts the full RGB range")

        Dim rule = ConfiguredRule(reference)
        Dim state As New PixelTriggerState(rule)
        check(Not state.Evaluate(reference, 0) AndAlso state.ChangedSamples = 0, "Healthy color never requests a key")
        check(Not state.Evaluate(changed, 100) AndAlso state.ChangedSamples = 1, "First changed sample only begins confirmation")
        check(Not state.Evaluate(changed, 200) AndAlso state.ChangedSamples = 2, "Second changed sample still suppresses action")
        check(state.Evaluate(changed, 300) AndAlso state.ChangedSamples = 3, "Third consecutive changed sample requests the configured key")
        check(state.Evaluate(changed, 301), "Evaluation alone does not consume a successful-send cooldown")
        state.RecordSent(300)
        check(Not state.Evaluate(changed, 2299), "Low pixel does not repeat before the successful-send cooldown")
        check(state.Evaluate(changed, 2300), "Low pixel repeats at the exact cooldown boundary")
        state.RecordSent(2300)
        check(Not state.Evaluate(changed, 2301) AndAlso state.ChangedSamples = 3, "Persistent low state stays confirmed while its cooldown runs")
        check(Not state.Evaluate(reference, 2400) AndAlso state.ChangedSamples = 0, "Recovery clears the low confirmation")
        check(Not state.Evaluate(changed, 2500) AndAlso Not state.Evaluate(changed, 2600), "A new drop needs confirmation after recovery")
        check(Not state.Evaluate(changed, 2700), "Recovery does not reset the last successful-send cooldown")
        check(state.Evaluate(changed, 4300), "Reconfirmed low state can repeat when the original cooldown expires")

        state.ResetConfirmation()
        check(state.ChangedSamples = 0, "Explicit reset clears confirmation")
        check(Not state.Evaluate(changed, 5000), "Changed sample starts again after explicit reset")
        check(Not state.Evaluate(Nothing, 5100) AndAlso state.ChangedSamples = 0, "Unavailable capture suppresses action and breaks confirmation")
        check(Not state.Evaluate(changed, 5200) AndAlso Not state.Evaluate(changed, 5300) AndAlso state.Evaluate(changed, 5400),
              "Three fresh changed samples are required after an unavailable capture")
        state.RecordSent(5400)
        state.Evaluate(Nothing, 5500)
        state.Evaluate(changed, 5600)
        state.Evaluate(changed, 5700)
        check(Not state.Evaluate(changed, 5800), "Unavailable samples do not bypass the previous send cooldown")

        rule.Enabled = False
        check(Not state.Evaluate(changed, 10000) AndAlso state.ChangedSamples = 0, "Disabled detector never sends even when low")
        rule.Enabled = True
        rule.HasPoint = False
        check(Not state.Evaluate(changed, 10000) AndAlso state.ChangedSamples = 0, "Uncalibrated detector never sends even when low")
        rule.HasPoint = True
        Dim mana As New PixelTriggerState(ConfiguredRule(Color.Blue))
        mana.Evaluate(Color.Black, 100)
        mana.Evaluate(Color.Black, 200)
        check(mana.Evaluate(Color.Black, 300), "Mana confirmation is independent of health send cooldown")

        CheckNormalization(check)
        CheckPersistence(check)
        CheckRepeatExclusion(check)
        CheckPickerMapping(check)
    End Sub

    Private Sub CheckRepeatExclusion(check As Action(Of Boolean, String))
        Dim settings As New KeyPresserSettings
        For Each repeat In settings.Rules
            repeat.Enabled = True
        Next
        settings.HealthPixel = ConfiguredRule(Color.Red)
        settings.ManaPixel = ConfiguredRule(Color.Blue)
        settings.ManaPixel.Key = "F10"
        Dim effective = settings.EffectiveRepeatRules().ToList()
        check(effective.Count = settings.Rules.Count - 2 AndAlso Not effective.Any(Function(rule) rule.Key = "9" OrElse rule.Key = "F10") AndAlso
              effective.Any(Function(rule) rule.Key = "F1") AndAlso effective.Any(Function(rule) rule.Key = "F"),
              "Automatic heal and mana keys are excluded from unconditional repeating")
        check(effective.All(Function(rule) rule.Enabled) AndAlso settings.Rules.Count = KeyPresserSettings.SupportedKeys.Count AndAlso settings.Rules.All(Function(rule) rule.Enabled),
              "Pixel-key exclusion preserves the saved repeating configuration")
        settings.ManaPixel.Key = "9"
        check(settings.EffectiveRepeatRules().Count() = settings.Rules.Count - 1, "A shared health and mana key is excluded once")
        settings.HealthPixel.Enabled = False
        settings.ManaPixel.Enabled = False
        check(settings.EffectiveRepeatRules().Count() = settings.Rules.Count, "Disabling automatic detectors restores ordinary repeating rules")

        Dim healOnly As New KeyPresserSettings With {.HealthPixel = ConfiguredRule(Color.Red)}
        Dim schedule As New KeyPressSchedule(healOnly.EffectiveRepeatRules(), 0)
        Dim detector As New PixelTriggerState(healOnly.HealthPixel)
        detector.Evaluate(Color.Black, 100)
        detector.Evaluate(Color.Black, 200)
        check(schedule.NextDueKey(Long.MaxValue) Is Nothing AndAlso detector.Evaluate(Color.Black, 300),
              "Healing works with every unconditional repeating key disabled")
    End Sub

    Private Sub CheckPickerMapping(check As Action(Of Boolean, String))
        Dim pixel As New Point(-1, -1)
        check(PixelPickerForm.TryMapImagePoint(New Size(200, 200), New Size(100, 50), New Point(0, 50), pixel) AndAlso pixel = Point.Empty,
              "Picker maps the top-left source pixel inside horizontal letterboxing")
        check(PixelPickerForm.TryMapImagePoint(New Size(200, 200), New Size(100, 50), New Point(199, 149), pixel) AndAlso pixel = New Point(99, 49),
              "Picker maps the last displayed source pixel without exceeding image bounds")
        check(PixelPickerForm.TryMapImagePoint(New Size(200, 200), New Size(100, 50), New Point(100, 100), pixel) AndAlso pixel = New Point(50, 25),
              "Picker accounts for image zoom and centering")
        check(Not PixelPickerForm.TryMapImagePoint(New Size(200, 200), New Size(100, 50), New Point(100, 49), pixel) AndAlso pixel = Point.Empty,
              "Picker rejects the upper letterbox and clears its output")
        check(Not PixelPickerForm.TryMapImagePoint(New Size(200, 200), New Size(100, 50), New Point(100, 150), pixel),
              "Picker rejects the lower letterbox boundary")
        check(Not PixelPickerForm.TryMapImagePoint(New Size(200, 100), New Size(50, 100), New Point(74, 50), pixel),
              "Picker rejects a vertical letterbox")
        check(PixelPickerForm.TryMapImagePoint(New Size(200, 100), New Size(50, 100), New Point(124, 99), pixel) AndAlso pixel = New Point(49, 99),
              "Picker maps tall images at their last visible edge")
        check(Not PixelPickerForm.TryMapImagePoint(New Size(200, 100), New Size(50, 100), New Point(125, 50), pixel),
              "Picker excludes the first pixel outside a vertical image edge")
        check(PixelPickerForm.TryMapImagePoint(New Size(7, 7), New Size(3, 2), New Point(6, 4), pixel) AndAlso pixel = New Point(2, 1),
              "Picker handles fractional zoom with integer-centered bounds")
        check(PixelPickerForm.TryMapImagePoint(New Size(10, 10), New Size(1, 1), New Point(9, 9), pixel) AndAlso pixel = Point.Empty,
              "Picker maps a one-pixel image safely")
        check(Not PixelPickerForm.TryMapImagePoint(Size.Empty, New Size(10, 10), Point.Empty, pixel) AndAlso
              Not PixelPickerForm.TryMapImagePoint(New Size(10, 10), Size.Empty, Point.Empty, pixel),
              "Picker rejects empty viewport and image sizes")
        check(Not PixelPickerForm.TryMapImagePoint(New Size(10, 10), New Size(10, 10), New Point(-1, 0), pixel) AndAlso
              Not PixelPickerForm.TryMapImagePoint(New Size(10, 10), New Size(10, 10), New Point(10, 0), pixel),
              "Picker rejects clicks outside viewport boundaries")
        Using source As New Bitmap(100, 50), picker As New PixelPickerForm(source, "EXP area", markBar:=True),
              host As New UserControl With {.Size = New Size(200, 200)}
            Dim preview = ModernUiChecks.Descendants(picker).OfType(Of PictureBox)().Single()
            host.Controls.Add(preview)
            host.CreateControl()
            Const flags As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
            Dim mouse As Action(Of String, Integer, Integer) = Sub(eventName, x, y)
                GetType(Control).GetMethod(eventName, flags).Invoke(preview, {New MouseEventArgs(MouseButtons.Left, 1, x, y, 0)})
            End Sub
            mouse("OnMouseDown", 179, 101)
            mouse("OnMouseMove", 20, 90)
            mouse("OnMouseUp", 20, 90)
            Dim area = DirectCast(GetType(PixelPickerForm).GetField("BarArea", flags).GetValue(picker), Rectangle)
            check(area = New Rectangle(10, 20, 80, 6) AndAlso picker.DialogResult = DialogResult.None,
                  $"A reverse drag captures the inclusive bar area and waits for a fill sample ({area}, preview {preview.ClientSize})")
            mouse("OnMouseDown", 25, 94)
            check(picker.DialogResult = DialogResult.OK AndAlso
                  DirectCast(GetType(PixelPickerForm).GetField("FillPoint", flags).GetValue(picker), Point) = New Point(12, 22),
                  "Clicking a filled pixel inside the selected area chooses its source row and color")
        End Using
    End Sub

    Private Function ConfiguredRule(reference As Color) As PixelTriggerRule
        Return New PixelTriggerRule With {
            .Enabled = True, .HasPoint = True, .RelativeX = 0.5, .RelativeY = 0.5,
            .Red = reference.R, .Green = reference.G, .Blue = reference.B,
            .Tolerance = 45, .Key = "9", .CooldownSeconds = 2D
        }
    End Function

    Private Sub CheckNormalization(check As Action(Of Boolean, String))
        Dim defaultHealth = PixelTriggerRule.HealthDefault()
        Dim defaultMana = PixelTriggerRule.ManaDefault()
        check(Not defaultHealth.Enabled AndAlso Not defaultHealth.HasPoint AndAlso defaultHealth.Key = "9" AndAlso defaultHealth.ReferenceColor() = Color.FromArgb(255, 0, 0),
              "Health defaults are disabled, uncalibrated, red, and mapped to key 9")
        check(Not defaultMana.Enabled AndAlso Not defaultMana.HasPoint AndAlso defaultMana.Key = "0" AndAlso defaultMana.ReferenceColor() = Color.FromArgb(0, 0, 255),
              "Mana defaults are disabled, uncalibrated, blue, and mapped to key 0")
        For Each invalid In {Double.NaN, Double.PositiveInfinity, -0.01, 1.01}
            Dim rule = ConfiguredRule(Color.Red)
            rule.RelativeX = invalid
            rule.Normalize(defaultHealth)
            check(Not rule.HasPoint AndAlso rule.RelativeX = 0 AndAlso rule.RelativeY = 0,
                  $"Invalid normalized coordinate {invalid} removes calibration")
        Next
        Dim endpoints = ConfiguredRule(Color.Red)
        endpoints.RelativeX = 0
        endpoints.RelativeY = 1
        endpoints.CooldownSeconds = 0.1D
        endpoints.Normalize(defaultHealth)
        check(endpoints.HasPoint AndAlso endpoints.RelativeX = 0 AndAlso endpoints.RelativeY = 1 AndAlso endpoints.CooldownSeconds = 0.1D,
              "Normalized endpoints and minimum cooldown remain valid")
        Dim malformed = ConfiguredRule(Color.Red)
        malformed.Red = 256
        malformed.Key = "A"
        malformed.Tolerance = -1
        malformed.CooldownSeconds = 0D
        malformed.Normalize(defaultHealth)
        check(Not malformed.HasPoint AndAlso malformed.ReferenceColor() = defaultHealth.ReferenceColor(), "Invalid saved RGB clears calibration and restores reference color")
        check(Not malformed.Enabled AndAlso malformed.Key = "9", "Unsupported pixel action key disables its trigger")
        check(malformed.Tolerance = 45 AndAlso malformed.CooldownSeconds = 2D, "Invalid pixel tolerance and cooldown restore defaults")
        Dim maximum = ConfiguredRule(Color.Blue)
        maximum.Tolerance = 255
        maximum.CooldownSeconds = 86400D
        maximum.Normalize(defaultMana)
        check(maximum.Tolerance = 255 AndAlso maximum.CooldownSeconds = 86400D, "Maximum tolerance and cooldown remain valid")

        Dim nullSettings As New KeyPresserSettings With {.HealthPixel = Nothing, .ManaPixel = Nothing}
        nullSettings.Normalize()
        check(nullSettings.HealthPixel IsNot Nothing AndAlso nullSettings.ManaPixel IsNot Nothing AndAlso
              Not nullSettings.HealthPixel.Enabled AndAlso Not nullSettings.ManaPixel.Enabled,
              "Null saved detector rules return to disabled defaults")
    End Sub

    Private Sub CheckPersistence(check As Action(Of Boolean, String))
        Dim directoryPath = Path.Combine(Path.GetTempPath(), "PixelTrigger.Tests-" & Guid.NewGuid().ToString("N"))
        Dim filePath = Path.Combine(directoryPath, "settings.json")
        Try
            Dim settings As New KeyPresserSettings With {.HealthPixel = ConfiguredRule(Color.FromArgb(210, 30, 40))}
            settings.HealthPixel.RelativeX = 0.73
            settings.HealthPixel.RelativeY = 0.12
            settings.HealthPixel.Key = "E"
            settings.HealthPixel.Tolerance = 36
            settings.HealthPixel.CooldownSeconds = 2.5D
            settings.Save(filePath)
            Dim loaded = KeyPresserSettings.Load(filePath)
            check(loaded.HealthPixel.Enabled AndAlso loaded.HealthPixel.HasPoint AndAlso loaded.HealthPixel.RelativeX = 0.73 AndAlso loaded.HealthPixel.RelativeY = 0.12,
                  "Pixel detector settings round-trip enabled state and normalized coordinates")
            check(loaded.HealthPixel.ReferenceColor() = settings.HealthPixel.ReferenceColor() AndAlso loaded.HealthPixel.Key = "E" AndAlso
                  loaded.HealthPixel.Tolerance = 36 AndAlso loaded.HealthPixel.CooldownSeconds = 2.5D,
                  "Pixel detector settings round-trip sampled RGB, action key, tolerance and cooldown")
            File.WriteAllText(filePath, "{""Rules"":[]}")
            loaded = KeyPresserSettings.Load(filePath)
            check(Not loaded.HealthPixel.Enabled AndAlso Not loaded.ManaPixel.Enabled AndAlso
                  Not loaded.HealthPixel.HasPoint AndAlso Not loaded.ManaPixel.HasPoint,
                  "Older settings load new pixel detectors disabled and uncalibrated")
        Finally
            If File.Exists(filePath) Then File.Delete(filePath)
            If File.Exists(filePath & ".tmp") Then File.Delete(filePath & ".tmp")
            If Directory.Exists(directoryPath) Then Directory.Delete(directoryPath)
        End Try
    End Sub
End Module
