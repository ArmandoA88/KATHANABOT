Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms
Imports TantraBot

Friend Module SessionStatisticsChecks
    Friend Sub Run(check As Action(Of Boolean, String))
        CheckIdentities(check)
        Dim stats As New SessionStatistics()
        Dim first As New GameOverview With {.Slot = 1, .Name = "River", .Running = True,
            .Window = New LauncherWindowNumbering.NumberedLauncher With {.Pid = 100, .Started = 1}}
        Dim second As New GameOverview With {.Slot = 2, .Name = "Sky", .Running = True}
        Dim games = {first, second}
        stats.Observe(games, 0)
        stats.ObserveOro(1, "River", 1000)
        stats.ObserveOro(1, "River", 1200)
        stats.ObserveOro(1, "River", Nothing)
        stats.ObserveOro(1, "River", 900)
        stats.ObserveOro(1, "River", 960)
        Dim river = stats.Characters.First()
        check(river.OroEarned.Equals(260D) AndAlso Not stats.Characters.Last().OroEarned.HasValue,
              "Only positive changes in the character's observed Oro balance count toward earnings")

        Dim progress As New ExperienceProgress
        Dim stamp As Long
        For Each value In {98, 98, 2, 99, 99, 100, 100, 0, 0, 2, 2}
            Dim before = progress.Gained
            progress.Observe(value, stamp, True, 0)
            stats.AddExperience(1, "River", progress.Gained - before)
            stamp += 500
        Next
        check(river.Experience.Equals(4L), "EXP counts the confirmed rollover from 98 to 2 without crediting an isolated bad read")
        check(stats.History.Count = 1 AndAlso stats.History(0).Detail.Contains("4 pp EXP") AndAlso stats.History(0).Detail.Contains("260 Oro"),
              "Measured EXP and Oro gains are grouped in the same character's activity history")

        first.Recovering = True
        stats.Observe(games, 120000)
        stats.Record(1, "River", SessionEvent.Death, "Jina")
        stats.Record(1, "River", SessionEvent.ReturnStarted, "Jina")
        stats.Record(1, "River", SessionEvent.Potion, "Key 1")
        stats.Record(1, "River", SessionEvent.Potion, "Key 1")
        stats.Record(1, "River", SessionEvent.ReturnCompleted, "Jina")
        stats.Record(2, "Sky", SessionEvent.ReturnFailed, "Spawn could not be verified")
        stats.Record(2, "Sky", SessionEvent.Crashed)
        stats.Record(1, "River", SessionEvent.Disconnected)
        stats.Observe(Array.Empty(Of GameOverview)(), 150000)
        check(river.FarmingMs = 120000 AndAlso river.RecoveringMs = 30000 AndAlso stats.Characters.Last().FarmingMs = 150000,
              "Recovery takes priority over farming and clocks remain independent by slot")
        check(river.Potions = 2 AndAlso river.Deaths = 1 AndAlso river.ReturnsStarted = 1 AndAlso river.ReturnsCompleted = 1 AndAlso
              river.Disconnects = 1 AndAlso stats.Characters.Last().ReturnsFailed = 1 AndAlso stats.Characters.Last().Crashes = 1,
              "Successful critical key sends, returns, pre-walk failures and connection events belong to the correct character")
        check(stats.History.First().Kind = SessionEvent.Disconnected AndAlso stats.History.First().At > DateTime.MinValue AndAlso
              stats.History.Single(Function(entry) entry.Kind = SessionEvent.Potion).Count = 2,
              "Timestamped activity is newest first and repeated critical sends are grouped")

        first.Recovering = False
        first.Window.Started = 2
        stats.Observe({first}, 220000)
        stats.ObserveOro(1, "River", 5000)
        stats.ObserveOro(1, "River", 5010)
        first.Window.Started = 3
        stats.Observe({first}, 225000)
        stats.ObserveOro(1, "River", 9000)
        stats.ObserveOro(1, "River", 0)
        stats.ObserveOro(1, "River", 5)
        check(stats.Characters.Count() = 2 AndAlso river.FarmingMs = 125000 AndAlso river.OroEarned.Equals(275D) AndAlso river.Deaths = 1,
              "Reconnects preserve the session but skip downtime and rebase Oro even when Windows reuses the process ID")
        CheckPage(stats, check)

        first.Name = "Sky"
        stats.Observe({first}, 235000)
        stats.Record(1, "Sky", SessionEvent.ReturnStarted, "Mandara")
        stats.Record(1, "Sky", SessionEvent.ReturnFailed, "Disconnected")
        stats.Record(1, "Sky", SessionEvent.Disconnected)
        Dim changed = stats.Characters.Single(Function(row) row.Slot = 1 AndAlso row.Name = "Sky")
        check(stats.Characters.Count() = 3 AndAlso changed.ReturnsFailed = 1 AndAlso changed.Crashes = 0 AndAlso
              changed.Disconnects = 1 AndAlso Not changed.Experience.HasValue AndAlso Not changed.OroEarned.HasValue,
              "Different characters in a slot and the same name on another slot keep separate totals")
        For i = 1 To SessionStatistics.HistoryLimit + 2
            stats.Record(1, "Sky", SessionEvent.Note, i.ToString())
        Next
        check(stats.History.Count = SessionStatistics.HistoryLimit AndAlso stats.History.Last().Detail = "3" AndAlso river.Deaths = 1,
              "Old history expires without changing lifetime session totals")
        stats.Reset()
        stats.Observe({first}, 245000)
        stats.ObserveOro(1, "Sky", 5000)
        check(stats.History.Count = 0 AndAlso stats.Characters.Single().FarmingMs = 0 AndAlso
              stats.Characters.Single().OroEarned.Equals(0D), "Reset starts a fresh clock and balance without stale events")
    End Sub

    Private Sub CheckIdentities(check As Action(Of Boolean, String))
        Dim stats As New SessionStatistics()
        Dim game As New GameOverview With {.Slot = 1, .Name = "Game 1", .Running = True}
        stats.Observe({game}, 0)
        stats.Record(1, "Game 1", SessionEvent.Death)
        stats.ConfirmName(1, "Game 1", "River")
        game.Name = "River"
        stats.Observe({game}, 2000)
        Dim river = stats.Characters.Single()
        check(river.Name = "River" AndAlso river.Deaths = 1 AndAlso river.FarmingMs = 2000 AndAlso
              stats.History.Single().Character Is river, "Initial verification relabels the slot's provisional time and events")
        stats.ConfirmName(1, "River", "Sky")
        stats.Record(1, "Sky", SessionEvent.Crashed)
        check(stats.Characters.Count() = 2 AndAlso river.Name = "River" AndAlso river.Crashes = 0 AndAlso
              stats.History.Last().Character Is river, "A previously verified character cannot be mistaken for a temporary nickname")
    End Sub

    Private Sub CheckPage(stats As SessionStatistics, check As Action(Of Boolean, String))
        Using font As New Font("Segoe UI", 10), host As New UserControl With {.Size = New Size(960, 660), .Font = font},
              tabs As New ModernTabControl With {.Dock = DockStyle.Fill}, page As New SessionPage(stats)
            tabs.TabPages.Add(page)
            host.Controls.Add(tabs)
            host.CreateControl()
            host.PerformLayout()
            page.RefreshStatistics()
            Dim body = DirectCast(page.Controls(0), TableLayoutPanel)
            Dim rows = DirectCast(body.GetControlFromPosition(0, 1), DataGridView)
            Dim events = DirectCast(body.GetControlFromPosition(0, 4), DataGridView)
            Dim filter = body.GetControlFromPosition(0, 0).Controls.OfType(Of ComboBox)().Single()
            check(rows.RowCount = 2 AndAlso events.RowCount = stats.History.Count AndAlso rows.Height > 80 AndAlso events.Height > 80,
                  "Session totals and activity have separate scrollable areas")
            Dim folder = Environment.GetEnvironmentVariable("NEOBOT_RENDER_CHECKS")
            If Directory.Exists(folder) Then
                Using image As New Bitmap(host.Width, host.Height)
                    host.DrawToBitmap(image, host.ClientRectangle)
                    image.Save(Path.Combine(folder, "session.png"), Imaging.ImageFormat.Png)
                End Using
            End If
            filter.SelectedIndex = 2
            check(rows.RowCount = 1 AndAlso events.RowCount = 2 AndAlso CStr(rows.Rows(0).Cells(0).Value).Contains("Sky"),
                  "Filtering a character narrows both statistics and event history")
            stats.ConfirmName(2, "Sky", "Sky")
            stats.Record(2, "Archer", SessionEvent.Death)
            page.RefreshStatistics()
            filter.SelectedItem = stats.Characters.Single(Function(row) row.Name = "Archer")
            stats.ConfirmName(2, "Archer", "Sky")
            page.RefreshStatistics()
            check(filter.Items.Count = 3 AndAlso filter.SelectedItem.ToString().Contains("Sky") AndAlso rows.RowCount = 1 AndAlso
                  events.RowCount = 3 AndAlso CStr(events.Rows(0).Cells(1).Value).Contains("Sky") AndAlso
                  stats.Characters.Last().Deaths = 1 AndAlso stats.Characters.Last().Crashes = 1,
                  "Reconnecting under a nickname merges its totals and keeps both tables filtered to the confirmed character")
        End Using
    End Sub
End Module
