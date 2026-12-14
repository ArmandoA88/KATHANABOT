Imports System.Diagnostics
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module MobFilterCombatChecks
    Private Const Members As BindingFlags = BindingFlags.NonPublic Or BindingFlags.Instance

    Private Class Receiver
        Inherits Form
        Public ReadOnly Received As New List(Of Keys)
        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = NativeMethods.WM_KEYDOWN Then Received.Add(CType(m.WParam.ToInt32(), Keys))
            MyBase.WndProc(m)
        End Sub
    End Class

    Private Class Session
        Implements IDisposable
        Friend ReadOnly Game As New Receiver()
        Friend ReadOnly Root As New SimpleKeyPresserForm()
        Friend ReadOnly Account As SimpleKeyPresserForm
        Friend ReadOnly Rules As KeyPresserSettings
        Private ReadOnly _dir As IO.DirectoryInfo = IO.Directory.CreateTempSubdirectory("NeoBot-mob-combat-")
        Private ReadOnly _type As Type = GetType(SimpleKeyPresserForm)

        Public Sub New()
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
            SetField("_confirmedWindowName", "Hero")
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
