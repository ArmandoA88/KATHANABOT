Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Windows.Forms
Imports TantraBot

Friend Module LiveEditingChecks
    Public Sub Run(check As Action(Of Boolean, String))
        CheckSchedules(check)
        CheckCooldowns(check)
        CheckLabels(check)
        CheckLabelSettings(check)
        CheckLiveControls(check)
        CheckIntervalWheel(check)
    End Sub

    Private Sub CheckLabelSettings(check As Action(Of Boolean, String))
        Dim defaults As New KeyPresserSettings
        check(defaults.FloatingButtonOffText = FloatingToggleForm.DefaultOffLabel AndAlso defaults.FloatingButtonOnText = FloatingToggleForm.DefaultOnLabel,
              "New settings use explicit default OFF and ON labels")
        Dim directoryPath = Path.Combine(Path.GetTempPath(), "LiveEditing.Tests-" & Guid.NewGuid().ToString("N"))
        Dim filePath = Path.Combine(directoryPath, "settings.json")
        Try
            defaults.FloatingButtonOffText = "  Waiting for me  "
            defaults.FloatingButtonOnText = "  Working for me  "
            defaults.Rules(0).Enabled = True
            defaults.Rules(0).IntervalSeconds = 1.5D
            defaults.HealthPixel.CooldownSeconds = 0.5D
            defaults.Save(filePath)
            Dim loaded = KeyPresserSettings.Load(filePath)
            check(loaded.FloatingButtonOffText = "Waiting for me" AndAlso loaded.FloatingButtonOnText = "Working for me", "Custom overlay labels persist in normalized form")
            check(loaded.Rules(0).Enabled AndAlso loaded.Rules(0).IntervalSeconds = 1.5D AndAlso loaded.HealthPixel.CooldownSeconds = 0.5D,
                  "Saving custom labels preserves live repeat and heal timing values")
            File.WriteAllText(filePath, "{""Rules"":[]}")
            loaded = KeyPresserSettings.Load(filePath)
            check(loaded.FloatingButtonOffText = FloatingToggleForm.DefaultOffLabel AndAlso loaded.FloatingButtonOnText = FloatingToggleForm.DefaultOnLabel,
                  "Older settings without label fields retain clear default ON and OFF text")
            File.WriteAllText(filePath, "{""FloatingButtonOffText"":null,""FloatingButtonOnText"":""   ""}")
            loaded = KeyPresserSettings.Load(filePath)
            check(loaded.FloatingButtonOffText = FloatingToggleForm.DefaultOffLabel AndAlso loaded.FloatingButtonOnText = FloatingToggleForm.DefaultOnLabel,
                  "Null or blank saved overlay labels normalize to their defaults")
            defaults.FloatingButtonOffText = New String("x"c, 100)
            defaults.Save(filePath)
            check(KeyPresserSettings.Load(filePath).FloatingButtonOffText.Length = 80, "Overlong overlay label is safely bounded when settings save")
        Finally
            If File.Exists(filePath) Then File.Delete(filePath)
            If File.Exists(filePath & ".tmp") Then File.Delete(filePath & ".tmp")
            If Directory.Exists(directoryPath) Then Directory.Delete(directoryPath)
        End Try
    End Sub

    Public Sub Render(check As Action(Of Boolean, String))
        Dim originalForeground = NativeMethods.GetForegroundWindow()
        Dim outputDirectory = Path.Combine(AppContext.BaseDirectory, "layout")
        Directory.CreateDirectory(outputDirectory)
        For Each dimensions In {New Size(148, 62), New Size(212, 80), New Size(600, 240)}
            Using floating As New FloatingToggleForm()
                floating.RestoreOverlaySize(dimensions)
                floating.SetGameBounds(New Rectangle(0, 0, 1024, 768), Point.Empty)
                floating.SetLabels("Idle - click here to resume the scheduled actions", "Active - click here to pause the scheduled actions")
                For Each running In {False, True}
                    floating.UpdateState(running, True)
                    Using rendered As New Bitmap(floating.Width, floating.Height)
                        floating.DrawToBitmap(rendered, New Rectangle(Point.Empty, rendered.Size))
                        Dim outputPath = Path.Combine(outputDirectory, $"floating-custom-{dimensions.Width}x{dimensions.Height}-{If(running, "on", "off")}.png")
                        rendered.Save(outputPath, ImageFormat.Png)
                        Console.WriteLine("LAYOUT: " & outputPath)
                    End Using
                    check(floating.Text = If(running, floating.OnLabel, floating.OffLabel),
                          $"Custom {If(running, "ON", "OFF")} label survives painting at {dimensions}")
                Next
            End Using
        Next
        check(NativeMethods.GetForegroundWindow() = originalForeground, "Custom label bitmap rendering preserves foreground focus")
    End Sub

    Private Function Rule(key As String, seconds As Decimal, Optional enabled As Boolean = True) As KeyPresserRule
        Return New KeyPresserRule With {.Key = key, .IntervalSeconds = seconds, .Enabled = enabled}
    End Function

    Private Sub CheckSchedules(check As Action(Of Boolean, String))
        Dim unchanged As New KeyPressSchedule({Rule("1", 1D), Rule("E", 2D)}, 0)
        unchanged.UpdateRules({Rule("1", 1D), Rule("E", 2D)}, 500)
        check(unchanged.NextDueKey(999) Is Nothing AndAlso unchanged.NextDueKey(1000) = "1", "Live apply preserves an unchanged key's original deadline")
        unchanged.RecordPress("1", 1000)
        unchanged.RecordPress("1", 2000)
        check(unchanged.NextDueKey(2000) = "E", "Live apply preserves independent deadlines for other unchanged keys")

        Dim changed As New KeyPressSchedule({Rule("1", 1D), Rule("E", 2D)}, 0)
        changed.UpdateRules({Rule("1", 5D), Rule("E", 2D)}, 500)
        check(changed.NextDueKey(1999) Is Nothing AndAlso changed.NextDueKey(2000) = "E", "Editing one interval does not reset another key's deadline")
        changed.RecordPress("E", 2000)
        changed.RecordPress("E", 4000)
        check(changed.NextDueKey(5499) Is Nothing AndAlso changed.NextDueKey(5500) = "1", "Changed interval waits its full new duration from the edit")

        Dim shortened As New KeyPressSchedule({Rule("1", 10D)}, 0)
        shortened.UpdateRules({Rule("1", 1D)}, 20000)
        check(shortened.NextDueKey(20000) Is Nothing AndAlso shortened.NextDueKey(20999) Is Nothing AndAlso shortened.NextDueKey(21000) = "1",
              "Shortening an overdue interval never creates an immediate catch-up burst")
        shortened.RecordPress("1", 21000)
        check(shortened.NextDueKey(21999) Is Nothing AndAlso shortened.NextDueKey(22000) = "1", "Updated repeat cadence continues after the first new press")

        Dim enabled As New KeyPressSchedule({Rule("F", 1D, False)}, 0)
        enabled.UpdateRules({Rule("F", 1D)}, 500)
        check(enabled.NextDueKey(1499) Is Nothing AndAlso enabled.NextDueKey(1500) = "F", "Newly enabled live key waits one full interval")
        enabled.UpdateRules({Rule("F", 1D, False)}, 600)
        check(enabled.NextDueKey(Long.MaxValue) Is Nothing, "Disabling a live key removes every pending occurrence")
        enabled.UpdateRules({Rule("F", 1D)}, 800)
        check(enabled.NextDueKey(1799) Is Nothing AndAlso enabled.NextDueKey(1800) = "F", "Re-enabling a key schedules from the latest enable time")

        Dim atomic As New KeyPressSchedule({Rule("1", 1D), Rule("E", 2D)}, 0)
        check(Throws(Of ArgumentException)(Sub() atomic.UpdateRules({Rule("1", 5D), Rule("E", 0D)}, 500)), "Invalid live interval is rejected")
        check(atomic.NextDueKey(999) Is Nothing AndAlso atomic.NextDueKey(1000) = "1", "Rejected live update preserves all original deadlines atomically")
        check(Throws(Of ArgumentException)(Sub() atomic.UpdateRules({Rule("1", 2D), Rule("1", 3D)}, 500)), "Duplicate enabled live keys are rejected")
        check(Throws(Of ArgumentException)(Sub() atomic.UpdateRules({Rule("A", 1D)}, 500)), "Unsupported enabled live keys are rejected")
        check(Throws(Of ArgumentException)(Sub() atomic.UpdateRules({Rule("1", 2D), Nothing}, 500)), "Null live rule elements are rejected")
        check(Throws(Of ArgumentNullException)(Sub() atomic.UpdateRules(Nothing, 500)), "Missing live rules collection is rejected")
        check(atomic.NextDueKey(1000) = "1", "All failed updates leave the active schedule available")
        Dim mutable = Rule("R", 1D)
        atomic.UpdateRules({mutable}, 1000)
        mutable.IntervalSeconds = 10D
        check(atomic.NextDueKey(1999) Is Nothing AndAlso atomic.NextDueKey(2000) = "R", "Active schedule snapshots the submitted rule instead of following later object mutation")
    End Sub

    Private Sub CheckCooldowns(check As Action(Of Boolean, String))
        Dim rule As New PixelTriggerRule With {.Enabled = True, .HasPoint = True, .Red = 255, .Key = "9", .CooldownSeconds = 2D}
        Dim state As New PixelTriggerState(rule)
        state.Evaluate(Color.Black, 100)
        state.Evaluate(Color.Black, 200)
        check(state.Evaluate(Color.Black, 300), "Live cooldown fixture reaches a confirmed low pixel")
        state.RecordSent(300)
        state.UpdateCooldown(1D)
        check(state.CooldownSeconds = 1D AndAlso state.ChangedSamples = 3, "Live cooldown edit preserves low-state confirmation")
        check(Not state.Evaluate(Color.Black, 1299) AndAlso state.Evaluate(Color.Black, 1300), "Shortened cooldown uses elapsed time since the last successful send")
        state.UpdateCooldown(5D)
        check(Not state.Evaluate(Color.Black, 5299) AndAlso state.Evaluate(Color.Black, 5300), "Lengthened cooldown retains the original last-send timestamp")
        check(Throws(Of ArgumentOutOfRangeException)(Sub() state.UpdateCooldown(0D)) AndAlso
              Throws(Of ArgumentOutOfRangeException)(Sub() state.UpdateCooldown(86401D)), "Invalid live cooldown bounds are rejected")
        check(state.CooldownSeconds = 5D AndAlso state.ChangedSamples = 3 AndAlso state.Evaluate(Color.Black, 5300),
              "Rejected cooldown edits preserve effective timing, confirmation and last-send state")

        Dim confirming As New PixelTriggerState(rule)
        confirming.Evaluate(Color.Black, 100)
        confirming.Evaluate(Color.Black, 200)
        confirming.UpdateCooldown(0.1D)
        check(confirming.ChangedSamples = 2 AndAlso confirming.Evaluate(Color.Black, 300), "Editing cooldown during confirmation does not restart the three-sample count")
        confirming.RecordSent(300)
        check(Not confirming.Evaluate(Color.Black, 399) AndAlso confirming.Evaluate(Color.Black, 400), "Minimum live cooldown still respects an exact successful-send boundary")
        confirming.UpdateCooldown(86400D)
        check(confirming.CooldownSeconds = 86400D, "Maximum live cooldown is accepted")
    End Sub

    Private Sub CheckLabels(check As Action(Of Boolean, String))
        Using floating As New FloatingToggleForm()
            Dim requests = 0
            AddHandler floating.ToggleRequested, Sub() requests += 1
            floating.SetLabels("  Waiting  ", "  Working  ")
            check(floating.OffLabel = "Waiting" AndAlso floating.OnLabel = "Working" AndAlso floating.Text = "Waiting", "Custom overlay labels trim whitespace and immediately update the stopped state")
            check(floating.AccessibleName.Contains("BOT OFF") AndAlso floating.AccessibleName.Contains("Waiting"), "Stopped custom overlay label retains an explicit accessible OFF state")
            floating.UpdateState(True, True)
            check(floating.Text = "Working" AndAlso floating.AccessibleName.Contains("BOT ON") AndAlso floating.AccessibleName.Contains("Working"), "Custom ON label follows the running state and accessibility text")
            floating.SetLabels("Resting", "Processing")
            check(floating.IsRunning AndAlso floating.Text = "Processing" AndAlso requests = 0, "Editing labels while running changes text without toggling the bot")
            floating.UpdateState(True, False)
            check(floating.Text.Contains("Processing") AndAlso floating.Text.Contains("busy") AndAlso floating.AccessibilityObject.DefaultAction = String.Empty,
                  "Busy custom overlay preserves its label and disables its accessible action")
            floating.SetLabels(" ", Nothing)
            check(floating.OffLabel = FloatingToggleForm.DefaultOffLabel AndAlso floating.OnLabel = FloatingToggleForm.DefaultOnLabel,
                  "Empty custom labels return to safe Start and Stop defaults")
            check(FloatingToggleForm.NormalizeLabel("  A" & vbCrLf & "B" & vbTab & "C  ", "Fallback") = "A  B C",
                  "Custom labels replace line breaks and tabs with spaces")
            check(FloatingToggleForm.NormalizeLabel(Nothing, "Fallback") = "Fallback", "Missing custom label uses its supplied fallback")
            check(FloatingToggleForm.NormalizeLabel(New String("x"c, 100), "Fallback").Length = 80, "Custom labels have a bounded stored length")
            Dim unicode = FloatingToggleForm.NormalizeLabel(New String("x"c, 79) & Char.ConvertFromUtf32(&H1F600), "Fallback")
            check(unicode.Length = 79 AndAlso Not Char.IsHighSurrogate(unicode.Last()), "Custom label truncation never leaves half of a surrogate pair")
            Dim alreadyLimited = FloatingToggleForm.NormalizeLabel(New String("x"c, 79) & ChrW(&HD83D), "Fallback")
            check(alreadyLimited.Length = 79 AndAlso Not Char.IsHighSurrogate(alreadyLimited.Last()),
                  "A label already limited by the text box cannot retain a trailing half-surrogate")
        End Using
    End Sub

    Private Sub CheckLiveControls(check As Action(Of Boolean, String))
        Using watch As New PixelWatchControl("Live timing", "9", Color.Red)
            Dim changed = 0
            AddHandler watch.TimingChanged, Sub() changed += 1
            watch.LoadRule(New PixelTriggerRule With {.Key = "9", .CooldownSeconds = 2.5D})
            check(changed = 0, "Loading a pixel rule does not emit a live timing edit")
            Dim controls = Descendants(watch).ToArray()
            Dim cooldown = controls.OfType(Of NumericUpDown)().Single(Function(control) control.AccessibleName = "Cooldown seconds for Live timing")
            watch.SetEditingEnabled(False, True)
            check(cooldown.Enabled AndAlso controls.Where(Function(control) TypeOf control Is NumericUpDown OrElse TypeOf control Is ComboBox OrElse TypeOf control Is Button OrElse TypeOf control Is CheckBox).
                  Where(Function(control) control IsNot cooldown).All(Function(control) Not control.Enabled),
                  "Running pixel controls permit only cooldown timing edits")
            cooldown.Value = 1.5D
            check(changed = 1 AndAlso watch.ReadRule().CooldownSeconds = 1.5D, "Changing the live cooldown emits one timing event with the new value")
            watch.LoadRule(New PixelTriggerRule With {.Key = "9", .CooldownSeconds = 3.5D})
            check(changed = 1, "Programmatic rule reload suppresses timing events after live editing")
            watch.SetEditingEnabled(False)
            check(Not cooldown.Enabled, "Default locked pixel controls also lock the cooldown")
            watch.SetEditingEnabled(True)
            check(cooldown.Enabled AndAlso controls.OfType(Of ComboBox)().Single().Enabled, "Stopped pixel controls restore cooldown and key editing")
        End Using
    End Sub

    Private Sub CheckIntervalWheel(check As Action(Of Boolean, String))
        Using form As New SimpleKeyPresserForm()
            Dim controls = Descendants(form).ToList()
            Dim editors = controls.OfType(Of NumericUpDown)().Where(Function(c) If(c.AccessibleName, "").StartsWith("Interval for ")).ToList()
            Dim wheelEdits = 0
            Dim intentionalEdits = True
            For Each editor In editors
                Dim key = KeyPresserSettings.SupportedKeys.Single(Function(k) editor.AccessibleName = $"Interval for {k} in seconds")
                controls.OfType(Of CheckBox)().Single(Function(c) c.AccessibleName = $"Enable {key}").Checked = True
                editor.Text = 36.5D.ToString()
                editor.UpButton()
                intentionalEdits = intentionalEdits AndAlso editor.Value = 37D
                editor.DownButton()
                intentionalEdits = intentionalEdits AndAlso editor.Value = 36.5D
                AddHandler editor.ValueChanged, Sub() wheelEdits += 1
                For Each target In editor.Controls.Cast(Of Control)().Prepend(editor)
                    For Each delta In {120, -120, 240, -240}
                        NativeMethods.SendMessage(target.Handle, &H20A, New IntPtr(delta << 16), IntPtr.Zero)
                    Next
                Next
            Next
            check(editors.Count = KeyPresserSettings.SupportedKeys.Count AndAlso wheelEdits = 0, "Mouse wheel messages over all repeat editors, text fields and spinner buttons never change intervals")
            check(intentionalEdits, "Typing and up/down adjustments still set every repeat interval")
        End Using
    End Sub

    Private Function Throws(Of T As Exception)(action As Action) As Boolean
        Try
            action()
            Return False
        Catch ex As T
            Return True
        End Try
    End Function

    Private Function Descendants(parent As Control) As IEnumerable(Of Control)
        Dim result As New List(Of Control)
        For Each child As Control In parent.Controls
            result.Add(child)
            result.AddRange(Descendants(child))
        Next
        Return result
    End Function
End Module
