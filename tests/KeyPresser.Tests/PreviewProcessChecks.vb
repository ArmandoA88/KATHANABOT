Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms
Imports TantraBot

Friend Module PreviewProcessChecks
    Private Const Checkpoint As Integer = &H8001

    Private NotInheritable Class Offscreen
        Inherits Form
        Private ReadOnly _receiver As Boolean
        Public WasActivated As Boolean

        Public Sub New(receiver As Boolean)
            _receiver = receiver
            ShowInTaskbar = False
            StartPosition = FormStartPosition.Manual
            Location = New Drawing.Point(If(receiver, -18000, -20000), -20000)
            FormBorderStyle = FormBorderStyle.None
            AutoScaleMode = AutoScaleMode.None
            ClientSize = New Size(640, 480)
        End Sub

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Protected Overrides Sub WndProc(ByRef m As Message)
            If _receiver Then
                Select Case m.Msg
                    Case &H6 ' WM_ACTIVATE
                        If (m.WParam.ToInt64() And &HFFFFL) <> 0 Then WasActivated = True
                    Case &H201, &H202, NativeMethods.WM_KEYDOWN, NativeMethods.WM_KEYUP
                        Console.WriteLine($"{m.Msg:X} {m.WParam.ToInt64()}")
                        Return
                    Case Checkpoint
                        Console.WriteLine(If(m.WParam = IntPtr.Zero, "held", "stopped"))
                        Return
                End Select
            End If
            MyBase.WndProc(m)
        End Sub
    End Class

    Friend Sub RunReceiver()
        Using window As New Offscreen(True), timeout As New System.Windows.Forms.Timer With {.Interval = 20000}
            AddHandler timeout.Tick, Sub() window.Close()
            AddHandler window.Shown, Sub()
                                         Console.WriteLine(window.Handle.ToInt64())
                                         Console.Out.Flush()
                                     End Sub
            timeout.Start()
            Application.Run(window)
            If window.WasActivated Then Console.WriteLine("activated")
        End Using
    End Sub

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim info As New ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "KeyPresser.Tests.exe"), "--preview-receiver") With {
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True}
        Using child = Process.Start(info)
            Try
                Dim line = child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult()
                Dim hwnd As New IntPtr(Long.Parse(line))
                If child.Id = Environment.ProcessId OrElse Not KeyPresserInput.IsValidTarget(hwnd, child.Id) Then Throw New IOException("Invalid preview receiver")
                Dim game As New GameOverview With {.Slot = 1, .Name = "External probe", .Window = New LauncherWindowNumbering.NumberedLauncher With {
                    .Number = 1, .Handle = hwnd, .Pid = child.Id, .Started = child.StartTime.ToUniversalTime().Ticks}}
                Using host As New Offscreen(False)
                    Dim card As New LivePreviewPage.PreviewTile(game) With {.Dock = DockStyle.Fill}
                    host.Controls.Add(card)
                    card.ShowInfo(game)
                    card.SetPreview(New Bitmap(320, 240), frameSize:=New Size(640, 480))
                    host.Show()
                    Dim box = card.ImageBounds
                    Dim center As New IntPtr(((box.Top + box.Height \ 2) << 16) Or (box.Left + box.Width \ 2))
                    NativeMethods.SendMessage(card.Handle, &H201, New IntPtr(1), center)
                    NativeMethods.SendMessage(card.Handle, NativeMethods.WM_KEYDOWN, New IntPtr(CInt(Keys.W)), New IntPtr(&H110001))
                    ' Delimit the held state in the same queue as the posted input, without sleeping.
                    Dim held = card.Controlling AndAlso card.Capture AndAlso NativeMethods.PostMessage(hwnd, Checkpoint, IntPtr.Zero, IntPtr.Zero)
                    card.StopCapture()
                    check(held AndAlso Not card.Controlling AndAlso Not card.Capture AndAlso NativeMethods.PostMessage(hwnd, Checkpoint, New IntPtr(1), IntPtr.Zero),
                          "Stopping the preview clears control and mouse capture")
                End Using
                If Not KeyPresserInput.IsValidTarget(hwnd, child.Id) OrElse Not NativeMethods.PostMessage(hwnd, &H10, IntPtr.Zero, IntPtr.Zero) OrElse
                   Not child.WaitForExit(5000) Then Throw New IOException("Preview receiver did not close")
                Dim log = child.StandardOutput.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult()
                Dim events = log.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
                check(child.ExitCode = 0 AndAlso events.SequenceEqual({"201 1", "100 87", "held", "202 0", "101 87", "stopped"}),
                      $"The background process receives left and W, then both releases without activation ({String.Join(", ", events)})")
            Finally
                If Not child.HasExited Then
                    child.Kill()
                    child.WaitForExit(5000)
                End If
            End Try
        End Using
    End Sub
End Module
