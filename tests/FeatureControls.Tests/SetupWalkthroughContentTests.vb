Friend Module SetupWalkthroughContentTests
    Public Sub Run()
        Dim steps = SetupWalkthroughContent.Steps
        Check(steps.Count >= 40 AndAlso steps.Count <= 60, "walkthrough must provide complete but navigable setting coverage")
        Check(steps.First().Key = "startup-held" AndAlso steps.Last().Key = "ready-manual-start", "walkthrough must begin stopped and end with an explicit manual start")
        Check(steps.Select(Function(item) item.Key).Distinct(StringComparer.Ordinal).Count() = steps.Count, "walkthrough keys must be unique for navigation")
        Check(New HashSet(Of String)(steps.Select(Function(item) item.TopicKey)).SetEquals(UserGuideContent.Topics.Select(Function(topic) topic.Key)), "walkthrough must cover every available help topic")
        Check(SetupWalkthroughContent.Languages.Select(Function(language) language.Code).SequenceEqual({"en", "es", "tl"}), "walkthrough must provide English, Spanish and Tagalog")
        For Each item In steps
            Check(Not String.IsNullOrWhiteSpace(item.TargetCaption), "each step needs a setting caption to identify its picture")
            Check({"", "raffle", "bet"}.Contains(item.WorkflowKind), "workflow routing must be explicit and recognized")
            For Each language In SetupWalkthroughContent.Languages
                Check(Not String.IsNullOrWhiteSpace(item.Title(language.Code)) AndAlso item.Body(language.Code).Length >= 100 AndAlso item.NextAction(language.Code).Length >= 12,
                      "missing practical translated instructions: " & item.Key & "/" & language.Code)
                Check(item.Title("unknown") = item.Title("en") AndAlso item.Body("fil") = item.Body("tl"), "language fallbacks must match the help catalog")
            Next
            Check(item.Body("en") <> item.Body("es") AndAlso item.Body("en") <> item.Body("tl"), "translated step bodies must not fall back to English")
            If item.TargetControlName.Length > 0 Then
                Dim field = GetType(Form1).GetField(item.TargetControlName, Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic)
                Check(field IsNot Nothing AndAlso GetType(System.Windows.Forms.Control).IsAssignableFrom(field.FieldType),
                      "walkthrough target must be an actual private Form1 Control field: " & item.Key)
            End If
        Next
        For Each binding In {
            ("select-game", "vision", "lstProcessWindows"), ("profiles", "combat", "btnProfiles"),
            ("final-save", "combat", "btnProfiles"), ("vision-health", "vision", "dgvRegions"),
            ("vision-target", "vision", "dgvRegions"), ("vision-messages", "vision", "dgvRegions"),
            ("combat-actions", "combat", "dgvCombat"), ("autopot-thresholds", "combat", "dgvCombat"),
            ("save-and-stop", "combat", "btnStopBot"), ("direct-kp", "combat", "_directKpButton"),
            ("loot-after-kill", "combat", "btnLootAfterKill"), ("notification-test", "autopot", "txtNtfyTopic"),
            ("extras-mod-browser-download", "extras", "_extrasModBrowserDownload"), ("extras-mod-browser-open", "extras", "_extrasModBrowserOpen"),
            ("quiz-database", "quiz", "chkQuizDatabaseRandomMode")}
            Dim item = steps.Single(Function(stepInfo) stepInfo.Key = binding.Item1)
            Check(item.TopicKey = binding.Item2 AndAlso item.TargetControlName = binding.Item3,
                  "critical setup target must open the page that actually owns its control: " & binding.Item1)
        Next
        For Each language In SetupWalkthroughContent.Languages
            Dim finish = steps.Last().Body(language.Code)
            Check(finish.Contains("Attack") AndAlso finish.Contains("F12") AndAlso finish.Contains("Stop Bot"), "finishing must explain a manual start and stop controls")
            Dim keyStep = steps.Single(Function(item) item.Key = "quiz-own-key")
            Dim databaseStep = steps.Single(Function(item) item.Key = "quiz-database")
            Check(databaseStep.TargetCaption = "Database + random (no API)" AndAlso databaseStep.Body(language.Code).Contains("ChatGPT") AndAlso databaseStep.Body(language.Code).Contains("0%"),
                  "Quiz picture step must identify the offline toggle and explain random results")
            Check(keyStep.TargetCaption = "Set API Key" AndAlso keyStep.Body(language.Code).Contains("Windows"), "Quiz key step must route to explicit entry and explain isolation")
            Check(steps.Single(Function(item) item.Key = "raffle-settings").WorkflowKind = "raffle" AndAlso
                  steps.Single(Function(item) item.Key = "bet-settings").WorkflowKind = "bet", "the two entry pages need independent picture/navigation routes")
            Check(steps.Single(Function(item) item.Key = "notification-test").Body(language.Code).Contains("ntfy"), "notification subscription needs exact destination guidance")
            Dim raffleCalibration = steps.Single(Function(item) item.Key = "raffle-calibration")
            Dim searchCaption = If(language.Code = "es", "Área de búsqueda", If(language.Code = "tl", "Itakda ang Search Area", "Set Search Area"))
            Check(raffleCalibration.Body(language.Code).Contains(searchCaption, StringComparison.Ordinal), "walkthrough must use the current one-area calibration control")
            Dim bettingCapture = steps.Single(Function(item) item.Key = "bet-calibration-preview").Body(language.Code)
            Check(bettingCapture.Contains("Back", StringComparison.Ordinal) AndAlso bettingCapture.Contains("Cancel", StringComparison.Ordinal), "walkthrough must explain that movement cannot trigger recovery clicks")
        Next
        Console.WriteLine("PASS: 56-step localized walkthrough covers every feature, Mod Browser download/open, independent entry pages, private Quiz keys, explicit tests and manual start/stop guidance.")
    End Sub

    Private Sub Check(value As Boolean, message As String)
        If Not value Then Throw New InvalidOperationException(message)
    End Sub
End Module
