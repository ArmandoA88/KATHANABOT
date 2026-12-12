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
        Public BuffActive As Boolean = True
        Public GameMessage As String
        Public WarningMessage, StackText As String
        Public MessageColor As Color = Color.Gold
        Public MissingBuffs As New HashSet(Of Integer)
        Public Shared ReadOnly BuffColors As Color() = {Color.Red, Color.Lime, Color.Blue, Color.Yellow, Color.Magenta, Color.Cyan, Color.White}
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
            If GameMessage IsNot Nothing Then
                e.Graphics.Clear(Color.FromArgb(30, 28, 26))
                Using font As New Font("Tahoma", 11, FontStyle.Regular, GraphicsUnit.Pixel)
                    TextRenderer.DrawText(e.Graphics, If(WarningMessage, ""), font, New Rectangle(1, 24, 150, 18), Color.FromArgb(122, 196, 117), TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
                    TextRenderer.DrawText(e.Graphics, If(StackText, ""), font, New Rectangle(1, 48, 35, 20), Color.White, TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
                    TextRenderer.DrawText(e.Graphics, GameMessage, font, New Rectangle(1, 1, 150, 20), MessageColor, TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
                End Using
                Return
            End If
            If DrawBars Then
                e.Graphics.FillRectangle(If(HealthLow, Brushes.Black, Brushes.Red), 12, 8, 44, 12)
                e.Graphics.FillRectangle(If(ManaLow, Brushes.Black, Brushes.Blue), 12, 25, 44, 12)
                e.Graphics.FillRectangle(If(Critical, Brushes.Black, Brushes.Red), 1, 8, 8, 12)
                e.Graphics.FillRectangle(If(Disconnected, Brushes.Magenta, Brushes.Gray), 65, 10, 8, 8)
                e.Graphics.FillRectangle(If(BuffActive, Brushes.Lime, Brushes.Gray), 122, 15, 12, 12)
                Dim left = 10
                For i = 0 To BuffColors.Length - 1
                    If MissingBuffs.Contains(i) Then Continue For
                    Using brush As New SolidBrush(BuffColors(i))
                        e.Graphics.FillRectangle(brush, left, 0, 12, 7)
                    End Using
                    left += 12
                Next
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
    Public Sub Run(check As Action(Of Boolean, String), Optional recoveryOnly As Boolean = False)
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
                dashboardHost.Size = New Size(900, 130)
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
                Dim skillAt = game.Received.IndexOf(CInt(Keys.D2))
                check(emergencyAt >= 0 AndAlso skillAt = emergencyAt + 1 AndAlso manaAt > skillAt AndAlso
                      game.ReceivedAt(skillAt) - game.ReceivedAt(emergencyAt) < 100,
                      "Simultaneous low readings send the potion then the healing skill together before mana")
                check(skillAt >= 0 AndAlso game.ReceivedAt.Count > skillAt + 1 AndAlso
                    game.ReceivedAt(skillAt + 1) - game.ReceivedAt(skillAt) >= 100,
                    "Both heals go out before the brief delay for mana and recurring keys")
                Dim presses As Func(Of Keys, Integer) = Function(key) game.Received.Where(Function(k) k = CInt(key)).Count()
                check(WaitFor(game, Function() presses(Keys.D2) >= 2 OrElse presses(Keys.D9) >= 2) AndAlso
                    presses(Keys.D9) = 1 AndAlso presses(Keys.D2) >= 2,
                    "Window 2 sends regular heal 2 on its own cooldown while emergency 9 is cooling down and both pixels stay low")
                game.Critical = False
                game.Disconnected = False
                check(WaitFor(game, Function() game.Received.Contains(CInt(Keys.D2)) AndAlso
                    disconnect.RuntimeStatus = "Watching for disconnect cue"), "Normal heal resumes and reconnect alert clears after recovery")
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
                Dim sharedCritical = PixelTriggerRule.CriticalDefault()
                sharedCritical.Enabled = True
                critical.LoadRule(sharedCritical)
                Dim buffs = DirectCast(formType.GetField("_buffWatches", PrivateMember).GetValue(bot), PixelWatchControl())
                Dim buff = buffs(0)
                health.LoadRule(originalHealth)
                disconnect.LoadRule(New PixelTriggerRule())
                Using full As New Bitmap(game.ClientSize.Width, game.ClientSize.Height)
                    ' Use the same full colors as the two synthetic client bars.
                    Using g = Graphics.FromImage(full)
                        g.FillRectangle(Brushes.Red, 12, 44, 100, 6)
                        g.FillRectangle(Brushes.Blue, 12, 53, 100, 6)
                        g.FillRectangle(Brushes.Gold, 12, 62, 5, 5)
                        g.FillRectangle(Brushes.Lime, 122, 15, 12, 12)
                    End Using
                    health.SetBar(New Rectangle(12, 44, 100, 6), New Point(15, 46), full)
                    mana.SetBar(New Rectangle(12, 53, 100, 6), New Point(15, 55), full)
                    experience.SetBar(New Rectangle(12, 62, 100, 5), New Point(13, 64), full)
                    buff.SetIcon(New Rectangle(122, 15, 12, 12), full)
                End Using
                Dim previewType = formType.Assembly.GetType("TantraBot.BarSamplePreview")
                Using barPreview = DirectCast(Activator.CreateInstance(previewType, New Object() {"EXP", game.Handle, Environment.ProcessId, experience.ReadRule()}), Form)
                    barPreview.Show()
                    Dim legend = barPreview.Controls.OfType(Of Label)().Single()
                    check(WaitFor(game, Function() legend.Text.Contains("5 / 100") AndAlso legend.Text.Contains("5%")), "Live preview samples covered EXP from the calibrated row")
                    game.ExpPercent = 41
                    check(WaitFor(game, Function() legend.Text.Contains("41 / 100")), "Live sample markers update with the game bar")
                    game.ExpPercent = 5
                    barPreview.Close()
                End Using
                Dim buffRule = buff.ReadRule()
                buffRule.Enabled = True
                buffRule.Key = "F"
                buff.LoadRule(buffRule)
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
                check(buff.RuntimeStatus = "Buff active" AndAlso Not game.Received.Contains(CInt(Keys.F)), "Covered active buff suppresses its recast")
                game.BuffActive = False
                check(WaitFor(game, Function() game.Received.Contains(CInt(Keys.F))), "Confirmed missing icon sends a buff key to the covered game")
                game.BuffActive = True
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
                check(WaitFor(game, Function() game.Received.Contains(CInt(Keys.D8))), "Critical heal uses the marked Health area and its own emergency key")
                game.ExpPercent = 50
                check(WaitFor(game, Function()
                    refreshDashboard()
                    Return dashboard.Items("0").SubItems(4).Text = "50%"
                End Function), "Dashboard receives a half-full EXP reading")
                Using rendered As New Bitmap(dashboard.Width, dashboard.Height)
                    dashboard.DrawToBitmap(rendered, New Rectangle(Point.Empty, rendered.Size))
                    For Each expected In {(2, Color.Red, 0), (3, Color.Blue, 100), (4, Color.Gold, 50)}
                        Dim bounds = dashboard.Items("0").SubItems(expected.Item1).Bounds
                        Dim stripe = If(expected.Item3 = 0, UiTheme.Border, expected.Item2)
                        Dim trackRows = Enumerable.Range(bounds.Top, bounds.Height).Where(
                            Function(py) rendered.GetPixel(bounds.Left + dashboard.LogicalToDeviceUnits(6), py).ToArgb() = stripe.ToArgb()).ToArray()
                        Dim y = trackRows.DefaultIfEmpty(bounds.Top).First()
                        Dim colors = Enumerable.Range(bounds.Left, bounds.Width).Select(Function(x) rendered.GetPixel(x, y).ToArgb()).ToArray()
                        Dim fill = colors.Where(Function(c) c = expected.Item2.ToArgb()).Count()
                        Dim empty = colors.Where(Function(c) c = UiTheme.Border.ToArgb()).Count()
                        Dim ink = dashboard.Items("0").SubItems(expected.Item1).ForeColor.ToArgb()
                        ' Compare to the unlettered top scanline to include antialiased edges and the outline.
                        Dim glyphs = (From py In trackRows
                                      From px In Enumerable.Range(bounds.Left, bounds.Width)
                                      Where rendered.GetPixel(px, py).ToArgb() <> colors(px - bounds.Left)
                                      Select New Point(px, py)).ToArray()
                        Dim centered = glyphs.Any(Function(p) rendered.GetPixel(p.X, p.Y).ToArgb() = ink) AndAlso
                            Math.Abs(glyphs.Min(Function(p) p.X) + glyphs.Max(Function(p) p.X) - bounds.Left - bounds.Right) <= dashboard.LogicalToDeviceUnits(7) AndAlso
                            Math.Abs(glyphs.Min(Function(p) p.Y) + glyphs.Max(Function(p) p.Y) - trackRows.First() - trackRows.Last()) <= dashboard.LogicalToDeviceUnits(5)
                        check(fill + empty >= bounds.Width * 0.85 AndAlso centered AndAlso
                              Math.Abs(fill * 100.0 / Math.Max(1, fill + empty) - expected.Item3) <= 3,
                              $"Dashboard centers {expected.Item3}% inside the sampled {expected.Item2.Name} gauge (width {bounds.Width}, fill {fill}, empty {empty}, track rows {trackRows.Length}, text pixels {glyphs.Length})")
                    Next
                End Using
                formType.GetMethod("StopPressing", PrivateMember).Invoke(bot, {"Stopped."})
                refreshDashboard()
                check(hpCell.Text = "—" AndAlso mpCell.Text = "—" AndAlso hpCell.ForeColor = UiTheme.Muted AndAlso
                      mpCell.ForeColor = UiTheme.Muted, "Stopped dashboard readings clear both percentages and their colors")
                For Each cb In table.Controls.OfType(Of CheckBox)()
                    cb.Checked = False
                Next
                ' A 100 ms potion cooldown expires before each 200 ms HP capture.
                ' The regular skill must still fire on every reading where it is due.
                Dim potion = critical.ReadRule()
                potion.Key = "1"
                potion.CooldownSeconds = 0.1D
                potion.Bar.StartBelow = 40
                potion.Bar.RecoverTo = 50
                critical.LoadRule(potion)
                hpRule.Bar.StartBelow = 60
                hpRule.Bar.RecoverTo = 75
                hpRule.CooldownSeconds = 0.8D
                health.LoadRule(hpRule)
                game.Received.Clear()
                game.ReceivedAt.Clear()
                game.HpPercent = 39
                game.MpPercent = 100
                formType.GetMethod("StartPressing", PrivateMember).Invoke(bot, Nothing)
                check(WaitFor(game, Function() presses(Keys.D9) >= 2 AndAlso presses(Keys.D1) >= 3) AndAlso
                      game.Received.Take(2).SequenceEqual({CInt(Keys.D1), CInt(Keys.D9)}) AndAlso presses(Keys.D1) > presses(Keys.D9),
                      "A 0.1 second potion keeps firing without starving the slower healing skill on the same HP bar")
                game.HpPercent = 50
                check(WaitFor(game, Function() critical.RuntimeStatus = "50%"), "The potion stops at its own 50% target")
                Dim potionCount = presses(Keys.D1), skillCount = presses(Keys.D9)
                check(WaitFor(game, Function() presses(Keys.D9) > skillCount) AndAlso presses(Keys.D1) = potionCount,
                      "The normal skill continues alone while HP is above the potion target")
                formType.GetMethod("StopPressing", PrivateMember).Invoke(bot, {"Stopped."})
                hpRule.Key = "2"
                hpRule.Bar.StartBelow = 80
                hpRule.Bar.RecoverTo = 80
                hpRule.CooldownSeconds = 0.1D
                health.LoadRule(hpRule)
                game.Received.Clear()
                game.HpPercent = 70
                formType.GetMethod("StartPressing", PrivateMember).Invoke(bot, Nothing)
                check(WaitFor(game, Function() presses(Keys.D2) >= 2) AndAlso presses(Keys.D1) = 0,
                      "At 70% HP only the regular skill is active")
                game.HpPercent = 39
                Dim paired = WaitFor(game, Function() presses(Keys.D1) >= 3)
                Dim firstPotion = game.Received.IndexOf(CInt(Keys.D1))
                check(paired AndAlso game.Received.Skip(firstPotion).Take(6).SequenceEqual({1, 2, 1, 2, 1, 2}.Select(Function(n) CInt(Keys.D0) + n)),
                      "With both cooldowns at 0.1 seconds, each critical reading sends 1 then 2 while the skill is already active")
                game.HpPercent = 80
                check(WaitFor(game, Function() health.RuntimeStatus = "80%" AndAlso critical.RuntimeStatus = "80%"),
                      "Both recovery rules stop at full skill recovery")
                formType.GetMethod("StopPressing", PrivateMember).Invoke(bot, {"Stopped."})
                If recoveryOnly Then Return
                health.LoadRule(PixelTriggerRule.HealthDefault())
                critical.LoadRule(PixelTriggerRule.CriticalDefault())
                mana.LoadRule(PixelTriggerRule.ManaDefault())
                Using preview As New Bitmap(game.ClientSize.Width, game.ClientSize.Height)
                    ' Use client-space artwork; window decorations are outside the capture.
                    Using g = Graphics.FromImage(preview)
                        For i = 0 To 6
                            Using brush As New SolidBrush(TestWindow.BuffColors(i))
                                g.FillRectangle(brush, 10 + 12 * i, 0, 12, 7)
                            End Using
                        Next
                    End Using
                    formType.GetMethod("LearnBuffRow", PrivateMember).Invoke(bot, New Object() {New Rectangle(10, 0, 84, 7), 7, preview})
                End Using
                For i = 0 To 6
                    Dim rule = buffs(i).ReadRule()
                    rule.Enabled = True
                    rule.Key = (i + 1).ToString()
                    rule.CooldownSeconds = 60
                    buffs(i).LoadRule(rule)
                Next
                game.Received.Clear()
                formType.GetMethod("StartPressing", PrivateMember).Invoke(bot, Nothing)
                check(WaitFor(game, Function() buffs.All(Function(w) w.RuntimeStatus = "Buff active")) AndAlso game.Received.Count = 0,
                      "All seven calibrated buffs are present in a covered game")
                game.MissingBuffs.UnionWith({0, 3})
                check(WaitFor(game, Function() game.Received.Count >= 2) AndAlso game.Received.OrderBy(Function(k) k).SequenceEqual({CInt(Keys.D1), CInt(Keys.D4)}),
                      "Compacting the buff row renews only the two missing icons with their own keys")
                game.MissingBuffs.UnionWith(Enumerable.Range(0, 7))
                check(WaitFor(game, Function() game.Received.Distinct().Count() = 7) AndAlso game.Received.Count = 7,
                      "Every missing buff gets its turn and earlier renewals keep their cooldowns")
                formType.GetMethod("StopPressing", PrivateMember).Invoke(bot, {"Stopped."})
                For i = 0 To buffs.Length - 1
                    buffs(i).LoadRule(KeyPresserSettings.DefaultBuff(i))
                Next
                experience.LoadRule(New PixelTriggerRule())
                Dim textSettings As New TextWatchSettings With {.Area = New Rectangle(0, 0, 150, 22), .GreenText = True}
                textSettings.Rules.Add(New GameTextRule With {.Enabled = True, .Phrase = "Gano # oro", .Key = "E"})
                textSettings.Rules.Add(New GameTextRule With {.Enabled = True, .Phrase = "Sin mana", .Key = "R"})
                formType.GetMethod("LoadTextControls", PrivateMember).Invoke(bot, {textSettings})
                game.GameMessage = "[Automático] Gano 37 oro"
                cover.GameMessage = "Sin mana"
                cover.Refresh()
                game.Received.Clear()
                Dim readOnce = DirectCast(formType.GetMethod("TestTextArea", PrivateMember).Invoke(bot, Nothing), Task)
                Dim output = DirectCast(formType.GetField("_textOutput", PrivateMember).GetValue(bot), TextBox)
                check(WaitFor(game, Function() readOnce.IsCompleted) AndAlso output.Text.Contains("37") AndAlso game.Received.Count = 0,
                      "Read once recognizes small gold text from a covered game without sending a key: " & output.Text)
                game.GameMessage = "Other message"
                Dim grid = DirectCast(formType.GetField("_textGrid", PrivateMember).GetValue(bot), DataGridView)
                grid.Rows(0).Cells("Action").Value = GameTextRule.StopAccount
                Dim frozenTest = DirectCast(formType.GetMethod("EvaluateFrozen", PrivateMember).Invoke(bot, Nothing), Task)
                check(WaitFor(game, Function() frozenTest.IsCompleted) AndAlso output.Text.Contains("37") AndAlso
                      output.Text.Contains("Stop account") AndAlso game.Received.Count = 0,
                      "Frozen tester evaluates edited actions on the original pixels without dispatching")
                grid.Rows(0).Cells("Action").Value = GameTextRule.SendKey
                game.GameMessage = "[Automático] Gano 37 oro"
                formType.GetMethod("StartPressing", PrivateMember).Invoke(bot, Nothing)
                check(WaitFor(game, Function() game.Received.Contains(CInt(Keys.E))), "A text-only profile triggers the numeric phrase in the covered game: " & output.Text)
                Dim hold = Stopwatch.StartNew()
                WaitFor(game, Function() hold.ElapsedMilliseconds > 1800)
                check(game.Received.SequenceEqual({CInt(Keys.E)}), "A persistent line fires once and the cover's text does not fire")
                game.GameMessage = "Gano 42 oro"
                check(WaitFor(game, Function() game.Received.Count = 2) AndAlso game.Received.Last() = CInt(Keys.E), "A new amount matches the same number pattern")
                game.GameMessage = "Sin mana"
                game.MessageColor = Color.FromArgb(122, 196, 117)
                check(WaitFor(game, Function() game.Received.Contains(CInt(Keys.R))), "With both filters active a green message sends its own key after a gold reward")
                formType.GetMethod("StopPressing", PrivateMember).Invoke(bot, {"Stopped."})
                textSettings.Rules.RemoveAt(1)
                textSettings.Warnings.Area = New Rectangle(0, 22, 150, 23)
                textSettings.Warnings.Rules.Add(New GameTextRule With {.Enabled = True, .Phrase = "Sin mana", .Action = GameTextRule.PauseRepeats})
                textSettings.Combat.Area = textSettings.Warnings.Area
                textSettings.Combat.Rules.Add(New GameTextRule With {.Enabled = True, .Phrase = "terminar", .Action = GameTextRule.StopAccount})
                textSettings.WatchInventory = True
                textSettings.Inventory.Area = New Rectangle(0, 46, 35, 23)
                game.StackText = "12"
                textSettings.WarnBelow = 20
                game.GameMessage = "Sin mana"
                game.MessageColor = Color.Gold
                game.WarningMessage = ""
                formType.GetMethod("LoadTextControls", PrivateMember).Invoke(bot, {textSettings})
                game.Received.Clear()
                formType.GetMethod("StartPressing", PrivateMember).Invoke(bot, Nothing)
                Dim notice As Func(Of String) = Function() CStr(formType.GetMethod("DashboardTextNotice", PrivateMember).Invoke(bot, Nothing))
                Dim selectArea = DirectCast(formType.GetField("_areaSelect", PrivateMember).GetValue(bot), ComboBox)
                selectArea.SelectedIndex = 3
                check(WaitFor(game, Function() notice().Contains("Low stack (12)")) AndAlso Not notice().Contains("Sin mana"),
                      "A covered inventory count flags the account independently of warning phrases in other areas: " & notice() & " / " & output.Text)
                game.StackText = "9"
                check(WaitFor(game, Function() notice().Contains("Low stack (9)")), "Isolated single digit potion counts can trigger the inventory warning")
                bot.AcknowledgeDashboardTextAlerts()
                game.StackText = "8"
                check(WaitFor(game, Function() output.Text.StartsWith("Stack 8 ·")) AndAlso notice() = "",
                      "A changing low count stays acknowledged while inventory monitoring continues")
                game.StackText = "25"
                check(WaitFor(game, Function() output.Text.StartsWith("Stack 25 ·")), "A replenished stack is read while its alert is dismissed")
                game.StackText = "9"
                check(WaitFor(game, Function() notice().Contains("Low stack (9)")), "A second low-stack episode with the same count alerts again")
                selectArea.SelectedIndex = 1
                game.WarningMessage = "Sin mana"
                game.StackText = "?"
                check(WaitFor(game, Function() notice().Contains("Pause repeat keys") AndAlso notice().Contains("Stack unknown")) AndAlso game.Received.Count = 0,
                      "Confirmed warning pauses repeats and unreadable stack digits become unknown: " & notice() & " / " & output.Text & " / keys " & String.Join(",", game.Received))
                bot.AcknowledgeDashboardTextAlerts()
                check(notice() = "" AndAlso CBool(formType.GetField("_pauseRepeats", PrivateMember).GetValue(bot)),
                      "Dashboard acknowledgement clears the text and unknown-stack alerts while keeping repeats paused")
                game.WarningMessage = "terminar"
                check(WaitFor(game, Function() notice().Contains("Stopped")) AndAlso Not CBool(formType.GetField("_running", PrivateMember).GetValue(bot)),
                      "A combat-area stop action stops the matching account")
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
