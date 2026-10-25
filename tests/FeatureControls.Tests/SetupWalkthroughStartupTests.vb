Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Runtime.CompilerServices
Imports System.Windows.Forms

Friend Module SetupWalkthroughStartupTests
    Private Const Hidden As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic

    Public Sub Run()
        StateAndResume()
        StartupHeldWithoutAppSideEffects()
        OwnedNavigationAndButton()
        Console.WriteLine("PASS: first-run walkthrough offer, private progress/resume, monotonic completion, startup hold before native work, explicit-only navigation and visible accent opener (owned offline state/UI).")
    End Sub

    Private Sub Check(value As Boolean, message As String)
        If Not value Then Throw New InvalidOperationException("Walkthrough startup: " & message)
    End Sub

    Private Sub StateAndResume()
        Dim fixtureDirectory = Path.Combine(Path.GetTempPath(), "KathanaWalkthrough_" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(fixtureDirectory)
        Dim progressFilePath = Path.Combine(fixtureDirectory, "progress.json")
        Try
            Dim store As New SetupWalkthroughStateStore(progressFilePath)
            Check(SetupWalkthroughStateStore.ShouldOfferOnFirstRun(store.Load()), "a clean installation must offer the illustrated guide")
            Dim saved As New SetupWalkthroughProgress With {.AutoShown = True, .StepIndex = 6, .StepKey = SetupWalkthroughContent.Steps(6).Key, .Language = "fil"}
            store.Save(saved)
            Dim loaded = store.Load()
            Check(Not SetupWalkthroughStateStore.ShouldOfferOnFirstRun(loaded) AndAlso loaded.StepIndex = 6 AndAlso loaded.StepKey = saved.StepKey AndAlso loaded.Language = "tl" AndAlso Not loaded.Completed,
                  "Later resumes the saved step/language without repeatedly opening on startup")
            Dim owner = RuntimeHelpers.GetUninitializedObject(GetType(Form1))
            SetField(owner, "_setupWalkthroughStore", store)
            SetField(owner, "_setupWalkthroughProgress", loaded)
            loaded.Completed = True
            Invoke(owner, "SaveWalkthroughProgress", 3, "es", False)
            Check(store.Load().Completed AndAlso store.Load().Language = "es", "reopening or browsing must never undo completed setup")
            SetField(owner, "_setupWalkthroughProgress", New SetupWalkthroughProgress With {.StepKey = SetupWalkthroughContent.Steps(9).Key, .StepIndex = 1})
            Check(CInt(Invoke(owner, "ResumeWalkthroughIndex")) = 9, "stable step keys take priority over changed catalog positions")
            File.WriteAllText(progressFilePath, "invalid-json")
            Check(SetupWalkthroughStateStore.ShouldOfferOnFirstRun(store.Load()), "corrupt progress must offer help rather than silently assume setup completed")
            File.WriteAllText(progressFilePath, "{""Version"":99,""AutoShown"":true}")
            Check(SetupWalkthroughStateStore.ShouldOfferOnFirstRun(store.Load()), "unknown progress formats must not suppress the first-run guide")
            store.Save(New SetupWalkthroughProgress With {.StepIndex = Integer.MaxValue, .Language = "invalid"})
            Check(store.Load().StepIndex = SetupWalkthroughContent.Steps.Count - 1 AndAlso store.Load().Language = "en", "progress uses bounded steps and recognized languages")
        Finally
            For Each ownedFile In Directory.EnumerateFiles(fixtureDirectory)
                File.Delete(ownedFile)
            Next
            Directory.Delete(fixtureDirectory)
        End Try
    End Sub

    Private Sub StartupHeldWithoutAppSideEffects()
        Dim owner = RuntimeHelpers.GetUninitializedObject(GetType(Form1))
        SetField(owner, "_setupWalkthroughAutoStartHeld", True)
        SetField(owner, "_launchAutoStart", Nothing)
        Invoke(owner, "AutoStartOnLaunch")
        Invoke(owner, "TryLaunchAutoStart")
        Check(GetType(Form1).GetField("_launchAutoStart", Hidden).GetValue(owner) Is Nothing,
              "the walkthrough startup gate must return before creating a scheduler, inspecting a native window or touching an engine")
    End Sub

    Private Sub OwnedNavigationAndButton()
        Dim owner = RuntimeHelpers.GetUninitializedObject(GetType(Form1))
        Dim tabsType = GetType(Form1).GetField("_mainTabs", Hidden).FieldType
        Using host As New Form With {.ClientSize = New Size(900, 620), .ShowInTaskbar = False, .StartPosition = FormStartPosition.Manual, .Location = New Point(-30000, -30000)},
              tabs = DirectCast(Activator.CreateInstance(tabsType, True), TabControl),
              home As New TabPage("Home"), vision As New TabPage("Vision"), combat As New TabPage("Combat Full"),
              scroller As New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True},
              capture As New Button With {.Text = "Capture Snapshot", .Name = "OwnedCapture", .Location = New Point(10, 850), .Size = New Size(200, 35)}
            SetField(owner, "_mainTabs", tabs)
            SetField(owner, "_dashboardTab", home)
            SetField(owner, "_visionTab", vision)
            SetField(owner, "_combatTab", combat)
            Check(Invoke(owner, "WalkthroughPage", "lite") Is combat, "the Direct KP walkthrough must open Combat Full after removing the legacy Lite tab")
            SetField(owner, "_setupWalkthroughProgress", New SetupWalkthroughProgress())
            Dim clicks = 0
            AddHandler capture.Click, Sub() clicks += 1
            scroller.Controls.Add(capture)
            vision.Controls.Add(scroller)
            tabs.TabPages.AddRange({home, vision, combat})
            tabs.Dock = DockStyle.Fill
            host.Controls.Add(tabs)
            host.Show()
            Application.DoEvents()
            Dim stepInfo As New SetupWalkthroughStep("fixture", "vision", "Capture Snapshot", "OwnedCapture", "", "Capture", "Captura", "Kunan", "Inspect only", "Solo revisar", "Suriin lamang", "Press Capture Snapshot yourself", "Pulsa Capture Snapshot", "Pindutin ang Capture Snapshot")
            Dim target = DirectCast(Invoke(owner, "NavigateWalkthroughStep", stepInfo, False), Control)
            Application.DoEvents()
            Check(target Is capture AndAlso tabs.SelectedTab Is vision AndAlso clicks = 0, "navigation selects and scrolls the setting without pressing its action")
            Dim position = scroller.PointToClient(capture.PointToScreen(Point.Empty))
            Check(position.Y >= 0 AndAlso position.Y < scroller.ClientSize.Height, "Open this setting must reveal an off-screen control")
            Using picture = DirectCast(Invoke(owner, "CaptureWalkthroughStep", stepInfo), Bitmap)
                Check(picture IsNot Nothing AndAlso clicks = 0, "illustration capture never executes the selected action")
            End Using
            Using guide As New SetupWalkthroughForm(5)
                guide.StartPosition = FormStartPosition.Manual
                guide.Location = New Point(-30000, -30000)
                guide.ShowInTaskbar = False
                guide.Show()
                Application.DoEvents()
                guide.WindowState = FormWindowState.Minimized
                SetField(owner, "_setupWalkthroughStore", New SetupWalkthroughStateStore(Path.Combine(Path.GetTempPath(), "unused-walkthrough-" & Guid.NewGuid().ToString("N") & ".json")))
                SetField(owner, "_setupWalkthroughForm", guide)
                Invoke(owner, "OpenSetupWalkthrough", "vision")
                Check(guide.CurrentStepIndex = 5 AndAlso guide.WindowState = FormWindowState.Normal AndAlso clicks = 0,
                      "returning with a feature's walkthrough button restores the existing step instead of restarting its chapter")
                SetField(owner, "_setupWalkthroughForm", Nothing)
            End Using
            Using button = DirectCast(Invoke(owner, "BuildSetupWalkthroughButton", "vision"), Button)
                Dim accent = button.BackColor
                Invoke(owner, "ApplyDarkTheme", button)
                Check(button.Text = "Setup Walkthrough" AndAlso button.AccessibleName.Contains("picture", StringComparison.OrdinalIgnoreCase) AndAlso button.BackColor = accent AndAlso button.Width >= 170,
                      "the visible walkthrough opener retains its accent and accessible purpose under the real theme")
            End Using
            SetField(owner, "_mainTabs", Nothing)
        End Using
    End Sub

    Private Sub SetField(owner As Object, name As String, value As Object)
        GetType(Form1).GetField(name, Hidden).SetValue(owner, value)
    End Sub

    Private Function Invoke(owner As Object, name As String, ParamArray arguments As Object()) As Object
        Return GetType(Form1).GetMethod(name, Hidden).Invoke(owner, arguments)
    End Function
End Module
