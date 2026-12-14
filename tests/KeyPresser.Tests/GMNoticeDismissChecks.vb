Imports System.Diagnostics
Imports System.Drawing
Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Windows.Forms
Imports TantraBot

Friend Module GMNoticeDismissChecks
    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Function SetWindowPos(hwnd As IntPtr, after As IntPtr, x As Integer, y As Integer,
                                  width As Integer, height As Integer, flags As UInteger) As Boolean
    End Function

    Private Class NoticeWindow
        Inherits Form

        Public Notice As Bitmap
        Public Origin As Point
        Public HideTitle, HideButton As Boolean
        Public ReadOnly Presses As New List(Of Point)
        Public ReadOnly Releases As New List(Of Point)
        Public ReadOnly Actions As New List(Of DisconnectRecovery.DialogKind)
        Public WasActive As Boolean

        Public Sub New()
            Text = "NeoBot notice probe " & Guid.NewGuid().ToString("N")
            AutoScaleMode = AutoScaleMode.None
            FormBorderStyle = FormBorderStyle.None
            ShowInTaskbar = False
            ClientSize = MapNavigator.GameSize
            StartPosition = FormStartPosition.Manual
            Location = Screen.PrimaryScreen.WorkingArea.Location
            DoubleBuffered = True
        End Sub

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Protected Overrides ReadOnly Property CreateParams As CreateParams
            Get
                Dim style = MyBase.CreateParams
                style.ExStyle = style.ExStyle Or &H8000000 Or &H80 ' WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                Return style
            End Get
        End Property

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            e.Graphics.Clear(Color.FromArgb(42, 42, 42))
            If Notice Is Nothing Then Return
            e.Graphics.DrawImageUnscaled(Notice, Origin)
            If HideTitle Then e.Graphics.FillRectangle(Brushes.Black, Origin.X + 55, Origin.Y + 37, 56, 10)
            If HideButton Then e.Graphics.FillRectangle(Brushes.Black, Origin.X + 130, Origin.Y + 430, 64, 20)
            ' Keep capture frames fresh outside the notice.
            e.Graphics.FillRectangle(If((Environment.TickCount64 \ 50) Mod 2 = 0, Brushes.White, Brushes.Black), 990, 720, 2, 2)
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = &H6 AndAlso (m.WParam.ToInt64() And &HFFFF) <> 0 Then WasActive = True
            If m.Msg = &H201 OrElse m.Msg = &H202 Then
                Dim xy = m.LParam.ToInt32()
                Dim clicks = If(m.Msg = &H201, Presses, Releases)
                clicks.Add(New Point(xy And &HFFFF, xy >> 16))
                Return
            End If
            MyBase.WndProc(m)
        End Sub
    End Class

    Private Sub PollFor(game As NoticeWindow, monitor As DisconnectRecovery, milliseconds As Integer,
                        Optional untilClicks As Integer = Integer.MaxValue, Optional enabled As Boolean = True)
        Dim elapsed = Stopwatch.StartNew()
        Do
            game.Refresh()
            Application.DoEvents()
            Dim otherDialogs = Not game.Origin.IsEmpty
            Dim result = monitor.Poll(otherDialogs, otherDialogs, acceptNotices:=enabled)
            If result <> DisconnectRecovery.DialogKind.None Then game.Actions.Add(result)
            Application.DoEvents()
            If game.Releases.Count >= untilClicks Then Exit Do
            Thread.Sleep(50)
        Loop While elapsed.ElapsedMilliseconds < milliseconds
    End Sub

    Friend Sub Run(check As Action(Of Boolean, String))
        CheckPreference(check)
        Using stream = GetType(GMNoticeDismissChecks).Assembly.GetManifestResourceStream("GMNoticeSamples.png"),
              samples As New Bitmap(stream), button = GMNoticeButton.Create(), panel As New Bitmap(330, 466),
              game As New NoticeWindow(), cover As New NoticeWindow(), instance = Process.GetCurrentProcess()
            Dim offsets = {New Point(55, 37), Point.Empty, New Point(320, 0), New Point(0, 456), New Point(320, 456)}
            For i = 0 To offsets.Length - 1
                For y = 0 To 9
                    For x = 0 To If(i = 0, 55, 9)
                        panel.SetPixel(offsets(i).X + x, offsets(i).Y + y, samples.GetPixel(x, i * 10 + y))
                    Next
                Next
            Next
            Using g = Graphics.FromImage(panel)
                g.DrawImageUnscaled(button, 130, 430)
            End Using
            game.Notice = panel
            game.Show()
            cover.Show()
            Const keepBoundsAndFocus As UInteger = &H13UI ' SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE
            If Not SetWindowPos(cover.Handle, New IntPtr(1), 0, 0, 0, 0, keepBoundsAndFocus) OrElse
                Not SetWindowPos(game.Handle, cover.Handle, 0, 0, 0, 0, keepBoundsAndFocus) Then
                Throw New InvalidOperationException("Could not position the two test windows.")
            End If
            Application.DoEvents()
            Dim target As New LauncherWindowNumbering.NumberedLauncher With {
                .Number = 76014, .Pid = instance.Id, .Started = instance.StartTime.ToUniversalTime().Ticks, .Handle = game.Handle}
            Dim episode As New DisconnectRecovery.DeathEpisode()
            Dim first As New Point(162, 440), pixel As Color, client As Size, reason As String = Nothing
            check(Not TargetPixelCapture.TryReadClientPixel(target.Handle, target.Pid, first, pixel, client, reason),
                  "The cover obscures the test game's GM notice button")
            Using monitor As New DisconnectRecovery(target, episode)
                PollFor(game, monitor, 600, enabled:=False)
                check(game.Presses.Count = 0, "Disabled notice handling leaves a complete notice untouched")

                ' Leave the notice visible to simulate the first click being ignored.
                PollFor(game, monitor, 12000, untilClicks:=1)
                check(game.Releases.SequenceEqual({first}), "A covered GM notice receives Aceptar at 162/440")
                PollFor(game, monitor, 10000, untilClicks:=2)
                check(game.Releases.SequenceEqual({first, first}), "An ignored notice click is retried after fresh confirmation")

                game.HideTitle = True
                PollFor(game, monitor, 4500)
                check(game.Presses.Count = 2, "An unrelated ornate panel with the same Aceptar button is left alone")
                game.HideTitle = False
                game.HideButton = True
                PollFor(game, monitor, 4500)
                check(game.Presses.Count = 2, "A verified notice title without its button cannot authorize a click")

                game.HideButton = False
                game.Origin = New Point(516, 220)
                PollFor(game, monitor, 12000, untilClicks:=3)
                Dim expected = {first, first, New Point(678, 660)}
                check(game.Presses.SequenceEqual(expected) AndAlso game.Releases.SequenceEqual(expected),
                      "A new moved notice receives a complete click at its own Aceptar button")
                check(game.Actions.SequenceEqual(Enumerable.Repeat(DisconnectRecovery.DialogKind.GameNotice, 3)) AndAlso
                      Not monitor.Clicked AndAlso Not monitor.ReadyToLaunch AndAlso Not episode.Confirmed AndAlso Not episode.RespawnClicked,
                      "GM notices do not arm a reconnect or a respawn")
                check(Not game.WasActive AndAlso Not cover.WasActive AndAlso cover.Presses.Count = 0 AndAlso cover.Releases.Count = 0,
                      $"Notice clicks stay in the background game (active {game.WasActive}, cover active {cover.WasActive}, cover clicks {cover.Releases.Count})")
            End Using
        End Using
    End Sub

    Private Sub CheckPreference(check As Action(Of Boolean, String))
        Dim folder = IO.Directory.CreateTempSubdirectory("NeoBot-notices-")
        Try
            Dim file = IO.Path.Combine(folder.FullName, "settings.json")
            Using root As New SimpleKeyPresserForm()
                Const members = Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic
                Dim login = DirectCast(root.GetType().GetField("_launcherLogin", members).GetValue(root), LauncherLoginControl)
                root.GetType().GetField("_settingsPath", members).SetValue(root, file)
                check(login.GameNoticeBox.Checked AndAlso New KeyPresserSettings().DismissGameNotices, "GM notices default to automatic dismissal")
                login.GameNoticeBox.Checked = False
                root.GetType().GetMethod("SaveSettings", members).Invoke(root, Nothing)
                Dim saved = KeyPresserSettings.Load(file)
                login.GameNoticeBox.Checked = True
                login.LoadAccounts(saved)
                check(Not saved.DismissGameNotices AndAlso Not login.GameNoticeBox.Checked AndAlso
                      login.ReconnectBox.Checked AndAlso login.PartyInviteBox.Checked,
                      "The GM notice preference persists separately from party invitations and reconnect")
            End Using
        Finally
            folder.Delete(recursive:=True)
        End Try
    End Sub
End Module
