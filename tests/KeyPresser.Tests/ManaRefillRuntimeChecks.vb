Imports System.IO
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module ManaRefillRuntimeChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Private Const Owner As String = "ManaTester"

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim folder = Directory.CreateTempSubdirectory("MANCO-mana-runtime-")
        Try
            Using self = Diagnostics.Process.GetCurrentProcess(), receiver As New Form With {.ClientSize = MapNavigator.GameSize},
                  root As New SimpleKeyPresserForm()
                Dim t = root.GetType()
                t.GetField("_settingsPath", Members).SetValue(root, Path.Combine(folder.FullName, "settings.json"))
                t.GetMethod("InitializeGameTabs", Members).Invoke(root, Nothing)
                Dim tabs = DirectCast(t.GetField("_gameTabs", Members).GetValue(root), TabControl)
                Dim tabHandle = tabs.Handle
                Dim window As New LauncherWindowNumbering.NumberedLauncher With {
                    .Number = 1, .Handle = receiver.Handle, .Pid = self.Id, .Started = self.StartTime.ToUniversalTime().Ticks}
                Dim windows = {window}
                t.GetMethod("SyncGameTabs", Members).Invoke(root, New Object() {windows})
                Dim game = DirectCast(tabs.TabPages(1).Tag, SimpleKeyPresserForm)
                Dim field As Func(Of String, Object) = Function(name) t.GetField(name, Members).GetValue(game)
                Dim put As Action(Of String, Object) = Sub(name, value) t.GetField(name, Members).SetValue(game, value)
                Dim canRefill = t.GetMethod("CanRefillPotion", Members)
                Dim ready As Func(Of Integer, Boolean) = Function(slot) CBool(canRefill.Invoke(game, {Owner, slot}))
                Dim poll As Func(Of Boolean) = Function() CBool(t.GetMethod("CheckPotionRefill", Members).Invoke(game, Nothing))
                Dim settings = DirectCast(field("_settings"), KeyPresserSettings)
                put("_target", DirectCast(field("_targets"), ComboBox).SelectedItem)
                put("_running", True)
                put("_wasReady", True)
                put("_confirmedWindowName", Owner)
                settings.ExpectedCharacterName = Owner
                settings.ManaPixel.Enabled = True
                settings.ManaPixel.Key = "0"
                settings.CriticalPixel.Enabled = True
                settings.CriticalPixel.Key = "1"
                settings.HealthPixel.Enabled = True
                settings.HealthPixel.Key = "2"
                check(Not ready(0) AndAlso Not ready(1) AndAlso Not poll() AndAlso field("_potionCheck") Is Nothing,
                      "Ordinary health and mana recovery never arm inventory refill without opt-in")
                settings.AutoRefillManaSlot = True
                check(ready(0) AndAlso Not ready(1) AndAlso Not CBool(canRefill.Invoke(game, {"OtherPlayer", 0})),
                      "Mana refill is independent of HP and requires the confirmed character")
                settings.ManaPixel.Key = "F10"
                check(Not ready(0), "F10 cannot substitute for number-row 0 during refill")
                settings.AutoRefillHpSlot = True
                check(ready(1) AndAlso Not ready(2) AndAlso Not CBool(canRefill.Invoke(game, {"OtherPlayer", 1})),
                      "HP refill defaults to the confirmed character's Critical health shortcut")
                settings.HpRefillUseHealth = True
                check(ready(2) AndAlso Not ready(1), "Choosing Health invalidates an in-flight Critical health refill")
                settings.HealthPixel.Key = "0"
                check(Not ready(0) AndAlso Not ready(2), "HP cannot refill the reserved mana key or an outdated shortcut")
                settings.HealthPixel.Key = "2"
                settings.ManaPixel.Key = "0"
                put("_characterName", "OtherPlayer")
                check(Not ready(0) AndAlso Not ready(2), "A different current HUD name interrupts both refills")
                put("_characterName", Owner)

                Dim paused = t.GetField("_groupPaused", Members)
                paused.SetValue(root, True)
                check(Not ready(0) AndAlso Not ready(2), "Pausing all accounts suspends both refills")
                paused.SetValue(root, False)
                Dim logins = DirectCast(field("_loginWindows"), Dictionary(Of Long, LauncherWindowNumbering.NumberedLauncher))
                logins(window.Number) = window
                check(Not ready(0) AndAlso Not ready(2), "Pending login blocks potion inventory input")
                logins.Clear()
                Dim death = DirectCast(field("_deathEpisode"), DisconnectRecovery.DeathEpisode)
                death.Confirmed = True
                check(Not ready(0) AndAlso Not ready(2), "A confirmed death blocks both refills")
                death.Confirmed = False
                Dim state = DirectCast(GetType(MapNavigator).GetField("_returnState", Members).GetValue(field("_map")), RespawnState)
                state.Phase = RespawnPhase.Walking
                check(Not ready(0) AndAlso Not ready(2), "A farm return retains control of inventory")
                state.Phase = RespawnPhase.Monitoring

                ' Exercise scheduling and cancellation without starting a frame capture.
                Dim mana = DirectCast(field("_manaRefill"), PotionRefillSchedule)
                Dim hp = DirectCast(field("_hpRefill"), PotionRefillSchedule)
                Dim now = Environment.TickCount64
                Dim due As Func(Of Integer) = Function() CInt(t.GetMethod("DuePotionSlot", Members).Invoke(game, {now}))
                check(due() = 2, "HP is inspected first when both checks are due together")
                hp.CooldownUntil = now + 60000
                hp.FailedDrags = 3
                check(due() = 0 AndAlso mana.FailedDrags = 0, "Missing HP stock and failed drags leave mana available")
                hp.CooldownUntil = 0
                mana.NextCheckAt = now + 60000
                hp.NextCheckAt = now + 60000
                check(ready(0) AndAlso ready(2) AndAlso Not poll() AndAlso field("_potionCheck") Is Nothing,
                      "A ready game waits for each scheduled inspection")
                Dim sent = t.GetMethod("NotePotionAttempt", Members)
                sent.Invoke(game, {settings.CriticalPixel, True})
                sent.Invoke(game, {settings.CriticalPixel, True})
                check(due() = -1, "Unrelated healing never accelerates the selected HP refill")
                put("_healthPercent", 25)
                sent.Invoke(game, {settings.HealthPixel, True})
                put("_healthPercent", 50)
                sent.Invoke(game, {settings.HealthPixel, True})
                check(due() = -1, "HP recovery resets the repeated-key check")
                sent.Invoke(game, {settings.HealthPixel, True})
                check(hp.NextCheckAt <= Environment.TickCount64 AndAlso mana.NextCheckAt > now,
                      "Two selected potion presses without HP gain advance only the HP inspection")
                Dim pending As New ManaRefillCheck(2)
                put("_potionCheck", pending)
                t.GetMethod("ResetManaRefill", Members).Invoke(game, Nothing)
                check(Not poll() AndAlso field("_potionCheck") Is pending, "A mana reset and due inspection cannot displace active HP work")
                hp.Notice = "Previous attempt"
                t.GetMethod("StopPressing", Members).Invoke(game, {"Stopped."})
                Dim cleared = DirectCast(field("_hpRefill"), PotionRefillSchedule)
                check(Not ready(0) AndAlso Not ready(2) AndAlso Not poll() AndAlso field("_potionCheck") Is Nothing AndAlso
                      cleared.Notice = "" AndAlso cleared.NextCheckAt = 0 AndAlso cleared.FailedDrags = 0,
                      "Stop invalidates the pending inspection and clears its schedule, notice and failed drags")
            End Using
        Finally
            folder.Delete(recursive:=True)
        End Try
    End Sub
End Module
