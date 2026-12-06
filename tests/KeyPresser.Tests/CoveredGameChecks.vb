Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

' Exercise the actual run timer, capture, confirmation and key delivery against
' a changing test window while a differently colored window covers both bars.
Friend Module CoveredGameChecks
    Private Class TestWindow
        Inherits Form
        Public HealthLow, ManaLow As Boolean
        Public ReadOnly Received As New List(Of Integer)
        Public DrawBars As Boolean
        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property
        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            MyBase.OnPaint(e)
            If DrawBars Then
                e.Graphics.FillRectangle(If(HealthLow, Brushes.Black, Brushes.Red), 12, 8, 44, 12)
                e.Graphics.FillRectangle(If(ManaLow, Brushes.Black, Brushes.Blue), 12, 25, 44, 12)
                e.Graphics.FillRectangle(If(Environment.TickCount64 Mod 100 < 50, Brushes.White, Brushes.Black), 90, 12, 3, 3)
            End If
        End Sub
        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = NativeMethods.WM_KEYUP Then Received.Add(m.WParam.ToInt32())
            MyBase.WndProc(m)
        End Sub
    End Class

    Private Const PrivateMember As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Public Sub Run(check As Action(Of Boolean, String))
        Dim formType = GetType(SimpleKeyPresserForm)
        Dim settingsFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") & ".json")
        Try
            Using game As New TestWindow, cover As New TestWindow, bot As New SimpleKeyPresserForm
                Dim desktop = Screen.PrimaryScreen.WorkingArea
                game.StartPosition = FormStartPosition.Manual
                game.Location = New Point(desktop.Right - 200, desktop.Bottom - 140)
                game.ClientSize = New Size(152, 72)
                game.ShowInTaskbar = False
                game.DrawBars = True
                game.BackColor = Color.SlateGray
                game.Show()
                cover.StartPosition = FormStartPosition.Manual
                cover.Bounds = game.Bounds
                cover.ShowInTaskbar = False
                cover.BackColor = Color.Lime
                cover.Show()
                Dim probe As Color, size As Size, reason As String = Nothing
                check(Not TargetPixelCapture.TryReadClientPixel(game.Handle, Environment.ProcessId, New Point(24, 14), probe, size, reason),
                      "Test cover blocks the desktop pixel reader")
                formType.GetField("_settingsPath", PrivateMember).SetValue(bot, settingsFile)
                Dim choiceType = formType.GetNestedType("WindowChoice", BindingFlags.NonPublic)
                Dim target = Activator.CreateInstance(choiceType)
                choiceType.GetProperty("Handle").SetValue(target, game.Handle)
                choiceType.GetProperty("ProcessId").SetValue(target, Environment.ProcessId)
                choiceType.GetProperty("ProcessName").SetValue(target, "Test game")
                Dim targets = DirectCast(formType.GetField("_targets", PrivateMember).GetValue(bot), ComboBox)
                targets.SelectedIndex = targets.Items.Add(target)
                Dim health = DirectCast(formType.GetField("_healthWatch", PrivateMember).GetValue(bot), PixelWatchControl)
                Dim mana = DirectCast(formType.GetField("_manaWatch", PrivateMember).GetValue(bot), PixelWatchControl)
                For Each bar In {health, mana}
                    Dim rule = If(bar Is health, PixelTriggerRule.HealthDefault(), PixelTriggerRule.ManaDefault())
                    rule.Enabled = True
                    rule.HasPoint = True
                    rule.UsePixelCoordinates = True
                    rule.PixelX = 24
                    rule.PixelY = If(bar Is health, 14, 31)
                    rule.CooldownSeconds = 10
                    bar.LoadRule(rule)
                Next
                formType.GetMethod("StartPressing", PrivateMember).Invoke(bot, Nothing)
                check(WaitFor(game, Function() health.RuntimeStatus.Contains("matches") AndAlso mana.RuntimeStatus.Contains("matches")),
                      $"Covered inactive target reports both healthy colors ({health.RuntimeStatus}, {mana.RuntimeStatus})")
                check(game.Received.Count = 0, "Cover color cannot trigger a heal or mana press")
                game.HealthLow = True
                check(WaitFor(game, Function() game.Received.Contains(AscW("9"c))), $"Covered health loss sends heal ({health.RuntimeStatus})")
                check(Not game.Received.Contains(AscW("0"c)), "Full mana does not trigger while covered health is low")
                game.ManaLow = True
                game.HealthLow = False
                check(WaitFor(game, Function() game.Received.Contains(AscW("0"c)) AndAlso health.RuntimeStatus.Contains("matches")),
                      $"Covered mana loss sends mana and recovered health matches ({mana.RuntimeStatus})")
                check(NativeMethods.GetForegroundWindow() <> game.Handle AndAlso cover.Received.Count = 0,
                      "Recovery keys reach the inactive game without activating it or typing into the cover")
                formType.GetMethod("StopPressing", PrivateMember).Invoke(bot, {"Stopped."})
            End Using
        Finally
            File.Delete(settingsFile)
        End Try
    End Sub

    Private Function WaitFor(game As Form, condition As Func(Of Boolean)) As Boolean
        Dim elapsed = Stopwatch.StartNew()
        Do
            game.Refresh()
            Application.DoEvents()
            If condition() Then Return True
            Threading.Thread.Sleep(25)
        Loop While elapsed.ElapsedMilliseconds < 6000
        Return False
    End Function
End Module
