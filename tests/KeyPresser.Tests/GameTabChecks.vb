Imports System.Diagnostics
Imports System.IO
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module GameTabChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic

    Private Class Receiver
        Inherits Form
        Public ReadOnly Received As New List(Of Integer)
        Protected Overrides Sub WndProc(ByRef message As Message)
            If message.Msg = NativeMethods.WM_KEYUP Then Received.Add(message.WParam.ToInt32())
            MyBase.WndProc(message)
        End Sub
    End Class

    Public Sub Run(check As Action(Of Boolean, String), render As Boolean)
        Dim directory = IO.Directory.CreateTempSubdirectory("NeoBotTabs-")
        Try
            Using one As New Receiver, two As New Receiver, replacement As New Receiver, root As New SimpleKeyPresserForm
                Dim formType = root.GetType()
                formType.GetField("_settingsPath", Members).SetValue(root, Path.Combine(directory.FullName, "settings.json"))
                formType.GetMethod("InitializeGameTabs", Members).Invoke(root, Nothing)
                Dim tabs = DirectCast(formType.GetField("_gameTabs", Members).GetValue(root), TabControl)
                Dim tabHandle = tabs.Handle
                Dim first = Launcher(1, one.Handle)
                Dim second = Launcher(2, two.Handle)
                Sync(root, second, first)
                check(tabs.TabPages.Cast(Of TabPage)().Select(Function(p) p.Text).SequenceEqual({"General", "1", "2"}),
                      "Two numbered windows create matching tabs in numeric order")
                Dim game1 = DirectCast(tabs.TabPages(1).Tag, SimpleKeyPresserForm)
                Dim game2 = DirectCast(tabs.TabPages(2).Tag, SimpleKeyPresserForm)
                If render Then
                    Using host As New UserControl With {.Size = New Drawing.Size(960, 840)}
                        host.Controls.Add(tabs)
                        tabs.SelectedIndex = 2
                        host.CreateControl()
                        host.PerformLayout()
                        Using screenshot As New Drawing.Bitmap(host.Width, host.Height)
                            host.DrawToBitmap(screenshot, host.ClientRectangle)
                            Dim layoutFolder = Path.Combine(AppContext.BaseDirectory, "layout")
                            IO.Directory.CreateDirectory(layoutFolder)
                            screenshot.Save(Path.Combine(layoutFolder, "numbered-game-tab.png"), Drawing.Imaging.ImageFormat.Png)
                        End Using
                        root.Controls.Add(tabs)
                    End Using
                End If
                Configure(game1, "1")
                Configure(game2, "2")
                tabs.SelectedIndex = 1
                formType.GetMethod("StartPressing", Members).Invoke(game1, Nothing)
                tabs.SelectedIndex = 2
                formType.GetMethod("StartPressing", Members).Invoke(game2, Nothing)
                tabs.SelectedIndex = 0
                check(WaitFor(Function() one.Received.Count >= 2 AndAlso two.Received.Count >= 2) AndAlso
                      one.Received.All(Function(key) key = CInt(Keys.D1)) AndAlso two.Received.All(Function(key) key = CInt(Keys.D2)),
                      "Both games receive only their own scheduled keys while a different tab is selected")
                tabs.SelectedIndex = 1
                check(formType.GetMethod("HotkeyController", Members).Invoke(root, Nothing) Is game1, "Toggle hotkey resolves to the selected numbered tab")
                formType.GetMethod("StopPressing", Members).Invoke(game1, {"Stopped."})
                Dim count2 = two.Received.Count
                Application.DoEvents()
                Dim count1 = one.Received.Count
                check(WaitFor(Function() two.Received.Count > count2) AndAlso one.Received.Count = count1, "Stopping tab 1 leaves tab 2 running")
                tabs.SelectedIndex = 2
                two.Dispose()
                Sync(root, first, Launcher(2, replacement.Handle))
                Dim reopened = DirectCast(tabs.TabPages(2).Tag, SimpleKeyPresserForm)
                check(game2.IsDisposed AndAlso reopened IsNot game2 AndAlso Not CBool(formType.GetField("_running", Members).GetValue(reopened)) AndAlso
                      replacement.Received.Count = 0, "A reused tab number gets a fresh, stopped controller")
                Dim slotSettings = DirectCast(formType.GetField("_settings", Members).GetValue(reopened), KeyPresserSettings)
                check(slotSettings.Rules.Where(Function(rule) rule.Enabled).Single().Key = "2", "Reopening window 2 restores its own saved key settings")
                formType.GetMethod("StartPressing", Members).Invoke(reopened, Nothing)
                check(WaitFor(Function() replacement.Received.Count > 0) AndAlso replacement.Received.All(Function(key) key = CInt(Keys.D2)),
                      "Starting the reused tab sends keys to the replacement HWND")
                formType.GetMethod("StartPressing", Members).Invoke(game1, Nothing)
                Dim stopAll = Message.Create(root.Handle, NativeMethods.WM_HOTKEY, New IntPtr(4102), IntPtr.Zero)
                formType.GetMethod("WndProc", Members).Invoke(root, New Object() {stopAll})
                check(Not CBool(formType.GetField("_running", Members).GetValue(game1)) AndAlso
                      Not CBool(formType.GetField("_running", Members).GetValue(reopened)), "F10 stops both active sessions")
                Sync(root, first)
                check(tabs.TabCount = 2 AndAlso tabs.TabPages(1).Tag Is game1 AndAlso reopened.IsDisposed, "Closing one game removes only its tab")
                Sync(root)
            End Using
        Finally
            directory.Delete(recursive:=True)
        End Try
    End Sub

    Private Function Launcher(slot As Integer, hwnd As IntPtr) As LauncherWindowNumbering.NumberedLauncher
        Return New LauncherWindowNumbering.NumberedLauncher With {.Number = slot, .Pid = Environment.ProcessId, .Handle = hwnd, .Started = 1234}
    End Function

    Private Sub Sync(root As SimpleKeyPresserForm, ParamArray windows As LauncherWindowNumbering.NumberedLauncher())
        root.GetType().GetMethod("SyncGameTabs", Members).Invoke(root, New Object() {windows})
    End Sub

    Private Sub Configure(game As SimpleKeyPresserForm, key As String)
        Dim table = DirectCast(game.GetType().GetField("_keyTable", Members).GetValue(game), TableLayoutPanel)
        table.Controls.OfType(Of CheckBox)().Single(Function(box) box.AccessibleName = "Enable " & key).Checked = True
        table.Controls.OfType(Of NumericUpDown)().Single(Function(interval) interval.AccessibleName = "Interval for " & key & " in seconds").Value = 0.1D
    End Sub

    Private Function WaitFor(condition As Func(Of Boolean)) As Boolean
        Dim elapsed = Stopwatch.StartNew()
        Do
            Application.DoEvents()
            If condition() Then Return True
            Threading.Thread.Sleep(10)
        Loop While elapsed.ElapsedMilliseconds < 3000
        Return False
    End Function
End Module
