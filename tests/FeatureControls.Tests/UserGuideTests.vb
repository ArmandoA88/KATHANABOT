Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Runtime.CompilerServices
Imports System.Windows.Forms

Module UserGuideTests
    Public Sub Run()
        Check(UserGuideContent.Languages.Select(Function(language) language.Code).SequenceEqual({"en", "es", "tl"}), "guide languages must include English, Spanish and Tagalog")
        Dim requiredTopics = {"home", "combat", "lite", "autopot", "vision", "autoloot", "buffwatch", "support", "leveling", "maxrange", "quiz", "resu", "trade", "extras", "background", "update", "diagnostics", "betting"}
        Check(New HashSet(Of String)(UserGuideContent.Topics.Select(Function(topic) topic.Key)).SetEquals(requiredTopics), "every main feature needs a guide")
        For Each topic In UserGuideContent.Topics
            Dim bodies As New HashSet(Of String)(StringComparer.Ordinal)
            For Each language In UserGuideContent.Languages
                Dim body = topic.Body(language.Code)
                Check(Not String.IsNullOrWhiteSpace(topic.Title(language.Code)) AndAlso body.Length > 650, "missing or incomplete guide: " & topic.Key & "/" & language.Code)
                Check(bodies.Add(body), "translated guide must not repeat an English fallback: " & topic.Key)
                Check(body.Contains("Stop", StringComparison.OrdinalIgnoreCase) OrElse body.Contains("F12", StringComparison.OrdinalIgnoreCase) OrElse topic.Key = "vision" OrElse topic.Key = "extras" OrElse topic.Key = "update", "guide missing stop guidance: " & topic.Key & "/" & language.Code)
            Next
        Next
        For Each language In UserGuideContent.Languages
            Dim background = UserGuideContent.GetText("background", language.Code)
            Check(background.Contains("Combat Full") AndAlso background.Contains("OFF") AndAlso background.Contains("Game window not found") AndAlso background.Contains("Unable to capture game client"), "background recovery steps missing: " & language.Code)
            Dim extras = UserGuideContent.GetText("extras", language.Code)
            Check(extras.Contains("Shrine of Shiva") AndAlso extras.Contains("Shivablessing24") AndAlso extras.Contains("shiva's blessing activated"), "keyword defaults missing: " & language.Code)
            For Each caption In {"Download Mod Browser", "Open Mod Browser", "Mod Browser GitHub source", "Mod Browser walkthrough", "mod-browser-v1.2.0", "SHA-256", "Cancel download", "F12"}
                Check(extras.Contains(caption, StringComparison.Ordinal), "Mod Browser instructions missing " & caption & ": " & language.Code)
            Next
            Dim betting = UserGuideContent.GetText("betting", language.Code)
            For Each caption In {"Raffles", "Regular Betting", "Random", "Use my number", "Maximum Rupiahs per entry", "Calibrate Overlay", "Preview Mapping", "Use automatic detection", "Save Calibration", "Vantu", "F12"}
                Check(betting.Contains(caption, StringComparison.Ordinal), "simple entry workflow missing " & caption & ": " & language.Code)
            Next
            For Each removedCaption In {"Calibrate grid", "Total spending limit", "Allow item entry costs", "Confirmation color change", "Save areas", "THREE-AREA", "TRES ÁREAS", "tatlong regions"}
                Check(Not betting.Contains(removedCaption, StringComparison.Ordinal), "removed advanced entry setting remains in guide: " & language.Code)
            Next
            Dim searchCaption = If(language.Code = "es", "Área de búsqueda", If(language.Code = "tl", "Itakda ang Search Area", "Set Search Area"))
            Check(betting.Contains(searchCaption, StringComparison.Ordinal) AndAlso betting.Contains("Back", StringComparison.Ordinal) AndAlso betting.Contains("Cancel", StringComparison.Ordinal),
                  "one-area calibration and no recovery-click guidance missing: " & language.Code)
            Dim quiz = UserGuideContent.GetText("quiz", language.Code)
            Check(quiz.Contains("Database + random (no API)") AndAlso quiz.Contains("ChatGPT") AndAlso quiz.Contains("0%"),
                  "Quiz guide must explain the optional API-free random mode, ChatGPT key requirement and unverified history")
            Dim ownKey As String
            Dim environmentText As String
            Select Case language.Code
                Case "es"
                    ownKey = "TU PROPIA"
                    environmentText = "variables de entorno"
                Case "tl"
                    ownKey = "SARILI MONG"
                    environmentText = "environment variables"
                Case Else
                    ownKey = "YOUR OWN"
                    environmentText = "environment variables"
            End Select
            Check(quiz.Contains("Set API Key") AndAlso quiz.Contains(ownKey) AndAlso quiz.Contains("Windows") AndAlso quiz.Contains(environmentText),
                "quiz guide must explain explicitly saved personal keys and no automatic Windows/environment import: " & language.Code)
        Next
        Check(UserGuideContent.GetText("absent", "en") = UserGuideContent.GetText("home", "en"), "unknown topic must safely return first guide")
        Check(UserGuideContent.GetText("vision", "fil") = UserGuideContent.GetText("vision", "tl"), "Filipino language alias must use Tagalog guide")
        Using owner As New Form With {.ClientSize = New Size(900, 620), .ShowInTaskbar = False,
                                      .StartPosition = FormStartPosition.Manual, .Location = New Point(-30000, -30000)}
            Using view As New UserGuidesView With {.Dock = DockStyle.Fill}
                owner.Controls.Add(view)
                owner.CreateControl()
                view.CreateControl()
                owner.Show()
                Application.DoEvents()
                Check(view.SelectedTopicKey = "home" AndAlso view.SelectedLanguageCode = "en", "first guide must initialize without Form1 or external actions")
                view.SelectTopic("buffwatch")
                For Each language In UserGuideContent.Languages
                    view.SelectedLanguageCode = language.Code
                    Check(view.SelectedTopicKey = "buffwatch", "language change must preserve selected topic")
                    Check(view.GuideText.Contains(UserGuideContent.GetTopic("buffwatch").Title(language.Code)), "view must render selected localized topic")
                Next
                Dim body = DirectCast(view.Controls.Find("GuideBody", True).Single(), RichTextBox)
                Check(body.ReadOnly AndAlso body.WordWrap AndAlso Not body.DetectUrls, "help must be read-only, wrap and avoid external URL actions")
                view.SelectTopic("background")
                Dim search = DirectCast(view.Controls.Find("GuideSearch", True).Single(), TextBox)
                search.Text = "Combat Full"
                DirectCast(view.Controls.Find("GuideFindNext", True).Single(), Button).PerformClick()
                Check(body.SelectedText = "Combat Full", "find must select the troubleshooting control text")
                view.SelectTopic("unknown")
                Check(view.SelectedTopicKey = "home", "unknown selected topic must fall back safely")
                view.SelectedLanguageCode = "unknown"
                Check(view.SelectedLanguageCode = "en", "unknown language must fall back safely")
            End Using
        End Using
        CheckContextNavigationAndRender()
        Console.WriteLine("PASS: embedded English/Spanish/Tagalog guides, feature coverage, recovery instructions and owned read-only help navigation/search.")
    End Sub

    Private Sub CheckContextNavigationAndRender()
        Const instanceFlags As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
        Dim owner = RuntimeHelpers.GetUninitializedObject(GetType(Form1))
        Dim tabsType = GetType(Form1).GetField("_mainTabs", instanceFlags).FieldType
        Using host As New Form With {.ClientSize = New Size(900, 620), .ShowInTaskbar = False,
                                     .StartPosition = FormStartPosition.Manual, .Location = New Point(-30000, -30000)},
              tabs = DirectCast(Activator.CreateInstance(tabsType, True), TabControl),
              feature As New TabPage("Owned feature"),
              fill As New Panel With {.Name = "OwnedFeatureContent", .Dock = DockStyle.Fill}
            feature.Controls.Add(fill)
            tabs.Dock = DockStyle.Fill
            GetType(Form1).GetField("_mainTabs", instanceFlags).SetValue(owner, tabs)
            Dim guide = DirectCast(GetType(Form1).GetMethod("BuildUserGuidesTab", instanceFlags).Invoke(owner, Nothing), TabPage)
            tabs.TabPages.Add(feature)
            tabs.TabPages.Add(guide)
            GetType(Form1).GetMethod("AttachContextHelp", instanceFlags).Invoke(owner, {feature, "background"})
            GetType(Form1).GetMethod("AttachContextHelp", instanceFlags).Invoke(owner, {feature, "background"})
            Check(feature.Controls.Find("ContextUserGuideHost", True).Length = 1, "attaching help twice must not duplicate the navigation strip")
            host.Controls.Add(tabs)
            host.Show()
            Application.DoEvents()
            Dim context = DirectCast(feature.Controls.Find("ContextUserGuideHost", True).Single(), Panel)
            Check(fill.Top >= context.Bottom AndAlso fill.Bottom <= feature.ClientSize.Height, "context help must reserve space above Fill content rather than cover controls")
            DirectCast(feature.Controls.Find("ContextUserGuide", True).Single(), Button).PerformClick()
            Dim view = DirectCast(GetType(Form1).GetField("_userGuidesView", instanceFlags).GetValue(owner), UserGuidesView)
            Check(tabs.SelectedTab Is guide AndAlso view.SelectedTopicKey = "background", "context help must select Help and the requested feature topic")
            For Each size In {New Size(900, 620), New Size(600, 420)}
                host.ClientSize = size
                For Each selection In {("background", "en"), ("extras", "es"), ("quiz", "tl")}
                    view.SelectTopic(selection.Item1)
                    view.SelectedLanguageCode = selection.Item2
                    host.PerformLayout()
                    view.PerformLayout()
                    Application.DoEvents()
                    Dim body = view.Controls.Find("GuideBody", True).Single()
                    For Each name In {"GuideLanguage", "GuideTopic", "GuideSearch", "GuideFindNext", "GuideBody", "GuideFindStatus"}
                        Dim control = view.Controls.Find(name, True).Single()
                        Dim bounds As New Rectangle(view.PointToClient(control.PointToScreen(Point.Empty)), control.Size)
                        Check(control.Visible AndAlso bounds.Width > 0 AndAlso bounds.Height > 0 AndAlso view.ClientRectangle.Contains(bounds),
                              name & " must be fully reachable at " & size.ToString() & "; bounds=" & bounds.ToString())
                    Next
                    Check(body.Height >= 175, "help body must remain readable at compact sizes")
                    Dim findButton = view.Controls.Find("GuideFindNext", True).Single()
                    Check(findButton.Width >= TextRenderer.MeasureText(findButton.Text, findButton.Font).Width + 6, "search action text must not clip")
                    Using bitmap As New Bitmap(host.ClientSize.Width, host.ClientSize.Height)
                        host.DrawToBitmap(bitmap, New Rectangle(Point.Empty, host.ClientSize))
                        bitmap.Save(Path.Combine(AppContext.BaseDirectory, $"user-guide-{selection.Item1}-{selection.Item2}-{size.Width}x{size.Height}.png"))
                    End Using
                Next
            Next
            GetType(Form1).GetField("_mainTabs", instanceFlags).SetValue(owner, Nothing)
            GetType(Form1).GetField("_userGuideTab", instanceFlags).SetValue(owner, Nothing)
            GetType(Form1).GetField("_userGuidesView", instanceFlags).SetValue(owner, Nothing)
        End Using
    End Sub

    Private Sub Check(value As Boolean, message As String)
        If Not value Then Throw New Exception(message)
    End Sub
End Module
