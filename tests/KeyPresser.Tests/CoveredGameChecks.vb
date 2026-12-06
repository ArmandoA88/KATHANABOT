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
        Public Critical, Disconnected As Boolean
        Public HpPercent As Integer = 100, MpPercent As Integer = 100
        Public ExpPercent As Integer = 5
        Public ReadOnly Received As New List(Of Integer)
        Public ReadOnly ReceivedAt As New List(Of Long)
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
                e.Graphics.FillRectangle(If(Critical, Brushes.Black, Brushes.Red), 1, 8, 8, 12)
                e.Graphics.FillRectangle(If(Disconnected, Brushes.Magenta, Brushes.Gray), 65, 10, 8, 8)
                e.Graphics.FillRectangle(If(Environment.TickCount64 Mod 100 < 50, Brushes.White, Brushes.Black), 90, 12, 3, 3)
                e.Graphics.FillRectangle(Brushes.Black, 12, 44, 100, 16)
                e.Graphics.FillRectangle(Brushes.Red, 12, 44, HpPercent, 6)
                e.Graphics.FillRectangle(Brushes.Blue, 12, 53, MpPercent, 6)
                e.Graphics.FillRectangle(Brushes.Black, 12, 62, 100, 5)
                For i = 0 To ExpPercent - 1
                    e.Graphics.FillRectangle(Brushes.Gold, 12 + (i * 19 Mod 100), 62, 1, 5)
                Next
            End If
        End Sub
        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = NativeMethods.WM_KEYUP Then
                Received.Add(m.WParam.ToInt32())
                ReceivedAt.Add(Environment.TickCount64)
            End If
            MyBase.WndProc(m)
        End Sub
    End Class

    Private Const PrivateMember As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Public Sub Run(check As Action(Of Boolean, String))
        Dim formType = GetType(SimpleKeyPresserForm)
        Dim settingsFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") & ".json")
        Try
            Using game As New TestWindow, cover As New TestWindow, bot As New SimpleKeyPresserForm, dashboardHost As New UserControl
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
                Dim experience = DirectCast(formType.GetField("_expWatch", PrivateMember).GetValue(bot), PixelWatchControl)
                Dim dashboard = DirectCast(formType.GetField("_accountList", PrivateMember).GetValue(bot), ListView)
                dashboardHost.Controls.Add(dashboard)
                Dim refreshDashboard As Action = Sub() formType.GetMethod("RefreshAccountDashboard", PrivateMember).Invoke(bot, Nothing)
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
                refreshDashboard()
                Dim hpCell = dashboard.Items("0").SubItems(2), mpCell = dashboard.Items("0").SubItems(3)
                check(hpCell.Text = "Mark bar" AndAlso mpCell.Text = "Mark bar", "Single-pixel dashboard readings point to bar calibration")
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
                game.Received.Clear()
                game.ReceivedAt.Clear()
                Dim critical = DirectCast(formType.GetField("_criticalWatch", PrivateMember).GetValue(bot), PixelWatchControl)
                Dim disconnect = DirectCast(formType.GetField("_disconnectWatch", PrivateMember).GetValue(bot), PixelWatchControl)
                Dim emergency = PixelTriggerRule.CriticalDefault()
                Dim originalHealth = health.ReadRule()
                Dim normal = health.ReadRule()
                normal.Key = "2"
                normal.CooldownSeconds = 0.2D
                health.LoadRule(normal)
                emergency.Key = "9"
                emergency.Enabled = True
                emergency.HasPoint = True
                emergency.UsePixelCoordinates = True
                emergency.PixelX = 4
                emergency.PixelY = 14
                emergency.CooldownSeconds = 4
                critical.LoadRule(emergency)
                disconnect.LoadRule(New PixelTriggerRule With {.Enabled = True, .HasPoint = True, .UsePixelCoordinates = True,
                    .PixelX = 68, .PixelY = 14, .Red = 255, .Blue = 255, .Tolerance = 0})
                Dim table = DirectCast(formType.GetField("_keyTable", PrivateMember).GetValue(bot), TableLayoutPanel)
                table.Controls.OfType(Of CheckBox)().Single(Function(c) c.AccessibleName = "Enable E").Checked = True
                table.Controls.OfType(Of NumericUpDown)().Single(Function(c) c.AccessibleName = "Interval for E in seconds").Value = 0.1D
                game.Critical = True
                game.HealthLow = True
                game.Disconnected = True
                formType.GetMethod("StartPressing", PrivateMember).Invoke(bot, Nothing)
                check(WaitFor(game, Function() game.Received.Contains(CInt(Keys.D0)) AndAlso
                    disconnect.RuntimeStatus = "Disconnect screen detected"), "All four rules work on the same covered game")
                Dim emergencyAt = game.Received.IndexOf(CInt(Keys.D9))
                Dim manaAt = game.Received.IndexOf(CInt(Keys.D0))
                check(emergencyAt >= 0 AndAlso manaAt > emergencyAt AndAlso Not game.Received.Take(emergencyAt).Contains(CInt(Keys.D2)),
                      "Critical health beats low health and simultaneous mana")
                check(emergencyAt >= 0 AndAlso game.ReceivedAt.Count > emergencyAt + 1 AndAlso
                    game.ReceivedAt(emergencyAt + 1) - game.ReceivedAt(emergencyAt) >= 100,
                    "A successful heal briefly defers both mana and recurring keys")
                Dim presses As Func(Of Keys, Integer) = Function(key) game.Received.Where(Function(k) k = CInt(key)).Count()
                check(WaitFor(game, Function() presses(Keys.D2) >= 2 OrElse presses(Keys.D9) >= 2) AndAlso
                    presses(Keys.D9) = 1 AndAlso presses(Keys.D2) >= 2,
                    "Window 2 sends regular heal 2 on its own cooldown while emergency 9 is cooling down and both pixels stay low")
                game.Critical = False
                game.Disconnected = False
                check(WaitFor(game, Function() game.Received.Contains(CInt(Keys.D2)) AndAlso
                    disconnect.RuntimeStatus = "Watching for disconnect cue"), "Normal heal resumes and reconnect alert clears after recovery")
                check(formType.GetField("_lastHeal", PrivateMember).GetValue(bot) IsNot Nothing AndAlso
                    formType.GetField("_lastMana", PrivateMember).GetValue(bot) IsNot Nothing, "Dashboard timestamps reflect delivered recovery keys")
                formType.GetMethod("StopPressing", PrivateMember).Invoke(bot, {"Stopped."})
                game.Received.Clear()
                game.Critical = True
                emergency.Key = normal.Key
                critical.LoadRule(emergency)
                formType.GetMethod("StartPressing", PrivateMember).Invoke(bot, Nothing)
                check(WaitFor(game, Function() presses(Keys.D2) > 0), "A shared emergency and normal heal key is delivered")
                Dim sharedCooldown = Stopwatch.StartNew()
                WaitFor(game, Function() sharedCooldown.ElapsedMilliseconds >= 800)
                check(presses(Keys.D2) = 1, "A shared heal key keeps the emergency cooldown while both thresholds remain low")
                formType.GetMethod("StopPressing", PrivateMember).Invoke(bot, {"Stopped."})
                critical.LoadRule(PixelTriggerRule.CriticalDefault())
                health.LoadRule(originalHealth)
                disconnect.LoadRule(New PixelTriggerRule())
                Using full As New Bitmap(game.ClientSize.Width, game.ClientSize.Height)
                    ' Use the same full colors as the two synthetic client bars.
                    Using g = Graphics.FromImage(full)
                        g.FillRectangle(Brushes.Red, 12, 44, 100, 6)
                        g.FillRectangle(Brushes.Blue, 12, 53, 100, 6)
                        g.FillRectangle(Brushes.Gold, 12, 62, 5, 5)
                    End Using
                    health.SetBar(New Rectangle(12, 44, 100, 6), New Point(15, 46), full)
                    mana.SetBar(New Rectangle(12, 53, 100, 6), New Point(15, 55), full)
                    experience.SetBar(New Rectangle(12, 62, 100, 5), New Point(13, 64), full)
                End Using
                Dim hpRule = health.ReadRule()
                hpRule.CooldownSeconds = 0.5D
                health.LoadRule(hpRule)
                Dim mpRule = mana.ReadRule()
                mpRule.Bar.ReserveBelow = 30
                mpRule.Bar.OffensiveKeys = {"E"}
                mana.LoadRule(mpRule)
                table.Controls.OfType(Of CheckBox)().Single(Function(c) c.AccessibleName = "Enable R").Checked = True
                table.Controls.OfType(Of NumericUpDown)().Single(Function(c) c.AccessibleName = "Interval for R in seconds").Value = 0.1D
                game.Received.Clear()
                game.HpPercent = 36
                game.MpPercent = 20
                formType.GetMethod("StartPressing", PrivateMember).Invoke(bot, Nothing)
                check(WaitFor(game, Function() game.Received.Contains(CInt(Keys.D9)) AndAlso game.Received.Contains(CInt(Keys.D0)) AndAlso
                    health.RuntimeStatus.StartsWith("36%") AndAlso mana.RuntimeStatus.StartsWith("20%")),
                    "Covered calibrated bars report percentages and trigger both recovery keys")
                check(Not game.Received.Contains(CInt(Keys.E)) AndAlso game.Received.Contains(CInt(Keys.R)),
                      "Mana reserve pauses only the chosen offensive key while healing and unselected repeats continue")
                game.HpPercent = 51
                game.MpPercent = 60
                Dim heals = game.Received.Where(Function(k) k = CInt(Keys.D9)).Count()
                check(WaitFor(game, Function() health.RuntimeStatus.StartsWith("51%") AndAlso game.Received.Contains(CInt(Keys.E)) AndAlso
                    game.Received.Where(Function(k) k = CInt(Keys.D9)).Count() > heals), "Recovery continues between thresholds and offensive keys resume above the mana reserve")
                game.HpPercent = 65
                check(WaitFor(game, Function() health.RuntimeStatus = "65%"), "Health recovery ends exactly at its configured target")
                Dim atTarget = game.Received.Where(Function(k) k = CInt(Keys.D9)).Count()
                Dim elapsed = Stopwatch.StartNew()
                WaitFor(game, Function() elapsed.ElapsedMilliseconds > 800)
                check(game.Received.Where(Function(k) k = CInt(Keys.D9)).Count() = atTarget, "The heal key stays idle after recovery")
                Dim profile = KeyPresserSettings.Load(settingsFile)
                check(profile.HealthPixel.Bar.SampleY.GetValueOrDefault() = 46 AndAlso profile.ExpPixel.Bar.FillArgb = Color.Gold.ToArgb() AndAlso
                      Not profile.ExpPixel.Enabled AndAlso profile.ManaPixel.Bar.OffensiveKeys.SequenceEqual({"E"}),
                    "Bar calibration and reserved offensive keys survive a profile reload")
                For Each level In {5, 100, 0}
                    game.ExpPercent = level
                    check(WaitFor(game, Function()
                        refreshDashboard()
                        Return experience.RuntimeStatus = $"{game.ExpPercent}%" AndAlso dashboard.Items("0").SubItems(4).Text = $"{game.ExpPercent}%"
                    End Function), $"Covered EXP area counts {level} of 100 colored points, including scattered matches")
                Next
                Dim green = Color.FromArgb(74, 222, 128), yellow = Color.FromArgb(250, 204, 21), red = Color.FromArgb(255, 102, 102)
                For Each pair In {(51, 50, green, yellow), (10, 9, yellow, red), (0, 100, red, green)}
                    game.HpPercent = pair.Item1
                    game.MpPercent = pair.Item2
                    Dim updated = WaitFor(game, Function()
                        refreshDashboard()
                        Return hpCell.Text = $"{game.HpPercent}%" AndAlso mpCell.Text = $"{game.MpPercent}%"
                    End Function)
                    check(updated AndAlso Not dashboard.Items("0").UseItemStyleForSubItems AndAlso
                          hpCell.ForeColor = pair.Item3 AndAlso mpCell.ForeColor = pair.Item4,
                          $"Dashboard independently colors measured health {game.HpPercent}% and mana {game.MpPercent}%")
                Next
                formType.GetMethod("StopPressing", PrivateMember).Invoke(bot, {"Stopped."})
                refreshDashboard()
                check(hpCell.Text = "—" AndAlso mpCell.Text = "—" AndAlso hpCell.ForeColor = UiTheme.Muted AndAlso
                      mpCell.ForeColor = UiTheme.Muted, "Stopped dashboard readings clear both percentages and their colors")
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
