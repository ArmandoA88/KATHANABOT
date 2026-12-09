Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Windows.Forms
Imports TantraBot

Friend Module DisconnectChecks
    Private Const Members As BindingFlags = BindingFlags.NonPublic Or BindingFlags.Instance
    Private Const Slot As Long = 76001

    <DllImport("user32.dll", EntryPoint:="CreateWindowExW", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Function CreateWindowEx(styles As Integer, className As String, title As String, windowStyle As UInteger,
                                    x As Integer, y As Integer, width As Integer, height As Integer,
                                    parent As IntPtr, id As IntPtr, instance As IntPtr, data As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Function DestroyWindow(handle As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll", EntryPoint:="SetWindowTextW", CharSet:=CharSet.Unicode)>
    Private Function SetWindowText(handle As IntPtr, title As String) As Boolean
    End Function

    Public Sub CheckExpiredDialog(check As Action(Of Boolean, String))
        ' A native, non-activating fixture outside the desktop, with the numbered game caption.
        Dim dialog = CreateWindowEx(&H8000080, "#32770", Slot.ToString(), &H90000000UI, -20000, -20000, 330, 105,
                                    IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero)
        If dialog = IntPtr.Zero Then Throw New System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error())
        Try
            Dim label = CreateWindowEx(0, "Static", "Session details", &H50000000UI, 3, 3, 315, 25, dialog, New IntPtr(100), IntPtr.Zero, IntPtr.Zero)
            Dim button = CreateWindowEx(0, "Button", "OK", &H50000000UI, 235, 65, 75, 24, dialog, New IntPtr(1), IntPtr.Zero, IntPtr.Zero)
            check(button <> IntPtr.Zero AndAlso label <> IntPtr.Zero AndAlso DisconnectRecovery.FindExpiryButton(dialog, Environment.ProcessId) = IntPtr.Zero,
                  "A numbered native dialog with an unrelated OK stays open")
            SetWindowText(label, "El tiempo de Juego se a excedido, el Juego a terminado")
            check(DisconnectRecovery.FindExpiryButton(dialog, Environment.ProcessId) = button AndAlso
                  DisconnectRecovery.FindExpiryButton(dialog, Environment.ProcessId + 1) = IntPtr.Zero, "The exact game-expired message identifies only its own native OK")
            Dim other = CreateWindowEx(0, "Button", "Cancel", &H50000000UI, 130, 65, 75, 24, dialog, New IntPtr(2), IntPtr.Zero, IntPtr.Zero)
            check(DisconnectRecovery.FindExpiryButton(dialog, Environment.ProcessId) = IntPtr.Zero, "An expiry-shaped dialog with another choice is left alone")
            DestroyWindow(other)
            Using instance = Process.GetCurrentProcess(),
                  monitor As New DisconnectRecovery(New LauncherWindowNumbering.NumberedLauncher With {
                      .Number = Slot, .Pid = instance.Id, .Started = instance.StartTime.ToUniversalTime().Ticks, .Handle = dialog})
                check(monitor.Poll(False, False) = DisconnectRecovery.DialogKind.None AndAlso Not monitor.Clicked, "Turning off reconnect leaves the native expiry dialog open")
                check(monitor.Poll(True, False) = DisconnectRecovery.DialogKind.None AndAlso
                      monitor.Poll(True, False) = DisconnectRecovery.DialogKind.Disconnect AndAlso monitor.Clicked AndAlso Not monitor.ReadyToLaunch,
                      "Two verified expiry observations click OK once and wait for the original process to exit")
            End Using
        Finally
            DestroyWindow(dialog)
        End Try
    End Sub

    Private Class DialogGame
        Inherits Form
        Public Original As Boolean
        Private _disconnected As Boolean
        Private _party As Boolean
        Private _acceptedInvites As Integer
        Private _closing As Boolean
        Private ReadOnly AcceptBox As New Rectangle(375, 225, 66, 19)
        Private ReadOnly PartyAcceptBox As New Rectangle(266, 225, 66, 19)
        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property
        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            MyBase.OnPaint(e)
            If Not Original Then Return
            e.Graphics.FillRectangle(Brushes.Black, 155, 138, 330, 125)
            e.Graphics.DrawRectangle(Pens.Goldenrod, 155, 138, 330, 125)
            Using font As New Font("Tahoma", 11, FontStyle.Regular, GraphicsUnit.Pixel)
                Dim message = If(_disconnected, "Fallo la conexión al servidor. Favor de intentar de nuevo", "Aceptar la invitación")
                If _party Then message = "xBARTx lo ha invitado a su party"
                TextRenderer.DrawText(e.Graphics, message, font, New Point(172, 168), Color.White, TextFormatFlags.NoPadding)
                If _party AndAlso _acceptedInvites > 0 Then
                    Using stream = GetType(DialogGame).Assembly.GetManifestResourceStream("PartyDialogButtons.png"), buttons As New Bitmap(stream)
                        e.Graphics.DrawImageUnscaledAndClipped(buttons, New Rectangle(PartyAcceptBox.Location, New Size(64, 19)))
                        e.Graphics.DrawImage(buttons, New Rectangle(AcceptBox.Location, New Size(64, 19)), New Rectangle(64, 0, 64, 19), GraphicsUnit.Pixel)
                    End Using
                    Return
                End If
                If _party Then
                    e.Graphics.FillRectangle(Brushes.SaddleBrown, PartyAcceptBox)
                    e.Graphics.DrawRectangle(Pens.Gold, PartyAcceptBox)
                    TextRenderer.DrawText(e.Graphics, "Aceptar", font, PartyAcceptBox, Color.White,
                                          TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
                End If
                e.Graphics.FillRectangle(Brushes.SaddleBrown, AcceptBox)
                e.Graphics.DrawRectangle(Pens.Gold, AcceptBox)
                TextRenderer.DrawText(e.Graphics, If(_party, "Cancelar", "Aceptar"), font, AcceptBox, Color.White,
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
            End Using
        End Sub
        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = &H8001 Then
                _party = False
                _disconnected = True
                Invalidate()
            ElseIf m.Msg = &H8002 Then
                _party = True
                Invalidate()
            ElseIf m.Msg = &H202 AndAlso Original Then
                Dim packed = m.LParam.ToInt32()
                If _party AndAlso PartyAcceptBox.Contains(packed And &HFFFF, packed >> 16) Then
                    _party = False
                    _acceptedInvites += 1
                    Invalidate()
                    Console.WriteLine("party-accepted")
                    Console.Out.Flush()
                    Return
                End If
                Environment.ExitCode = If(_disconnected AndAlso AcceptBox.Contains(packed And &HFFFF, packed >> 16), 0, 3)
                If Not _closing Then
                    _closing = True
                    Hide()
                    Dim exitTimer As New System.Windows.Forms.Timer With {.Interval = 1500}
                    AddHandler exitTimer.Tick, Sub()
                        exitTimer.Dispose()
                        Close()
                    End Sub
                    exitTimer.Start()
                End If
                Return
            End If
            MyBase.WndProc(m)
        End Sub
    End Class

    Public Sub RunProbe(original As Boolean)
        Using game As New DialogGame With {.Original = original, .Text = If(original, Slot.ToString(), "Replacement"), .ClientSize = New Size(640, 400)}
            Application.Run(game)
        End Using
    End Sub

    Public Sub Run(check As Action(Of Boolean, String))
        CheckExpiredDialog(check)
        Dim classifier = GetType(SimpleKeyPresserForm).Assembly.GetType("TantraBot.DisconnectRecovery").
            GetMethod("Classify", BindingFlags.NonPublic Or BindingFlags.Static)
        Dim classify As Func(Of String, String) = Function(message) classifier.Invoke(Nothing, {message}).ToString()
        check(classify("Fallo la conexi6n al servidor, Favor de intentar de nuevo") = "Disconnect", "Window 2 server message matches the captured OCR spelling")
        check(classify("Falló la conexión de Internet") = "Disconnect", "The Internet connection failure wording also matches")
        check(classify("Conexión de Internet disponible") = "None" AndAlso classify("Conexi6n al servidor") = "None", "An ordinary connection message does not trigger recovery")
        Dim host = Path.Combine(AppContext.BaseDirectory, "KeyPresser.Tests.exe")
        Dim name = "NeoDisconnectTest-" & Guid.NewGuid().ToString("N")
        Dim image = ProcessRenameService.PrepareExecutable(host, name, ExecutableRenameMode.CreateCopy)
        Dim dir = Directory.CreateTempSubdirectory("NeoBot-reconnect-")
        Try
            Using original = Process.Start(New ProcessStartInfo(image, "--original") With {.UseShellExecute = False, .RedirectStandardOutput = True}),
                  root As New SimpleKeyPresserForm(), cover As New DialogGame()
                Dim ready = Stopwatch.StartNew()
                Do
                    original.Refresh()
                    If original.MainWindowTitle = Slot.ToString() Then Exit Do
                    Thread.Sleep(50)
                Loop While Not original.HasExited AndAlso ready.Elapsed.TotalSeconds < 6
                If original.MainWindowTitle <> Slot.ToString() Then Throw New TimeoutException("Test game did not open.")
                Dim originalHandle = original.MainWindowHandle
                Dim bounds As NativeMethods.RECT
                NativeMethods.GetWindowRect(originalHandle, bounds)
                cover.StartPosition = FormStartPosition.Manual
                cover.Bounds = Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom)
                cover.Show()
                Dim t = root.GetType()
                t.GetField("_settingsPath", Members).SetValue(root, Path.Combine(dir.FullName, "settings.json"))
                t.GetMethod("InitializeGameTabs", Members).Invoke(root, Nothing)
                Dim settings As New KeyPresserSettings With {.LoginLauncherPath = host, .NumberLauncherWindows = False, .ReopenDisconnectedAccounts = False}
                settings.LauncherAccounts(Slot) = New LauncherAccount With {.Username = "test", .Password = "test"}.Protect()
                settings.LauncherProcessNames(Slot) = name
                t.GetField("_settings", Members).SetValue(root, settings)
                DirectCast(t.GetField("_numberLaunchers", Members).GetValue(root), CheckBox).Checked = False
                Dim launcherUi = DirectCast(t.GetField("_launcherLogin", Members).GetValue(root), LauncherLoginControl)
                launcherUi.LoadAccounts(settings)
                t.GetField("_launcherWatch", Members).SetValue(root, New CancellationTokenSource())
                t.GetField("_watchStarted", Members).SetValue(root, Date.UtcNow.Ticks)
                Dim scan = t.GetMethod("ScanLaunchersAsync", Members)
                Dim elapsed = Stopwatch.StartNew()
                Dim requested As Boolean
                Dim acceptedInvites As Integer
                Dim acknowledgement As Task(Of String) = Nothing
                Dim replacement As Boolean
                Dim prematureLaunch As Boolean
                Do
                    Dim task = DirectCast(scan.Invoke(root, Nothing), Task)
                    While Not task.IsCompleted
                        Application.DoEvents()
                        Thread.Sleep(10)
                    End While
                    task.GetAwaiter().GetResult()
                    If Not requested AndAlso elapsed.Elapsed.TotalSeconds >= 5 Then
                        check(Not original.HasExited, "An unrelated Aceptar dialog is left open")
                        requested = True
                        acknowledgement = original.StandardOutput.ReadLineAsync()
                        NativeMethods.PostMessage(originalHandle, &H8002, IntPtr.Zero, IntPtr.Zero)
                    ElseIf acknowledgement IsNot Nothing AndAlso acknowledgement.IsCompleted Then
                        If acknowledgement.Result <> "party-accepted" Then Exit Do
                        acceptedInvites += 1
                        If acceptedInvites = 1 Then
                            acknowledgement = original.StandardOutput.ReadLineAsync()
                            NativeMethods.PostMessage(originalHandle, &H8002, IntPtr.Zero, IntPtr.Zero)
                        Else
                            acknowledgement = Nothing
                            settings.ReopenDisconnectedAccounts = True
                            launcherUi.LoadAccounts(settings)
                            NativeMethods.PostMessage(originalHandle, &H8001, IntPtr.Zero, IntPtr.Zero)
                        End If
                    End If
                    If original.HasExited Then
                        For Each candidate In Process.GetProcessesByName(name)
                            Using candidate
                                If candidate.Id <> original.Id AndAlso candidate.MainWindowTitle = Slot.ToString() Then replacement = True
                            End Using
                        Next
                        If replacement Then Exit Do
                    ElseIf requested Then
                        For Each candidate In Process.GetProcessesByName(name)
                            Using candidate
                                If candidate.Id <> original.Id Then prematureLaunch = True
                            End Using
                        Next
                    End If
                    Application.DoEvents()
                    Thread.Sleep(150)
                Loop While elapsed.Elapsed.TotalSeconds < 50
                check(acceptedInvites = 2, "Two successive invitations from the same player click Aceptar and keep the covered game open while reconnect is off")
                If Not original.HasExited Then
                    Using capture As New BackgroundPixelCapture(originalHandle, original.Id)
                        Dim region As New TextRegion With {.Area = New Rectangle(60, 100, 520, 200), .GoldText = False}
                        For i = 1 To 12
                            NativeMethods.PostMessage(originalHandle, &H8001, IntPtr.Zero, IntPtr.Zero)
                            Thread.Sleep(120)
                            Dim reading = capture.ReadText(region)
                            If reading.Pixels Is Nothing Then Continue For
                            Console.WriteLine("Fixture OCR: " & reading.Text)
                            Exit For
                        Next
                    End Using
                End If
                check(original.HasExited AndAlso original.ExitCode = 0, "OCR clicks the Aceptar button inside the disconnect dialog")
                check(replacement AndAlso Not prematureLaunch, "The launcher waits for process exit before reopening the original account slot")
            End Using
        Finally
            For Each game In Process.GetProcessesByName(name)
                Using game
                    If Not game.HasExited Then
                        game.CloseMainWindow()
                        If Not game.WaitForExit(3000) Then game.Kill()
                        game.WaitForExit()
                    End If
                End Using
            Next
            File.Delete(image)
            dir.Delete(True)
        End Try
    End Sub
End Module
