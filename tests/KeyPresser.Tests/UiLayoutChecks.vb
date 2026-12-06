Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Windows.Forms
Imports TantraBot

Friend Module UiLayoutChecks
    Public Sub Run(check As Action(Of Boolean, String))
        ProcessRenameChecks.Render(check)
        Dim originalForeground = NativeMethods.GetForegroundWindow()
        Dim outputDirectory = Path.Combine(AppContext.BaseDirectory, "layout")
        Directory.CreateDirectory(outputDirectory)
        For Each width In {600, 474}
            For Each health In {True, False}
                Using watch As New PixelWatchControl(If(health, "Health / red bar", "Mana / blue bar"), If(health, "9", "0"), If(health, Color.Red, Color.Blue))
                    watch.Font = New Font("Segoe UI", 10.0F)
                    watch.Width = width
                    watch.SetTargetSize(New Size(1024, 768))
                    watch.SetPickedPixel(New PointF(0.735F, 0.125F), If(health, Color.FromArgb(210, 30, 40), Color.FromArgb(30, 40, 210)), New Size(1024, 768))
                    watch.SetRuntimeStatus("Pixel capture unavailable - waiting for a readable target frame.")
                    watch.CreateControl()
                    LayoutTree(watch)
                    check(watch.ReadRule().Key = If(health, "9", "0"), $"{watch.Text} retains its selected action key while laying out")
                    Using rendered As New Bitmap(watch.Width, watch.Height)
                        watch.DrawToBitmap(rendered, New Rectangle(Point.Empty, rendered.Size))
                        Dim outputPath = Path.Combine(outputDirectory, $"pixel-{width}-{If(health, "health", "mana")}.png")
                        rendered.Save(outputPath, ImageFormat.Png)
                        Console.WriteLine("LAYOUT: " & outputPath)
                    End Using
                    Dim clipped = Descendants(watch).Where(Function(control) TypeOf control Is Button OrElse TypeOf control Is ComboBox OrElse TypeOf control Is NumericUpDown).
                        Where(Function(control) Not WithinAncestor(control, watch)).ToList()
                    For Each control In clipped
                        Console.WriteLine($"CLIPPED: {control.GetType().Name}: {control.Bounds}, parent {control.Parent.Bounds}")
                    Next
                    check(clipped.Count = 0, $"{watch.Text} controls fit a {width}-pixel panel")
                End Using
            Next
        Next
        Dim currentForeground = NativeMethods.GetForegroundWindow()
        Dim foregroundProcess As UInteger
        NativeMethods.GetWindowThreadProcessId(currentForeground, foregroundProcess)
        ' The user can switch apps while these hidden controls are rendered.
        check(currentForeground = originalForeground OrElse foregroundProcess <> Environment.ProcessId,
              "Control bitmap rendering never activates the test process")
        FloatingToggleChecks.Render(check)
        LiveEditingChecks.Render(check)
        ModernUiChecks.Render(check)
    End Sub

    Private Function Descendants(parent As Control) As IEnumerable(Of Control)
        Dim result As New List(Of Control)
        For Each child As Control In parent.Controls
            result.Add(child)
            result.AddRange(Descendants(child))
        Next
        Return result
    End Function

    Private Sub LayoutTree(parent As Control)
        parent.PerformLayout()
        For Each child As Control In parent.Controls
            LayoutTree(child)
        Next
        parent.PerformLayout()
    End Sub

    Private Function WithinAncestor(control As Control, ancestor As Control) As Boolean
        Dim bounds = control.Bounds
        Dim current = control.Parent
        While current IsNot Nothing AndAlso current IsNot ancestor
            bounds.Offset(current.Location)
            current = current.Parent
        End While
        Return current Is ancestor AndAlso ancestor.ClientRectangle.Contains(bounds)
    End Function
End Module
