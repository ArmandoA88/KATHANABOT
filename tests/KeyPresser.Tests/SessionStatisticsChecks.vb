Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot
Imports Totals = TantraBot.SessionStatistics.Totals

Friend Module SessionStatisticsChecks
    Friend Sub Run(check As Action(Of Boolean, String))
        CheckIdentities(check)
        CheckSorting(check)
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

    Private Sub CheckSorting(check As Action(Of Boolean, String))
        Dim stats As New SessionStatistics()
        stats.Record(1, "Brook", SessionEvent.Disconnected, "Cove")
        stats.Record(3, "Dale", SessionEvent.ReturnCompleted, "Hill")
        stats.Record(4, "Ash", SessionEvent.Note, "Gate")
        stats.Record(2, "Cedar", SessionEvent.Death, "Arch")
        ' Cross a year boundary so sorting the displayed month and day gives the wrong order.
        For i = 0 To stats.History.Count - 1
            stats.History(i).At = New DateTime(2026, 1, 1, 0, 0, 1).AddSeconds(-i)
        Next
        Dim brook = stats.Characters.Single(Function(row) row.Name = "Brook")
        Dim cedar = stats.Characters.Single(Function(row) row.Name = "Cedar")
        Dim dale = stats.Characters.Single(Function(row) row.Name = "Dale")
        Dim ash = stats.Characters.Single(Function(row) row.Name = "Ash")
        Dim byName = {ash, brook, cedar, dale}
        Using host As New UserControl With {.Size = New Size(1100, 660)},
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
            CheckOrder(check, events, "Local time", SortOrder.Descending, {cedar, ash, dale, brook})
            CheckSort(check, rows, "Character", SortOrder.Ascending, byName)
            CheckMetric(check, page, rows, "Farming", {ash, cedar, dale, brook}, Sub(r, n) r.FarmingMs = n * 3600000)
            CheckMetric(check, page, rows, "Recovery", {dale, brook, cedar, ash}, Sub(r, n) r.RecoveringMs = n * 3600000)
            CheckMetric(check, page, rows, "EXP gain", {cedar, ash, brook}, Sub(r, n) r.Experience = n, missing:=dale)
            CheckMetric(check, page, rows, "Oro earned", {brook, dale, ash}, Sub(r, n) r.OroEarned = n * 10D, missing:=cedar)
            CheckMetric(check, page, rows, "Potions", {brook, ash, dale, cedar}, Sub(r, n) r.Potions = n)
            CheckMetric(check, page, rows, "Deaths", {ash, dale, brook, cedar}, Sub(r, n) r.Deaths = n)
            ash.ReturnsCompleted = 2
            ash.ReturnsStarted = 20
            brook.ReturnsCompleted = 2
            brook.ReturnsStarted = 3
            cedar.ReturnsCompleted = 10
            cedar.ReturnsStarted = 10
            dale.ReturnsStarted = 1
            page.RefreshStatistics()
            CheckSort(check, rows, "Returns", SortOrder.Descending, {dale, brook, ash, cedar})
            CheckMetric(check, page, rows, "Failed", {dale, cedar, ash, brook}, Sub(r, n) r.ReturnsFailed = n)
            CheckMetric(check, page, rows, "Disconnects", {brook, cedar, ash, dale}, Sub(r, n) r.Disconnects = n)
            CheckMetric(check, page, rows, "Crashes", {cedar, ash, brook, dale}, Sub(r, n) r.Crashes = n)

            ' No history version change here. Each click must invalidate the cached event order.
            CheckSort(check, events, "Local time", SortOrder.Ascending, {brook, dale, ash, cedar})
            CheckSort(check, events, "Character", SortOrder.Ascending, byName)
            CheckSort(check, events, "Event", SortOrder.Ascending, {ash, cedar, brook, dale})
            CheckSort(check, events, "Details", SortOrder.Ascending, {cedar, brook, ash, dale})
            host.Width = 730
            host.PerformLayout()
            rows.CurrentCell = rows.Rows(0).Cells(0)
            rows.HorizontalScrollingOffset = 100
            Dim offset = rows.HorizontalScrollingOffset
            cedar.Crashes = 150
            page.RefreshStatistics()
            CheckOrder(check, rows, "Crashes", SortOrder.Ascending, {ash, brook, dale, cedar})
            check(CStr(rows.CurrentCell.Value) = cedar.ToString(), "The selected character follows its live counter to a new row")
            check(offset > 0 AndAlso rows.HorizontalScrollingOffset = offset, "A live reordering keeps the same columns in view in a narrow window")

            filter.SelectedItem = ash
            stats.Record(4, "Ash", SessionEvent.Note, "Delta")
            stats.Record(5, "Elm", SessionEvent.Note, "Bridge")
            Dim elm = stats.Characters.Last()
            elm.Crashes = 50
            page.RefreshStatistics()
            check(filter.SelectedItem Is ash AndAlso rows.RowCount = 1 AndAlso events.RowCount = 2 AndAlso
                  CStr(events.Rows(0).Cells(3).Value) = "Gate" AndAlso CStr(events.Rows(1).Cells(3).Value) = "Delta",
                  "Adding a character and a newer event preserves the selected character and sorted details")
            filter.SelectedIndex = 0
            CheckOrder(check, rows, "Crashes", SortOrder.Ascending, {ash, elm, brook, dale, cedar})
            CheckOrder(check, events, "Details", SortOrder.Descending, {dale, ash, ash, brook, elm, cedar})
            For n = 1 To 30
                stats.Record(5, "Elm", SessionEvent.Note, $"Travel {n:00}")
            Next
            page.RefreshStatistics()
            events.FirstDisplayedScrollingRowIndex = 5
            Dim anchor = events.Rows(5).Tag
            stats.Record(1, "Brook", SessionEvent.Note, "Zone")
            page.RefreshStatistics()
            check(events.Rows(events.FirstDisplayedScrollingRowIndex).Tag Is anchor,
                  "New activity keeps the same event at the top while reading sorted history")
            stats.Reset()
            page.RefreshStatistics()
            check(rows.RowCount = 0 AndAlso events.RowCount = 0, "Session reset clears both sorted tables")
        End Using
    End Sub

    Private Sub CheckMetric(check As Action(Of Boolean, String), page As SessionPage, grid As DataGridView,
                            title As String, ascending As Totals(), assign As Action(Of Totals, Long),
                            Optional missing As Totals = Nothing)
        ' Include measured zero, two digits and three digits to distinguish typed values from display strings.
        Dim values = {0L, 20L, 100L, 101L}
        For i = 0 To ascending.Length - 1
            assign(ascending(i), values(i))
        Next
        page.RefreshStatistics()
        CheckSort(check, grid, title, SortOrder.Descending, ascending, missing)
    End Sub

    Private Sub CheckSort(check As Action(Of Boolean, String), grid As DataGridView, title As String,
                          first As SortOrder, ascending As Totals(), Optional missing As Totals = Nothing)
        Dim column = grid.Columns.Cast(Of DataGridViewColumn)().Single(Function(c) c.HeaderText = title)
        Dim click = GetType(DataGridView).GetMethod("OnColumnHeaderMouseClick", BindingFlags.Instance Or BindingFlags.NonPublic)
        For Each direction In {first, If(first = SortOrder.Ascending, SortOrder.Descending, SortOrder.Ascending)}
            Dim mouse As New MouseEventArgs(MouseButtons.Left, 1, 4, 4, 0)
            click.Invoke(grid, {New DataGridViewCellMouseEventArgs(column.Index, -1, 4, 4, mouse)})
            Dim expected As IEnumerable(Of Totals) = ascending
            If direction = SortOrder.Descending Then expected = expected.Reverse()
            If missing IsNot Nothing Then expected = expected.Append(missing)
            CheckOrder(check, grid, title, direction, expected)
        Next
    End Sub

    Private Sub CheckOrder(check As Action(Of Boolean, String), grid As DataGridView, title As String,
                           direction As SortOrder, expected As IEnumerable(Of Totals))
        Dim columns = grid.Columns.Cast(Of DataGridViewColumn)()
        Dim character = columns.Single(Function(c) c.HeaderText = "Character").Index
        Dim labels = grid.Rows.Cast(Of DataGridViewRow)().Select(Function(r) CStr(r.Cells(character).Value))
        Dim glyphs = columns.All(Function(c) c.HeaderCell.SortGlyphDirection =
                                     If(c.HeaderText = title, direction, SortOrder.None))
        check(glyphs AndAlso labels.SequenceEqual(expected.Select(Function(r) r.ToString())),
              $"{grid.AccessibleName} shows the {direction} {title} order and a single matching header arrow")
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
