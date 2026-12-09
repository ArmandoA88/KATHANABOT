Imports System.Diagnostics
Imports System.Drawing
Imports System.Reflection
Imports System.Threading
Imports System.Windows.Forms
Imports TantraBot

Friend Module RespawnMonitorChecks
    Private Class WarningWindow
        Inherits Form

        Public ShowWarning As Boolean = True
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
                e.Graphics.DrawImageUnscaled(_picture, (ClientSize.Width - _picture.Width) \ 2, (ClientSize.Height - _picture.Height) \ 2)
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
            Using monitor As New DisconnectRecovery(target)
                PollFor(game, monitor, enabled:=False, milliseconds:=3500)
                check(game.Releases.Count = 0, "Disabled auto-respawn leaves the death warning visible")

                ' Let the confirming read finish, but do not poll to act on it until after resetting.
                Dim ready = WaitForPendingConfirmation(game, monitor)
                monitor.ResetRespawn()
                monitor.Poll(reconnect:=False, acceptParty:=False, autoRespawn:=True)
                Application.DoEvents()
                check(ready AndAlso game.Releases.Count = 0, "Reset discards a pending confirmation even if auto-respawn is immediately re-enabled")

                PollFor(game, monitor, enabled:=True, milliseconds:=12000, untilClicks:=1)
                Dim button As New Rectangle(game.ClientSize.Width \ 2 + 52, game.ClientSize.Height \ 2 + 28, 65, 22)
                check(game.Releases.Count = 1 AndAlso button.Contains(game.Releases(0)) AndAlso Not monitor.Clicked,
                      "Two confirmed death readings click Aceptar in the mock window and keep its session open")
                PollFor(game, monitor, enabled:=True, milliseconds:=7500)
                check(game.Releases.Count = 1, "A lingering death warning receives only one click")
                monitor.ResetRespawn()
                PollFor(game, monitor, enabled:=False, milliseconds:=500)
                PollFor(game, monitor, enabled:=True, milliseconds:=4000)
                check(game.Releases.Count = 1, "Toggling auto-respawn off and on cannot repeat a click on the same warning")

                game.ShowWarning = False
                PollFor(game, monitor, enabled:=True, milliseconds:=7500)
                game.ShowWarning = True
                PollFor(game, monitor, enabled:=True, milliseconds:=12000, untilClicks:=2)
                check(game.Releases.Count = 2 AndAlso button.Contains(game.Releases(1)),
                      "After the warning visibly clears, the next death gets its own Aceptar click")
            End Using
        End Using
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
                        Optional untilClicks As Integer = Integer.MaxValue)
        Dim timer = Stopwatch.StartNew()
        Do
            game.Refresh()
            Application.DoEvents()
            monitor.Poll(reconnect:=False, acceptParty:=False, autoRespawn:=enabled)
            Application.DoEvents()
            Thread.Sleep(60)
        Loop While timer.ElapsedMilliseconds < milliseconds AndAlso game.Releases.Count < untilClicks
    End Sub
End Module
