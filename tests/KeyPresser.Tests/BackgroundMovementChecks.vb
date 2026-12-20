Imports System.Drawing
Imports System.Reflection
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports TantraBot

Friend Module BackgroundMovementChecks
    Private ReadOnly SendStep As MethodInfo = GetType(MapNavigator).GetMethod("SendGroundStep", BindingFlags.Instance Or BindingFlags.NonPublic)

    Private Class Receiver
        Inherits Form

        Friend ReadOnly Messages As New List(Of Message)
        Friend OnPress As Action
        Friend OnRelease As Action
        Friend MovementKeys As Integer

        Friend Sub New()
            ShowInTaskbar = False
            StartPosition = FormStartPosition.Manual
            Location = New Point(-20000, -20000)
            AutoScaleMode = AutoScaleMode.None
            FormBorderStyle = FormBorderStyle.None
            ClientSize = MapNavigator.GameSize
        End Sub

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg >= PreviewInput.MouseMove AndAlso m.Msg <= PreviewInput.Wheel Then
                Messages.Add(m)
                If m.Msg = PreviewInput.LeftDown Then OnPress?.Invoke()
                If m.Msg = PreviewInput.LeftUp Then OnRelease?.Invoke()
                Return
            End If
            If (m.Msg = NativeMethods.WM_KEYDOWN OrElse m.Msg = NativeMethods.WM_KEYUP) AndAlso
                {Keys.W, Keys.A, Keys.S, Keys.D}.Contains(CType(m.WParam.ToInt32(), Keys)) Then MovementKeys += 1
            MyBase.WndProc(m)
        End Sub

        Friend Function OneClickAt(p As Point) As Boolean
            Return Messages.Select(Function(m) m.Msg).SequenceEqual({PreviewInput.MouseMove, PreviewInput.LeftDown, PreviewInput.LeftUp}) AndAlso
                Messages.All(Function(m) New Point(m.LParam.ToInt32()) = p AndAlso m.WParam.ToInt32() = If(m.Msg = PreviewInput.LeftDown, 1, 0))
        End Function
    End Class

    Private Function ClickGround(nav As MapNavigator, target As Point) As Task
        Return DirectCast(SendStep.Invoke(nav, New Object() {New Point(334, 826), target, Environment.TickCount64, Nothing}), Task)
    End Function

    Private Sub PumpUntil(done As Func(Of Boolean))
        Dim deadline = Environment.TickCount64 + 5000
        While Not done()
            If Environment.TickCount64 > deadline Then Throw New TimeoutException("Background movement timed out.")
            Application.DoEvents()
            Threading.Thread.Sleep(2)
        End While
        Application.DoEvents()
    End Sub

    Private Sub Complete(action As Task)
        PumpUntil(Function() action.IsCompleted)
        action.GetAwaiter().GetResult()
    End Sub

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim folder = IO.Directory.CreateTempSubdirectory("MANCO-movement-")
        Try
            Using first As New Receiver(), second As New Receiver()
                first.Show()
                second.Show()
                Application.DoEvents()
                Dim a As New LauncherWindowNumbering.NumberedLauncher With {.Number = 1, .Handle = first.Handle, .Pid = Environment.ProcessId}
                Dim b As New LauncherWindowNumbering.NumberedLauncher With {.Number = 2, .Handle = second.Handle, .Pid = Environment.ProcessId}
                Using left As New MapNavigator(a, IO.Path.Combine(folder.FullName, "map-1.json"), Function() True, Function() False),
                      right As New MapNavigator(b, IO.Path.Combine(folder.FullName, "map-2.json"), Function() True, Function() False)
                    Dim west As New Point(590, 298), east As New Point(420, 405)
                    Dim foreground = NativeMethods.GetForegroundWindow()
                    a.Pid += 1
                    Complete(ClickGround(left, west))
                    a.Pid -= 1
                    check(first.Messages.Count = 0, "A stale PID blocks even the initial ground mouse move")

                    Complete(Task.WhenAll(ClickGround(left, west), ClickGround(right, east)))
                    check(first.OneClickAt(west) AndAlso second.OneClickAt(east) AndAlso
                          foreground <> first.Handle AndAlso foreground <> second.Handle AndAlso NativeMethods.GetForegroundWindow() = foreground,
                          "Two background walks each send one matching move, press and release without taking focus")

                    first.Messages.Clear()
                    Dim pending = ClickGround(left, west)
                    left.Halt("Navigation stopped.")
                    Complete(pending)
                    check(first.Messages.Select(Function(m) m.Msg).SequenceEqual({PreviewInput.MouseMove}),
                          "Stopping after aiming cancels the pending button press")

                    first.Messages.Clear()
                    Dim held As Task = Nothing, earlyRelease = False
                    first.OnPress = Sub() left.Halt("Navigation stopped.")
                    first.OnRelease = Sub() earlyRelease = Not held.IsCompleted
                    held = ClickGround(left, west)
                    Complete(held)
                    check(earlyRelease AndAlso first.OneClickAt(west) AndAlso second.OneClickAt(east),
                          "Stopping during a press releases it immediately and exactly once in its original window")

                    first.WindowState = FormWindowState.Minimized
                    PumpUntil(Function() NativeMethods.IsIconic(first.Handle))
                    first.Messages.Clear()
                    Complete(ClickGround(left, west))
                    check(first.Messages.Count = 0, "A minimized window cannot receive a ground click")
                    Dim beforeRestore = NativeMethods.GetForegroundWindow()
                    Dim restored = MovementInput.RestoreForReading(first.Handle, a.Pid)
                    PumpUntil(Function() Not NativeMethods.IsIconic(first.Handle))
                    check(restored AndAlso beforeRestore <> first.Handle AndAlso NativeMethods.GetForegroundWindow() = beforeRestore,
                          "The window restores for fresh readings without taking focus")
                    check(first.MovementKeys = 0 AndAlso second.MovementKeys = 0, "Background movement sends no WASD presses or releases")
                End Using
            End Using
        Finally
            folder.Delete(recursive:=True)
        End Try
    End Sub
End Module
