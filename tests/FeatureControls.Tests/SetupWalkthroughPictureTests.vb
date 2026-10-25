Imports System.Drawing
Imports System.Windows.Forms

Module SetupWalkthroughPictureTests
    Private Const HeaderHeight As Integer = 52
    Private ReadOnly HiddenBackground As Color = Color.FromArgb(35, 43, 55)

    Public Sub Run()
        CheckFallbacksAndExamples()
        CheckOwnedCapture()
        CheckOwnedTabHeader()
        Console.WriteLine("PASS: owned walkthrough pictures redact private values/game images, preserve controls, highlight targets and safely fall back to examples.")
    End Sub

    Private Sub CheckOwnedCapture()
        Using host As New Form With {.ClientSize = New Size(760, 590), .ShowInTaskbar = False,
                                     .StartPosition = FormStartPosition.Manual, .Location = New Point(-30000, -30000)},
              surface As New Panel With {.Dock = DockStyle.Fill, .BackColor = Color.FromArgb(61, 64, 70)},
              fakeGameImage As New Bitmap(230, 85)
            Using graphics = System.Drawing.Graphics.FromImage(fakeGameImage)
                graphics.Clear(Color.Fuchsia)
            End Using
            Dim privateLabel As New Label With {.Text = "private character / OCR announcement", .Bounds = New Rectangle(20, 12, 280, 24), .BackColor = Color.Fuchsia}
            Dim trustedLabel As New Label With {.Text = "Maximum Rupiahs per entry", .Bounds = New Rectangle(20, 43, 280, 24), .BackColor = Color.CornflowerBlue}
            Dim key As New TextBox With {.Name = "QuizApiKey", .Text = "sk-owned-fixture-not-a-real-key", .Bounds = New Rectangle(20, 80, 280, 27), .BackColor = Color.Lime}
            Dim message As New RichTextBox With {.Text = "private channel, webhook and chat message", .Bounds = New Rectangle(20, 120, 280, 60), .BackColor = Color.Lime}
            Dim process As New ComboBox With {.Bounds = New Rectangle(20, 195, 280, 28), .DropDownStyle = ComboBoxStyle.DropDownList}
            process.Items.Add("private-character KathanaGame.exe [1234]")
            process.SelectedIndex = 0
            Dim list As New ListBox With {.Bounds = New Rectangle(20, 235, 280, 76), .BackColor = Color.Lime}
            list.Items.Add("private process / path")
            Dim link As New LinkLabel With {.Text = "https://example.invalid/private-token", .Bounds = New Rectangle(330, 12, 380, 24), .BackColor = Color.Fuchsia}
            Dim preview As New PictureBox With {.Bounds = New Rectangle(330, 80, 230, 85), .Image = fakeGameImage}
            Dim grid As New DataGridView With {.Bounds = New Rectangle(330, 195, 380, 170), .AllowUserToAddRows = False,
                                               .EnableHeadersVisualStyles = False, .RowHeadersVisible = False}
            grid.ColumnHeadersDefaultCellStyle.BackColor = Color.CornflowerBlue
            grid.Columns.Add("Question", "Question")
            grid.Columns.Add("Answer", "Answer")
            grid.Rows.Add("private OCR question", "private answer / source URL")
            grid.Rows.Add("hp_bar", "private coordinate value")
            Dim number As New NumericUpDown With {.Name = "MaximumRupiahs", .Bounds = New Rectangle(20, 335, 280, 28), .Maximum = 1000000D, .Value = 123456D, .BackColor = Color.CornflowerBlue}
            Dim secretNumber As New NumericUpDown With {.Name = "PrivateToken", .Bounds = New Rectangle(20, 382, 280, 28), .Maximum = 1000000D, .Value = 987654D, .BackColor = Color.Lime}
            Dim target As New Button With {.Name = "OwnedCalibration", .Text = "Calibrate Overlay", .Bounds = New Rectangle(330, 405, 230, 42)}
            Dim enabled As New CheckBox With {.Text = "Enable automatic entries", .Checked = True, .Bounds = New Rectangle(20, 440, 280, 27)}
            Dim profiles As New Button With {.Text = "Profile: private-owned-character", .Bounds = New Rectangle(20, 485, 280, 28)}
            Dim partyChat As New Button With {.Text = "Party: private owned chat phrase", .Bounds = New Rectangle(330, 485, 380, 28)}
            Dim runtimeWidget As New OwnedRuntimeWidget With {.Bounds = New Rectangle(20, 530, 280, 30)}
            Dim changed = 0
            Dim invoked = 0
            AddHandler key.TextChanged, Sub() changed += 1
            AddHandler process.SelectedIndexChanged, Sub() changed += 1
            AddHandler number.ValueChanged, Sub() changed += 1
            AddHandler target.Click, Sub() invoked += 1
            AddHandler enabled.CheckedChanged, Sub() changed += 1
            surface.Controls.AddRange({privateLabel, trustedLabel, key, message, process, list, link, preview, grid, number, secretNumber, target, enabled, profiles, partyChat, runtimeWidget})
            host.Controls.Add(surface)
            host.Show()
            Application.DoEvents()
            Using before As New Bitmap(surface.Width, surface.Height)
                surface.DrawToBitmap(before, surface.ClientRectangle)
                Using captured = SetupWalkthroughPictures.Capture(surface, target, target.Text, {trustedLabel.Text})
                    Check(captured.Width = surface.ClientSize.Width AndAlso captured.Height > surface.ClientSize.Height, "capture must include the actual client view and its explanatory frame")
                    For Each control As Control In New Control() {privateLabel, key, message, process, list, link, preview, secretNumber, profiles, partyChat, runtimeWidget}
                        CheckCovered(captured, control, surface, control.GetType().Name)
                    Next
                    CheckCovered(captured, grid, surface, "database rows", grid.Height - 4)
                    Check(RegionMatches(before, captured, trustedLabel.Bounds) > 0.95R, "only an explicitly trusted static Label caption may remain visible")
                    Check(RegionMatches(before, captured, number.Bounds) > 0.85R, "ordinary numeric settings must remain visible, including the nested numeric editor")
                    Check(RegionMatches(before, captured, New Rectangle(grid.Left + 5, grid.Top + 4, grid.Width - 20, grid.ColumnHeadersHeight - 8)) > 0.95R, "database column headings must remain visible while row data is hidden")
                    Check(RegionMatches(before, captured, Rectangle.Inflate(target.Bounds, -5, -5)) > 0.95R, "the action caption must remain visible inside its gold outline")
                    Check(CountGold(captured, New Rectangle(target.Left - 6, HeaderHeight + target.Top - 30, target.Width + 12, target.Height + 38)) > 100,
                          "the requested target needs a gold outline and numbered pointer")
                    Check(CountColor(captured, New Rectangle(preview.Left, preview.Top + HeaderHeight, preview.Width, preview.Height), Color.Fuchsia) = 0,
                          "a game preview must retain none of its source image pixels")
                End Using
                ' A target can itself be sensitive: its gold outline must not restore
                ' its value or bypass the normal redaction.
                Using captured = SetupWalkthroughPictures.Capture(surface, key, "Set API Key")
                    CheckCovered(captured, key, surface, "highlighted private field")
                    CheckCovered(captured, trustedLabel, surface, "untrusted Label")
                    Check(CountGold(captured, New Rectangle(key.Left - 6, HeaderHeight + key.Top - 30, key.Width + 12, key.Height + 38)) > 100,
                          "a masked target still needs the gold guide pointer")
                End Using
                Using captured = SetupWalkthroughPictures.Capture(surface, grid, "hp_bar")
                    Dim rowBounds = grid.GetRowDisplayRectangle(1, True)
                    rowBounds.Offset(grid.Location)
                    rowBounds.Offset(0, HeaderHeight)
                    Check(CountGold(captured, Rectangle.Inflate(rowBounds, 6, 6)) > 100, "a matching Vision setting must highlight its visible grid row")
                    CheckCovered(captured, grid, surface, "other database data", grid.Height - 4)
                    Check(CStr(grid.Rows(1).Cells(1).Value) = "private coordinate value", "row highlighting must not edit live cell values")
                End Using
                Using captured = SetupWalkthroughPictures.Capture(surface, profiles, "Profiles")
                    CheckCovered(captured, profiles, surface, "targeted dynamic profile caption")
                    Check(CountColor(captured, New Rectangle(runtimeWidget.Left, runtimeWidget.Top + HeaderHeight, runtimeWidget.Width, runtimeWidget.Height), Color.Fuchsia) = 0,
                          "a custom-painted runtime widget must retain none of its private rendered pixels")
                End Using
            End Using
            Check(key.Text = "sk-owned-fixture-not-a-real-key" AndAlso message.Text.Contains("private channel"), "capture must not replace text in live controls")
            Check(CStr(process.SelectedItem).StartsWith("private-character") AndAlso list.Items.Count = 1, "capture must preserve process selections and list contents")
            Check(number.Value = 123456D AndAlso secretNumber.Value = 987654D AndAlso enabled.Checked, "capture must not change settings or toggles")
            Check(profiles.Text = "Profile: private-owned-character" AndAlso partyChat.Text = "Party: private owned chat phrase", "redaction must preserve actual dynamic profile/chat button captions")
            Check(CStr(grid.Rows(0).Cells(0).Value) = "private OCR question" AndAlso preview.Image Is fakeGameImage, "capture must not change database rows or detach the actual image")
            Check(fakeGameImage.GetPixel(10, 10).ToArgb() = Color.Fuchsia.ToArgb(), "disposing walkthrough pictures must not dispose or modify the source image")
            Check(changed = 0 AndAlso invoked = 0, "taking guide pictures must not fire value-change or action handlers")
            preview.Image = Nothing
        End Using
    End Sub

    Private NotInheritable Class OwnedRuntimeWidget
        Inherits Control

        Protected Overrides Sub OnPaint(args As PaintEventArgs)
            MyBase.OnPaint(args)
            args.Graphics.Clear(Color.Fuchsia)
            Using font As New Font("Segoe UI", 9.0F)
                args.Graphics.DrawString("private player name outside Label", font, Brushes.Black, 2, 2)
            End Using
        End Sub
    End Class

    Private Sub CheckOwnedTabHeader()
        Using host As New Form With {.ClientSize = New Size(700, 480), .ShowInTaskbar = False,
                                     .StartPosition = FormStartPosition.Manual, .Location = New Point(-30000, -30000)},
              surface As New Panel With {.Dock = DockStyle.Fill},
              tabs As New TabControl With {.Bounds = New Rectangle(20, 30, 630, 400)},
              first As New TabPage("First"), target As New TabPage("Combat Skills")
            tabs.TabPages.Add(first)
            tabs.TabPages.Add(target)
            tabs.SelectedTab = target
            surface.Controls.Add(tabs)
            host.Controls.Add(surface)
            host.Show()
            Application.DoEvents()
            Using image = SetupWalkthroughPictures.Capture(surface, target, "Combat Skills")
                Dim header = tabs.GetTabRect(1)
                header.Offset(tabs.Location)
                header.Offset(0, HeaderHeight)
                Check(CountGold(image, Rectangle.Inflate(header, 7, 7)) > 100, "a nested TabPage target must highlight its actual tab header")
                Check(CountGold(image, New Rectangle(tabs.Left + 20, tabs.Bottom - 9 + HeaderHeight, tabs.Width - 40, 8)) = 0,
                      "tab guidance must not outline the whole page content instead of its header")
            End Using
        End Using
    End Sub

    Private Sub CheckFallbacksAndExamples()
        Using image = SetupWalkthroughPictures.Capture(Nothing, Nothing, "Capture Snapshot")
            Check(image.Size = New Size(920, 510), "missing native controls must return an example diagram")
            Check(CountGold(image, New Rectangle(0, 455, image.Width, 45)) > 30, "the fallback must visibly identify itself as an illustration/example")
        End Using
        Using surface As New Panel, target As New Button
            surface.Dispose()
            Using image = SetupWalkthroughPictures.Capture(surface, target, "Calibrate Overlay")
                Check(image.Size = New Size(920, 510), "disposed controls must safely return an example")
            End Using
        End Using
        Using image = SetupWalkthroughPictures.CreateOverview("Prepare the game", "Update", "home")
            Check(image.Width <= 1280 AndAlso image.Height <= 960, "example pictures must remain reasonably bounded")
            Check(CountGold(image, New Rectangle(250, 145, 610, 150)) > 100, "the example must highlight its illustrative target")
        End Using
        Using image = SetupWalkthroughPictures.CreateVisionExample("Calibrate Vision")
            Check(image.Size = New Size(920, 510), "the Vision example must have a predictable compact size")
            Check(image.GetPixel(50, 96).ToArgb() <> image.GetPixel(50, 139).ToArgb(), "the Vision diagram must distinguish HP and MP regions")
        End Using
    End Sub

    Private Sub CheckCovered(image As Bitmap, control As Control, surface As Control, description As String, Optional localY As Integer = -1)
        Dim point = surface.PointToClient(control.PointToScreen(New Point(control.Width - 2, If(localY < 0, control.Height \ 2, localY))))
        point.Offset(0, HeaderHeight)
        Check(image.GetPixel(point.X, point.Y).ToArgb() = HiddenBackground.ToArgb(), description & " must be covered with an opaque neutral placeholder")
    End Sub

    Private Function RegionMatches(before As Bitmap, captured As Bitmap, bounds As Rectangle) As Double
        Dim same = 0
        Dim total = 0
        For y = bounds.Top To bounds.Bottom - 1
            For x = bounds.Left To bounds.Right - 1
                If before.GetPixel(x, y).ToArgb() = captured.GetPixel(x, y + HeaderHeight).ToArgb() Then same += 1
                total += 1
            Next
        Next
        Return same / CDbl(Math.Max(1, total))
    End Function

    Private Function CountGold(image As Bitmap, bounds As Rectangle) As Integer
        Dim count = 0
        Dim clipped = Rectangle.Intersect(bounds, New Rectangle(Point.Empty, image.Size))
        For y = clipped.Top To clipped.Bottom - 1
            For x = clipped.Left To clipped.Right - 1
                Dim color = image.GetPixel(x, y)
                If color.R > 220 AndAlso color.G > 150 AndAlso color.G < 235 AndAlso color.B < 130 Then count += 1
            Next
        Next
        Return count
    End Function

    Private Function CountColor(image As Bitmap, bounds As Rectangle, expected As Color) As Integer
        Dim count = 0
        For y = bounds.Top To bounds.Bottom - 1
            For x = bounds.Left To bounds.Right - 1
                If image.GetPixel(x, y).ToArgb() = expected.ToArgb() Then count += 1
            Next
        Next
        Return count
    End Function

    Private Sub Check(condition As Boolean, message As String)
        If Not condition Then Throw New InvalidOperationException(message)
    End Sub
End Module
