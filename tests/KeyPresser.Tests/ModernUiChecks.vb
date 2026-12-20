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
            widget.SetInfo(New WidgetInfo With {.Activity = "ROUTE"})
            check(widget.IsRunning AndAlso widget.Text = "Returning · Stop" AndAlso widget.AccessibilityObject.DefaultAction = "Stop bot",
                  "A returning widget shows the route and retains its Stop action")
            widget.SetInfo(New WidgetInfo With {.Activity = "PAUSED"})
            check(widget.Text = "Combat paused · Stop" AndAlso widget.CanToggle, "A held combat session is identified as paused on the floating toggle")
            widget.SetInfo(New WidgetInfo With {.Activity = "RUNNING"})
            check(widget.Text = FloatingToggleForm.DefaultOnLabel, "The normal running label returns after farm arrival")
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
        Dim activated = False
        Dim outputDirectory = Path.Combine(AppContext.BaseDirectory, "layout")
        Directory.CreateDirectory(outputDirectory)
        For Each dimensions In {New Size(148, 62), New Size(212, 80), New Size(300, 160), New Size(600, 240)}
            Using widget As New FloatingToggleForm
                widget.RestoreOverlaySize(dimensions)
                widget.SetGameBounds(New Rectangle(0, 0, 1024, 768), Point.Empty)
                widget.UpdateState(True, True)
                check(widget.AccessibleName.StartsWith("MANCO-BOT", StringComparison.Ordinal),
                      $"The {dimensions.Width}-pixel game overlay uses the MANCO-BOT name")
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
            check(form.Text.StartsWith("MANCO-BOT ", StringComparison.Ordinal) AndAlso
                  Descendants(form).OfType(Of Label)().Any(Function(label) label.Text = "MANCO-BOT"),
                  "The main window and dashboard header display MANCO-BOT")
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
                check(tabs.SelectedTab.Text = "Dashboard", "General opens on the all-bot dashboard")
                For index = 0 To tabs.TabPages.Count - 1
                    tabs.SelectedIndex = index
                    ' Other desktop applications can exchange focus during the bitmap renders.
                    activated = activated OrElse RendererTookFocus(foreground)
                    LayoutTree(host)
                    Using bitmap As New Bitmap(host.Width, host.Height)
                        host.DrawToBitmap(bitmap, New Rectangle(Point.Empty, bitmap.Size))
                        Dim path = IO.Path.Combine(outputDirectory, $"modern-main-{index}.png")
                        bitmap.Save(path, ImageFormat.Png)
                        Console.WriteLine("LAYOUT: " & path)
                    End Using
                Next
                check(Not tabs.TabPages.Cast(Of TabPage)().Any(Function(page) page.Text = "Appearance" OrElse page.Text = "Rename process"), "Retired configuration tabs are absent")
                tabs.SelectedTab = tabs.TabPages.Cast(Of TabPage)().Single(Function(page) page.Text = "Repeat keys")
                ' Include the outer General tab, as in the running application.
                Using workspace As New ModernTabControl With {.Dock = DockStyle.Fill}
                    Dim general As New TabPage("General")
                    general.Controls.Add(layout)
                    workspace.TabPages.Add(general)
                    host.Controls.Add(workspace)
                    For Each size In {New Size(960, 745), New Size(744, 601), New Size(744, 810), New Size(960, 840), New Size(1904, 930)}
                        host.Size = size
                        host.Font = form.Font
                        LayoutTree(host)
                        Dim page = tabs.SelectedTab
                        Dim target = Descendants(layout).Single(Function(c) c.AccessibleName = "Target window")
                        Dim options = Descendants(layout).OfType(Of CheckBox)().Where(Function(c) c.Text.StartsWith("Send keys") OrElse
                            c.Text.StartsWith("Show on/off") OrElse c.Text.StartsWith("Name game windows")).ToArray()
                        Dim topControlsHeight = tabs.Top - layout.ClientRectangle.Top
                        check(topControlsHeight <= 95 AndAlso target.Visible AndAlso target.Width >= 150 AndAlso
                              options.Length = 3 AndAlso options.All(Function(c) c.Visible AndAlso c.Top = options(0).Top AndAlso c.Parent.ClientRectangle.Contains(c.Bounds)),
                              $"Header, target and three options fit in {topControlsHeight}px above the tabs at {size.Width}x{size.Height}")
                        Dim grid = Descendants(page).OfType(Of TableLayoutPanel)().Single()
                        Dim viewport = page.RectangleToScreen(page.ClientRectangle)
                        Dim fits = grid.Controls.Cast(Of Control)().All(
                            Function(c) c.Visible AndAlso viewport.Contains(c.RectangleToScreen(c.ClientRectangle)) AndAlso
                                c.Height >= grid.Font.Height)
                        Dim editors = grid.Controls.OfType(Of NumericUpDown)().ToArray()
                        Dim overlap = editors.Any(Function(a) editors.Any(Function(b) a IsNot b AndAlso a.Bounds.IntersectsWith(b.Bounds)))
                        check(fits AndAlso editors.Length = KeyPresserSettings.SupportedKeys.Count AndAlso Not overlap AndAlso
                              Not Descendants(page).OfType(Of ScrollableControl)().Any(Function(c) c.VerticalScroll.Visible OrElse c.HorizontalScroll.Visible),
                              $"All {KeyPresserSettings.SupportedKeys.Count} repeat keys and timers fit without scrolling at {size.Width}x{size.Height} (page {page.ClientSize})")
                    Next
                    tabs.SelectedTab = tabs.TabPages.Cast(Of TabPage)().Single(Function(page) page.Text = "Auto heal / mana")
                    Dim recovery = tabs.SelectedTab
                    Dim health = Descendants(recovery).OfType(Of PixelWatchControl)().Single(Function(card) card.Text.StartsWith("Health"))
                    Dim mana = Descendants(recovery).OfType(Of PixelWatchControl)().Single(Function(card) card.Text.StartsWith("Mana"))
                    Dim match = Descendants(recovery).OfType(Of Button)().Single(Function(button) button.AccessibleName = "Match heal and mana to tabs")
                    Dim refills = match.Parent.Controls.OfType(Of Button)().Where(Function(b) b.Text.Contains("refill")).ToArray()
                    Dim pick = Descendants(health).OfType(Of Button)().Single(Function(button) button.AccessibleName = "Mark bar area for " & health.Text)
                    For Each card In Descendants(recovery).OfType(Of PixelWatchControl)()
                        Dim pixelButton = Descendants(card).OfType(Of Button)().Single(Function(b) b.Text = "Sample color")
                        check(pixelButton.Visible = card.Text.StartsWith("Reconnect"), $"Only reconnect shows a separate color sampler ({card.Text})")
                    Next
                    For Each size In {New Size(960, 745), New Size(744, 745), New Size(1904, 930)}
                        host.Size = size
                        LayoutTree(host)
                        Dim viewport = recovery.RectangleToScreen(recovery.ClientRectangle)
                        Dim matchBounds = match.RectangleToScreen(match.ClientRectangle)
                        check(refills.Length = 2 AndAlso match.Parent.Controls.Cast(Of Control)().All(
                            Function(c) c.Visible AndAlso viewport.Contains(c.RectangleToScreen(c.ClientRectangle))),
                            $"Both potion refill buttons and all toolbar controls fit at {size.Width}x{size.Height}")
                        Dim cardGap = health.PointToScreen(Point.Empty).Y - matchBounds.Bottom
                        check(matchBounds.Top - viewport.Top < 16 AndAlso cardGap >= 0 AndAlso cardGap < 32 AndAlso
                              viewport.Contains(matchBounds) AndAlso viewport.Contains(pick.RectangleToScreen(pick.ClientRectangle)),
                              $"Match to tabs is pinned directly above the recovery cards at {size.Width}x{size.Height}")
                        check(If(size.Width >= 960, mana.Top = health.Top AndAlso mana.Left >= health.Right, mana.Top >= health.Bottom),
                              $"Recovery cards fit the available width at {size.Width}x{size.Height}")
                        If size.Width = 1904 Then
                            Using bitmap As New Bitmap(recovery.Width, recovery.Height)
                                recovery.DrawToBitmap(bitmap, New Rectangle(Point.Empty, bitmap.Size))
                                bitmap.Save(Path.Combine(outputDirectory, "recovery-wide.png"), ImageFormat.Png)
                            End Using
                        End If
                    Next
                End Using
            End Using
        End Using
        check(Not activated AndAlso Not RendererTookFocus(foreground), "Rendering all MANCO-BOT views never activates the test application")
    End Sub

    Private Function RendererTookFocus(initial As IntPtr) As Boolean
        Dim hwnd = NativeMethods.GetForegroundWindow()
        Dim pid As UInteger
        NativeMethods.GetWindowThreadProcessId(hwnd, pid)
        Return hwnd <> initial AndAlso pid = Environment.ProcessId
    End Function

    Friend Function Descendants(parent As Control) As IEnumerable(Of Control)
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
