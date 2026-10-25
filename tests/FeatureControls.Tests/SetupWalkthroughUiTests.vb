Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Windows.Forms

' Only this guide and owned fake pictures are created. No Form1 constructor,
' game window, input simulator, HTTP request or notification sender is used.
Friend Module SetupWalkthroughUiTests
    Private Const Hidden As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic

    Public Sub Run()
        NavigationAndCompletion()
        ResumeLaterAndFailures()
        CompactLayoutsAndFallback()
        RenderRealSpanishRaffleStep()
        Console.WriteLine("PASS: modeless multilingual illustrated walkthrough, deferred picture callbacks, chapters/steps, explicit navigation, final-only completion, resume/later, compact accessible layout and owned image disposal (offline UI only).")
    End Sub

    Private Function Steps() As SetupWalkthroughStep()
        Return {
            New SetupWalkthroughStep("welcome", "home", "Home", "", "", "Welcome", "Bienvenido", "Maligayang pagdating", "Choose a language and inspect each setting before starting.", "Elige un idioma y revisa los ajustes antes de iniciar.", "Pumili ng wika at suriin ang settings bago magsimula.", "Choose a language, then press Next.", "Elige idioma y pulsa Next.", "Pumili ng wika at pindutin ang Next."),
            New SetupWalkthroughStep("vision", "vision", "Capture Snapshot", "capture", "", "Check Vision", "Revisa Vision", "Suriin ang Vision", "Open Vision and inspect the screenshot. This guide does not press the capture button. Continue only after verifying the selected character.", "Abre Vision y revisa la captura. La guía no pulsa el botón de captura. Continúa tras verificar el personaje.", "Buksan ang Vision at suriin ang screenshot. Hindi pinipindot ng gabay ang capture. Magpatuloy kapag tama ang karakter.", "Open this setting, inspect it, then reopen the walkthrough.", "Abre el ajuste, revísalo y vuelve a la guía.", "Buksan at suriin ang setting, saka bumalik sa gabay."),
            New SetupWalkthroughStep("finish", "combat", "Combat Full", "Attack", "", "Ready for a manual start", "Listo para iniciar manualmente", "Handa para sa manual start", "Finish saves your place. Starting combat remains your own action.", "Finalizar guarda tu lugar. Tú decides cuándo iniciar combate.", "Ise-save ng Finish ang progress. Ikaw pa rin ang magsisimula ng combat.", "Finish, inspect your switches, then start manually.", "Finaliza, revisa los interruptores e inicia manualmente.", "Tapusin, suriin ang toggles, saka manual na magsimula.")}
    End Function

    Private Sub NavigationAndCompletion()
        Dim pictures As New List(Of Bitmap)()
        Dim imageCalls = 0, navigationCalls = 0, helpCalls = 0
        Dim navigated As String = "", helped As String = ""
        Dim progress As New List(Of (Index As Integer, Language As String, Complete As Boolean))()
        Dim catalog = Steps()
        Using guide As New SetupWalkthroughForm(0, "en",
            Function(stepItem)
                imageCalls += 1
                Dim bitmap = Picture(stepItem.Title("en"))
                pictures.Add(bitmap)
                Return bitmap
            End Function,
            Sub(stepItem)
                navigationCalls += 1 : navigated = stepItem.Key
            End Sub,
            Sub(topic)
                helpCalls += 1 : helped = topic
            End Sub,
            Sub(index, language, complete) progress.Add((index, language, complete)), catalog)
            Check(imageCalls = 0 AndAlso progress.Count = 0 AndAlso navigationCalls = 0, "Construction defers root callbacks until its form field can be assigned")
            Check(guide.ShowInTaskbar AndAlso Not guide.TopMost AndAlso guide.CurrentStepIndex = 0 AndAlso guide.SelectedLanguageCode = "en", "The guide is modeless/taskbar-reachable and starts with the welcome language")
            ShowOwned(guide)
            Check(imageCalls = 1 AndAlso progress.Count = 1 AndAlso Not progress(0).Complete, "First display requests an illustration and records resume state only")
            Check(Field(Of Button)(guide, "_back").Enabled = False AndAlso Field(Of Button)(guide, "_next").Visible AndAlso Not Field(Of Button)(guide, "_finish").Visible, "Welcome offers Next without completion")
            Check(Field(Of ComboBox)(guide, "_chapter").Items.Count = 3 AndAlso Field(Of ComboBox)(guide, "_stepChoice").Items.Count = 3, "Chapter and step selectors expose the full catalog")
            Dim firstImage = pictures(0)
            Field(Of Button)(guide, "_next").PerformClick()
            Check(guide.CurrentStepIndex = 1 AndAlso imageCalls = 2 AndAlso navigationCalls = 0 AndAlso helpCalls = 0, "Next changes only guide content and the read-only picture callback")
            Check(Disposed(firstImage), "Replacing the illustration disposes the previous owned image")
            guide.SelectedLanguageCode = "es"
            Check(guide.CurrentStepIndex = 1 AndAlso guide.SelectedLanguageCode = "es" AndAlso Field(Of RichTextBox)(guide, "_body").Text.Contains("Abre Vision", StringComparison.Ordinal), "Spanish translates the current step without losing position")
            guide.SelectedLanguageCode = "fil"
            Check(guide.SelectedLanguageCode = "tl" AndAlso Field(Of Label)(guide, "_nextAction").Text.Contains("Buksan", StringComparison.Ordinal), "Filipino alias selects Tagalog instructions and next action")
            CallGuide(guide, "FinishClicked", Nothing, EventArgs.Empty)
            Check(Not guide.Completed AndAlso Not progress.Any(Function(value) value.Complete), "Calling Finish before the final step cannot mark completion")
            Field(Of Button)(guide, "_openSetting").PerformClick()
            Check(navigationCalls = 1 AndAlso navigated = "vision" AndAlso guide.WindowState = FormWindowState.Minimized AndAlso Not guide.Completed, "Only the explicit Open action invokes navigation and minimizes the guide")
            RestoreOwned(guide)
            Field(Of Button)(guide, "_help").PerformClick()
            Check(helpCalls = 1 AndAlso helped = "vision" AndAlso guide.WindowState = FormWindowState.Minimized, "Detailed help opens only its current help topic")
            RestoreOwned(guide)
            Field(Of ComboBox)(guide, "_chapter").SelectedIndex = 0
            Check(guide.CurrentStepIndex = 0, "Selecting a chapter goes to its first step")
            Field(Of ComboBox)(guide, "_stepChoice").SelectedIndex = 2
            Check(guide.CurrentStepIndex = 2 AndAlso Field(Of Button)(guide, "_finish").Visible AndAlso Not Field(Of Button)(guide, "_next").Visible, "The final step swaps Next for a clear Finish action")
            Field(Of Button)(guide, "_finish").PerformClick()
            Check(guide.Completed AndAlso progress.Where(Function(value) value.Complete).Count() = 1 AndAlso progress.Last().Complete, "Only explicit final Finish records completion, once")
            Check(navigationCalls = 1 AndAlso helpCalls = 1, "Completion never starts or presses any real setting")
        End Using
        Check(pictures.All(Function(bitmap) Disposed(bitmap)), "Closing the guide disposes every illustration it owned")
    End Sub

    Private Sub ResumeLaterAndFailures()
        Dim progress As New List(Of (Index As Integer, Language As String, Complete As Boolean))()
        Using guide As New SetupWalkthroughForm(1, "es", progressChanged:=Sub(index, language, complete) progress.Add((index, language, complete)), steps:=Steps())
            ShowOwned(guide)
            Check(guide.CurrentStepIndex = 1 AndAlso guide.SelectedLanguageCode = "es", "A reopened guide restores saved chapter/step and language")
            Field(Of Button)(guide, "_later").PerformClick()
            Check(Not guide.Completed AndAlso progress.Last().Index = 1 AndAlso progress.Last().Language = "es" AndAlso Not progress.Last().Complete, "Later closes while retaining resume state without completion")
        End Using
        Using guide As New SetupWalkthroughForm(999, "unknown", steps:=Steps())
            Check(guide.CurrentStepIndex = 2 AndAlso guide.SelectedLanguageCode = "en", "Invalid saved positions/languages are bounded safely")
        End Using
        Dim failProgress As Boolean = True
        Using guide As New SetupWalkthroughForm(2, "en", progressChanged:=Sub(index, language, complete)
                                                                                  If failProgress Then Throw New IOException("owned progress failure")
                                                                              End Sub, steps:=Steps())
            ShowOwned(guide)
            Field(Of Button)(guide, "_finish").PerformClick()
            Check(Not guide.Completed AndAlso Not guide.IsDisposed AndAlso guide.Visible, "Failed progress persistence cannot silently mark completion")
            failProgress = False
            Field(Of Button)(guide, "_finish").PerformClick()
            Check(guide.Completed, "Finish can be retried after the owned persistence failure clears")
        End Using
    End Sub

    Private Sub CompactLayoutsAndFallback()
        Using guide As New SetupWalkthroughForm(imageProvider:=Function(stepItem) As Bitmap
                                                                  Throw New InvalidOperationException("owned screenshot unavailable")
                                                              End Function, steps:=Steps())
            ShowOwned(guide)
            Dim picture = Field(Of PictureBox)(guide, "_picture")
            Check(picture.Image IsNot Nothing AndAlso picture.SizeMode = PictureBoxSizeMode.Zoom AndAlso Field(Of Label)(guide, "_imageStatus").Text.StartsWith("Illustration", StringComparison.Ordinal), "Capture failure produces a clearly labeled usable illustration")
            Check(Field(Of RichTextBox)(guide, "_body").ReadOnly AndAlso Not Field(Of RichTextBox)(guide, "_body").DetectUrls AndAlso Field(Of Button)(guide, "_enlarge").Enabled, "Instructions remain read-only, scrollable and enlargable without network navigation")
            For Each size In {New Size(900, 650), New Size(760, 600)}
                guide.Size = size : guide.PerformLayout() : Application.DoEvents()
                Check(picture.Height >= 120 AndAlso Field(Of RichTextBox)(guide, "_body").Height >= 60, "Compact sizes keep both illustration and instructions usable")
                For Each name In {"_language", "_chapter", "_stepChoice", "_openSetting", "_help", "_enlarge", "_back", "_next", "_later"}
                    Dim control = Field(Of Control)(guide, name)
                    Dim bounds = guide.RectangleToClient(control.RectangleToScreen(control.ClientRectangle))
                    Check(control.Visible AndAlso guide.ClientRectangle.Contains(bounds), name & " stays fully visible and keyboard reachable at " & size.ToString())
                Next
                Check(Field(Of Button)(guide, "_next").Text.Contains("&", StringComparison.Ordinal) AndAlso guide.AcceptButton Is Field(Of Button)(guide, "_next"), "Next supports a keyboard mnemonic and default Enter action")
                Using bitmap As New Bitmap(guide.Width, guide.Height)
                    guide.DrawToBitmap(bitmap, New Rectangle(Point.Empty, guide.Size))
                    bitmap.Save(Path.Combine(AppContext.BaseDirectory, $"setup-walkthrough-{size.Width}x{size.Height}.png"))
                End Using
            Next
        End Using
    End Sub

    Private Function Picture(title As String) As Bitmap
        Dim bitmap As New Bitmap(1000, 520)
        Using drawing = Graphics.FromImage(bitmap), font As New Font("Segoe UI", 20, FontStyle.Bold), border As New Pen(Color.Gold, 5)
            drawing.Clear(Color.FromArgb(15, 21, 38))
            drawing.DrawString("Owned settings illustration: " & title, font, Brushes.White, New RectangleF(35, 30, 900, 100))
            drawing.DrawRectangle(border, 45, 160, 860, 200)
            drawing.DrawString("1  Inspect this setting", font, Brushes.LightSkyBlue, 80, 215)
        End Using
        Return bitmap
    End Function

    Private Sub RenderRealSpanishRaffleStep()
        Dim index = SetupWalkthroughContent.Steps.ToList().FindIndex(Function(stepItem) stepItem.Key = "raffle-calibration")
        If index < 0 Then Throw New InvalidOperationException("The real catalog needs its raffle calibration step.")
        Using guide As New SetupWalkthroughForm(index, "es", imageProvider:=Function(stepItem) Picture(stepItem.Title("es")), navigation:=Sub(stepItem) GC.KeepAlive(stepItem), deepHelp:=Sub(topic) GC.KeepAlive(topic))
            ShowOwned(guide)
            guide.Size = New Size(900, 650) : guide.PerformLayout() : Application.DoEvents()
            Using bitmap As New Bitmap(guide.Width, guide.Height)
                guide.DrawToBitmap(bitmap, New Rectangle(Point.Empty, guide.Size))
                bitmap.Save(Path.Combine(AppContext.BaseDirectory, "setup-walkthrough-raffle-es-900x650.png"))
            End Using
        End Using
    End Sub

    Private Function Disposed(bitmap As Bitmap) As Boolean
        Try
            bitmap.GetPixel(0, 0)
            Return False
        Catch ex As ArgumentException
            Return True
        Catch ex As ObjectDisposedException
            Return True
        End Try
    End Function

    Private Sub ShowOwned(guide As Form)
        guide.StartPosition = FormStartPosition.Manual : guide.Location = New Point(-30000, -30000) : guide.ShowInTaskbar = False
        guide.Show() : Application.DoEvents()
    End Sub
    Private Sub RestoreOwned(guide As Form)
        guide.WindowState = FormWindowState.Normal : guide.Location = New Point(-30000, -30000) : Application.DoEvents()
    End Sub
    Private Function Field(Of T)(owner As Object, name As String) As T
        Return DirectCast(owner.GetType().GetField(name, Hidden).GetValue(owner), T)
    End Function
    Private Sub CallGuide(owner As Object, name As String, ParamArray arguments As Object())
        owner.GetType().GetMethod(name, Hidden).Invoke(owner, arguments)
    End Sub
    Private Sub Check(condition As Boolean, message As String)
        If Not condition Then Throw New InvalidOperationException(message)
    End Sub
End Module
