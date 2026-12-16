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
                Dim canRefill = t.GetMethod("CanRefillMana", Members)
                Dim ready As Func(Of Boolean) = Function() CBool(canRefill.Invoke(game, {Owner}))
                Dim poll As Func(Of Boolean) = Function() CBool(t.GetMethod("CheckManaRefill", Members).Invoke(game, Nothing))
                Dim settings = DirectCast(field("_settings"), KeyPresserSettings)
                put("_target", DirectCast(field("_targets"), ComboBox).SelectedItem)
                put("_running", True)
                put("_wasReady", True)
                put("_confirmedWindowName", Owner)
                settings.ExpectedCharacterName = Owner
                settings.ManaPixel.Enabled = True
                settings.ManaPixel.Key = "0"
                check(Not ready() AndAlso Not poll() AndAlso field("_manaCheck") Is Nothing,
                      "An ordinary mana rule never arms inventory refill without opt-in")
                settings.AutoRefillManaSlot = True
                check(ready() AndAlso Not CBool(canRefill.Invoke(game, {"OtherPlayer"})),
                      "Only the confirmed owner of the running numbered game can refill slot 10")
                settings.ManaPixel.Key = "F10"
                check(Not ready(), "F10 cannot substitute for number-row 0 during refill")
                settings.ManaPixel.Key = "0"
                put("_characterName", "OtherPlayer")
                check(Not ready(), "A different current HUD name interrupts refill")
                put("_characterName", Owner)

                Dim paused = t.GetField("_groupPaused", Members)
                paused.SetValue(root, True)
                check(Not ready(), "Pausing all accounts suspends mana refill")
                paused.SetValue(root, False)
                Dim logins = DirectCast(field("_loginWindows"), Dictionary(Of Long, LauncherWindowNumbering.NumberedLauncher))
                logins(window.Number) = window
                check(Not ready(), "Pending login blocks mana inventory input")
                logins.Clear()
                Dim death = DirectCast(field("_deathEpisode"), DisconnectRecovery.DeathEpisode)
                death.Confirmed = True
                check(Not ready(), "A confirmed death blocks mana refill")
                death.Confirmed = False
                Dim state = DirectCast(GetType(MapNavigator).GetField("_returnState", Members).GetValue(field("_map")), RespawnState)
                state.Phase = RespawnPhase.Walking
                check(Not ready(), "A farm return retains control of inventory")
                state.Phase = RespawnPhase.Monitoring

                ' Exercise scheduling and cancellation without starting a frame capture.
                put("_nextManaSlotAt", Environment.TickCount64 + 60000)
                check(ready() AndAlso Not poll() AndAlso field("_manaCheck") Is Nothing,
                      "A ready game waits for its next scheduled mana inspection")
                Dim pending As New ManaRefillCheck()
                put("_manaCheck", pending)
                put("_manaRefillNotice", "Previous attempt")
                t.GetMethod("StopPressing", Members).Invoke(game, {"Stopped."})
                check(Not ready() AndAlso Not poll() AndAlso field("_manaCheck") Is Nothing AndAlso
                      CStr(field("_manaRefillNotice")) = "" AndAlso CLng(field("_nextManaSlotAt")) = 0,
                      "Stop invalidates the pending inspection and clears its schedule and notice")
            End Using
        Finally
            folder.Delete(recursive:=True)
        End Try
    End Sub
End Module
