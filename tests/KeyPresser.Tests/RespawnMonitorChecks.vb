Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Threading
Imports System.Windows.Forms
Imports TantraBot

Friend Module RespawnMonitorChecks
    Private Class WarningWindow
        Inherits Form

        Public ShowWarning As Boolean = True
        Public HideDeathMessage As Boolean
        Public ReadOnly Releases As New List(Of Point)
        Private ReadOnly _picture As Bitmap

        Public Sub New(picture As Bitmap)
            _picture = picture
            Text = "NeoBot respawn monitor test"
            AutoScaleMode = AutoScaleMode.None
            FormBorderStyle = FormBorderStyle.None
            ShowInTaskbar = False
            ClientSize = New Size(640, 360)
            StartPosition = FormStartPosition.Manual
            Location = Screen.PrimaryScreen.WorkingArea.Location
            DoubleBuffered = True
        End Sub

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            e.Graphics.Clear(Color.FromArgb(42, 42, 42))
            If ShowWarning Then
                Dim left = (ClientSize.Width - _picture.Width) \ 2, top = (ClientSize.Height - _picture.Height) \ 2
                e.Graphics.DrawImageUnscaled(_picture, left, top)
                If HideDeathMessage Then e.Graphics.FillRectangle(Brushes.Black, left, top + 43, _picture.Width, 27)
            End If
            ' Give Windows Graphics Capture a fresh frame even while the warning remains unchanged.
            e.Graphics.FillRectangle(If((Environment.TickCount64 \ 50) Mod 2 = 0, Brushes.White, Brushes.Black), 2, 2, 2, 2)
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = &H202 Then
                Dim xy = m.LParam.ToInt32()
                Releases.Add(New Point(xy And &HFFFF, xy >> 16))
            End If
            MyBase.WndProc(m)
        End Sub
    End Class

    Public Sub Run(check As Action(Of Boolean, String))
        Using stream = GetType(WarningWindow).Assembly.GetManifestResourceStream("DeathDialogSample.png"),
              picture As New Bitmap(stream), game As New WarningWindow(picture), instance = Process.GetCurrentProcess()
            game.Show()
            Dim target As New LauncherWindowNumbering.NumberedLauncher With {
                .Number = 76002, .Pid = Environment.ProcessId, .Started = instance.StartTime.ToUniversalTime().Ticks, .Handle = game.Handle}
            Dim episode As New DisconnectRecovery.DeathEpisode()
            Dim deaths = 0, cleared = 0
            Dim report As Action = Sub() deaths += 1
            Dim clear As Action = Sub() cleared += 1
            Dim button As New Rectangle(game.ClientSize.Width \ 2 + 52, game.ClientSize.Height \ 2 + 28, 65, 22)
            Using monitor As New DisconnectRecovery(target, episode)
                game.HideDeathMessage = True
                PollFor(game, monitor, enabled:=True, milliseconds:=4500, reportDeath:=report)
                check(deaths = 0 AndAlso game.Releases.Count = 0, "An unrelated Aceptar button does not warn of a death or trigger a click")
                game.HideDeathMessage = False

                ' Let the confirming read finish, but do not poll to act on it until after resetting.
                Dim ready = WaitForPendingConfirmation(game, monitor)
                monitor.ResetRespawn()
                monitor.Poll(reconnect:=False, acceptParty:=False, autoRespawn:=True)
                Application.DoEvents()
                check(ready AndAlso game.Releases.Count = 0, "Reset discards a pending confirmation even if auto-respawn is immediately re-enabled")

                PollFor(game, monitor, enabled:=True, milliseconds:=12000, untilClicks:=1, reportDeath:=report)
                check(deaths = 1 AndAlso game.Releases.Count = 1 AndAlso button.Contains(game.Releases(0)) AndAlso Not monitor.Clicked,
                      "Two confirmed death readings warn and click Aceptar in the mock window while keeping its session open")
                check(Not monitor.TryMarkDeathReported(), "A map confirmation cannot repeat the same native death alert")
            End Using
            ' Stopping all clients and resuming replaces the monitor on the surviving game window.
            Using monitor As New DisconnectRecovery(target, episode)
                PollFor(game, monitor, enabled:=True, milliseconds:=7500, reportDeath:=report, reportCleared:=clear)
                check(deaths = 1 AndAlso cleared = 0 AndAlso game.Releases.Count = 1,
                      "A recreated monitor for the same window cannot repeat the warning or click on a lingering prompt")
                monitor.ResetRespawn()
                PollFor(game, monitor, enabled:=False, milliseconds:=500, reportDeath:=report)
                PollFor(game, monitor, enabled:=True, milliseconds:=4000, reportDeath:=report)
                check(deaths = 1 AndAlso game.Releases.Count = 1, "Toggling auto-respawn off and on cannot repeat an alert or click on the same warning")

                game.ShowWarning = False
                PollFor(game, monitor, enabled:=True, milliseconds:=7500, reportDeath:=report, reportCleared:=clear)
                check(cleared = 1, "Clean captures after a confirmed death report the dialog cleared exactly once")
                game.ShowWarning = True
                PollFor(game, monitor, enabled:=True, milliseconds:=12000, untilClicks:=2, reportDeath:=report)
                check(deaths = 2 AndAlso game.Releases.Count = 2 AndAlso button.Contains(game.Releases(1)),
                      "After the warning visibly clears, the next death gets its own alert and Aceptar click")
            End Using
            CheckDashboardWarnings(game, target, check)
        End Using
    End Sub

    Private Sub CheckDashboardWarnings(game As WarningWindow, target As LauncherWindowNumbering.NumberedLauncher,
                                       check As Action(Of Boolean, String))
        Const members = BindingFlags.Instance Or BindingFlags.NonPublic
        Dim directory = IO.Directory.CreateTempSubdirectory("NeoBot-death-alerts-")
        Try
            Using root As New SimpleKeyPresserForm, secondWindow As New Form(), preview As New UserControl
                Dim formType = root.GetType()
                formType.GetField("_settingsPath", members).SetValue(root, Path.Combine(directory.FullName, "settings.json"))
                formType.GetMethod("InitializeGameTabs", members).Invoke(root, Nothing)
                Dim second As New LauncherWindowNumbering.NumberedLauncher With {
                    .Number = target.Number + 1, .Pid = target.Pid, .Started = target.Started, .Handle = secondWindow.Handle}
                Dim windows As New List(Of LauncherWindowNumbering.NumberedLauncher) From {target, second}
                formType.GetMethod("SyncGameTabs", members).Invoke(root, {windows})
                Dim tabs = DirectCast(formType.GetField("_gameTabs", members).GetValue(root), TabControl)
                Dim firstGame = DirectCast(tabs.TabPages(1).Tag, SimpleKeyPresserForm)
                Dim otherGame = DirectCast(tabs.TabPages(2).Tag, SimpleKeyPresserForm)
                formType.GetField("_confirmedWindowName", members).SetValue(firstGame, "AlertOne")
                formType.GetField("_confirmedWindowName", members).SetValue(otherGame, "AlertTwo")
                Dim login = DirectCast(formType.GetField("_launcherLogin", members).GetValue(root), LauncherLoginControl)
                login.PartyInviteBox.Checked = False
                Dim respawn = DirectCast(formType.GetField("_autoRespawn", members).GetValue(firstGame), CheckBox)
                respawn.Checked = False
                For Each session In {firstGame, otherGame}
                    formType.GetField("_nextCharacterRead", members).SetValue(session, Long.MaxValue)
                    Dim keys = DirectCast(formType.GetField("_keyTable", members).GetValue(session), TableLayoutPanel)
                    keys.Controls.OfType(Of CheckBox)().Single(Function(box) box.AccessibleName = "Enable 1").Checked = True
                    keys.Controls.OfType(Of NumericUpDown)().Single(Function(interval) interval.AccessibleName = "Interval for 1 in seconds").Value = 3600
                    formType.GetMethod("StartPressing", members).Invoke(session, Nothing)
                Next
                check(CBool(formType.GetField("_running", members).GetValue(firstGame)) AndAlso
                      CBool(formType.GetField("_running", members).GetValue(otherGame)), "Two test characters start with ordinary combat profiles")

                Dim dashboard = DirectCast(formType.GetField("_accountList", members).GetValue(root), ListView)
                Dim parent = dashboard.Parent
                preview.ClientSize = New Size(950, 360)
                preview.Controls.Add(dashboard)
                preview.CreateControl()
                Dim refresh As Action = Sub() formType.GetMethod("RefreshAccountDashboard", members).Invoke(root, Nothing)
                Dim notes As Func(Of Long, String) =
                    Function(slot) dashboard.Items(slot.ToString()).SubItems(dashboard.Columns("Alerts").Index).Text
                refresh()
                Dim before = game.Releases.Count
                Dim poll = formType.GetMethod("PollGameDialogs", members)
                Dim args As Object() = {windows, New Dictionary(Of Long, String)}
                Dim timer = Stopwatch.StartNew()
                Do
                    game.Refresh()
                    Application.DoEvents()
                    poll.Invoke(root, args)
                    refresh()
                    If notes(target.Number).Contains("died", StringComparison.OrdinalIgnoreCase) Then Exit Do
                    Thread.Sleep(60)
                Loop While timer.ElapsedMilliseconds < 15000
                check(game.Releases.Count = before AndAlso notes(target.Number).Contains("died", StringComparison.OrdinalIgnoreCase) AndAlso
                      root.Text.Contains("AlertOne"), "A running game with auto-respawn off gets a named dashboard death warning without clicking Aceptar")

                otherGame.ReportCharacterDeath()
                otherGame.ReportRespawnRequested()
                formType.GetMethod("StopPressing", members).Invoke(otherGame, {"Stopped after respawn."})
                refresh()
                check(notes(second.Number).Contains("Respawn requested", StringComparison.OrdinalIgnoreCase) AndAlso
                      notes(second.Number).Contains("farming site", StringComparison.OrdinalIgnoreCase) AndAlso
                      root.Text.Contains("AlertOne") AndAlso root.Text.Contains("AlertTwo"),
                      "After respawn and Stop, both named death reminders remain visible")
                CheckRespawnEvidence(otherGame, Function() notes(second.Number), refresh, check)

                Dim firstRow = dashboard.Items(target.Number.ToString()), secondRow = dashboard.Items(second.Number.ToString())
                secondRow.Selected = True
                Application.DoEvents()
                check(notes(target.Number).Contains("died") AndAlso notes(second.Number).Contains("respawned"),
                      "Selecting a dashboard row without a click preserves both warnings")
                GameTabChecks.ClickDashboardRow(dashboard, firstRow, MouseButtons.Right)
                GameTabChecks.ClickDashboardRow(dashboard, Nothing)
                check(notes(target.Number).Contains("died") AndAlso notes(second.Number).Contains("respawned"),
                      "Right-clicks and clicks below the final row do not clear any character")
                GameTabChecks.ClickDashboardRow(dashboard, firstRow, column:=1)
                refresh()
                check(notes(target.Number) = "" AndAlso Not root.Text.Contains("AlertOne") AndAlso root.Text.Contains("AlertTwo"),
                      "One click in the Status cell clears only the clicked character, even when a different row was selected")
                Dim clear = DirectCast(formType.GetField("_acknowledgeDeath", members).GetValue(root), Button)
                firstRow.Selected = True
                respawn.Checked = True
                timer.Restart()
                Do
                    game.Refresh()
                    Application.DoEvents()
                    poll.Invoke(root, args)
                    Application.DoEvents()
                    If game.Releases.Count > before Then Exit Do
                    Thread.Sleep(60)
                Loop While timer.ElapsedMilliseconds < 12000
                refresh()
                check(game.Releases.Count = before + 1 AndAlso notes(target.Number) = "" AndAlso Not root.Text.Contains("AlertOne"),
                      "Enabling auto-respawn clicks the existing prompt without restoring the acknowledged warning")
                firstGame.ReportDeathPromptCleared()
                FeedNativeHud(firstGame, "AlertOne", alive:=True, Environment.TickCount64)
                refresh()
                check(notes(target.Number) = "", "A later healthy HUD cannot restore an acknowledged death reminder")
                otherGame.ReportReturnCompleted()
                refresh()
                check(notes(second.Number) = "" AndAlso Not root.Text.Contains("AlertTwo"),
                      "Verified automatic arrival at the farming site clears the remaining reminder")
                firstGame.ReportCharacterDeath()
                check(notes(target.Number).Contains("died") AndAlso clear.Enabled,
                      "A subsequent death raises a new warning on the already selected row")
                GameTabChecks.ClickDashboardRow(dashboard, firstRow)
                check(Not root.Text.Contains("AlertOne") AndAlso Not notes(target.Number).Contains("died"),
                      "One click on an already selected row clears its new warning immediately")
                firstGame.ReportCharacterDeath()
                GetType(Button).GetMethod("OnClick", members).Invoke(clear, {EventArgs.Empty})
                check(Not root.Text.Contains("AlertOne"), "The explicit clear button still acknowledges a selected death warning")
                parent.Controls.Add(dashboard)
            End Using
        Finally
            directory.Delete(recursive:=True)
        End Try
    End Sub

    Private Sub CheckRespawnEvidence(game As SimpleKeyPresserForm, notes As Func(Of String), refresh As Action,
                                     check As Action(Of Boolean, String))
        Dim respawned As Func(Of Boolean) = Function() notes().Contains("AlertTwo respawned", StringComparison.OrdinalIgnoreCase)
        FeedNativeHud(game, "AlertTwo", alive:=True, Environment.TickCount64)
        refresh()
        check(Not respawned(), "A successful click and healthy HUD alone cannot announce respawn while the death prompt remains")
        game.ReportDeathPromptCleared()
        Dim clearedAt = Environment.TickCount64
        SpinWait.SpinUntil(Function() Environment.TickCount64 > clearedAt, 1000)
        FeedNativeHud(game, "AlertTwo", alive:=True, clearedAt - 1000)
        refresh()
        check(Not respawned(), "A healthy HUD captured before dialog clearance cannot confirm respawn")
        FeedNativeHud(game, "OtherCharacter", alive:=True, Environment.TickCount64)
        refresh()
        check(Not respawned(), "A different character's healthy HUD cannot confirm the dead character's respawn")
        FeedNativeHud(game, "AlertTwo", alive:=False, Environment.TickCount64)
        refresh()
        check(Not respawned(), "A cleared warning and an empty HP bar still wait for the character to return alive")
        FeedNativeHud(game, "AlertTwo", alive:=True, Environment.TickCount64)
        refresh()
        check(respawned() AndAlso notes().Contains("farming site", StringComparison.OrdinalIgnoreCase),
              "A fresh positive HP bar with the same character name confirms respawn and keeps the farming reminder")
    End Sub

    Friend Sub FeedNativeHud(game As SimpleKeyPresserForm, name As String, alive As Boolean, observedAt As Long)
        Dim size As New Size(CharacterNameReader.FrameWidth, HudBarProposal.PanelHeight)
        Dim frame As New GameTextReading With {.ClientSize = size, .CapturedArea = New Rectangle(Point.Empty, size),
            .Pixels = New Integer(size.Width * size.Height - 1) {}}
        For Each marker In HudBarProposal.Markers
            frame.Pixels(marker.Y * size.Width + marker.X) = marker.Rgb
        Next
        If alive Then Array.Fill(frame.Pixels, Color.Red.ToArgb(), 23 * size.Width + 3, 164)
        Dim sample As New CharacterNameReader.HudReading With {.ObservedAt = observedAt, .CharacterName = name, .Panel = HudBarProposal.Find(frame)}
        game.GetType().GetField("_characterRead", BindingFlags.NonPublic Or BindingFlags.Instance).SetValue(game, Task.FromResult(sample))
    End Sub

    Private Function WaitForPendingConfirmation(game As WarningWindow, monitor As DisconnectRecovery) As Boolean
        Const fields As BindingFlags = BindingFlags.NonPublic Or BindingFlags.Instance
        Dim previous = GetType(DisconnectRecovery).GetField("_previous", fields)
        Dim read = GetType(DisconnectRecovery).GetField("_read", fields)
        Dim timer = Stopwatch.StartNew()
        Do
            game.Refresh()
            Application.DoEvents()
            Dim task = TryCast(read.GetValue(monitor), Task)
            If task IsNot Nothing AndAlso previous.GetValue(monitor) IsNot Nothing Then
                If task.IsCompletedSuccessfully Then Return True
            Else
                monitor.Poll(reconnect:=False, acceptParty:=False, autoRespawn:=True)
            End If
            Thread.Sleep(50)
        Loop While timer.ElapsedMilliseconds < 12000
        Return False
    End Function

    Private Sub PollFor(game As WarningWindow, monitor As DisconnectRecovery, enabled As Boolean, milliseconds As Integer,
                        Optional untilClicks As Integer = Integer.MaxValue, Optional reportDeath As Action = Nothing,
                        Optional reportCleared As Action = Nothing)
        Dim timer = Stopwatch.StartNew()
        Do
            game.Refresh()
            Application.DoEvents()
            monitor.Poll(reconnect:=False, acceptParty:=False, autoRespawn:=enabled, reportDeath:=reportDeath, reportDeathCleared:=reportCleared)
            Application.DoEvents()
            Thread.Sleep(60)
        Loop While timer.ElapsedMilliseconds < milliseconds AndAlso game.Releases.Count < untilClicks
    End Sub
End Module
