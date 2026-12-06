Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms
Imports TantraBot

Friend Module ModernUiChecks
    Public Sub Run(check As Action(Of Boolean, String))
        Dim color As Color = Color.Red
        check(UiTheme.TryParseHex("#38bdf8", color) AndAlso UiTheme.ToHex(color) = "#38BDF8", "Accent hex values normalize to six uppercase RGB digits")
        check(UiTheme.TryParseHex("  112233  ", color) AndAlso color = Color.FromArgb(17, 34, 51), "Accent parsing accepts optional hash and surrounding spaces")
        For Each invalid In {"", "#123", "#12345678", "#GG1122", "-12345", "12 345", "0x1234"}
            color = Color.Red
            check(Not UiTheme.TryParseHex(invalid, color) AndAlso color = Color.Empty, $"Invalid accent code is rejected: {invalid}")
        Next
        check(UiTheme.ContrastRatio(UiTheme.Text, UiTheme.Surface) >= 4.5 AndAlso UiTheme.ContrastRatio(UiTheme.Muted, UiTheme.Surface) >= 4.5,
              "Main text and secondary text have readable contrast on dark cards")
        For Each accent In {Color.Yellow, Color.FromArgb(8, 51, 68), Color.FromArgb(56, 189, 248)}
            UiTheme.SetAccent(accent)
            Using button As New Button With {.Tag = "primary"}
                UiTheme.Apply(button)
                check(UiTheme.ContrastRatio(button.ForeColor, button.BackColor) >= 4.5, "Accent buttons preserve text contrast for bright and dark custom colors")
            End Using
            Using form As New SimpleKeyPresserForm
                Dim badge = Descendants(form).OfType(Of Label)().Single(Function(item) item.Text = "READY")
                check(UiTheme.ContrastRatio(badge.ForeColor, badge.BackColor) >= 4.5, "The session badge stays readable with a custom accent color")
            End Using
        Next
        UiTheme.TryParseHex(UiTheme.DefaultAccentHex, color)
        UiTheme.SetAccent(color)
        Using swatch As New Panel With {.Tag = "color-swatch", .BackColor = Color.FromArgb(212, 18, 31)}
            UiTheme.Apply(swatch)
            check(swatch.BackColor = Color.FromArgb(212, 18, 31), "Applying the theme preserves a calibrated pixel color")
        End Using
        check(FloatingToggleForm.FormatElapsed(TimeSpan.FromSeconds(75)) = "01:15" AndAlso
              FloatingToggleForm.FormatElapsed(TimeSpan.FromHours(25) + TimeSpan.FromSeconds(1)) = "25:00:01", "Widget runtime remains accurate beyond one hour and one day")
        Using widget As New FloatingToggleForm
            Dim toggles = 0
            AddHandler widget.ToggleRequested, Sub() toggles += 1
            widget.UpdateState(True, True)
            widget.SetLabels("Ready to start", "Pause my bot")
            widget.SetInfo(New WidgetInfo With {.TargetName = "Demo game · 1234", .Activity = "PAUSED", .SentCount = 128, .ActiveKeyCount = 5, .Health = "9 · MATCH", .Mana = "0 · LOW"})
            check(widget.IsRunning AndAlso widget.Text = "Pause my bot" AndAlso toggles = 0, "Widget information updates preserve running state, custom labels and toggle actions")
            widget.AccessibilityObject.DoDefaultAction()
            check(toggles = 1, "The richer widget retains its accessible toggle action")
        End Using
        Dim directoryPath = Path.Combine(Path.GetTempPath(), "NeoBot.Theme.Tests-" & Guid.NewGuid().ToString("N"))
        Dim settingsPath = Path.Combine(directoryPath, "settings.json")
        Try
            Dim settings As New KeyPresserSettings With {.AccentColorHex = "aabbcc"}
            settings.Save(settingsPath)
            check(KeyPresserSettings.Load(settingsPath).AccentColorHex = "#AABBCC", "Custom accent color persists without changing its RGB value")
            File.WriteAllText(settingsPath, "{""AccentColorHex"":""invalid""}")
            check(KeyPresserSettings.Load(settingsPath).AccentColorHex = UiTheme.DefaultAccentHex, "Invalid saved theme colors fall back to a readable default")
        Finally
            If File.Exists(settingsPath) Then File.Delete(settingsPath)
            If Directory.Exists(directoryPath) Then Directory.Delete(directoryPath)
        End Try
    End Sub

    Public Sub Render(check As Action(Of Boolean, String))
        Dim foreground = NativeMethods.GetForegroundWindow()
        Dim outputDirectory = Path.Combine(AppContext.BaseDirectory, "layout")
        Directory.CreateDirectory(outputDirectory)
        For Each dimensions In {New Size(148, 62), New Size(212, 80), New Size(300, 160), New Size(600, 240)}
            Using widget As New FloatingToggleForm
                widget.RestoreOverlaySize(dimensions)
                widget.SetGameBounds(New Rectangle(0, 0, 1024, 768), Point.Empty)
                widget.UpdateState(True, True)
                widget.SetInfo(New WidgetInfo With {
                    .TargetName = "Imperio Online · 18452", .Activity = "RUNNING", .DeliveryMode = "BACKGROUND",
                    .SentCount = 128, .ActiveKeyCount = 5, .Elapsed = TimeSpan.FromSeconds(223), .Health = "9 · MATCH", .Mana = "0 · LOW"
                })
                Using bitmap As New Bitmap(widget.Width, widget.Height)
                    widget.DrawToBitmap(bitmap, New Rectangle(Point.Empty, bitmap.Size))
                    Dim path = IO.Path.Combine(outputDirectory, $"modern-widget-{dimensions.Width}x{dimensions.Height}.png")
                    bitmap.Save(path, ImageFormat.Png)
                    Console.WriteLine("LAYOUT: " & path)
                End Using
            End Using
        Next
        Using form As New SimpleKeyPresserForm
            Dim layout = form.Controls(0)
            form.Controls.Remove(layout)
            For Each watch In Descendants(layout).OfType(Of PixelWatchControl)()
                Dim health = watch.Text.StartsWith("Health", StringComparison.Ordinal)
                watch.SetTargetSize(New Size(1024, 768))
                watch.SetSampledPixel(New Point(320, If(health, 40, 60)), If(health, Color.FromArgb(217, 31, 56), Color.FromArgb(35, 109, 226)))
                watch.SetRuntimeStatus(If(health, "Color matches - #D91F38", "Color changed - key 0, cooldown 2.0s."))
            Next
            Using host As New UserControl With {.Size = New Size(960, 840), .BackColor = UiTheme.Canvas}
                host.Controls.Add(layout)
                layout.Dock = DockStyle.Fill
                host.CreateControl()
                LayoutTree(host)
                Dim tabs = Descendants(host).OfType(Of ModernTabControl)().Single()
                For index = 0 To tabs.TabPages.Count - 1
                    tabs.SelectedIndex = index
                    LayoutTree(host)
                    Using bitmap As New Bitmap(host.Width, host.Height)
                        host.DrawToBitmap(bitmap, New Rectangle(Point.Empty, bitmap.Size))
                        Dim path = IO.Path.Combine(outputDirectory, $"modern-main-{index}.png")
                        bitmap.Save(path, ImageFormat.Png)
                        Console.WriteLine("LAYOUT: " & path)
                    End Using
                Next
                check(tabs.TabPages.Cast(Of TabPage)().Any(Function(page) page.Text = "Appearance"), "Modern main window exposes the accent color and color-code guide")
            End Using
        End Using
        check(NativeMethods.GetForegroundWindow() = foreground, "Modern UI rendering preserves the foreground window")
    End Sub

    Private Function Descendants(parent As Control) As IEnumerable(Of Control)
        Return parent.Controls.Cast(Of Control)().SelectMany(Function(child) {child}.Concat(Descendants(child)))
    End Function

    Private Sub LayoutTree(parent As Control)
        parent.PerformLayout()
        For Each child As Control In parent.Controls
            LayoutTree(child)
        Next
        parent.PerformLayout()
    End Sub
End Module
