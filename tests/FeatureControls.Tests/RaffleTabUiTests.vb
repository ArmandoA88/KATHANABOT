Imports System.Collections
Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Runtime.CompilerServices
Imports System.Threading
Imports System.Windows.Forms

' Owned controls only: never construct Form1, load real ledgers, preview a game,
' arm an entry workflow or send game input.
Friend Module RaffleTabUiTests
    Private Const HiddenInstance As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Private Const AnyInstance As BindingFlags = BindingFlags.Instance Or BindingFlags.Public Or BindingFlags.NonPublic

    Public Sub Run()
        Dim owner = RuntimeHelpers.GetUninitializedObject(GetType(Form1))
        SetFormField(owner, "_applyingSettings", True)
        SetFormField(owner, "_raffleLoading", True)
        Dim session As New RaffleBettingSession()
        SetFormField(owner, "_raffleSession", session)
        SetFormField(owner, "_raffleLedgerError", "")

        Using tab = DirectCast(InvokeForm(owner, "BuildRaffleBettingTab", False), TabPage),
              host As New Form With {.ClientSize = New Size(900, 620), .ShowInTaskbar = False,
                                     .StartPosition = FormStartPosition.Manual, .Location = New Point(-30000, -30000)},
              tabs As New TabControl With {.Dock = DockStyle.Fill}
            Try
                tabs.TabPages.Add(tab)
                host.Controls.Add(tabs)
                InvokeForm(owner, "ApplyDarkTheme", tab)
                Check(Descendants(tab).OfType(Of Label)().All(Function(label) label.ForeColor.GetBrightness() > label.BackColor.GetBrightness() + 0.4F),
                      "the production theme must keep raffle instructions readable")
                host.Show()
                Application.DoEvents()
                Dim editors = FormField(Of IList)(owner, "_raffleEditors").Cast(Of Object)().ToArray()
                Dim workflowTabs = tab.Controls.Find("RaffleWorkflowTabs", True).OfType(Of TabControl)().Single()
                Check(tab.Text = "Raffles & Betting" AndAlso editors.Length = 2 AndAlso workflowTabs.TabPages.Cast(Of TabPage)().Select(Function(page) page.Text).SequenceEqual({"Raffles", "Regular Betting"}),
                      "raffles and regular betting need independent pages")
                Check(workflowTabs.DrawMode = TabDrawMode.OwnerDrawFixed, "the inner page headers must use the app's dark drawing")
                Check(EditField(Of TabPage)(editors(0), "Page") IsNot EditField(Of TabPage)(editors(1), "Page") AndAlso
                      EditField(Of PictureBox)(editors(0), "Preview") IsNot EditField(Of PictureBox)(editors(1), "Preview") AndAlso
                      EditField(Of Label)(editors(0), "Calibration") IsNot EditField(Of Label)(editors(1), "Calibration") AndAlso
                      EditField(Of Label)(editors(0), "Status") IsNot EditField(Of Label)(editors(1), "Status") AndAlso
                      EditField(Of Label)(editors(0), "PreviewStatus") IsNot EditField(Of Label)(editors(1), "PreviewStatus"), "each workflow owns its page, screenshot and information labels")
                Check(EditField(Of CheckBox)(editors(0), "Armed").Text = "Enable automatic raffles" AndAlso
                      EditField(Of CheckBox)(editors(1), "Armed").Text = "Enable regular betting", "both switches need clear independent captions")
                Check(editors.All(Function(editor) Not EditField(Of CheckBox)(editor, "Armed").Checked), "both switches must start OFF")
                Check(editors.All(Function(editor) EditField(Of NumericUpDown)(editor, "Maximum").Value = 0D), "new monetary limits permit free entries only")
                Check(editors.All(Function(editor) EditField(Of ComboBox)(editor, "NumberMode").SelectedIndex = 0 AndAlso Not EditField(Of NumericUpDown)(editor, "Number").Enabled),
                      "Random is the default; a favorite number is editable only in fixed-number mode")
                Check(editors.All(Function(editor) EditField(Of ComboBox)(editor, "NumberMode").Items.Cast(Of Object)().Select(Function(item) item.ToString()).SequenceEqual({"Random", "Use my number"})),
                      "number selection must offer the two clear modes")
                Check(editors.All(Function(editor) EditField(Of NumericUpDown)(editor, "Number").Minimum = 1D AndAlso EditField(Of NumericUpDown)(editor, "Number").Maximum = 100D),
                      "favorite numbers must stay within supported dialog ranges")
                Check(Not FormField(Of System.Windows.Forms.Timer)(owner, "_raffleTimer").Enabled, "opening the tab must not start gameplay")
                Check(FormField(Of System.Windows.Forms.Timer)(owner, "_raffleTimer").Interval = 1000, "enabled workflows use a one-second nonoverlapping scan cadence")
                Dim itemNote = tab.Controls.Find("RaffleItemFeeNote", True).OfType(Of Label)().Single()
                Check(itemNote.Visible AndAlso itemNote.Text = "Raffles may use 1 Vantu per entry; other item fees are skipped.",
                      "the simple raffle card must disclose its supported item fee")
                For Each editor In editors
                    Check(Descendants(EditField(Of TabPage)(editor, "Page")).OfType(Of Button)().Select(Function(button) button.Text).SequenceEqual({"Calibrate Overlay", "Preview Mapping"}),
                          "each independent page needs its own calibration and preview actions")
                Next
                CheckQuizStyleParity(owner, editors)

                ' Only owned controls are armed, with handlers suppressed. Loading any
                ' saved state must disarm them without erasing spending or a consumed event.
                SetFormField(owner, "_raffleLoading", True)
                For Each editor In editors
                    EditField(Of CheckBox)(editor, "Armed").Checked = True
                Next
                Check(session.Raffle.Ledger.TryReserve(40, 100, 1000) AndAlso session.RegularBet.Ledger.TryReserve(90, 100, 1000), "prepare owned spending history")
                session.Raffle.Latched = True
                Dim gate = EditField(Of RaffleBettingGate)(editors(0), "Gate")
                gate.Observe(True, True, DateTimeOffset.UtcNow)
                Check(gate.TryLatch(), "prepare an already attempted event")
                Dim previousChoice = EditField(Of Object)(editors(0), "Choice")
                Dim saved As New RaffleBettingSettings With {
                    .Raffle = MakeLegacyProfile(6, 75, False),
                    .RegularBet = MakeLegacyProfile(8, 125, True)}
                saved.Raffle.UseCalibratedAreas = True
                InvokeForm(owner, "ApplyPersistedRaffleBettingState", saved)
                Check(editors.All(Function(editor) Not EditField(Of CheckBox)(editor, "Armed").Checked) AndAlso Not FormField(Of System.Windows.Forms.Timer)(owner, "_raffleTimer").Enabled,
                      "previously enabled saved settings must never restart automatic entries")
                Check(FormField(Of RaffleBettingSession)(owner, "_raffleSession") Is session AndAlso session.Raffle.Ledger.Spent = 40 AndAlso session.RegularBet.Ledger.Spent = 90 AndAlso
                      session.Raffle.Latched AndAlso EditField(Of RaffleBettingGate)(editors(0), "Gate") Is gate AndAlso gate.IsLatched,
                      "profile loading must preserve independent spending and attempted-event state")
                Check(EditField(Of Object)(editors(0), "Choice") IsNot previousChoice, "profile loading must discard a stale random-number selection")
                Check(EditField(Of ComboBox)(editors(0), "NumberMode").SelectedIndex = 1 AndAlso EditField(Of NumericUpDown)(editors(0), "Number").Enabled AndAlso
                      EditField(Of NumericUpDown)(editors(0), "Number").Value = 6D AndAlso EditField(Of NumericUpDown)(editors(0), "Maximum").Value = 75D,
                      "a saved favorite number and its per-entry cap must be restored")
                Check(EditField(Of ComboBox)(editors(1), "NumberMode").SelectedIndex = 0 AndAlso Not EditField(Of NumericUpDown)(editors(1), "Number").Enabled AndAlso
                      EditField(Of NumericUpDown)(editors(1), "Maximum").Value = 125D,
                      "regular betting must retain its separate random choice and monetary cap")
                CheckSimpleProfile(EditField(Of RaffleBettingProfile)(editors(0), "Profile"), True)
                CheckSimpleProfile(EditField(Of RaffleBettingProfile)(editors(1), "Profile"), False)
                Check(EditField(Of RaffleBettingProfile)(editors(0), "Profile").UseCalibratedAreas AndAlso EditField(Of Label)(editors(0), "Calibration").Text.Contains("saved", StringComparison.OrdinalIgnoreCase),
                      "loading a saved overlay must preserve its areas and show the calibrated state")

                ' Settings handlers are guarded from real persistence throughout this fixture.
                Dim numberMode = EditField(Of ComboBox)(editors(0), "NumberMode")
                numberMode.SelectedIndex = 0
                Check(Not EditField(Of NumericUpDown)(editors(0), "Number").Enabled, "Random disables favorite-number editing")
                numberMode.SelectedIndex = 1
                Check(EditField(Of NumericUpDown)(editors(0), "Number").Enabled, "Use my number enables favorite-number editing")
                EditField(Of NumericUpDown)(editors(0), "Number").Value = 7
                EditField(Of NumericUpDown)(editors(0), "Maximum").Value = 456
                InvokeForm(owner, "ReadRaffleEditor", editors(0))
                Dim roundtrip = DirectCast(InvokeForm(owner, "BuildPersistedRaffleBettingState"), RaffleBettingSettings)
                Check(Not roundtrip.Raffle.RandomNumberEnabled AndAlso roundtrip.Raffle.SelectedNumber = 7 AndAlso roundtrip.Raffle.MaximumEntryCost = 456,
                      "edited favorite number and per-entry limit must roundtrip")
                Check(roundtrip.RegularBet.RandomNumberEnabled AndAlso roundtrip.RegularBet.SelectedNumber = 8 AndAlso roundtrip.RegularBet.MaximumEntryCost = 125,
                      "editing raffle settings must not alter regular betting")
                CheckSimpleProfile(roundtrip.Raffle, True)
                CheckSimpleProfile(roundtrip.RegularBet, False)
                Check(roundtrip.Raffle.UseCalibratedAreas AndAlso Not roundtrip.RegularBet.UseCalibratedAreas,
                      "calibration remains independent for each workflow when number or money preferences change")
                roundtrip.Raffle.PanelRegion.X = 99
                roundtrip.RegularBet.GridRegion.W = 99
                Check(EditField(Of RaffleBettingProfile)(editors(0), "Profile").PanelRegion.X = 10 AndAlso EditField(Of RaffleBettingProfile)(editors(1), "Profile").GridRegion.W = 360,
                      "persisted preferences must not share mutable geometry with the editor")
                CheckIndependentPreviews(owner, editors)
                CheckHelpAndScrolling(owner, tab, host, workflowTabs, editors)
            Finally
                InvokeForm(owner, "ShutdownRaffleBetting")
                SetFormField(owner, "_rafflesTab", Nothing)
                SetFormField(owner, "_raffleEditors", Nothing)
                SetFormField(owner, "_raffleSession", Nothing)
            End Try
        End Using
        Console.WriteLine("PASS: separate Quiz-style Raffles/Regular Betting pages, independently owned previews, safe settings restoration, per-entry caps and help/scroll reachability at compact sizes.")
    End Sub

    Private Sub CheckSimpleProfile(profile As RaffleBettingProfile, raffle As Boolean)
        Check(Not profile.Enabled AndAlso profile.AutomaticLayoutEnabled AndAlso profile.SessionLimit = Long.MaxValue,
              "legacy arming/calibration/session choices must normalize to the simple automatic workflow")
        Check(profile.TriggerWords = If(raffle, "raffle", "place bet") AndAlso profile.SubmitWords = If(raffle, "enter" & vbLf & "enter raffle", "place bet"),
              "each workflow must recognize only its supported dialog actions")
        If raffle Then
            Check(profile.AllowItemEntries AndAlso profile.AllowedEntryItem = "Vantu" AndAlso profile.MaximumItemEntryCount = 1 AndAlso profile.ItemSessionLimit = Long.MaxValue,
                  "simple raffles support the disclosed single-Vantu entry only")
        Else
            Check(Not profile.AllowItemEntries AndAlso profile.AllowedEntryItem = "" AndAlso profile.MaximumItemEntryCount = 0 AndAlso profile.ItemSessionLimit = 0,
                  "ordinary betting cannot inherit item-spending permission")
        End If
    End Sub

    Private Sub CheckQuizStyleParity(owner As Object, editors As Object())
        Dim quizOwner = RuntimeHelpers.GetUninitializedObject(GetType(Form1))
        SetFormField(quizOwner, "_quizSettingsLoading", True)
        SetFormField(quizOwner, "_applyingSettings", True)
        Using timer As New System.Windows.Forms.Timer(), cancellation As New CancellationTokenSource()
            SetFormField(quizOwner, "_quizScanTimer", timer)
            SetFormField(quizOwner, "_quizNoticeCancellation", cancellation)
            Dim answerType = GetType(Form1).GetField("_quizAnswerDatabase", HiddenInstance).FieldType
            SetFormField(quizOwner, "_quizAnswerDatabase", Activator.CreateInstance(answerType))
            Using quizPage = DirectCast(InvokeForm(quizOwner, "BuildQuizTab"), TabPage)
                InvokeForm(quizOwner, "ApplyDarkTheme", quizPage)
                Dim quizScroll = quizPage.Controls.OfType(Of Panel)().Single(Function(panel) panel.AutoScroll)
                Dim quizHeading = Descendants(quizPage).OfType(Of Label)().Single(Function(label) label.Text = "QUIZ & RAFFLE")
                Dim quizDescription = Descendants(quizPage).OfType(Of Label)().Single(Function(label) label.Text.StartsWith("Checks the bundled", StringComparison.Ordinal))
                Dim quizButton = Descendants(quizPage).OfType(Of Button)().Single(Function(button) button.Text = "Calibrate Overlay")
                Dim quizSettings = FormField(Of CheckBox)(quizOwner, "chkQuizSolverEnabled").Parent
                Dim quizInformation = FormField(Of Label)(quizOwner, "lblQuizCalibration").Parent
                Dim quizPreview = FormField(Of PictureBox)(quizOwner, "picQuizPreview")
                For Each editor In editors
                    Dim page = EditField(Of TabPage)(editor, "Page")
                    DirectCast(page.Parent, TabControl).SelectedTab = page
                    page.PerformLayout()
                    Application.DoEvents()
                    Dim scroll = page.Controls.OfType(Of Panel)().Single(Function(panel) panel.AutoScroll)
                    Dim heading = Descendants(page).OfType(Of Label)().Single(Function(label) label.Name.StartsWith("RaffleHeading", StringComparison.Ordinal))
                    Dim description = Descendants(page).OfType(Of Label)().Single(Function(label) label.Name.StartsWith("RaffleDescription", StringComparison.Ordinal))
                    Dim settings = page.Controls.Find("RaffleSettings" & EditField(Of RaffleBettingKind)(editor, "Kind").ToString(), True).Single()
                    Dim information = EditField(Of Label)(editor, "Calibration").Parent
                    Dim preview = EditField(Of PictureBox)(editor, "Preview")
                    Check(scroll.Padding = quizScroll.Padding AndAlso heading.Height = quizHeading.Height AndAlso heading.Font.Name = quizHeading.Font.Name AndAlso
                          heading.Font.Size = quizHeading.Font.Size AndAlso heading.Font.Style = quizHeading.Font.Style AndAlso heading.ForeColor = quizHeading.ForeColor,
                          "workflow padding and title typography must match the actual Quiz page")
                    Check(description.Height = quizDescription.Height AndAlso description.Font.Size = quizDescription.Font.Size AndAlso description.ForeColor = quizDescription.ForeColor,
                          "workflow descriptions must use Quiz typography and spacing")
                    Check(settings.Height = quizSettings.Height AndAlso settings.Padding = quizSettings.Padding AndAlso settings.Margin = quizSettings.Margin AndAlso settings.BackColor = quizSettings.BackColor,
                          "workflow settings must use the actual Quiz card dimensions and theme")
                    Check(information.Height >= quizInformation.Height AndAlso information.Padding = quizInformation.Padding AndAlso information.Margin = quizInformation.Margin AndAlso information.BackColor = quizInformation.BackColor,
                          "workflow information must share the Quiz card style and allow wrapped status text")
                    For Each button In Descendants(page).OfType(Of Button)()
                        Check(button.Size = quizButton.Size AndAlso button.Margin = quizButton.Margin AndAlso button.FlatStyle = quizButton.FlatStyle AndAlso button.BackColor = quizButton.BackColor AndAlso button.ForeColor = quizButton.ForeColor,
                              "calibration and preview actions must use actual Quiz button styling")
                    Next
                    Check(preview.Height = quizPreview.Height AndAlso preview.BackColor = quizPreview.BackColor AndAlso preview.BorderStyle = quizPreview.BorderStyle AndAlso preview.SizeMode = quizPreview.SizeMode AndAlso Not preview.TabStop,
                          "each page needs its own full-size Quiz-style read-only screenshot")
                    Check(Descendants(page).OfType(Of ComboBox)().Count() = 1 AndAlso Descendants(page).OfType(Of NumericUpDown)().Count() = 2,
                          "raffle pages should expose their own number and money controls without Quiz AI settings")
                Next
                Check(Not timer.Enabled, "building a comparison Quiz fixture must not start its scanner")
            End Using
        End Using
    End Sub

    Private Sub CheckIndependentPreviews(owner As Object, editors As Object())
        Dim first = EditField(Of PictureBox)(editors(0), "Preview")
        Dim second = EditField(Of PictureBox)(editors(1), "Preview")
        Dim firstStatus = EditField(Of Label)(editors(0), "PreviewStatus")
        Dim secondStatus = EditField(Of Label)(editors(1), "PreviewStatus")
        Dim originalSecondStatus = secondStatus.Text
        Using source As New Bitmap(640, 480)
            Using drawing = Graphics.FromImage(source)
                drawing.Clear(Color.DarkRed)
            End Using
            InvokeForm(owner, "ShowRaffleFrame", editors(0), source, EditField(Of RaffleBettingProfile)(editors(0), "Profile"), Nothing)
            Dim firstImage = DirectCast(first.Image, Bitmap)
            Check(firstImage IsNot Nothing AndAlso second.Image Is Nothing AndAlso secondStatus.Text = originalSecondStatus,
                  "updating the raffle screenshot must not change the regular-bet preview or caption")
            Dim rememberedFirstStatus = firstStatus.Text
            InvokeForm(owner, "ShowRaffleFrame", editors(1), source, EditField(Of RaffleBettingProfile)(editors(1), "Profile"), Nothing)
            Dim secondImage = DirectCast(second.Image, Bitmap)
            Check(secondImage IsNot Nothing AndAlso secondImage IsNot firstImage AndAlso first.Image Is firstImage AndAlso firstStatus.Text = rememberedFirstStatus,
                  "updating regular betting must preserve the raffle screenshot and caption")
            Dim rememberedSecondStatus = secondStatus.Text
            InvokeForm(owner, "ShowRaffleFrame", editors(0), source, EditField(Of RaffleBettingProfile)(editors(0), "Profile"), Nothing)
            Check(first.Image IsNot firstImage AndAlso IsDisposed(firstImage) AndAlso second.Image Is secondImage AndAlso Not IsDisposed(secondImage) AndAlso secondStatus.Text = rememberedSecondStatus,
                  "replacing a screenshot must dispose only that workflow's previous image")
            Check(source.GetPixel(300, 300).ToArgb() = Color.DarkRed.ToArgb(), "preview updates must keep their owned input snapshot usable")
        End Using
    End Sub

    Private Function IsDisposed(bitmap As Bitmap) As Boolean
        Try
            bitmap.GetPixel(0, 0)
            Return False
        Catch ex As ArgumentException
            Return True
        Catch ex As ObjectDisposedException
            Return True
        End Try
    End Function

    Private Sub CheckHelpAndScrolling(owner As Object, tab As TabPage, host As Form, workflowTabs As TabControl, editors As Object())
        InvokeForm(owner, "AttachContextHelp", tab, "betting")
        InvokeForm(owner, "AttachContextHelp", tab, "betting")
        Check(tab.Controls.Find("ContextUserGuideHost", True).Length = 1, "the tab needs one contextual help strip")
        Dim helpHost = DirectCast(tab.Controls.Find("ContextUserGuideHost", True).Single(), Panel)
        Dim helpButton = DirectCast(tab.Controls.Find("ContextUserGuide", True).Single(), Button)
        For Each size In {New Size(900, 620), New Size(600, 420)}
            host.ClientSize = size
            host.PerformLayout()
            tab.PerformLayout()
            Application.DoEvents()
            Check(workflowTabs.Top >= helpHost.Bottom AndAlso workflowTabs.Bottom <= tab.ClientSize.Height, "context help must stay above both workflow pages")
            Dim helpBounds = tab.RectangleToClient(helpButton.RectangleToScreen(helpButton.ClientRectangle))
            Check(helpButton.Visible AndAlso tab.ClientRectangle.Contains(helpBounds), "help must remain fully reachable at " & size.ToString())
            For Each editor In editors
                Dim page = EditField(Of TabPage)(editor, "Page")
                workflowTabs.SelectedTab = page
                Dim scroll = page.Controls.OfType(Of Panel)().Single(Function(panel) panel.AutoScroll)
                scroll.AutoScrollPosition = Point.Empty
                page.PerformLayout()
                scroll.PerformLayout()
                Application.DoEvents()
                SaveOwnedRender(host, page.Text.Replace(" ", "-").ToLowerInvariant() & "-top", size)
                For Each name In {"Armed", "NumberMode", "Number", "Maximum"}
                    CheckReachable(scroll, EditField(Of Control)(editor, name), name, size)
                Next
                For Each button In Descendants(page).OfType(Of Button)()
                    CheckReachable(scroll, button, button.Text, size)
                Next
                For Each name In {"Calibration", "Status", "PreviewStatus"}
                    CheckReachable(scroll, EditField(Of Label)(editor, name), name, size)
                Next
                Dim itemNote = page.Controls.Find("RaffleItemFeeNote", True).OfType(Of Label)().SingleOrDefault()
                If itemNote IsNot Nothing Then CheckReachable(scroll, itemNote, "Vantu fee disclosure", size)
                Dim preview = EditField(Of PictureBox)(editor, "Preview")
                scroll.ScrollControlIntoView(preview)
                Application.DoEvents()
                Dim previewBounds = scroll.RectangleToClient(preview.RectangleToScreen(preview.ClientRectangle))
                Check(preview.Visible AndAlso previewBounds.IntersectsWith(scroll.ClientRectangle), "the full-size screenshot must remain reachable at " & size.ToString())
                Check(scroll.VerticalScroll.Visible, "Quiz-size content must scroll at " & size.ToString())
                scroll.AutoScrollPosition = New Point(0, scroll.VerticalScroll.Maximum)
                Application.DoEvents()
                SaveOwnedRender(host, page.Text.Replace(" ", "-").ToLowerInvariant() & "-bottom", size)
            Next
        Next
    End Sub

    Private Sub CheckReachable(scroll As Panel, control As Control, caption As String, clientSize As Size)
        scroll.ScrollControlIntoView(control)
        Application.DoEvents()
        Dim bounds = scroll.RectangleToClient(control.RectangleToScreen(control.ClientRectangle))
        Check(control.Visible AndAlso control.Width > 45 AndAlso control.Height > 12 AndAlso scroll.ClientRectangle.Contains(New Point(bounds.Left + bounds.Width \ 2, bounds.Top + bounds.Height \ 2)),
              caption & " must be reachable by scrolling at " & clientSize.ToString())
    End Sub

    Private Sub SaveOwnedRender(host As Form, position As String, clientSize As Size)
        Using bitmap As New Bitmap(host.Width, host.Height)
            host.DrawToBitmap(bitmap, New Rectangle(Point.Empty, host.Size))
            bitmap.Save(Path.Combine(AppContext.BaseDirectory, $"raffle-tab-{position}-{clientSize.Width}x{clientSize.Height}.png"))
        End Using
    End Sub

    Private Iterator Function Descendants(parent As Control) As IEnumerable(Of Control)
        For Each child As Control In parent.Controls
            Yield child
            For Each descendant In Descendants(child)
                Yield descendant
            Next
        Next
    End Function

    Private Function MakeLegacyProfile(number As Integer, maximum As Long, random As Boolean) As RaffleBettingProfile
        Return New RaffleBettingProfile With {
            .Enabled = True, .AutomaticLayoutEnabled = False, .RandomNumberEnabled = random,
            .TriggerWords = "legacy custom event", .SubmitWords = "legacy submit", .Rows = 2, .Columns = 4,
            .SelectedNumber = number, .MaximumEntryCost = maximum, .SessionLimit = 1, .ConfirmationColorDelta = 42,
            .AllowItemEntries = True, .AllowedEntryItem = "Legacy Item", .MaximumItemEntryCount = 99, .ItemSessionLimit = 99,
            .ReferenceWidth = 640, .ReferenceHeight = 480, .PanelRegion = New RectRegion(10, 10, 620, 450),
            .GridRegion = New RectRegion(30, 80, 360, 200), .CostRegion = New RectRegion(40, 320, 100, 30),
            .SubmitRegion = New RectRegion(450, 340, 100, 45)}
    End Function

    Private Function FormField(Of T)(owner As Object, name As String) As T
        Return DirectCast(GetType(Form1).GetField(name, HiddenInstance).GetValue(owner), T)
    End Function

    Private Sub SetFormField(owner As Object, name As String, value As Object)
        GetType(Form1).GetField(name, HiddenInstance).SetValue(owner, value)
    End Sub

    Private Function EditField(Of T)(editor As Object, name As String) As T
        Return DirectCast(editor.GetType().GetField(name, AnyInstance).GetValue(editor), T)
    End Function

    Private Function InvokeForm(owner As Object, name As String, ParamArray arguments As Object()) As Object
        Return GetType(Form1).GetMethod(name, HiddenInstance).Invoke(owner, arguments)
    End Function

    Private Sub Check(condition As Boolean, message As String)
        If Not condition Then Throw New InvalidOperationException(message)
    End Sub
End Module
