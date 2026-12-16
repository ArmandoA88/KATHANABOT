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
            CheckDialog(settings, check)
            settings.Save(settingsPath)
            Dim saved = KeyPresserSettings.Load(settingsPath)
            check(Custom(saved), "Mana refill preferences survive a settings round trip")
            Dim backupPath = Path.Combine(folder.FullName, "backup.json")
            ProfileBackup.Export(backupPath, saved)
            Dim restored As New KeyPresserSettings
            ProfileBackup.Restore(backupPath, restored)
            check(Custom(restored), "Profile backups restore all five mana refill preferences")

            Dim legacy = JsonNode.Parse(File.ReadAllText(backupPath)).AsObject()
            For Each name In {"AutoRefillManaSlot", "ManaRefillIntervalSeconds", "ManaRefillMaxAttempts", "ManaRefillOpenInventory", "ManaRefillRestoreInventory"}
                legacy.Remove(name)
            Next
            File.WriteAllText(backupPath, legacy.ToJsonString())
            ProfileBackup.Restore(backupPath, restored)
            check(Defaults(restored), "Restoring an older profile clears a previous mana refill opt-in")
            restored.ManaRefillIntervalSeconds = -10
            restored.ManaRefillMaxAttempts = Integer.MaxValue
            restored.Normalize()
            check(restored.ManaRefillIntervalSeconds = 5 AndAlso restored.ManaRefillMaxAttempts = 10, "Invalid settings cannot cause rapid or unlimited attempts")
            restored.ManaRefillIntervalSeconds = Integer.MaxValue
            restored.ManaRefillMaxAttempts = 0
            restored.Normalize()
            check(restored.ManaRefillIntervalSeconds = 3600 AndAlso restored.ManaRefillMaxAttempts = 1, "Refill interval and attempt limits also bound the opposite extremes")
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

    Private Sub CheckDialog(settings As KeyPresserSettings, check As Action(Of Boolean, String))
        For Each rule In {PixelTriggerRule.ManaDefault(), New PixelTriggerRule With {.Enabled = True, .Key = "F10"}}
            Using dialog As New SimpleKeyPresserForm.ManaRefillDialog(settings, rule, general:=False)
                check(Not dialog.OptIn.Enabled, "Disabled Mana recovery or F10 cannot enable slot 10 refill")
            End Using
        Next
        settings.ManaPixel = New PixelTriggerRule With {.Enabled = True, .HasPoint = True, .UsePixelCoordinates = True,
            .PixelX = 11, .PixelY = 19, .Blue = 255, .Key = "0"}
        Using dialog As New SimpleKeyPresserForm.ManaRefillDialog(settings, settings.ManaPixel, general:=True)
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

    Private Sub CheckMatch(settingsPath As String, source As KeyPresserSettings, check As Action(Of Boolean, String))
        Using first As New Form, second As New Form, root As New SimpleKeyPresserForm
            Dim t = root.GetType()
            t.GetField("_settingsPath", Members).SetValue(root, settingsPath)
            Dim field = t.GetField("_settings", Members)
            field.SetValue(root, source)
            DirectCast(t.GetField("_manaWatch", Members).GetValue(root), PixelWatchControl).LoadRule(source.ManaPixel)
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
            For Each controller In {root, game}
                Dim button = DirectCast(t.GetField("_manaRefillButton", Members).GetValue(controller), Button)
                check(button.Parent.Parent.Text = "Auto heal / mana", "General and numbered tabs offer Mana refill in Auto heal / mana")
            Next

            Dim flags = t.GetNestedType("RecoveryRules", BindingFlags.NonPublic)
            Dim match As Action(Of String) = Sub(rule) t.GetMethod("MatchRecoveryRules", Members).Invoke(root,
                New Object() {[Enum].Parse(flags, rule), rule, New SimpleKeyPresserForm() {game}})
            match("Mana")
            Dim targetPath = CStr(t.GetField("_settingsPath", Members).GetValue(game))
            Dim saved = KeyPresserSettings.Load(targetPath)
            check(Custom(saved) AndAlso saved.ManaPixel.Enabled AndAlso saved.ManaPixel.Key = "0" AndAlso Defaults(untouched),
                  "Mana Match saves the recovery key and all refill preferences on the selected game only")
            source.CopyManaRefillFrom(New KeyPresserSettings)
            match("Health")
            check(Custom(target) AndAlso Custom(KeyPresserSettings.Load(targetPath)), "Later source changes and Health-only matches leave the copied refill settings alone")
            Directory.CreateDirectory(targetPath & ".tmp")
            match("Mana")
            check(Custom(target), "A failed save rolls back the refill preferences along with the Mana rule")
        End Using
    End Sub
End Module
