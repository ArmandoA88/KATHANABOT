Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module FloatingToggleChecks
    Public Sub Run(check As Action(Of Boolean, String))
        CheckPositions(check)
        CheckSettings(check)
        Dim originalForeground = NativeMethods.GetForegroundWindow()
        Using floating As New FloatingToggleForm()
            Dim requested = 0
            AddHandler floating.ToggleRequested, Sub() requested += 1
            check(Not floating.IsRunning, "Floating toggle opens in stopped state without auto-starting input")
            check(floating.TopMost AndAlso Not floating.ShowInTaskbar AndAlso floating.Owner Is Nothing,
                  "Floating toggle is topmost, unowned, and absent from the taskbar")
            check(floating.Controls.Count = 0, "Floating toggle uses owner drawing without a focusable child button")
            Dim parameters = DirectCast(GetType(FloatingToggleForm).GetProperty("CreateParams", BindingFlags.Instance Or BindingFlags.NonPublic).GetValue(floating), CreateParams)
            check((parameters.ExStyle And &H8000000) <> 0 AndAlso (parameters.ExStyle And &H80) <> 0,
                  "Floating window styles include NOACTIVATE and TOOLWINDOW")
            Dim showWithoutActivation = GetType(FloatingToggleForm).GetProperty("ShowWithoutActivation", BindingFlags.Instance Or BindingFlags.NonPublic)
            check(CBool(showWithoutActivation.GetValue(floating)), "Floating window opts out of activation when displayed")
            Dim activationMessage = Message.Create(IntPtr.Zero, &H21, IntPtr.Zero, IntPtr.Zero)
            Dim activationArguments As Object() = {activationMessage}
            GetType(FloatingToggleForm).GetMethod("WndProc", BindingFlags.Instance Or BindingFlags.NonPublic).Invoke(floating, activationArguments)
            check(DirectCast(activationArguments(0), Message).Result = New IntPtr(3),
                  "Floating mouse-activation handler returns MA_NOACTIVATE without activating a window")

            floating.UpdateState(False, True)
            check(Not floating.IsRunning AndAlso floating.CanToggle, "Stopped floating toggle can request Start")
            floating.AccessibilityObject.DoDefaultAction()
            check(requested = 1, "One enabled accessible action raises exactly one toggle request")
            floating.UpdateState(True, True)
            check(floating.IsRunning AndAlso floating.CanToggle, "Floating state follows an externally successful Start")
            floating.AccessibilityObject.DoDefaultAction()
            check(requested = 2, "Running floating toggle raises one Stop request through the same action")
            floating.UpdateState(True, False)
            floating.AccessibilityObject.DoDefaultAction()
            check(requested = 2 AndAlso floating.IsRunning AndAlso Not floating.CanToggle,
                  "Disabled floating action raises no request and preserves current run state")
            floating.UpdateState(False, False)
            floating.AccessibilityObject.DoDefaultAction()
            check(requested = 2 AndAlso Not floating.IsRunning, "Disabled stopped floating action cannot start input")
            floating.RestorePosition(New Point(100, 100))
            check(requested = 2 AndAlso Not floating.IsRunning, "Restoring floating position never starts or toggles the app")
        End Using
        check(NativeMethods.GetForegroundWindow() = originalForeground, "Hidden floating-state tests preserve foreground focus")
    End Sub

    Public Sub Render(check As Action(Of Boolean, String))
        Dim originalForeground = NativeMethods.GetForegroundWindow()
        Dim outputDirectory = Path.Combine(AppContext.BaseDirectory, "layout")
        Directory.CreateDirectory(outputDirectory)
        For Each dimensions In {New Size(212, 80), New Size(148, 62), New Size(600, 240)}
            Using floating As New FloatingToggleForm()
                floating.RestoreOverlaySize(dimensions)
                floating.SetGameBounds(New Rectangle(0, 0, 1024, 768), Point.Empty)
                For Each running In {False, True}
                    floating.UpdateState(running, True)
                    Using rendered As New Bitmap(floating.Width, floating.Height)
                        floating.DrawToBitmap(rendered, New Rectangle(Point.Empty, rendered.Size))
                        Dim prefix = If(dimensions = New Size(212, 80), "floating", $"floating-{dimensions.Width}x{dimensions.Height}")
                        Dim outputPath = Path.Combine(outputDirectory, $"{prefix}-{If(running, "on", "off")}.png")
                        rendered.Save(outputPath, ImageFormat.Png)
                        Console.WriteLine("LAYOUT: " & outputPath)
                        Dim first = rendered.GetPixel(0, 0)
                        Dim varied = False
                        For y = 0 To rendered.Height - 1 Step Math.Max(1, rendered.Height \ 12)
                            For x = 0 To rendered.Width - 1 Step Math.Max(1, rendered.Width \ 24)
                                If rendered.GetPixel(x, y).ToArgb() <> first.ToArgb() Then varied = True
                            Next
                        Next
                        check(varied, $"Floating {If(running, "ON", "OFF")} {dimensions} owner drawing renders actual content without showing a window")
                    End Using
                Next
            End Using
        Next
        check(NativeMethods.GetForegroundWindow() = originalForeground, "Floating bitmap rendering preserves foreground focus")
    End Sub

    Private Sub CheckPositions(check As Action(Of Boolean, String))
        Dim areas = {New Rectangle(0, 0, 1920, 1080), New Rectangle(-1280, 0, 1280, 1024)}
        Dim buttonSize As New Size(100, 60)
        check(FloatingToggleForm.ConstrainLocation(New Point(200, 100), buttonSize, areas) = New Point(200, 100),
              "Floating position already inside the primary work area stays unchanged")
        check(FloatingToggleForm.ConstrainLocation(New Point(-1000, 100), buttonSize, areas) = New Point(-1000, 100),
              "Floating position supports negative coordinates on a secondary monitor")
        check(FloatingToggleForm.ConstrainLocation(New Point(1900, 1070), buttonSize, areas) = New Point(1820, 1020),
              "Floating position clamps its whole rectangle inside primary right/bottom edges")
        check(FloatingToggleForm.ConstrainLocation(New Point(-80, 100), buttonSize, areas) = New Point(-100, 100),
              "A floating button spanning monitors stays on the monitor with greatest overlap")
        check(FloatingToggleForm.ConstrainLocation(New Point(-5000, -2000), buttonSize, areas) = New Point(-1280, 0),
              "Disconnected saved monitor coordinates move to the nearest available work area")
        Dim gapAreas = {New Rectangle(0, 0, 100, 100), New Rectangle(200, 0, 100, 100)}
        Dim gapPoint = FloatingToggleForm.ConstrainLocation(New Point(150, 30), New Size(20, 20), gapAreas)
        check(gapAreas.Any(Function(area) area.Contains(New Rectangle(gapPoint, New Size(20, 20)))),
              "Floating position in a monitor gap resolves fully inside a real work area")
        check(FloatingToggleForm.ConstrainLocation(New Point(50, 50), New Size(300, 200), {New Rectangle(0, 0, 100, 100)}) = Point.Empty,
              "An oversized floating button anchors at the work area's top-left")
        check(FloatingToggleForm.ConstrainLocation(New Point(40, 50), buttonSize, Array.Empty(Of Rectangle)()) = New Point(40, 50),
              "Pure floating constraint preserves the proposal when no work area is supplied")
        check(FloatingToggleForm.ConstrainLocation(New Point(2000, 2000), buttonSize, {Rectangle.Empty, areas(0)}) = New Point(1820, 1020),
              "Empty work-area entries do not trap a floating button outside a usable display")
        For Each extreme In {New Point(Integer.MinValue, Integer.MinValue), New Point(Integer.MaxValue, Integer.MaxValue)}
            Dim constrained = FloatingToggleForm.ConstrainLocation(extreme, buttonSize, areas)
            check(areas.Any(Function(area) area.Contains(New Rectangle(constrained, buttonSize))),
                  $"Extreme saved coordinate {extreme} is constrained without integer overflow")
        Next
    End Sub

    Private Sub CheckSettings(check As Action(Of Boolean, String))
        Dim defaults As New KeyPresserSettings
        check(defaults.FloatingButtonVisible AndAlso Not defaults.FloatingButtonX.HasValue AndAlso Not defaults.FloatingButtonY.HasValue,
              "New settings show the floating toggle and leave its initial position unspecified")
        Dim directoryPath = Path.Combine(Path.GetTempPath(), "FloatingToggle.Tests-" & Guid.NewGuid().ToString("N"))
        Dim filePath = Path.Combine(directoryPath, "settings.json")
        Try
            defaults.FloatingButtonVisible = False
            defaults.FloatingButtonX = -1200
            defaults.FloatingButtonY = 80
            defaults.Save(filePath)
            Dim loaded = KeyPresserSettings.Load(filePath)
            check(Not loaded.FloatingButtonVisible AndAlso loaded.FloatingButtonX.HasValue AndAlso loaded.FloatingButtonX.Value = -1200 AndAlso
                  loaded.FloatingButtonY.HasValue AndAlso loaded.FloatingButtonY.Value = 80,
                  "Floating visibility and negative-monitor position round-trip through settings")
            defaults.FloatingButtonVisible = True
            defaults.FloatingButtonX = Nothing
            defaults.FloatingButtonY = Nothing
            defaults.Save(filePath)
            loaded = KeyPresserSettings.Load(filePath)
            check(loaded.FloatingButtonVisible AndAlso Not loaded.FloatingButtonX.HasValue AndAlso Not loaded.FloatingButtonY.HasValue,
                  "Floating settings preserve visible mode and an unspecified location")
            File.WriteAllText(filePath, "{""Rules"":[]}")
            loaded = KeyPresserSettings.Load(filePath)
            check(loaded.FloatingButtonVisible AndAlso Not loaded.FloatingButtonX.HasValue AndAlso Not loaded.FloatingButtonY.HasValue,
                  "Older settings enable the new floating toggle without inventing a saved position")
        Finally
            If File.Exists(filePath) Then File.Delete(filePath)
            If File.Exists(filePath & ".tmp") Then File.Delete(filePath & ".tmp")
            If Directory.Exists(directoryPath) Then Directory.Delete(directoryPath)
        End Try
    End Sub
End Module
