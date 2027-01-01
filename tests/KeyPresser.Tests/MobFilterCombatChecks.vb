Imports System.Diagnostics
Imports System.Drawing
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module MobFilterCombatChecks
    Private Const Members As BindingFlags = BindingFlags.NonPublic Or BindingFlags.Instance

    Friend Class Receiver
        Inherits Form
        Public ReadOnly Received As New List(Of Keys)
        Friend ReadOnly FDown As New List(Of Long)
        Friend ReadOnly FRepeat As New List(Of Long)
        Friend ReadOnly FUp As New List(Of Long)
        Friend ReadOnly EDown As New List(Of Long)
        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = NativeMethods.WM_KEYDOWN Then Received.Add(CType(m.WParam.ToInt32(), Keys))
            If m.Msg = NativeMethods.WM_KEYDOWN AndAlso m.WParam.ToInt32() = CInt(Keys.E) Then EDown.Add(Environment.TickCount64)
            If m.WParam = New IntPtr(CInt(Keys.F)) Then
                If m.Msg = NativeMethods.WM_KEYDOWN Then
                    If (m.LParam.ToInt64() And &H40000000L) <> 0 Then
                        FRepeat.Add(Environment.TickCount64)
                    Else
                        FDown.Add(Environment.TickCount64)
                    End If
                End If
                If m.Msg = NativeMethods.WM_KEYUP Then FUp.Add(Environment.TickCount64)
            End If
            MyBase.WndProc(m)
        End Sub
    End Class

    Friend Class Session
        Implements IDisposable
        Friend ReadOnly Game As Receiver
        Friend ReadOnly Root As New SimpleKeyPresserForm()
        Friend ReadOnly Account As SimpleKeyPresserForm
        Friend ReadOnly Rules As KeyPresserSettings
        Private ReadOnly _dir As IO.DirectoryInfo = IO.Directory.CreateTempSubdirectory("NeoBot-mob-combat-")
        Private ReadOnly _type As Type = GetType(SimpleKeyPresserForm)

        Public Sub New(Optional owner As String = "Hero", Optional target As Receiver = Nothing)
            Game = If(target, New Receiver())
            _type.GetField("_settingsPath", Members).SetValue(Root, IO.Path.Combine(_dir.FullName, "settings.json"))
            _type.GetMethod("InitializeGameTabs", Members).Invoke(Root, Nothing)
            Using process = Diagnostics.Process.GetCurrentProcess()
                Dim windows = {New LauncherWindowNumbering.NumberedLauncher With {.Number = 3, .Pid = process.Id, .Started = process.StartTime.ToUniversalTime().Ticks, .Handle = Game.Handle}}
                _type.GetMethod("SyncGameTabs", Members).Invoke(Root, {windows})
            End Using
            Dim tabs = DirectCast(_type.GetField("_gameTabs", Members).GetValue(Root), TabControl)
            Account = DirectCast(tabs.TabPages(1).Tag, SimpleKeyPresserForm)
            Dim grid = DirectCast(_type.GetField("_keyTable", Members).GetValue(Account), TableLayoutPanel)
            For Each token In {"E", "R", "1", "F3", "F"}
                grid.Controls.OfType(Of CheckBox).Single(Function(box) box.AccessibleName = "Enable " & token).Checked = True
            Next
            SetField("_confirmedWindowName", owner)
            CallMethod("StartPressing")
            DirectCast(_type.GetField("_timer", Members).GetValue(Account), System.Windows.Forms.Timer).Stop()
            Rules = DirectCast(_type.GetField("_settings", Members).GetValue(Account), KeyPresserSettings)
            SetField("_wasReady", True)
            SetField("_nextMobRead", Long.MaxValue)
        End Sub

        Friend Sub SetField(name As String, value As Object)
            _type.GetField(name, Members).SetValue(Account, value)
        End Sub
        Friend Function Field(name As String) As Object
            Return _type.GetField(name, Members).GetValue(Account)
        End Function
        Friend Sub CallMethod(name As String, ParamArray args As Object())
            _type.GetMethod(name, Members).Invoke(Account, args)
        End Sub
        Friend Sub Due()
            Dim clock = DirectCast(Field("_clock"), Stopwatch)
            SetField("_schedule", New KeyPressSchedule(Rules.EffectiveRepeatRules(), clock.ElapsedMilliseconds - 1000000))
        End Sub
        Friend Sub SkillsDue()
            Rules.Rules.Single(Function(rule) rule.Key = "E").IntervalSeconds = 3.9D
            Due()
            Dim clock = DirectCast(Field("_clock"), Stopwatch)
            Dim schedule = DirectCast(Field("_schedule"), KeyPressSchedule)
            schedule.RecordPress("E", clock.ElapsedMilliseconds - 1900)
            schedule.RecordPress("F", clock.ElapsedMilliseconds)
        End Sub
        Friend Function GeneralProtectsWindow(hwnd As IntPtr) As Boolean
            Dim choice = Activator.CreateInstance(_type.GetNestedType("WindowChoice", BindingFlags.NonPublic), True)
            choice.GetType().GetProperty("Handle").SetValue(choice, hwnd)
            choice.GetType().GetProperty("ProcessId").SetValue(choice, Environment.ProcessId)
            _type.GetField("_target", Members).SetValue(Root, choice)
            _type.GetMethod("StartMobFilter", Members).Invoke(Root, Nothing)
            Return CBool(_type.GetProperty("MobFilterActive", Members).GetValue(Root))
        End Function
        Friend Sub Tick()
            SetField("_nextMobRead", Long.MaxValue)
            CallMethod("OnTimerTick", Nothing, EventArgs.Empty)
            Application.DoEvents()
        End Sub
        Friend Sub Feed(name As String, age As Long, Optional owner As String = "Hero", Optional hpBar As Boolean = True,
                        Optional generation As Long = -1)
            Dim reading As New MobTargetReading With {.State = If(name Is Nothing, MobTargetState.Unreadable, If(name = "", MobTargetState.Blank, MobTargetState.Named)),
                .Character = owner, .Name = If(name, ""), .HasHealthBar = hpBar, .CapturedAt = Environment.TickCount64 - age}
            QueueReading(reading, generation)
        End Sub
        Friend Function FeedHud(frame As GameTextReading, age As Long) As MobTargetReading
            Dim reading = MobTargetReader.Read(frame, HudBarProposal.Find(frame), Environment.TickCount64 - age)
            QueueReading(reading, -1)
            Return reading
        End Function
        Private Sub QueueReading(reading As MobTargetReading, generation As Long)
            SetField("_mobTask", Task.FromResult(reading))
            SetField("_mobTaskGeneration", If(generation < 0, CLng(Field("_mobGeneration")), generation))
            Tick()
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            CallMethod("StopPressing", "Test complete.")
            Root.Dispose()
            Game.Dispose()
            _dir.Delete(True)
        End Sub
    End Class

    Friend Sub Run(check As Action(Of Boolean, String))
        CheckV2Combat(check)
        CheckLootOnDeath(check)
        CheckPickupPriority(check)
        CheckRetargetLock(check)
        CheckBlockedSkills(check)
        Using s As New Session()
            DirectCast(s.Field("_lockRetarget"), CheckBox).Checked = False
            Dim received = s.Game.Received
            Using plain As New Receiver()
                check(Not s.GeneralProtectsWindow(plain.Handle), "A General macro targeting an ordinary application retains its normal repeats")
            End Using
            check(s.GeneralProtectsWindow(s.Game.Handle), "Manually choosing an already verified game window in General keeps its target filter")
            s.Due()
            s.SetField("_manaPending", True)
            s.Feed("Avara Kara", 180)
            check(received.Contains(Keys.F) AndAlso received.Contains(Keys.D0) AndAlso
                  Not received.Intersect({Keys.R, Keys.D1, Keys.F3, Keys.E}).Any(), "One suspect target sample holds offensive keys and leaves mana recovery and loot usable")
            received.Clear()
            Dim beforeE = CLng(s.Field("_mobGeneration"))
            s.Feed("Avara Kara", 40)
            check(received.SequenceEqual({Keys.E}), "A confirmed blocked Avara Kara gets only the acquisition key in the actual timer")
            Dim useBlockList = DirectCast(s.Field("_useBlockList"), CheckBox)
            check(useBlockList.Enabled AndAlso useBlockList.Checked, "The block list switch is available while this character is running")
            received.Clear()
            useBlockList.Checked = False
            s.Due()
            s.Feed(Nothing, 5)
            check(received.Contains(Keys.E) AndAlso received.Contains(Keys.R) AndAlso received.Contains(Keys.F3) AndAlso
                  s.Rules.MobFilter.BlockedNames.Contains("Avara Kara"), "Turning the list off resumes ordinary targeting and attack keys even on an unreadable frame")
            received.Clear()
            useBlockList.Checked = True
            s.Due()
            s.Feed("Avara Kara", 130)
            check(Not received.Intersect({Keys.E, Keys.R, Keys.F3}).Any(), "Re-enabling the list waits for fresh confirmation before acting")
            received.Clear()
            beforeE = CLng(s.Field("_mobGeneration"))
            s.Feed("Avara Kara", 10)
            check(received.SequenceEqual({Keys.E}), "Re-enabling the list skips the previously saved blocked mob again")
            received.Clear()
            s.Feed("Aran", 25, generation:=beforeE)
            s.Feed("Aran", 18)
            check(received.Count = 0, "A capture from before E and one new allowed capture cannot authorize an attack")
            s.Feed("Aran", 2)
            check(received.Contains(Keys.R) AndAlso received.Contains(Keys.F3) AndAlso received.Contains(Keys.D1) AndAlso Not received.Contains(Keys.E),
                  "Two fresh allowed readings permit attack, number and function keys and retain the verified target")
            received.Clear()
            s.Due()
            s.Feed("Aran", 1300)
            s.Feed("Aran", 160, owner:="Another")
            s.Feed("Aran", 5, owner:="Another")
            check(Not received.Intersect({Keys.R, Keys.D1, Keys.F3, Keys.E}).Any(), "Stale or different-character evidence cannot attack or acquire")
            received.Clear()
            s.Rules.MobFilter.WhitelistOnly = True
            s.Rules.MobFilter.AllowedNames = {"Aran"}
            s.SetField("_nextMobAcquire", 0L)
            s.Feed("Other Mob", 130)
            s.Feed("Other Mob", 10)
            check(received.SequenceEqual({Keys.E}), "Whitelist mode reacquires a nonlisted combat target without attacking")
            received.Clear()
            s.Feed("", 90, hpBar:=False)
            s.Feed("", 10, hpBar:=False)
            check(received.Count = 0, "The blank panel immediately after acquisition cannot spam E")
            s.SetField("_nextMobAcquire", 0L)
            s.Tick()
            check(received.SequenceEqual({Keys.E}), "A verified blank panel retries acquisition when its interval expires")
            received.Clear()
            s.SetField("_mobRetries", 3)
            s.SetField("_nextMobAcquire", 0L)
            s.Feed("Hero", 150)
            s.Feed("Hero", 5)
            check(received.SequenceEqual({Keys.E}) AndAlso CLng(s.Field("_nextMobAcquire")) > Environment.TickCount64 + 4000,
                  "Selecting oneself cannot attack and repeated skips back off without permanently disabling acquisition")
            received.Clear()
            s.CallMethod("SendMobTextKey", "F3")
            Application.DoEvents()
            check(received.Count = 0, "A configured text-triggered attack also waits for a verified allowed target")
            Dim nav = DirectCast(s.Field("_map"), MapNavigator)
            DirectCast(GetType(MapNavigator).GetField("_returnState", Members).GetValue(nav), RespawnState).Pause("Return active")
            s.Due()
            s.Feed("Aran", 80)
            s.Feed("Aran", 5)
            check(received.Count = 0, "An existing return hold continues to suppress both attacks and acquisition")
        End Using
    End Sub

    Private Function TargetHud(sheet As Bitmap, sample As Integer, Optional fillWidth As Integer = -1) As GameTextReading
        Const width = 170, height = 76
        Dim frame As New GameTextReading With {.ClientSize = New Size(1024, 768), .CapturedArea = New Rectangle(419, 636, width, height),
            .Pixels = New Integer(width * height - 1) {}}
        For y = 0 To height - 1
            For x = 0 To width - 1
                ' The Fabric HUD supplies the native empty lower bar. Keep the
                ' selected mob's name, the character's HP and the frame intact.
                Dim source = If(fillWidth >= 0 AndAlso y >= 65 AndAlso y <= 73 AndAlso
                    (x < 3 OrElse (x >= 3 + fillWidth AndAlso x <= 167)), 2, sample)
                frame.Pixels(y * width + x) = sheet.GetPixel(x, source * height + y).ToArgb()
            Next
        Next
        Return frame
    End Function

    Private Function V2Hud(sheet As Bitmap, sample As Integer, fillWidth As Integer) As GameTextReading
        Dim frame = TargetHud(sheet, sample, fillWidth)
        Dim w = frame.CapturedArea.Width
        ' V2 changes the left rail and backing. Retain the native right rail,
        ' glyphs, HP fill and the exposed mirror of the top border on row 73.
        For Each mark In {(52, &HAB9C6C), (55, &HA09568), (58, &H978D65), (62, &H898160), (64, &H817C5D)}
            frame.Pixels(mark.Item1 * w) = &HFF000000 Or mark.Item2
        Next
        For y = 54 To 64
            For x = 1 To 166
                Dim i = y * w + x
                If (frame.Pixels(i) And &HFFFFFF) <> &HFFFFFF Then frame.Pixels(i) = Color.Black.ToArgb()
            Next
        Next
        ' Sample 0 has only 149 red pixels. Use the full native strip from
        ' sample 3 when testing the far right edge at maximum health.
        If fillWidth = MobTargetReader.HealthWidth Then
            For y = 65 To 73
                For x = 3 To 167
                    frame.Pixels(y * w + x) = sheet.GetPixel(x, 3 * 76 + y).ToArgb()
                Next
            Next
        End If
        For y = 65 To 72
            For x = 3 + fillWidth To 166
                frame.Pixels(y * w + x) = Color.Black.ToArgb()
            Next
        Next
        Return frame
    End Function

    Private Sub CheckV2Combat(check As Action(Of Boolean, String))
        Using stream = GetType(MobFilterCombatChecks).Assembly.GetManifestResourceStream("MobTargetHudSamples.png"),
              sheet As New Bitmap(stream), s As New Session("xBLASTx")
            Dim live = V2Hud(sheet, 0, 64), blank = V2Hud(sheet, 1, 0), covered = V2Hud(sheet, 0, 64)
            Dim read As Func(Of GameTextReading, MobTargetReading) =
                Function(frame) MobTargetReader.Read(frame, HudBarProposal.Find(frame))
            check(read(blank).State = MobTargetState.Blank AndAlso read(blank).HealthPixels.Equals(0),
                  "An exposed black V2 panel with an empty strip is a blank selection")
            For Each width In {1, 36, 94, 165}
                Dim matched = read(V2Hud(sheet, 0, width))
                check(matched.IsCombatTarget AndAlso matched.Name = "Zaku Gosu" AndAlso matched.HealthPixels.Equals(width),
                      $"A V2 target with {width} red pixels remains readable")
            Next
            Dim own = read(V2Hud(sheet, 3, 36))
            check(own.Name = own.Character AndAlso own.State = MobTargetState.Named AndAlso Not own.IsCombatTarget,
                  "The V2 player's own health strip cannot authorize a skill")
            Dim damaged = V2Hud(sheet, 0, 64)
            damaged.Pixels(58 * 170) = damaged.Pixels(58 * 170 + 167)
            check(read(damaged).State = MobTargetState.Unreadable, "Mixed V2 and original left edges are rejected")
            damaged = V2Hud(sheet, 0, 64)
            damaged.Pixels(60 * 170 + 25) = &HFF123456
            check(read(damaged).State = MobTargetState.Unreadable, "A colored overlay on the black V2 label is rejected")
            damaged = V2Hud(sheet, 0, 64)
            damaged.Pixels(70 * 170 + 21) = 0
            check(read(damaged).State = MobTargetState.Unreadable, "A broken red strip cannot approve a V2 attack")
            For y = 54 To 64
                Array.Fill(covered.Pixels, Color.Black.ToArgb(), y * 170 + 60, 50)
            Next
            For Each rule In s.Rules.Rules
                rule.Enabled = {"4", "5", "6", "R", "F3", "E", "F"}.Contains(rule.Key)
            Next
            Dim received = s.Game.Received
            s.Due()
            s.FeedHud(blank, 180)
            s.FeedHud(blank, 110)
            s.FeedHud(blank, 5)
            check(received.Count = 2 AndAlso received.Contains(Keys.E) AndAlso received.Contains(Keys.F),
                  "V2 keeps timed E and F available on an empty target panel and holds every skill")
            received.Clear()
            s.SkillsDue()
            s.FeedHud(covered, 180)
            s.FeedHud(covered, 120)
            check(received.Count = 0, "A covered V2 label with live target HP cannot authorize attacks")
            Dim target = s.FeedHud(live, 80)
            check(target.Name = "Zaku Gosu" AndAlso target.HealthPixels.Equals(64) AndAlso received.Count = 0,
                  "The first readable V2 target needs fresh confirmation before attacking")
            s.FeedHud(live, 5)
            Dim skills = {Keys.D4, Keys.D5, Keys.D6, Keys.R, Keys.F3}
            check(received.Count = skills.Length AndAlso skills.All(Function(key) received.Contains(key)),
                  "Two matching V2 captures release the pending 4, 5, 6, R and F3 repeats")
            received.Clear()
            s.CallMethod("ResetMobEvidence")
            s.Rules.MobFilter.BlockedNames = {"Zaku Gosu"}
            s.SkillsDue()
            s.FeedHud(live, 120)
            s.FeedHud(live, 5)
            check(received.SequenceEqual({Keys.E}), "The same V2 mob on the block list gets only E")
        End Using
    End Sub

    Private Sub CheckLootOnDeath(check As Action(Of Boolean, String))
        Using stream = GetType(MobFilterCombatChecks).Assembly.GetManifestResourceStream("MobTargetHudSamples.png"),
              sheet As New Bitmap(stream), s As New Session("xBLASTx")
            Dim live = TargetHud(sheet, 0), dead = TargetHud(sheet, 0, 0), blank = TargetHud(sheet, 1, 0)
            Dim nextLive = TargetHud(sheet, 7), nextDead = TargetHud(sheet, 7, 0)
            Dim target = MobTargetReader.Read(dead, HudBarProposal.Find(dead))
            check(target.State = MobTargetState.Named AndAlso target.Character = "xBLASTx" AndAlso
                  target.Name = "Zaku Gosu" AndAlso Not target.HasHealthBar AndAlso target.HealthPixels.Equals(0),
                  "The empty lower HP bar keeps the same readable player and selected mob")
            Dim sliver = TargetHud(sheet, 0, 1)
            check(MobTargetReader.Read(sliver, HudBarProposal.Find(sliver)).HealthPixels.Equals(1),
                  "Even one red pixel of target HP is still a living mob")
            Dim obscured = TargetHud(sheet, 0, 0)
            obscured.Pixels(70 * 170 + 20) = live.Pixels(70 * 170 + 20)
            check(Not MobTargetReader.Read(obscured, HudBarProposal.Find(obscured)).HealthPixels.HasValue,
                  "A remnant of red above the exposed frame invalidates an apparent zero")

            Dim loot = DirectCast(s.Field("_lootOnDeath"), CheckBox), received = s.Game.Received
            ' The hold measurement spans the 500 ms autosave. Keep the
            ' controls in sync so the fixture does not re-enable its default skills.
            Dim grid = DirectCast(s.Field("_keyTable"), TableLayoutPanel)
            For Each box In grid.Controls.OfType(Of CheckBox)()
                If box.Checked Then box.Checked = False
            Next
            s.CallMethod("SaveSettings")
            s.Due()
            s.FeedHud(live, 210)
            s.FeedHud(live, 110)
            s.FeedHud(dead, 5)
            check(loot.Enabled AndAlso Not loot.Checked AndAlso Not s.Rules.MobFilter.LootOnDeath AndAlso received.Count = 0,
                  "Loot on death starts disabled and sends no F for a dying target")

            loot.Checked = True
            s.FeedHud(dead, 220)
            check(s.Rules.MobFilter.LootOnDeath AndAlso received.Count = 0, "Enabling loot on a target already at zero cannot send F")
            s.FeedHud(live, 190)
            s.FeedHud(live, 160)
            check(received.Count = 0, "A living selected mob does not send F")
            s.FeedHud(dead, 135)
            check(received.SequenceEqual({Keys.F}), "The first named zero after live Zaku Gosu sends F with timed repeats off")
            check(s.Game.FUp.Count = 0 AndAlso s.Game.FDown.Count = 1, "Death F returns immediately with only key-down queued")
            s.FeedHud(dead, 115)
            s.Tick()
            check(received.SequenceEqual({Keys.F}), "Repeated zero readings and idle timer ticks do not loot the same death twice")
            Dim deadline = Environment.TickCount64 + 2500
            While s.Game.FUp.Count = 0 AndAlso Environment.TickCount64 < deadline
                Application.DoEvents()
                Threading.Thread.Sleep(5)
            End While
            Dim heldMs = If(s.Game.FUp.Count > 0, s.Game.FUp(0) - s.Game.FDown(0), -1L)
            check(s.Game.FUp.Count = 1 AndAlso heldMs >= 1450 AndAlso heldMs < 2100,
                  $"Death F holds for 1.5 seconds without another combat tick ({heldMs} ms)")
            s.FeedHud(nextLive, 85)
            s.FeedHud(nextLive, 55)
            s.FeedHud(nextDead, 45)
            check(received.SequenceEqual({Keys.F, Keys.F}), "A second living mob can trigger one more F on its own death")
            received.Clear()
            s.FeedHud(blank, 35)
            s.FeedHud(nextLive, 20)
            s.FeedHud(nextDead, 5)
            check(received.SequenceEqual({Keys.F}), "A fresh mob of the same species can trigger the next pickup")
            received.Clear()

            For Each interruption In {"changed target", "lost target", "stale frame", "changed character", "new selection", "covered bar"}
                s.CallMethod("ResetMobEvidence")
                s.FeedHud(live, 210)
                s.FeedHud(live, 120)
                Select Case interruption
                    Case "changed target"
                        s.FeedHud(nextDead, 70)
                        s.FeedHud(nextDead, 5)
                    Case "lost target"
                        s.FeedHud(blank, 70)
                        s.FeedHud(dead, 5)
                    Case "stale frame"
                        s.FeedHud(dead, 1300)
                    Case "changed character"
                        s.SetField("_confirmedWindowName", "AnotherPlayer")
                        s.FeedHud(dead, 5)
                        s.SetField("_confirmedWindowName", "xBLASTx")
                    Case "new selection"
                        s.CallMethod("MobSelectionChanged", Environment.TickCount64)
                        s.FeedHud(dead, 5)
                    Case "covered bar"
                        Dim covered = TargetHud(sheet, 0, 0)
                        covered.Pixels(73 * 170 + 85) = covered.Pixels(85) Xor &HFFFFFF
                        check(Not s.FeedHud(covered, 5).HealthPixels.HasValue, "A covered HP border is unreadable even with a clear name")
                End Select
                check(received.Count = 0, $"A {interruption} cannot confirm a selected mob death")
                received.Clear()
            Next

            DirectCast(s.Field("_useBlockList"), CheckBox).Checked = False
            CheckDisappearingMob(check, s, sheet, blank, dead)
            s.FeedHud(live, 350)
            s.FeedHud(sliver, 220)
            s.SetField("_pauseRepeats", True)
            s.FeedHud(dead, 120)
            s.SetField("_pauseRepeats", False)
            s.FeedHud(dead, 5)
            check(received.Count = 0, "A pause prevents pickup and cannot leave a pending F on resume")
            s.CallMethod("ResetMobEvidence")
            grid.Controls.OfType(Of CheckBox)().Single(Function(box) box.AccessibleName = "Enable F").Checked = True
            s.CallMethod("SaveSettings")
            s.Due()
            s.FeedHud(live, 200)
            s.FeedHud(live, 120)
            check(received.Count = 0, "Loot on death suppresses a due F repeat while the block list is off")
            s.FeedHud(dead, 60)
            s.Due()
            s.FeedHud(dead, 5)
            check(received.SequenceEqual({Keys.F}), "With the block list off, a death and a due F repeat still send just one F")
            received.Clear()
            Dim ups = s.Game.FUp.Count
            loot.Checked = False
            Application.DoEvents()
            check(s.Game.FUp.Count = ups + 1, "Disabling mob loot releases an outstanding F immediately")
            s.Due()
            s.Tick()
            check(received.SequenceEqual({Keys.F}) AndAlso s.Game.FUp.Count = ups + 2 AndAlso s.Game.FUp.Last() - s.Game.FDown.Last() < 150,
                  "Disabling loot on death restores the short configured F repeat")
            loot.Checked = True
            s.FeedHud(live, 100)
            s.FeedHud(dead, 10)
            ups = s.Game.FUp.Count
            s.CallMethod("StopPressing", "Stopped during a pickup.")
            Application.DoEvents()
            check(s.Game.FUp.Count = ups + 1, "Stopping a character releases its held F")
            Dim other As New MobLootKey(), reason As String = Nothing
            check(other.TryHold(s.Game.Handle, Environment.ProcessId, False, reason), "A new session can start another hold")
            Application.DoEvents()
            Threading.Thread.Sleep(260)
            other.TryHold(s.Game.Handle, Environment.ProcessId, False, reason)
            Application.DoEvents()
            Threading.Thread.Sleep(1310)
            Application.DoEvents()
            check(other.Holding AndAlso s.Game.FUp.Count = ups + 1, "An old release cannot shorten the next pickup after another kill or stop")
            other.Release()
            Application.DoEvents()
            check(s.Game.FUp.Count = ups + 2 AndAlso Not other.Holding, "Overlapping pickups end with a single release to the original game")
        End Using
    End Sub

    Private Sub CheckDisappearingMob(check As Action(Of Boolean, String), s As Session, sheet As Bitmap,
                                     blank As GameTextReading, dead As GameTextReading)
        Dim received = s.Game.Received
        ' These captures lost both the name and bar before a named zero was
        ' visible. The second target briefly regained two pixels before death.
        For Each trace In {(Sample:=0, First:=135, Last:=64), (Sample:=7, First:=23, Last:=25), (Sample:=0, First:=74, Last:=74)}
            s.CallMethod("ResetMobEvidence")
            Dim first = s.FeedHud(TargetHud(sheet, trace.Sample, trace.First), 410)
            Dim last = s.FeedHud(TargetHud(sheet, trace.Sample, trace.Last), 210)
            check(first.HealthPixels.Equals(trace.First) AndAlso last.HealthPixels.Equals(trace.Last) AndAlso received.Count = 0,
                  $"Live target HP changing from {trace.First} to {trace.Last} pixels cannot trigger F")
            Dim cleared = s.FeedHud(blank, 35)
            s.FeedHud(blank, 5)
            check(cleared.State = MobTargetState.Blank AndAlso cleared.HealthPixels.Equals(0) AndAlso received.SequenceEqual({Keys.F}),
                  $"Target HP {trace.First} to {trace.Last} to a clear blank loots exactly once")
            received.Clear()
        Next

        s.CallMethod("ResetMobEvidence")
        s.FeedHud(TargetHud(sheet, 0, 74), 150)
        s.FeedHud(blank, 5)
        check(received.Count = 0, "A single low sample before losing a selection is insufficient for a blank-panel kill")
        s.CallMethod("ResetMobEvidence")
        s.FeedHud(TargetHud(sheet, 0, 8), 210)
        s.FeedHud(dead, 145)
        check(received.SequenceEqual({Keys.F}), "One live 8-pixel bar followed by a named zero sends F immediately")
        s.FeedHud(TargetHud(sheet, 0, 2), 80)
        s.FeedHud(TargetHud(sheet, 0, 5), 40)
        s.FeedHud(blank, 5)
        check(received.SequenceEqual({Keys.F}), "A few pixels of regeneration after zero cannot loot the same kill again when it disappears")
        received.Clear()

        Dim retarget = s.Rules.Rules.Single(Function(rule) rule.Key = "E")
        For Each ending In {blank, dead}
            s.CallMethod("ResetMobEvidence")
            s.FeedHud(TargetHud(sheet, 0, 135), 410)
            s.FeedHud(TargetHud(sheet, 0, 110), 210)
            retarget.Enabled = True
            s.Due()
            s.Tick()
            retarget.Enabled = False
            s.Due()
            s.FeedHud(ending, 0)
            check(received.SequenceEqual({Keys.E}),
                  $"Without a name filter, E clears the last target before a {If(ending Is blank, "blank", "same-name zero")} frame")
            received.Clear()
        Next
        s.CallMethod("ResetMobEvidence")
    End Sub

    Private Sub CheckPickupPriority(check As Action(Of Boolean, String))
        Using stream = GetType(MobFilterCombatChecks).Assembly.GetManifestResourceStream("MobTargetHudSamples.png"),
              sheet As New Bitmap(stream), s As New Session("xBLASTx")
            Dim live = TargetHud(sheet, 0, 135), wounded = TargetHud(sheet, 0, 64), blank = TargetHud(sheet, 1, 0)
            Dim game = s.Game, loot = DirectCast(s.Field("_lootOnDeath"), CheckBox)
            loot.Checked = True
            s.CallMethod("SaveSettings")
            check(loot.Text.Contains("1.5 seconds") AndAlso s.Rules.MobFilter.LockRetarget,
                  "Mob targets shows the 1.5-second hold with locked E available")
            s.FeedHud(live, 310)
            s.FeedHud(wounded, 170)
            s.Rules.Rules.Single(Function(rule) rule.Key = "E").IntervalSeconds = 1.2D
            s.Due()
            s.Tick()
            check(game.Received.Count = 0, "A due locked E waits for the wounded mob's next HP reading")
            s.FeedHud(blank, 10)
            check(game.Received.SequenceEqual({Keys.F}) AndAlso CStr(s.Field("_currentMobAction")).Contains("Holding F (1.5 s)"),
                  "A disappearing mob starts pickup ahead of an overdue E and displays the hold")
            s.Feed("Avara Kara", 6, "xBLASTx")
            s.Feed("Avara Kara", 2, "xBLASTx")
            s.CallMethod("SendMobTextKey", "E")
            s.CallMethod("SendMobTextKey", "R")
            s.SetField("_manaPending", True)
            s.Tick()
            check(game.Received.SequenceEqual({Keys.F, Keys.D0}), "Blocked skips and text E wait for F, while mana recovery continues")
            Dim deadline = Environment.TickCount64 + 2700
            While game.EDown.Count = 0 AndAlso Environment.TickCount64 < deadline
                Threading.Thread.Sleep(25)
                s.Tick()
            End While
            Dim heldMs = If(game.FUp.Count > 0 AndAlso game.FDown.Count > 0, game.FUp(0) - game.FDown(0), -1L)
            check(game.FDown.Count = 1 AndAlso game.FRepeat.Count >= 2 AndAlso game.FUp.Count = 1 AndAlso
                  game.FRepeat.All(Function(t) t > game.FDown(0) AndAlso t <= game.FUp(0)) AndAlso heldMs >= 1450 AndAlso heldMs < 2100,
                  $"Late drops receive held F repeats with a single release ({heldMs} ms, {game.FRepeat.Count} repeats)")
            check(game.EDown.Count = 1 AndAlso game.FUp.Count = 1 AndAlso game.EDown(0) >= game.FUp(0) AndAlso
                  Not game.Received.Intersect({Keys.D1, Keys.R, Keys.F3}).Any(),
                  "The pending E runs once after F-up without an attack or a burst of missed keys")

            DirectCast(s.Field("_useBlockList"), CheckBox).Checked = False
            For Each rule In s.Rules.Rules
                rule.Enabled = rule.Key = "E"
            Next
            ' The filtered part left attack keys pending. Start the no-filter case
            ' with only E scheduled and make it due on the blank frame.
            Dim clock = DirectCast(s.Field("_clock"), Stopwatch)
            s.SetField("_schedule", New KeyPressSchedule(s.Rules.EffectiveRepeatRules(), clock.ElapsedMilliseconds))
            game.Received.Clear()
            s.FeedHud(live, 270)
            s.FeedHud(wounded, 120)
            s.Due()
            s.FeedHud(blank, 10)
            s.Tick()
            check(game.Received.SequenceEqual({Keys.F}), $"With both lists off, a simultaneous death wins over a due E ({String.Join(", ", game.Received)})")
            s.SetField("_pauseRepeats", True)
            s.Tick()
            check(game.FUp.Count = 2 AndAlso game.EDown.Count = 1, "Pausing cancels the hold without sending E")
            s.SetField("_pauseRepeats", False)
            s.Tick()
            check(game.EDown.Count = 2, "When pickup is cancelled, an overdue E is still due on resume")

            ' With HP above half, a capture already in flight can still contain
            ' the only blank frame before the next target appears.
            game.Received.Clear()
            s.FeedHud(live, 240)
            s.FeedHud(TargetHud(sheet, 0, 110), 130)
            Dim inFlight As New TaskCompletionSource(Of MobTargetReading)()
            s.SetField("_mobTask", inFlight.Task)
            s.Due()
            s.Tick()
            check(game.Received.Count = 0, "A due E cannot discard a pending HP capture with the name filter off")
            inFlight.SetResult(MobTargetReader.Read(blank, HudBarProposal.Find(blank)))
            s.Tick()
            check(game.Received.SequenceEqual({Keys.F}), "An in-flight kill goes straight to pickup before E")
            s.SetField("_disconnectActive", True)
            s.Tick()
            s.Tick()
            check(game.FUp.Count = 3 AndAlso game.EDown.Count = 2 AndAlso Not DirectCast(s.Field("_mobLootKey"), MobLootKey).Holding,
                  "A disconnect releases F and holds the queued E even with both lists off")

            Dim tracker As New MobLootTracker()
            Dim reading As MobTargetReading = Nothing
            For Each at In {1000L, 1500L, 2000L, 2250L}
                reading = MobTargetReader.Read(wounded, HudBarProposal.Find(wounded), at)
                tracker.Observe(reading)
                check(tracker.WaitBeforeRetarget(at, False, reading) = (at < 2200),
                      $"A surviving wounded mob can delay E for only 1.2 seconds (elapsed {at - 1000} ms)")
            Next
            check(tracker.WaitBeforeRetarget(2250, True, reading) AndAlso Not tracker.WaitBeforeRetarget(3000, True, reading),
                  "An in-flight capture delays E only while the last target is fresh")
        End Using
    End Sub

    Private Sub CheckBlockedSkills(check As Action(Of Boolean, String))
        Using s As New Session()
            Dim received = s.Game.Received
            For Each locked In {True, False}
                DirectCast(s.Field("_lockRetarget"), CheckBox).Checked = locked
                s.SkillsDue()
                s.SetField("_nextMobAcquire", Long.MaxValue)
                Dim oldSelection = CLng(s.Field("_mobGeneration"))
                s.Feed(If(locked, "Avara Kara", "AvaraKara"), 140)
                s.Feed("Avara Kara", 5)
                Dim schedule = DirectCast(s.Field("_schedule"), KeyPressSchedule)
                Dim clock = DirectCast(s.Field("_clock"), Stopwatch)
                Dim exceptE = KeyPresserSettings.SupportedKeys.Where(Function(k) k <> "E").ToArray()
                check(received.SequenceEqual({Keys.E}) AndAlso schedule.NextDueKey(clock.ElapsedMilliseconds + 3000, exceptE) Is Nothing,
                      $"Due skills substitute one early E and restart its 3.9 second timer even during backoff (lock={locked})")
                received.Clear()
                s.Feed("Aran", 70, generation:=oldSelection)
                s.Feed("Aran", 40)
                s.Feed(Nothing, 20)
                s.Feed("Avarakara", 80)
                s.Feed("Avarakara", 5)
                s.Tick()
                check(received.Count = 0 AndAlso CLng(s.Field("_blockedRetryAt")) <= Environment.TickCount64 + 500,
                      $"No queued attacks or duplicate E while the target settles, with a short retry limit (lock={locked})")
                For attempt = 1 To 4
                    If attempt = 1 Then
                        Threading.Thread.Sleep(475)
                    Else
                        s.SetField("_blockedRetryAt", Environment.TickCount64 - 1L)
                    End If
                    s.Feed("Avarakara", 110)
                    s.Feed("Avarakara", 4)
                Next
                check(received.SequenceEqual(Enumerable.Repeat(Keys.E, 4)),
                      $"Repeated Avarakara selections keep getting E without a long backoff or any attack (lock={locked})")
                received.Clear()
                If locked Then s.Due()
                s.Feed("Aran", 90)
                s.Feed("Aran", 3)
                check(received.Contains(Keys.R) AndAlso received.Contains(Keys.D1) AndAlso received.Contains(Keys.F3) AndAlso Not received.Contains(Keys.E),
                      $"Pending skills get the confirmed safe target before another due E (lock={locked})")
                received.Clear()
            Next

            s.CallMethod("ResetMobEvidence")
            s.SkillsDue()
            s.CallMethod("MobSelectionChanged", Environment.TickCount64)
            s.Feed("Zaku", 110)
            Dim confirmation = CLng(s.Field("_nextMobRead"))
            check(received.Count = 0 AndAlso confirmation > 0 AndAlso confirmation <= Environment.TickCount64 + 90,
                  "The first allowed target after E requests a quick second frame and holds attacks")
            s.Feed("Zaku", 5)
            check(received.Contains(Keys.R) AndAlso received.Contains(Keys.D1) AndAlso received.Contains(Keys.F3) AndAlso Not received.Contains(Keys.E),
                  "An allowed target gets the waiting attacks as soon as the second fresh frame arrives")
            received.Clear()
            s.CallMethod("ResetMobEvidence")
            s.SkillsDue()
            s.Feed("Aran", 410)
            s.Feed("Aran", 300)
            check(received.Count = 0, "An older allowed reading cannot authorize skills while waiting for the current selection")
            s.Feed("Aran", 2)
            received.Clear()
            s.SkillsDue()
            s.Tick()
            check(received.Count = 0 AndAlso CLng(s.Field("_nextMobRead")) = 0,
                  "A newly due skill requests a new frame instead of using even a recent approval from a previous tick")
            s.Rules.ManaPixel.Bar = New BarCalibration With {.OffensiveKeys = {"E"}, .ReserveBelow = 30}
            s.Feed("Avara Kara", 140)
            s.Feed("Avara Kara", 5)
            check(received.Count = 0, "Unlocked E respects the mana reserve while attacks stay blocked")
            s.Rules.ManaPixel.Bar.ReserveBelow = 0
            s.SetField("_pauseRepeats", True)
            s.Tick()
            check(received.Count = 0, "The block-list shortcut respects a repeat pause")
            s.SetField("_pauseRepeats", False)
            DirectCast(s.Field("_schedule"), KeyPressSchedule).Reset(DirectCast(s.Field("_clock"), Stopwatch).ElapsedMilliseconds)
            s.CallMethod("SendMobTextKey", "F3")
            s.CallMethod("SendMobTextKey", "R")
            s.Tick()
            check(received.SequenceEqual({Keys.E}), "Text-triggered attacks against a blocked mob substitute one E without waiting for repeats")
            received.Clear()
            s.Rules.Rules.Single(Function(r) r.Key = "E").Enabled = False
            s.CallMethod("ResetMobEvidence")
            s.Due()
            s.Feed("Avara Kara", 130)
            s.Feed("Avara Kara", 10)
            check(received.SequenceEqual({Keys.F}), "Disabling E with attacks due permits only loot on a blocked mob")
        End Using
    End Sub

    Private Sub CheckRetargetLock(check As Action(Of Boolean, String))
        Using s As New Session()
            Dim received = s.Game.Received, lockBox = DirectCast(s.Field("_lockRetarget"), CheckBox)
            check(lockBox.Enabled AndAlso lockBox.Checked, "E retargeting is locked by default and can be changed while running")
            s.Rules.Rules.Single(Function(r) r.Key = "E").IntervalSeconds = 0.2D
            s.Rules.ManaPixel.Bar = New BarCalibration With {.OffensiveKeys = {"E", "R"}, .ReserveBelow = 30}
            s.SetField("_nextMobAcquire", Long.MaxValue)
            s.Due()
            For Each name In {Nothing, Nothing, "", "Avara Kara", Nothing, ""}
                s.Feed(name, 5)
                Threading.Thread.Sleep(215)
            Next
            check(received.Where(Function(k) k <> Keys.F).SequenceEqual(Enumerable.Repeat(Keys.E, 6)),
                  "The same E timer keeps retargeting through unreadable, blank and blocked panels, low mana and filter backoff")
            received.Clear()
            s.Rules.ManaPixel.Bar.ReserveBelow = 0
            s.Feed("Aran", 150)
            s.Feed("Aran", 80)
            s.Feed("Aran", 5)
            received.Clear()
            s.Due()
            s.Tick()
            Dim retarget = received.IndexOf(Keys.E)
            check(retarget >= 0 AndAlso Not received.Skip(retarget + 1).Any() AndAlso s.Field("_mobReading") Is Nothing,
                  "An allowed mob cannot suppress a due E and the same tick cannot attack using the old target")
            received.Clear()
            s.Feed("Aran", 30, generation:=CLng(s.Field("_mobGeneration")) - 1)
            s.Feed("Avara Kara", 15)
            s.Feed("Avara Kara", 4)
            check(Not received.Intersect({Keys.R, Keys.D1, Keys.F3}).Any(), "A capture from before E cannot authorize attacks on the newly selected blocked mob")
            s.Feed("Aran", 3)
            s.Feed("Aran", 1)
            check(received.Contains(Keys.R) OrElse received.Contains(Keys.F3), "Two fresh allowed readings resume scheduled attacks between retargets")
            received.Clear()
            s.Due()
            s.Feed(Nothing, 4, owner:="OtherHero")
            check(Not received.Contains(Keys.E), "A known different character cannot receive a locked E")
            s.Feed(Nothing, 3, owner:="Hero")
            check(received.Contains(Keys.E), "A matching character can retarget again even before a mob name is readable")
            received.Clear()
            s.Rules.MobFilter.WhitelistOnly = True
            s.Rules.MobFilter.AllowedNames = {"Aran"}
            s.Feed("Other Mob", 90)
            s.Feed("Other Mob", 10)
            s.Due()
            s.Tick()
            check(received.Contains(Keys.E) AndAlso Not received.Intersect({Keys.D1, Keys.R, Keys.F3}).Any(),
                  "Whitelist mode keeps E running while holding attacks against a nonlisted mob")
            received.Clear()
            For Each rule In s.Rules.Rules
                rule.Enabled = rule.Key = "E"
            Next
            s.Due()
            s.Feed(Nothing, 4)
            s.Tick()
            check(received.SequenceEqual({Keys.E}), "E works as the only enabled repeat and is not sent twice within its interval")
            received.Clear()
            s.SetField("_disconnectActive", True)
            s.Due()
            s.Tick()
            check(received.Count = 0, "An active disconnect holds locked E even when its deadline is due")
            s.SetField("_disconnectActive", False)
            s.Rules.Rules.Single(Function(r) r.Key = "E").Enabled = False
            s.Due()
            s.Feed("Avara Kara", 5)
            check(received.Count = 0, "Disabling the E repeat keeps it off even with the lock enabled")
        End Using
    End Sub
End Module
