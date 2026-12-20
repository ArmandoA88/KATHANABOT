Imports System.IO
Imports System.Reflection
Imports System.Text.Json.Nodes
Imports System.Windows.Forms
Imports TantraBot

Friend Module ManaRefillSettingsChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim folder = Directory.CreateTempSubdirectory("MANCO-refill-")
        Try
            Dim settingsPath = Path.Combine(folder.FullName, "settings.json")
            File.WriteAllText(settingsPath, "{}")
            Dim settings = KeyPresserSettings.Load(settingsPath)
            check(Defaults(settings), "Existing profiles start with mana refill off, 10 seconds, three attempts and inventory restoration")
            check(HpDefaults(settings), "Existing profiles start with HP refill off and Critical health selected")
            CheckDialog(settings, check)
            CheckHpDialog(settings, check)
            settings.Save(settingsPath)
            Dim saved = KeyPresserSettings.Load(settingsPath)
            check(Custom(saved), "Mana refill preferences survive a settings round trip")
            check(HpCustom(saved), "HP refill preferences and shortcut selection survive a settings round trip")
            Dim backupPath = Path.Combine(folder.FullName, "backup.json")
            ProfileBackup.Export(backupPath, saved)
            Dim restored As New KeyPresserSettings
            ProfileBackup.Restore(backupPath, restored)
            check(Custom(restored), "Profile backups restore all five mana refill preferences")
            check(HpCustom(restored), "Profile backups restore HP refill independently of mana")

            Dim legacy = JsonNode.Parse(File.ReadAllText(backupPath)).AsObject()
            For Each name In {"AutoRefillHpSlot", "HpRefillUseHealth", "HpRefillIntervalSeconds", "HpRefillMaxAttempts", "HpRefillOpenInventory", "HpRefillRestoreInventory"}
                legacy.Remove(name)
            Next
            File.WriteAllText(backupPath, legacy.ToJsonString())
            ProfileBackup.Restore(backupPath, restored)
            check(HpDefaults(restored) AndAlso Custom(restored), "Restoring a mana-only backup resets HP refill and preserves mana")
            For Each name In {"AutoRefillManaSlot", "ManaRefillIntervalSeconds", "ManaRefillMaxAttempts", "ManaRefillOpenInventory", "ManaRefillRestoreInventory"}
                legacy.Remove(name)
            Next
            File.WriteAllText(backupPath, legacy.ToJsonString())
            ProfileBackup.Restore(backupPath, restored)
            check(Defaults(restored), "Restoring an older profile clears a previous mana refill opt-in")
            restored.ManaRefillIntervalSeconds = -10
            restored.ManaRefillMaxAttempts = Integer.MaxValue
            restored.HpRefillIntervalSeconds = Integer.MaxValue
            restored.HpRefillMaxAttempts = 0
            restored.Normalize()
            check(restored.ManaRefillIntervalSeconds = 5 AndAlso restored.ManaRefillMaxAttempts = 10, "Invalid settings cannot cause rapid or unlimited attempts")
            check(restored.HpRefillIntervalSeconds = 3600 AndAlso restored.HpRefillMaxAttempts = 1, "HP refill caps its interval and always allows at least one attempt")
            restored.ManaRefillIntervalSeconds = Integer.MaxValue
            restored.ManaRefillMaxAttempts = 0
            restored.HpRefillIntervalSeconds = -1
            restored.HpRefillMaxAttempts = Integer.MaxValue
            restored.Normalize()
            check(restored.ManaRefillIntervalSeconds = 3600 AndAlso restored.ManaRefillMaxAttempts = 1, "Refill interval and attempt limits also bound the opposite extremes")
            check(restored.HpRefillIntervalSeconds = 5 AndAlso restored.HpRefillMaxAttempts = 10, "HP refill limits rapid checks and repeated failures")
            CheckMatch(settingsPath, saved, check)
        Finally
            folder.Delete(recursive:=True)
        End Try
    End Sub

    Private Function Defaults(settings As KeyPresserSettings) As Boolean
        Return Not settings.AutoRefillManaSlot AndAlso settings.ManaRefillIntervalSeconds = 10 AndAlso
            settings.ManaRefillMaxAttempts = 3 AndAlso settings.ManaRefillOpenInventory AndAlso settings.ManaRefillRestoreInventory
    End Function

    Private Function Custom(settings As KeyPresserSettings) As Boolean
        Return settings.AutoRefillManaSlot AndAlso settings.ManaRefillIntervalSeconds = 47 AndAlso
            settings.ManaRefillMaxAttempts = 6 AndAlso Not settings.ManaRefillOpenInventory AndAlso Not settings.ManaRefillRestoreInventory
    End Function

    Private Function HpDefaults(settings As KeyPresserSettings) As Boolean
        Return Not settings.AutoRefillHpSlot AndAlso Not settings.HpRefillUseHealth AndAlso settings.HpRefillIntervalSeconds = 10 AndAlso
            settings.HpRefillMaxAttempts = 3 AndAlso settings.HpRefillOpenInventory AndAlso settings.HpRefillRestoreInventory
    End Function

    Private Function HpCustom(settings As KeyPresserSettings, Optional useHealth As Boolean = True) As Boolean
        Return settings.AutoRefillHpSlot AndAlso settings.HpRefillUseHealth = useHealth AndAlso settings.HpRefillIntervalSeconds = 31 AndAlso
            settings.HpRefillMaxAttempts = 4 AndAlso Not settings.HpRefillOpenInventory AndAlso Not settings.HpRefillRestoreInventory
    End Function

    Private Sub CheckDialog(settings As KeyPresserSettings, check As Action(Of Boolean, String))
        For Each rule In {PixelTriggerRule.ManaDefault(), New PixelTriggerRule With {.Enabled = True, .Key = "F10"}}
            Using dialog As New SimpleKeyPresserForm.PotionRefillDialog(settings, rule, general:=False)
                check(Not dialog.OptIn.Enabled, "Disabled Mana recovery or F10 cannot enable slot 10 refill")
            End Using
        Next
        settings.ManaPixel = New PixelTriggerRule With {.Enabled = True, .HasPoint = True, .UsePixelCoordinates = True,
            .PixelX = 11, .PixelY = 19, .Blue = 255, .Key = "0"}
        Using dialog As New SimpleKeyPresserForm.PotionRefillDialog(settings, settings.ManaPixel, general:=True)
            check(dialog.OptIn.Enabled AndAlso Not dialog.OptIn.Checked AndAlso Not dialog.CheckSeconds.Enabled,
                  "General can prepare refill for numbered games once Mana uses number row 0")
            dialog.OptIn.Checked = True
            dialog.CheckSeconds.Value = 47
            dialog.Attempts.Value = 6
            dialog.RestoreInventory.Checked = False
            dialog.OpenInventory.Checked = False
            check(Defaults(settings) AndAlso Not dialog.RestoreInventory.Enabled, "Refill edits wait for Save and restoration depends on opening inventory")
            dialog.ApplyTo(settings)
        End Using
    End Sub

    Private Sub CheckHpDialog(settings As KeyPresserSettings, check As Action(Of Boolean, String))
        Dim rule As New PixelTriggerRule With {.Enabled = True}
        For Each key In {"0", "10", "F1", "F10", "E", " 1", "１", "", Nothing}
            rule.Key = key
            check(KeyPresserSettings.HpRefillSlot(rule) = -1, $"HP refill rejects invalid shortcut '{key}'")
        Next
        check(Enumerable.Range(1, 9).All(Function(slot) KeyPresserSettings.HpRefillSlot(
              New PixelTriggerRule With {.Enabled = True, .Key = slot.ToString()}) = slot), "HP refill accepts every number-row key from 1 through 9")
        settings.CriticalPixel = New PixelTriggerRule With {.Enabled = True, .HasPoint = True, .Key = "1", .Red = 255}
        settings.HealthPixel = New PixelTriggerRule With {.Enabled = True, .HasPoint = True, .Key = "2", .Red = 255}
        Using dialog As New SimpleKeyPresserForm.PotionRefillDialog(settings, settings.CriticalPixel, settings.HealthPixel, general:=True)
            check(dialog.UseCritical.Checked AndAlso dialog.UseCritical.Text.Contains("key 1") AndAlso
                  dialog.UseHealth.Text.Contains("key 2") AndAlso dialog.OptIn.Enabled AndAlso Not dialog.OptIn.Checked,
                  "HP refill displays both configured keys and defaults to the critical rule without opting in")
            dialog.UseHealth.Checked = True
            dialog.OptIn.Checked = True
            dialog.CheckSeconds.Value = 31
            dialog.Attempts.Value = 4
            dialog.RestoreInventory.Checked = False
            dialog.OpenInventory.Checked = False
            check(HpDefaults(settings) AndAlso Not dialog.RestoreInventory.Enabled, "HP edits wait for Save and restoration depends on opening inventory")
            dialog.ApplyTo(settings)
            check(HpCustom(settings) AndAlso Custom(settings), "Choosing Health for HP potions leaves mana refill unchanged")
        End Using
        Dim disabled = PixelTriggerRule.HealthDefault()
        Dim snapshot = settings.HpRefillSnapshot()
        Using dialog As New SimpleKeyPresserForm.PotionRefillDialog(snapshot, settings.CriticalPixel, disabled, general:=False)
            Dim save = DirectCast(dialog.AcceptButton, Button)
            check(dialog.UseHealth.Checked AndAlso dialog.OptIn.Checked AndAlso dialog.OptIn.Enabled AndAlso Not save.Enabled,
                  "A disabled HP rule allows turning refill off or choosing a valid key")
            dialog.UseCritical.Checked = True
            check(save.Enabled, "Switching to a valid Critical health key allows saving")
            dialog.UseHealth.Checked = True
            dialog.OptIn.Checked = False
            check(save.Enabled AndAlso Not dialog.OptIn.Enabled, "A disabled Health key cannot be opted back in")
            dialog.ApplyTo(snapshot)
            check(Not snapshot.AutoRefillHpSlot AndAlso HpCustom(settings), "Disabling HP refill works without changing the source profile")
        End Using
    End Sub

    Private Sub CheckMatch(settingsPath As String, source As KeyPresserSettings, check As Action(Of Boolean, String))
        Using first As New Form, second As New Form, root As New SimpleKeyPresserForm
            Dim t = root.GetType()
            t.GetField("_settingsPath", Members).SetValue(root, settingsPath)
            Dim field = t.GetField("_settings", Members)
            field.SetValue(root, source)
            DirectCast(t.GetField("_manaWatch", Members).GetValue(root), PixelWatchControl).LoadRule(source.ManaPixel)
            DirectCast(t.GetField("_criticalWatch", Members).GetValue(root), PixelWatchControl).LoadRule(source.CriticalPixel)
            DirectCast(t.GetField("_healthWatch", Members).GetValue(root), PixelWatchControl).LoadRule(source.HealthPixel)
            t.GetMethod("InitializeGameTabs", Members).Invoke(root, Nothing)
            Dim tabs = DirectCast(t.GetField("_gameTabs", Members).GetValue(root), TabControl)
            Dim tabHandle = tabs.Handle
            Dim windows = {
                New LauncherWindowNumbering.NumberedLauncher With {.Number = 1, .Handle = first.Handle, .Pid = Environment.ProcessId, .Started = 1234},
                New LauncherWindowNumbering.NumberedLauncher With {.Number = 2, .Handle = second.Handle, .Pid = Environment.ProcessId, .Started = 1234}}
            t.GetMethod("SyncGameTabs", Members).Invoke(root, New Object() {windows})
            Dim game = DirectCast(tabs.TabPages(1).Tag, SimpleKeyPresserForm)
            Dim target = DirectCast(field.GetValue(game), KeyPresserSettings)
            Dim untouched = DirectCast(field.GetValue(tabs.TabPages(2).Tag), KeyPresserSettings)
            check(Defaults(target) AndAlso Defaults(untouched), "New games never inherit General's mana refill settings automatically")
            check(HpDefaults(target) AndAlso HpDefaults(untouched), "New games never inherit General's HP refill opt-in")
            For Each controller In {root, game}
                Dim button = DirectCast(t.GetField("_manaRefillButton", Members).GetValue(controller), Button)
                check(button.Parent.Parent.Text = "Auto heal / mana", "General and numbered tabs offer Mana refill in Auto heal / mana")
                Dim hpButton = DirectCast(t.GetField("_hpRefillButton", Members).GetValue(controller), Button)
                check(hpButton.Parent Is button.Parent, "General and numbered tabs offer HP refill beside Mana refill")
            Next

            Dim flags = t.GetNestedType("RecoveryRules", BindingFlags.NonPublic)
            Dim match As Action(Of String) = Sub(rule) t.GetMethod("MatchRecoveryRules", Members).Invoke(root,
                New Object() {[Enum].Parse(flags, rule), rule, New SimpleKeyPresserForm() {game}})
            match("Mana")
            Dim targetPath = CStr(t.GetField("_settingsPath", Members).GetValue(game))
            Dim saved = KeyPresserSettings.Load(targetPath)
            check(Custom(saved) AndAlso saved.ManaPixel.Enabled AndAlso saved.ManaPixel.Key = "0" AndAlso Defaults(untouched),
                  "Mana Match saves the recovery key and all refill preferences on the selected game only")
            match("Critical")
            check(HpDefaults(target), "Mana and Critical matches leave HP refill alone when the source uses Health")
            source.CopyManaRefillFrom(New KeyPresserSettings)
            match("Health")
            check(Custom(target) AndAlso Custom(KeyPresserSettings.Load(targetPath)), "Later source changes and Health-only matches leave the copied refill settings alone")
            saved = KeyPresserSettings.Load(targetPath)
            check(HpCustom(saved) AndAlso saved.HealthPixel.Enabled AndAlso saved.HealthPixel.Key = "2" AndAlso HpDefaults(untouched),
                  "Matching Health copies its HP refill settings to the selected game only")
            source.HpRefillUseHealth = False
            match("Health")
            check(HpCustom(target), "Changing the source to Critical and matching Health does not overwrite the previous selection")
            match("Critical")
            saved = KeyPresserSettings.Load(targetPath)
            check(HpCustom(saved, False) AndAlso saved.CriticalPixel.Enabled AndAlso saved.CriticalPixel.Key = "1" AndAlso Custom(saved),
                  "Matching Critical copies the selected HP refill rule and leaves mana alone")
            Directory.CreateDirectory(targetPath & ".tmp")
            source.CopyHpRefillFrom(New KeyPresserSettings)
            match("Critical")
            check(HpCustom(target, False) AndAlso HpCustom(KeyPresserSettings.Load(targetPath), False), "A failed save rolls back HP refill preferences")
            match("Mana")
            check(Custom(target), "A failed save rolls back the refill preferences along with the Mana rule")
        End Using
    End Sub
End Module
