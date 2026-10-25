Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Windows.Forms

Friend Module RaffleCalibrationUiTests
    Private Const Hidden As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic

    Public Sub Run()
        MappingTests()
        QuizStyleParityTests()
        ValidationAndSaveTests()
        FreshAndResetTests()
        DragTests()
        Console.WriteLine("PASS: independent Quiz-style broad-search editor, matching toolbar/footer/overlay styling, letterbox-safe mapping, scaled ROI preload, empty-screen drawing, preference-preserving save/cancel and automatic reset (owned UI only).")
    End Sub

    Private Function SavedProfile() As RaffleBettingProfile
        Return New RaffleBettingProfile With {
            .Enabled = True, .AutomaticLayoutEnabled = True, .UseCalibratedAreas = True,
            .RandomNumberEnabled = False, .SelectedNumber = 17, .MaximumEntryCost = 1234,
            .SessionLimit = 5678, .AllowItemEntries = True, .AllowedEntryItem = "Vantu",
            .MaximumItemEntryCount = 1, .ItemSessionLimit = 3,
            .TriggerWords = "original event", .SubmitWords = "enter raffle", .ConfirmationColorDelta = 42,
            .ReferenceWidth = 800, .ReferenceHeight = 600,
            .PanelRegion = New RectRegion(10, 10, 780, 570), .GridRegion = New RectRegion(30, 100, 700, 320),
            .SubmitRegion = New RectRegion(280, 460, 200, 60), .CostRegion = New RectRegion(45, 50, 120, 20)}
    End Function

    Private Sub QuizStyleParityTests()
        Using snapshot = MakeSnapshot(), quiz As New QuizCalibrationForm(snapshot, New Rectangle(10, 10, 780, 570), New Rectangle(30, 100, 700, 320)), editor As New RaffleBettingCalibrationForm(snapshot, SavedProfile())
            ' Windows clamps a window to the desktop once its handle exists, so the literal 1180x790 is only
            ' checked where the primary screen can hold it (CI runners use a small desktop).
            Dim bounds = Screen.PrimaryScreen.Bounds
            Dim holdsEditor = bounds.Width >= 1260 AndAlso bounds.Height >= 860
            Check(editor.MinimumSize = quiz.MinimumSize AndAlso editor.MinimumSize = New Size(900, 650) AndAlso
                  (Not holdsEditor OrElse (editor.Size = quiz.Size AndAlso editor.Size = New Size(1180, 790))), "Raffle editor matches the actual independent Quiz window size/minimum")
            Check(editor.BackColor = quiz.BackColor AndAlso editor.ForeColor = quiz.ForeColor, "Raffle window uses the actual Quiz dark background and foreground")
            Dim quizTop = quiz.Controls.OfType(Of Panel)().Single(Function(panel) panel.Dock = DockStyle.Top)
            Dim quizBottom = quiz.Controls.OfType(Of Panel)().Single(Function(panel) panel.Dock = DockStyle.Bottom)
            Dim top = Field(Of Panel)(editor, "_topPanel"), bottom = Field(Of Panel)(editor, "_bottomPanel")
            Check(top.Height = quizTop.Height + 34 AndAlso top.Padding = quizTop.Padding AndAlso top.BackColor = quizTop.BackColor, "Quiz header layout adds only one slim language/reset row")
            Check(bottom.Height = quizBottom.Height AndAlso bottom.Padding = quizBottom.Padding AndAlso bottom.BackColor = quizBottom.BackColor, "Footer height/padding/colors match actual Quiz footer")
            Dim instruction = Field(Of Label)(editor, "_instructions"), quizInstruction = Field(Of Label)(quiz, "_instruction")
            Check(instruction.Font.FontFamily.Name = quizInstruction.Font.FontFamily.Name AndAlso instruction.Font.Size = quizInstruction.Font.Size AndAlso instruction.Font.Bold = quizInstruction.Font.Bold AndAlso instruction.ForeColor = quizInstruction.ForeColor, "Active instruction matches Quiz's 10-point bold white type")
            Dim quizSteps = quizTop.Controls.OfType(Of Button)().OrderBy(Function(button) button.Left).ToArray()
            Dim steps = Field(Of Button())(editor, "_stepButtons")
            Check(steps.Length = 1 AndAlso steps(0).Height = quizSteps(0).Height AndAlso steps(0).FlatStyle = quizSteps(0).FlatStyle AndAlso steps(0).BackColor = quizSteps(0).BackColor AndAlso steps(0).ForeColor = quizSteps(0).ForeColor, "One broad-search toolbar button reuses actual Quiz visual style without coupling their state")
            Dim save = Field(Of Button)(editor, "_save"), cancel = Field(Of Button)(editor, "_cancel")
            Dim quizSave = quizBottom.Controls.OfType(Of Button)().Single(Function(button) button.Text = "Save Calibration")
            Dim quizCancel = quizBottom.Controls.OfType(Of Button)().Single(Function(button) button.Text = "Cancel")
            Check(save.Text = quizSave.Text AndAlso save.Width = quizSave.Width AndAlso save.Dock = quizSave.Dock AndAlso save.BackColor = quizSave.BackColor AndAlso save.FlatStyle = quizSave.FlatStyle, "Save Calibration uses the actual Quiz caption, green color, 145px width and docking")
            Check(cancel.Width = quizCancel.Width AndAlso cancel.Dock = quizCancel.Dock AndAlso cancel.DialogResult = DialogResult.Cancel, "Cancel uses the actual Quiz 100px footer control")
            Dim legend = Field(Of Label)(editor, "_legend")
            Check(legend.Text.Contains("Gold", StringComparison.Ordinal) AndAlso legend.Text.Contains("automatically", StringComparison.Ordinal) AndAlso Not legend.Text.Contains("Green", StringComparison.Ordinal) AndAlso Not legend.Text.Contains("Cyan", StringComparison.Ordinal) AndAlso legend.ForeColor = quizBottom.Controls.OfType(Of Label)().Single().ForeColor, "Footer legend uses Quiz typography/color and explains automatic inner-button discovery")
            Dim picture = Field(Of PictureBox)(editor, "_picture"), quizPicture = Field(Of PictureBox)(quiz, "_picture")
            Check(picture.Dock = quizPicture.Dock AndAlso picture.SizeMode = quizPicture.SizeMode AndAlso picture.BackColor = quizPicture.BackColor AndAlso picture.Image IsNot quizPicture.Image AndAlso Not picture.TabStop, "Both independent editors use full Zoom screenshots without sharing captured images")
            picture.Dock = DockStyle.None : quizPicture.Dock = DockStyle.None
            picture.Size = snapshot.Size : quizPicture.Size = snapshot.Size
            Using quizPaint As New Bitmap(snapshot.Width, snapshot.Height), rafflePaint As New Bitmap(snapshot.Width, snapshot.Height)
                Using quizGraphics = System.Drawing.Graphics.FromImage(quizPaint), raffleGraphics = System.Drawing.Graphics.FromImage(rafflePaint)
                    quizGraphics.Clear(Color.FromArgb(11, 17, 23)) : raffleGraphics.Clear(Color.FromArgb(11, 17, 23))
                    Dim area As New Rectangle(40, 80, 210, 140)
                    CallEditor(quiz, "DrawArea", quizGraphics, area, Color.Gold, "AREA")
                    CallEditor(editor, "DrawArea", raffleGraphics, area, Color.Gold, "AREA")
                End Using
                For y As Integer = 70 To 230
                    For x As Integer = 30 To 260
                        Check(quizPaint.GetPixel(x, y).ToArgb() = rafflePaint.GetPixel(x, y).ToArgb(), "Independent overlay paint matches the actual Quiz 32-alpha fill, 3px border and bold badge pixels")
                    Next
                Next
            End Using
        End Using
    End Sub

    Private Sub MappingTests()
        Dim imageSize As New Size(1000, 500), viewport As New Size(500, 500)
        Check(RaffleBettingCalibrationForm.ZoomDisplayRectangle(imageSize, viewport) = New RectangleF(0, 125, 500, 250), "Centered Zoom mapping includes vertical letterboxing")
        Check(RaffleBettingCalibrationForm.ClientToImagePoint(New Point(250, 250), imageSize, viewport).Value = New Point(500, 250), "Viewport center maps to actual client coordinates")
        Check(Not RaffleBettingCalibrationForm.ClientToImagePoint(New Point(250, 20), imageSize, viewport).HasValue, "Clicking a letterbox cannot begin a selection")
        Check(RaffleBettingCalibrationForm.ClientToImagePoint(New Point(250, 20), imageSize, viewport, True).Value = New Point(500, 0), "An active drag clamps to the screenshot edge")
        Check(RaffleBettingCalibrationForm.ZoomDisplayRectangle(New Size(0, 10), viewport).IsEmpty, "An invalid source cannot produce a coordinate mapping")
        Dim horizontal = RaffleBettingCalibrationForm.ZoomDisplayRectangle(New Size(500, 1000), New Size(600, 400))
        Check(horizontal = New RectangleF(200, 0, 200, 400), "Portrait images include horizontal letterboxing")
    End Sub

    Private Sub ValidationAndSaveTests()
        Dim original = SavedProfile()
        Using snapshot = MakeSnapshot(), editor As New RaffleBettingCalibrationForm(snapshot, original)
            Dim save = Field(Of Button)(editor, "_save")
            Dim steps = Field(Of Button())(editor, "_stepButtons")
            Dim areas = Field(Of Rectangle())(editor, "_areas")
            Dim language = Field(Of ComboBox)(editor, "_language")
            Dim instructions = Field(Of Label)(editor, "_instructions")
            Check(save.Enabled AndAlso editor.ResultProfile Is Nothing AndAlso areas(0) = New Rectangle(10, 10, 780, 570), "Same-client saved broad-search mapping preloads without an early result")
            Check(steps.Length = 1 AndAlso areas.Length = 1 AndAlso Descendants(editor).OfType(Of NumericUpDown)().Count() = 0 AndAlso Descendants(editor).OfType(Of TextBox)().Count() = 0 AndAlso Descendants(editor).OfType(Of CheckBox)().Count() = 0, "Overlay editor exposes only one drawing step and no number/price/item/mode controls")
            Check(steps(0).BackColor = Color.FromArgb(180, 125, 35), "Single search-area button uses Quiz-style gold fill")
            CallEditor(editor, "SelectStage", 0)
            Check(instructions.Text.Contains("ALL possible dialog positions", StringComparison.Ordinal) AndAlso instructions.Text.Contains("no event is visible", StringComparison.Ordinal), "Broad search can be drawn before an event and covers changing dialog positions")
            language.SelectedIndex = 1
            Check(instructions.Text.Contains("TODAS las posiciones", StringComparison.Ordinal) AndAlso save.Text = "Guardar calibración", "Spanish broad-search guidance and save action are available")
            language.SelectedIndex = 2
            Check(instructions.Text.Contains("LAHAT", StringComparison.Ordinal) AndAlso save.Text.Contains("I-save", StringComparison.Ordinal), "Tagalog drawing guidance is available")
            language.SelectedIndex = 0
            Check(instructions.Text.Contains("Enter / Enter raffle / Place bet", StringComparison.Ordinal), "All supported dynamically located submit labels are explained")
            Dim tips = Field(Of ToolTip)(editor, "_tips").GetToolTip(instructions)
            Check(tips.Contains("Preview Mapping", StringComparison.Ordinal) AndAlso tips.Contains("cut off", StringComparison.Ordinal) AndAlso tips.Contains("Cancel or Back", StringComparison.Ordinal), "Detailed guidance explains preview, clipped-dialog rejection and non-submit Cancel/Back controls")
            areas(0) = New Rectangle(-1, 10, 780, 570)
            CallEditor(editor, "RefreshValidation")
            Check(Not save.Enabled, "Negative search origins prevent saving")
            areas(0) = New Rectangle(10, 10, 800, 570)
            CallEditor(editor, "RefreshValidation")
            Check(Not save.Enabled, "A search area extending outside the client prevents saving")
            areas(0) = New Rectangle(10, 10, Integer.MaxValue, 570)
            CallEditor(editor, "RefreshValidation")
            Check(Not save.Enabled, "Overflowing panel extents are rejected")
            areas(0) = New Rectangle(10, 10, 2, 570)
            CallEditor(editor, "RefreshValidation")
            Check(Not save.Enabled, "Accidental thin selections cannot save")
            areas(0) = New Rectangle(10, 10, 780, 570)
            CallEditor(editor, "RefreshValidation")
            Check(save.Enabled, "One valid broad area is sufficient without drawing inner controls")
            SaveOwnedRender(editor)
            CallEditor(editor, "SaveClicked", Nothing, EventArgs.Empty)
            Dim result = editor.ResultProfile
            Check(result IsNot Nothing AndAlso result.UseCalibratedAreas AndAlso result.AutomaticLayoutEnabled AndAlso Not result.Enabled, "Saving the broad area enables automatic layout detection and leaves automation OFF")
            Check(result.ReferenceWidth = 800 AndAlso result.ReferenceHeight = 600 AndAlso result.PanelRegion.X = 10 AndAlso result.PanelRegion.W = 780 AndAlso result.GridRegion.W = 0 AndAlso result.GridRegion.H = 0 AndAlso result.SubmitRegion.W = 0 AndAlso result.SubmitRegion.H = 0, "Only the search ROI is stored in game-client pixels; stale number/submit constraints are cleared")
            Check(result.SelectedNumber = 17 AndAlso Not result.RandomNumberEnabled AndAlso result.MaximumEntryCost = 1234 AndAlso result.SessionLimit = 5678 AndAlso result.AllowItemEntries AndAlso result.AllowedEntryItem = "Vantu" AndAlso result.MaximumItemEntryCount = 1 AndAlso result.ItemSessionLimit = 3 AndAlso result.TriggerWords = original.TriggerWords AndAlso result.SubmitWords = original.SubmitWords AndAlso result.ConfirmationColorDelta = 42 AndAlso result.CostRegion.X = 45, "Saving geometry preserves every number/spending/item preference and does not invent a fee area")
            result.PanelRegion.X = 99
            Check(editor.ResultProfile.PanelRegion.X = 10 AndAlso original.PanelRegion.X = 10 AndAlso original.Enabled, "Result getters and caller settings are independent clones")
        End Using
    End Sub

    Private Sub FreshAndResetTests()
        Dim original = SavedProfile()
        Using snapshot = MakeSnapshot(), raffle As New RaffleBettingCalibrationForm(snapshot, original, "Raffles"), betting As New RaffleBettingCalibrationForm(snapshot, original, "Regular betting")
            Check(raffle.Text = "Raffles Overlay Calibration" AndAlso betting.Text = "Regular betting Overlay Calibration" AndAlso Field(Of Bitmap)(raffle, "_source") IsNot Field(Of Bitmap)(betting, "_source"), "Each independent workflow identifies and owns its own screenshot editor")
        End Using
        Using larger As New Bitmap(1024, 768), editor As New RaffleBettingCalibrationForm(larger, original)
            Check(Field(Of Rectangle())(editor, "_areas")(0) = New Rectangle(12, 12, 1000, 731) AndAlso Field(Of Button)(editor, "_save").Enabled, "Changed client size preloads the proportionally scaled search ROI with outward rounding")
            CallEditor(editor, "SaveClicked", Nothing, EventArgs.Empty)
            Dim result = editor.ResultProfile
            Check(result.ReferenceWidth = 1024 AndAlso result.ReferenceHeight = 768 AndAlso result.PanelRegion.X = 12 AndAlso result.PanelRegion.Y = 12 AndAlso result.PanelRegion.W = 1000 AndAlso result.PanelRegion.H = 731 AndAlso Not result.Enabled, "Saving scaled preload binds new current-client coordinates while keeping automation OFF")
            Check(original.ReferenceWidth = 800 AndAlso original.ReferenceHeight = 600 AndAlso original.PanelRegion.X = 10 AndAlso original.PanelRegion.W = 780, "Scaled preload never mutates the caller's original reference dimensions or ROI")
        End Using
        Dim legacy = original.Clone()
        legacy.GridRegion = New RectRegion(-200, -100, Integer.MaxValue, 400)
        legacy.SubmitRegion = Nothing
        Using snapshot = MakeSnapshot(), editor As New RaffleBettingCalibrationForm(snapshot, legacy)
            Check(Field(Of Rectangle())(editor, "_areas")(0) = New Rectangle(10, 10, 780, 570) AndAlso Field(Of Button)(editor, "_save").Enabled, "Stale legacy inner rectangles cannot suppress an otherwise valid broad-search preload")
        End Using
        Dim clipped = original.Clone()
        clipped.PanelRegion.X = 799
        Using snapshot = MakeSnapshot(), editor As New RaffleBettingCalibrationForm(snapshot, clipped)
            Check(Field(Of Rectangle())(editor, "_areas")(0).IsEmpty AndAlso Not Field(Of Button)(editor, "_save").Enabled, "A saved ROI clipped beyond its original client is never silently clamped or reused")
            Check(clipped.PanelRegion.X = 799, "Invalid preload does not mutate the caller's region")
        End Using
        Dim automatic = original.Clone()
        automatic.UseCalibratedAreas = False
        Using snapshot = MakeSnapshot(), editor As New RaffleBettingCalibrationForm(snapshot, automatic)
            Check(Not Field(Of Button)(editor, "_save").Enabled AndAlso Field(Of Rectangle())(editor, "_areas").All(Function(area) area.IsEmpty), "Old automatic profile rectangles are not treated as an explicit mapping")
            Dim language = Field(Of ComboBox)(editor, "_language")
            Dim reset = Field(Of Button)(editor, "_fullWindow")
            Check(reset.Enabled AndAlso reset.Text = "Use automatic detection", "Automatic reset is available with no drawings")
            language.SelectedIndex = 1
            Check(reset.Text.Contains("automática", StringComparison.Ordinal), "Automatic reset has a Spanish label")
            language.SelectedIndex = 2
            Check(reset.Text.Contains("Gamitin", StringComparison.Ordinal), "Automatic reset has a Tagalog label")
            CallEditor(editor, "UseAutomaticDetectionClicked", Nothing, EventArgs.Empty)
            Dim result = editor.ResultProfile
            Check(result IsNot Nothing AndAlso Not result.UseCalibratedAreas AndAlso result.AutomaticLayoutEnabled AndAlso Not result.Enabled AndAlso result.PanelRegion.X = 0 AndAlso result.PanelRegion.W = 800 AndAlso result.PanelRegion.H = 600 AndAlso result.GridRegion.W = 0 AndAlso result.SubmitRegion.W = 0, "Automatic reset explicitly restores full-game detection without requiring areas")
            Check(result.SelectedNumber = original.SelectedNumber AndAlso result.MaximumEntryCost = original.MaximumEntryCost AndAlso result.RandomNumberEnabled = original.RandomNumberEnabled AndAlso result.AllowedEntryItem = original.AllowedEntryItem, "Automatic reset preserves the user's choices and entry permissions")
            Check(automatic.PanelRegion.X = 10, "Reset does not mutate the supplied profile")
        End Using
        Using snapshot = MakeSnapshot(), editor As New RaffleBettingCalibrationForm(snapshot, original)
            Field(Of Rectangle())(editor, "_areas")(0) = New Rectangle(0, 0, 800, 600)
            editor.DialogResult = DialogResult.Cancel
            editor.Close()
            Check(editor.ResultProfile Is Nothing AndAlso original.PanelRegion.X = 10 AndAlso original.UseCalibratedAreas AndAlso original.Enabled, "Cancel produces no result and changes no caller mapping or activation state")
        End Using
    End Sub

    Private Sub DragTests()
        Using snapshot As New Bitmap(1000, 500), editor As New RaffleBettingCalibrationForm(snapshot, New RaffleBettingProfile())
            Dim picture = Field(Of PictureBox)(editor, "_picture")
            picture.Dock = DockStyle.None : picture.Size = New Size(500, 500)
            CallEditor(editor, "PictureDown", picture, New MouseEventArgs(MouseButtons.Left, 1, 250, 20, 0))
            Check(Not Field(Of Boolean)(editor, "_dragging"), "Letterbox clicks cannot start a region")
            CallEditor(editor, "PictureDown", picture, New MouseEventArgs(MouseButtons.Left, 1, 50, 150, 0))
            CallEditor(editor, "PictureUp", picture, New MouseEventArgs(MouseButtons.Left, 1, 450, 350, 0))
            Dim areas = Field(Of Rectangle())(editor, "_areas")
            Check(areas.Length = 1 AndAlso areas(0) = New Rectangle(100, 50, 801, 401) AndAlso Field(Of Integer)(editor, "_activeStage") = 0 AndAlso Field(Of Button)(editor, "_save").Enabled, "One drag on an empty screenshot maps through Zoom letterboxing and completes search calibration")
            CallEditor(editor, "PictureDown", picture, New MouseEventArgs(MouseButtons.Left, 1, 450, 350, 0))
            CallEditor(editor, "PictureUp", picture, New MouseEventArgs(MouseButtons.Left, 1, 550, 550, 0))
            Check(areas(0).Right = 1000 AndAlso areas(0).Bottom = 500 AndAlso Not picture.Capture, "A replacement drag clamps to actual image pixels and releases capture without creating inner areas")
            CallEditor(editor, "SaveClicked", Nothing, EventArgs.Empty)
            Check(editor.ResultProfile IsNot Nothing AndAlso Not editor.ResultProfile.Enabled AndAlso editor.ResultProfile.UseCalibratedAreas AndAlso editor.ResultProfile.GridRegion.W = 0 AndAlso editor.ResultProfile.SubmitRegion.W = 0, "A blank screenshot is sufficient to save broad automatic search without any visible event")
        End Using
    End Sub

    Private Function MakeSnapshot() As Bitmap
        Dim bitmap As New Bitmap(800, 600)
        Using graphics = System.Drawing.Graphics.FromImage(bitmap), font As New Font("Segoe UI", 12), fill As New SolidBrush(Color.FromArgb(45, 35, 20))
            graphics.Clear(Color.FromArgb(15, 18, 25))
            graphics.FillRectangle(fill, New Rectangle(10, 10, 780, 570))
            graphics.DrawString("Raffle - Pick a number 1-20 to enter. Entry: Vantu x1.", font, Brushes.White, 25, 45)
            For number As Integer = 1 To 20
                Dim area As New Rectangle(40 + ((number - 1) Mod 5) * 135, 110 + ((number - 1) \ 5) * 75, 125, 65)
                graphics.FillRectangle(Brushes.SaddleBrown, area)
                graphics.DrawRectangle(Pens.Goldenrod, area)
                graphics.DrawString("#" & number.ToString(), font, Brushes.White, area.X + 45, area.Y + 8)
            Next
            graphics.DrawRectangle(Pens.Goldenrod, New Rectangle(280, 460, 200, 60))
            graphics.DrawString("Enter raffle", font, Brushes.White, 320, 480)
        End Using
        Return bitmap
    End Function

    Private Sub SaveOwnedRender(editor As RaffleBettingCalibrationForm)
        editor.StartPosition = FormStartPosition.Manual : editor.Location = New Point(-30000, -30000) : editor.ShowInTaskbar = False
        editor.Show() : Application.DoEvents()
        For Each size In {New Size(1180, 790), New Size(900, 650)}
            editor.Size = size : editor.PerformLayout() : Application.DoEvents()
            Dim top = Field(Of Panel)(editor, "_topPanel"), bottom = Field(Of Panel)(editor, "_bottomPanel"), picture = Field(Of PictureBox)(editor, "_picture")
            Check(picture.Top >= top.Bottom AndAlso picture.Bottom <= bottom.Top AndAlso picture.Height > 200, "Quiz-style toolbar/footer leave a usable full screenshot at both supported sizes")
            For Each stepButton In Field(Of Button())(editor, "_stepButtons")
                Check(top.ClientRectangle.Contains(stepButton.Bounds), "Every drawing step remains within the slim toolbar")
            Next
            Check(top.ClientRectangle.Contains(Field(Of ComboBox)(editor, "_language").Bounds) AndAlso top.ClientRectangle.Contains(Field(Of Button)(editor, "_fullWindow").Bounds) AndAlso top.ClientRectangle.Contains(Field(Of Label)(editor, "_status").Bounds), "Language, automatic reset and validation stay reachable in the slim extra row")
            Using rendered As New Bitmap(editor.Width, editor.Height)
                editor.DrawToBitmap(rendered, New Rectangle(Point.Empty, editor.Size))
                rendered.Save(Path.Combine(AppContext.BaseDirectory, $"raffle-overlay-editor-{size.Width}x{size.Height}.png"))
                If size.Width = 1180 Then rendered.Save(Path.Combine(AppContext.BaseDirectory, "raffle-overlay-editor.png"))
            End Using
        Next
    End Sub

    Private Iterator Function Descendants(parent As Control) As IEnumerable(Of Control)
        For Each child As Control In parent.Controls
            Yield child
            For Each descendant In Descendants(child)
                Yield descendant
            Next
        Next
    End Function
    Private Function Field(Of T)(owner As Object, name As String) As T
        Return DirectCast(owner.GetType().GetField(name, Hidden).GetValue(owner), T)
    End Function
    Private Sub CallEditor(owner As Object, name As String, ParamArray arguments As Object())
        owner.GetType().GetMethod(name, Hidden).Invoke(owner, arguments)
    End Sub
    Private Sub Check(condition As Boolean, message As String)
        If Not condition Then Throw New InvalidOperationException(message)
    End Sub
End Module
