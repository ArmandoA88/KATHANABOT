Imports System.Drawing
Imports System.IO
Imports System.Text.Json
Imports System.Windows.Forms
Imports TantraBot

Friend Module FarmDiagnosticChecks
    Private Const Owner As String = "ScoutOne"
    Private ReadOnly Start As New Point(288, 818)
    Private ReadOnly Wall As New Point(280, 818)
    Private ReadOnly Goal As New Point(264, 818)

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim temp = Directory.CreateTempSubdirectory("MancoDiagnostics-")
        Try
            Dim route = JinaRoute.Create().Route
            Dim log As New FarmDiagnostics(temp.FullName, "Jina", route, Owner, 1000)
            Dim client = MapNavigator.GameSize
            Dim frame As New GameTextReading With {.ClientSize = client, .CapturedArea = New Rectangle(Point.Empty, client),
                .Pixels = Enumerable.Repeat(Color.White.ToArgb(), client.Width * client.Height).ToArray()}
            log.Observe(Owner, "Jina", Start, Goal, 1100, frame)
            log.Sent(Start, Goal, New Point(529, 553), 1300, "Following the road", Wall, 0.5, 1.1)
            log.Observe(Owner, "Jina", Wall, Goal, 15900, frame)
            log.SaveAsync("Stalled", "15 second stall", 16000).GetAwaiter().GetResult()
            log.Observe(Owner, "Jina", Goal, Goal, 20000, frame)
            log.SaveAsync("Arrived", "Verified arrival", 21000).GetAwaiter().GetResult()
            Dim folder = Path.Combine(temp.FullName, "routes", "diagnostics")
            Dim reports = log.ReadReports()
            check(reports.Count = 2, "A stall and a later arrival preserve separate route snapshots")
            If reports.Count <> 2 Then Return
            Dim incident = reports.Single(Function(r) r.Outcome = "Stalled")
            Dim sent = incident.Trace.Single(Function(o) o.Click.HasValue)
            check(incident.ElapsedMs = 15000 AndAlso incident.Reason.Contains("15") AndAlso incident.Trace.Last().Position = Wall AndAlso
                  sent.Position = Start AndAlso sent.Target.Equals(Goal) AndAlso sent.Prediction.Equals(Wall) AndAlso
                  sent.AngleRadians.Equals(0.5) AndAlso sent.Scale.Equals(1.1) AndAlso sent.ElapsedMs = 300,
                  "The failed leg includes the last position, clicked pixel, target, prediction, camera and timing")
            check(incident.Screenshot <> "" AndAlso Directory.GetFiles(folder, "*.jpg").Length = 1,
                  "Only a fresh client incident retains an image")
            If incident.Screenshot <> "" Then
                Using image As New Bitmap(Path.Combine(folder, incident.Screenshot))
                    check(image.Size = client AndAlso image.GetPixel(512, 400).R > 245 AndAlso image.GetPixel(20, 700).R < 10,
                          "The saved client image keeps the ground and masks chat")
                End Using
            End If
            Dim second As New FarmDiagnostics(temp.FullName, "Jina", route, "ScoutTwo", 30000)
            second.Observe("ScoutTwo", "Jina", Wall, Goal, 30900, frame)
            second.Observe(Owner, "Jina", Start, Goal, 31000, frame)
            second.SaveAsync("Failed", "Character changed", 31100).GetAwaiter().GetResult()
            reports = second.ReadReports()
            check(reports.First().Screenshot Is Nothing AndAlso reports.First().Trace.Last().Position = Wall,
                  "A different character invalidates the image and cannot add positions to this walk")
            Dim summary = log.Analyze(reports)
            Using game As New WaypointRecoveryChecks.Game(), viewer = game.Nav.CreateRouteReport("Jina", route.ToArray(), reports, summary)
                Dim grid = viewer.Controls.OfType(Of TableLayoutPanel)().Single()
                Dim controls = grid.Controls.OfType(Of TableLayoutPanel)().Single()
                Dim picker = grid.Controls.OfType(Of ComboBox)().Single()
                Dim slider = controls.Controls.OfType(Of TrackBar)().Single()
                Dim screenshot = controls.Controls.OfType(Of Button)().Single(Function(b) b.Text = "Screenshot")
                picker.SelectedItem = reports.Single(Function(r) r.Outcome = "Stalled")
                slider.Value = 1
                check(screenshot.Enabled AndAlso slider.Maximum = incident.Trace.Length - 1 AndAlso
                      grid.Controls.OfType(Of Label)().Any(Function(c) c.Text.Contains("Predicted 280 / 818") AndAlso c.Text.Contains("Click 529 / 553")),
                      "Seeking a saved incident shows the click, prediction and available screenshot")
                picker.SelectedItem = reports.Single(Function(r) r.Outcome = "Arrived")
                check(Not screenshot.Enabled AndAlso slider.Value = slider.Maximum AndAlso game.Clicks = 0 AndAlso
                      grid.Controls.OfType(Of FarmBreadcrumbTrail)().Single().BreadcrumbCount = route.Count,
                      "Selecting a successful return redraws the trail without game input or a stale screenshot")
            End Using
            check(summary.Completed = 1 AndAlso summary.Failed = 1 AndAlso summary.Incidents = 1 AndAlso
                  summary.MeanCompletionSeconds.Equals(20.0) AndAlso summary.Hotspots.Length = 1 AndAlso
                  summary.Hotspots.First().Walks = 2 AndAlso summary.Hotspots.First().Recovered = 1 AndAlso
                  summary.Hotspots.First().Failed = 1 AndAlso Directory.GetFiles(folder, "summary-*.json").Length = 1,
                  "Same-route reports count a recovered walk once and identify the repeated trouble spot")
            Dim changed = route.ToArray()
            changed(1) = Start
            check(New FarmDiagnostics(temp.FullName, "Jina", changed, Owner, 0).ReadReports().Count = 0 AndAlso
                  New FarmDiagnostics(temp.FullName, "Other", route, Owner, 0).ReadReports().Count = 0,
                  "Replays never mix maps or previous versions of the path")
            For index = 0 To FarmDiagnostics.TraceLimit + 5
                second.Observe("ScoutTwo", "Jina", New Point(300 + index, 818), Goal, 32000 + index, frame)
            Next
            second.SaveAsync("Failed", "Stale capture", 39000).GetAwaiter().GetResult()
            Dim latest = second.ReadReports().First()
            check(latest.Trace.Length = FarmDiagnostics.TraceLimit AndAlso latest.Screenshot Is Nothing,
                  "Long walks retain a bounded trace and stale frames cannot be saved")
            File.WriteAllText(Directory.GetFiles(folder, "walk-*.json").First(), "{")
            check(log.ReadReports().Count = 3, "A damaged diagnostic does not hide other replays")
            Dim unrelated = Path.Combine(folder, "walk-notes.json")
            File.WriteAllText(unrelated, "user notes")
            For index = 1 To FarmDiagnostics.ReportLimit
                Dim name = $"walk-{New String("A"c, 64)}-{index:D21}-{Guid.NewGuid():N}"
                Dim record = Path.Combine(folder, name & ".json")
                File.WriteAllText(record, "{}")
                File.WriteAllText(Path.ChangeExtension(record, ".jpg"), "")
                File.SetLastWriteTimeUtc(record, Date.UtcNow.AddDays(-2))
            Next
            log.SaveAsync("Arrived", "Next walk", 45000).GetAwaiter().GetResult()
            check(Directory.GetFiles(folder, "walk-*.json").Length <= FarmDiagnostics.ReportLimit + 1 AndAlso
                  Directory.GetFiles(folder, "*.jpg").Length < FarmDiagnostics.ReportLimit AndAlso File.Exists(unrelated),
                  "Retention trims old diagnostic pairs without touching unrelated files")
            Dim unavailable As New FarmDiagnostics(unrelated, "Jina", route, Owner, 0)
            unavailable.SaveAsync("Failed", "Read only folder", 46000).GetAwaiter().GetResult()
            check(File.ReadAllText(unrelated) = "user notes", "An unavailable diagnostic folder never interrupts the caller")
            CheckRetention(check, Path.Combine(temp.FullName, "retention"), frame)
        Finally
            temp.Delete(recursive:=True)
        End Try
    End Sub

    Private Sub CheckRetention(check As Action(Of Boolean, String), games As String, frame As GameTextReading)
        Dim route = {Start, Wall, Goal}
        Dim folder = Path.Combine(games, "routes", "diagnostics")
        Dim active As New FarmDiagnostics(games, "Jina", route, Owner, 1000)
        active.Observe(Owner, "Jina", Start, Wall, 1100, frame)
        active.SaveAsync("Failed", "Earlier failure", 1200).GetAwaiter().GetResult()
        Dim stale = Directory.GetFiles(folder, "walk-*.json").Single()
        Dim foreign = Path.Combine(games, "routes", "other.jpg")
        File.WriteAllText(foreign, "unrelated")
        Dim earlier = active.ReadReports().Single()
        earlier.Screenshot = "..\other.jpg"
        File.WriteAllBytes(stale, JsonSerializer.SerializeToUtf8Bytes(earlier))
        check(active.ReadReports().Single().Screenshot Is Nothing, "A forged screenshot path never opens outside the report pair")

        Dim quiet As New FarmDiagnostics(games, "Another", route, "ScoutTwo", 2000)
        quiet.Observe("ScoutTwo", "Another", Wall, Goal, 2100, frame)
        quiet.SaveAsync("Failed", "Quiet account failure", 2200).GetAwaiter().GetResult()
        Dim image = quiet.ReadReports().Single().Screenshot
        Dim recovery As New FarmDiagnostics(games, "Another", route, "ScoutTwo", 3000)
        recovery.SaveAsync("Arrived", "Quiet account recovered", 3200).GetAwaiter().GetResult()
        Dim failed As New FarmDiagnostics(games, "Jina", route, Owner, 4000)
        failed.SaveAsync("Failed", "Latest failure", 4200).GetAwaiter().GetResult()

        ' Model frequent completed walks on one route without running a full
        ' archive cleanup for each synthetic observation.
        Dim template = active.ReadReports().First()
        template.Outcome = "Arrived"
        Dim prefix = Path.GetFileName(stale).Substring(0, 70)
        Dim stamp = Date.UtcNow
        For i = 1 To FarmDiagnostics.ReportLimit + 4
            template.Walk = Guid.NewGuid()
            template.RecordedUtc = stamp.AddTicks(i)
            Dim name = $"{prefix}{template.RecordedUtc:yyyyMMddHHmmssfffffff}-{Guid.NewGuid():N}.json"
            File.WriteAllBytes(Path.Combine(folder, name), JsonSerializer.SerializeToUtf8Bytes(template))
        Next
        Dim corrupt = Path.Combine(folder, $"{prefix}{stamp:yyyyMMddHHmmssfffffff}-{Guid.NewGuid():N}.json")
        File.WriteAllText(corrupt, "{")
        Dim notes = Path.Combine(folder, "walk-notes.json")
        File.WriteAllText(notes, "keep this")
        Dim latest As New FarmDiagnostics(games, "Jina", route, Owner, 5000)
        latest.SaveAsync("Arrived", "Next completed run", 5300).GetAwaiter().GetResult()
        Dim busy = latest.ReadReports(), other = quiet.ReadReports()
        check(busy.Count + other.Count = FarmDiagnostics.ReportLimit AndAlso
              Directory.GetFiles(folder, "walk-*.json").Length = FarmDiagnostics.ReportLimit + 1 AndAlso
              Not File.Exists(corrupt) AndAlso File.Exists(notes), "The shared archive holds 48 valid reports despite broken or unrelated JSON")
        check(other.Count = 2 AndAlso other.Any(Function(r) r.Outcome = "Failed") AndAlso
              other.Any(Function(r) r.Outcome = "Arrived") AndAlso image <> "" AndAlso File.Exists(Path.Combine(folder, image)),
              "An active account cannot crowd out a quieter character's last failure, image and later arrival on another map")
        check(busy.Where(Function(r) r.Outcome = "Failed").Count() = 1 AndAlso busy.Any(Function(r) r.Outcome = "Failed" AndAlso r.Reason = "Latest failure") AndAlso
              Not File.Exists(stale) AndAlso Not File.Exists(Path.ChangeExtension(stale, ".jpg")) AndAlso File.Exists(foreign),
              "Only the latest failure is protected per character, and pruning never uses a path from JSON")
    End Sub
End Module
