Imports System.Diagnostics
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports TantraBot

Friend Module BackgroundMovementChecks
    Private Class Receiver
        Inherits Form

        Public ReadOnly Presses As New List(Of Keys)
        Public ReadOnly Releases As New List(Of Keys)
        Public SystemPresses As Integer

        Public Sub New(caption As String)
            Text = caption
            ShowInTaskbar = False
            ClientSize = New Drawing.Size(240, 60)
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = NativeMethods.WM_KEYDOWN OrElse m.Msg = NativeMethods.WM_KEYUP Then
                Dim key = CType(m.WParam.ToInt32(), Keys)
                If {Keys.W, Keys.A, Keys.S, Keys.D}.Contains(key) Then
                    If m.Msg = NativeMethods.WM_KEYDOWN Then
                        Presses.Add(key)
                        If NativeMethods.GetAsyncKeyState(CInt(key)) < 0 Then
                            SystemPresses += 1
                        End If
                    Else
                        Releases.Add(key)
                    End If
                End If
            End If
            MyBase.WndProc(m)
        End Sub
    End Class

    Private Function UntilTrue(ready As Func(Of Boolean)) As Boolean
        Dim elapsed = Stopwatch.StartNew()
        Do
            Application.DoEvents()
            If ready() Then Return True
            Thread.Sleep(5)
        Loop While elapsed.ElapsedMilliseconds < 5000
        Return False
    End Function

    Friend Sub Run(check As Action(Of Boolean, String))
        Using first As New Receiver("NeoBot WASD test - first"), second As New Receiver("NeoBot WASD test - second"),
              editor As New Receiver("Unrelated foreground window"), stopWalk As New CancellationTokenSource()
            first.Show()
            second.Show()
            editor.Show()
            editor.Activate()
            Dim pid = Environment.ProcessId
            Dim foreground = NativeMethods.GetForegroundWindow()
            Dim invalid = MovementInput.PulseAsync(first.Handle, pid + 1, Keys.W, 150, stopWalk.Token, Function() True)
            check(UntilTrue(Function() invalid.IsCompleted) AndAlso invalid.Result.Status <> MovementPulseStatus.Sent AndAlso first.Presses.Count = 0,
                  "A stale window and PID pair cannot receive a movement key")
            Dim a = MovementInput.PulseAsync(first.Handle, pid, Keys.W, 450, stopWalk.Token, Function() True)
            Dim b = MovementInput.PulseAsync(second.Handle, pid, Keys.D, 300, stopWalk.Token, Function() True)
            check(UntilTrue(Function() first.Presses.Contains(Keys.W) AndAlso second.Presses.Contains(Keys.D)) AndAlso
                  first.Releases.Count = 0 AndAlso second.Releases.Count = 0 AndAlso foreground <> first.Handle AndAlso
                  foreground <> second.Handle AndAlso NativeMethods.GetForegroundWindow() = foreground,
                  "Two background walks can hold keys at once without changing the active window")
            check(UntilTrue(Function() a.IsCompleted AndAlso b.IsCompleted AndAlso first.Releases.Contains(Keys.W) AndAlso second.Releases.Contains(Keys.D)) AndAlso
                  a.Result.Status = MovementPulseStatus.Sent AndAlso b.Result.Status = MovementPulseStatus.Sent AndAlso
                  first.Presses.SequenceEqual({Keys.W}) AndAlso first.Releases.SequenceEqual({Keys.W}) AndAlso
                  second.Presses.SequenceEqual({Keys.D}) AndAlso second.Releases.SequenceEqual({Keys.D}) AndAlso
                  first.SystemPresses = 0 AndAlso second.SystemPresses = 0 AndAlso NativeMethods.GetForegroundWindow() = foreground,
                  "Each game receives its own key pair without changing system key state")

            Dim active = MovementInput.PulseAsync(first.Handle, pid, Keys.A, 1500, stopWalk.Token, Function() True)
            Dim started = UntilTrue(Function() first.Presses.Contains(Keys.A))
            stopWalk.Cancel()
            Dim canceled = MovementInput.PulseAsync(second.Handle, pid, Keys.W, 180, stopWalk.Token, Function() True)
            check(started AndAlso UntilTrue(Function() active.IsCompleted AndAlso canceled.IsCompleted AndAlso first.Releases.Contains(Keys.A)) AndAlso
                  active.IsCanceled AndAlso canceled.IsCanceled AndAlso first.Releases.SequenceEqual({Keys.W, Keys.A}) AndAlso
                  Not second.Presses.Contains(Keys.W), "Stopping releases the held key exactly once and prevents new movement")
            Dim walking = MovementInput.PulseAsync(first.Handle, pid, Keys.S, 350, CancellationToken.None, Function() True)
            started = UntilTrue(Function() first.Presses.Contains(Keys.S))
            second.Activate()
            Dim afterSwitch = NativeMethods.GetForegroundWindow()
            check(started AndAlso UntilTrue(Function() walking.IsCompleted AndAlso first.Releases.Contains(Keys.S)) AndAlso walking.Result.Status = MovementPulseStatus.Sent AndAlso
                  NativeMethods.GetForegroundWindow() = afterSwitch AndAlso Not second.Presses.Contains(Keys.S) AndAlso Not second.Releases.Contains(Keys.S) AndAlso
                  editor.Presses.Count = 0 AndAlso editor.Releases.Count = 0 AndAlso first.SystemPresses = 0,
                  "Switching apps mid-step keeps both movement messages on the original game")
            Dim stale = MovementInput.PulseAsync(first.Handle, pid, Keys.W, 120, CancellationToken.None, Function() False)
            check(UntilTrue(Function() stale.IsCompleted) AndAlso stale.Result.Status <> MovementPulseStatus.Sent AndAlso
                  NativeMethods.GetForegroundWindow() = afterSwitch AndAlso first.Presses.Count = 3,
                  "An expired navigation reading cannot steal focus or start another step")
            first.WindowState = FormWindowState.Minimized
            Application.DoEvents()
            Dim beforeRestore = NativeMethods.GetForegroundWindow()
            MovementInput.RestoreForReading(first.Handle, pid)
            check(UntilTrue(Function() Not NativeMethods.IsIconic(first.Handle)) AndAlso NativeMethods.GetForegroundWindow() = beforeRestore AndAlso beforeRestore <> first.Handle,
                  $"An armed walk restores without taking focus (before {beforeRestore}, after {NativeMethods.GetForegroundWindow()}, game {first.Handle})")
            Using chat As New TextBox()
                first.Controls.Add(chat)
                first.Activate()
                chat.Focus()
                Dim typing = MovementInput.PulseAsync(first.Handle, pid, Keys.W, 120, CancellationToken.None, Function() True)
                check(chat.Focused AndAlso UntilTrue(Function() typing.IsCompleted) AndAlso typing.Result.Status <> MovementPulseStatus.Sent AndAlso
                      chat.Text = "" AndAlso first.Presses.Count = 3, "A focused child text field cannot receive WASD movement as typed text")
                check(typing.IsCompleted AndAlso typing.Result.Message.Contains("keyboard focus") AndAlso typing.Result.Message.Contains("chat"),
                      "The movement hold explains which control needs to release keyboard focus")
            End Using
            Dim interrupted = MovementInput.PulseAsync(second.Handle, pid, Keys.A, 1500, CancellationToken.None, Function() True)
            started = UntilTrue(Function() second.Presses.Contains(Keys.A))
            second.Hide()
            check(started AndAlso UntilTrue(Function() interrupted.IsCompleted AndAlso second.Releases.Contains(Keys.A)) AndAlso
                  interrupted.Result.Status = MovementPulseStatus.Retry AndAlso interrupted.Result.Message.Contains("visible"),
                  "A game hidden mid-step releases its held key and explains the wait for visibility")
        End Using
    End Sub
End Module
