Imports System.IO
Imports System.Reflection
Imports System.Text.Json.Nodes
Imports System.Windows.Forms
Imports TantraBot

Friend Module MobFilterSettingsChecks
    Friend Sub Run(check As Action(Of Boolean, String))
        Dim directory = IO.Directory.CreateTempSubdirectory("NeoBot.MobFilter.")
        Dim path = IO.Path.Combine(directory.FullName, "game.json")
        Dim backup = IO.Path.Combine(directory.FullName, "backup.json")
        Try
            File.WriteAllText(path, "{}")
            Dim old = KeyPresserSettings.Load(path)
            Dim filter = old.MobFilter
            check(Not filter.LootOnDeath, "Older profiles leave automatic looting off")
            check(filter.LockRetarget AndAlso filter.UseBlockList AndAlso filter.IsActive AndAlso Not filter.WhitelistOnly AndAlso Not filter.AllowsName(" AVARA" & vbTab & "Kara ") AndAlso
                  filter.AllowsName("Avara Karana") AndAlso filter.AllowsName("Avara-Kara") AndAlso Not filter.AllowsName(""),
                  "An older profile blocks Avara Kara by exact case-independent name and preserves punctuation and longer names")
            check(Not filter.AllowsName("Avarakara") AndAlso filter.AllowsName("Avarakarana"),
                  "A missing word gap still blocks Avara Kara without matching longer names")
            filter.BlockedNames = {"AVARAKARA", "Jungle Tiger"}
            check(Not filter.AllowsName("Avara Kara") AndAlso filter.AllowsName("JungleTiger"),
                  "A one-word Avarakara entry covers the spaced HUD name and keeps other names exact")
            filter.BlockedNames = {"  Avara   Kara  ", "AVARA KARA", " "}
            filter.AllowedNames = {"Avara Kara", " Jungle  Tiger ", "jungle tiger"}
            filter.WhitelistOnly = True
            check(filter.BlockedNames.SequenceEqual({"Avara Kara"}) AndAlso filter.AllowedNames.SequenceEqual({"Avara Kara", "Jungle Tiger"}) AndAlso
                  Not filter.AllowsName("Avara Kara") AndAlso filter.AllowsName("jungle tiger") AndAlso Not filter.AllowsName("Tiger"),
                  "Whitelist and blacklist entries are normalized and deduplicated, and a blocked entry wins an overlap")
            filter.UseBlockList = False
            filter.LockRetarget = False
            filter.LootOnDeath = True
            check(filter.IsActive AndAlso filter.AllowsName("Avara Kara") AndAlso Not filter.AllowsName("Tiger") AndAlso Not filter.AllowsName(""),
                  "Disabling the block list lets an allowed overlapping name through while the whitelist still applies")
            old.Save(path)
            Dim restored = KeyPresserSettings.Load(path)
            check(restored.MobFilter.LootOnDeath, "Loot on death survives reopening a character profile")
            check(Not restored.MobFilter.LockRetarget AndAlso Not restored.MobFilter.UseBlockList AndAlso restored.MobFilter.WhitelistOnly AndAlso restored.MobFilter.AllowsName("Jungle Tiger") AndAlso Not restored.MobFilter.AllowsName("Tiger"),
                  "A character profile retains whitelist mode and both lists after reopening")
            ProfileBackup.Export(backup, old)
            Dim destination As New KeyPresserSettings With {.ExpectedCharacterName = "OtherSlot"}
            ProfileBackup.Restore(backup, destination)
            check(destination.MobFilter.LootOnDeath, "A portable profile restores the loot setting")
            check(destination.ExpectedCharacterName = "OtherSlot" AndAlso Not destination.MobFilter.LockRetarget AndAlso Not destination.MobFilter.UseBlockList AndAlso destination.MobFilter.WhitelistOnly AndAlso
                  destination.MobFilter.BlockedNames.SequenceEqual(filter.BlockedNames) AndAlso destination.MobFilter.AllowedNames.SequenceEqual(filter.AllowedNames),
                  "A portable profile restores both lists and the selected mode to the destination slot")
            Dim legacy = JsonNode.Parse(File.ReadAllText(backup)).AsObject()
            legacy.Remove("MobFilter")
            File.WriteAllText(backup, legacy.ToJsonString())
            destination.MobFilter.BlockedNames = {"Local mob"}
            ProfileBackup.Restore(backup, destination)
            check(destination.MobFilter.LootOnDeath AndAlso destination.MobFilter.BlockedNames.SequenceEqual({"Local mob"}),
                  "Importing a backup without mob settings retains the destination's loot choice and mob list")
            restored.MobFilter.WhitelistOnly = False
            restored.MobFilter.UseBlockList = True
            restored.MobFilter.BlockedNames = {}
            restored.Save(path)
            Dim disabled = KeyPresserSettings.Load(path).MobFilter
            check(Not disabled.IsActive AndAlso disabled.AllowsName(Nothing), "Intentionally clearing the blacklist persists across saves")
            check(disabled.LootOnDeath AndAlso Not disabled.IsActive, "Loot on death works independently of name filtering")
            disabled.WhitelistOnly = True
            disabled.AllowedNames = {}
            check(disabled.IsActive AndAlso Not disabled.AllowsName("Any mob"), "An explicitly empty whitelist holds every attack")
            CheckEditor(path, check)
        Finally
            directory.Delete(True)
        End Try
    End Sub

    Private Sub CheckEditor(path As String, check As Action(Of Boolean, String))
        Const members = BindingFlags.NonPublic Or BindingFlags.Instance
        Dim formType = GetType(SimpleKeyPresserForm)
        Using form As New SimpleKeyPresserForm()
            formType.GetField("_settingsPath", members).SetValue(form, path)
            formType.GetField("_loadingUi", members).SetValue(form, False)
            Dim blocked = DirectCast(formType.GetField("_blockedMobs", members).GetValue(form), TextBox)
            Dim allowed = DirectCast(formType.GetField("_allowedMobs", members).GetValue(form), TextBox)
            Dim mode = DirectCast(formType.GetField("_mobMode", members).GetValue(form), ComboBox)
            Dim useBlockList = DirectCast(formType.GetField("_useBlockList", members).GetValue(form), CheckBox)
            Dim retargetLock = DirectCast(formType.GetField("_lockRetarget", members).GetValue(form), CheckBox)
            Dim loot = DirectCast(formType.GetField("_lootOnDeath", members).GetValue(form), CheckBox)
            Dim addBlocked = DirectCast(formType.GetField("_blockTarget", members).GetValue(form), Button)
            Dim addAllowed = DirectCast(formType.GetField("_allowTarget", members).GetValue(form), Button)
            Dim click = GetType(Button).GetMethod("OnClick", members)
            form.UpdateMobTargetReading(" Jungle   Tiger ", "Attack allowed")
            click.Invoke(addBlocked, {EventArgs.Empty})
            click.Invoke(addBlocked, {EventArgs.Empty})
            click.Invoke(addAllowed, {EventArgs.Empty})
            check(blocked.Lines.SequenceEqual({"Avara Kara", "Jungle Tiger"}) AndAlso allowed.Lines.SequenceEqual({"Jungle Tiger"}),
                  "The observed target can be added to either editor without duplicating a name")
            form.UpdateMobTargetReading("", "Target unreadable")
            check(Not addBlocked.Enabled AndAlso Not addAllowed.Enabled, "An unreadable target clears both add-current controls")
            mode.SelectedIndex = 1
            allowed.Lines = {"Frost Wolf"}
            Dim settings = DirectCast(formType.GetField("_settings", members).GetValue(form), KeyPresserSettings)
            Dim live = settings.MobFilter
            check(live.WhitelistOnly AndAlso live.AllowsName("Frost Wolf") AndAlso Not live.AllowsName("Jungle Tiger"),
                  "Changing the profile's mode and names updates the running policy immediately")
            useBlockList.Checked = False
            retargetLock.Checked = False
            loot.Checked = True
            check(settings.MobFilter.LootOnDeath, "The loot checkbox updates the active character immediately")
            formType.GetMethod("SaveSettings", members).Invoke(form, Nothing)
            Dim saved = KeyPresserSettings.Load(path).MobFilter
            check(saved.LootOnDeath, "The form saves the loot choice for this character")
            check(Not saved.LockRetarget AndAlso Not saved.UseBlockList AndAlso saved.WhitelistOnly AndAlso saved.AllowedNames.SequenceEqual({"Frost Wolf"}) AndAlso saved.BlockedNames.SequenceEqual(blocked.Lines),
                  "The form saves the disabled block list with its names and selected mode")
            Using peer As New SimpleKeyPresserForm()
                Dim peerPath = IO.Path.Combine(IO.Path.GetDirectoryName(path), "second.json")
                formType.GetField("_settingsPath", members).SetValue(peer, peerPath)
                Dim match = formType.GetMethod("ApplyMatch", members)
                Dim none = [Enum].ToObject(match.GetParameters()(1).ParameterType, 0)
                Dim reason = CStr(match.Invoke(peer, {form, none, Array.Empty(Of KeyPresserRule)(), True}))
                Dim peerLoot = DirectCast(formType.GetField("_lootOnDeath", members).GetValue(peer), CheckBox)
                allowed.Lines = {"New entry"}
                useBlockList.Checked = True
                retargetLock.Checked = True
                loot.Checked = False
                Dim copied = KeyPresserSettings.Load(peerPath).MobFilter
                check(peerLoot.Checked AndAlso copied.LootOnDeath AndAlso Not settings.MobFilter.LootOnDeath,
                      "Matching copies the loot option once and switching it off later affects only the source character")
                check(reason Is Nothing AndAlso Not copied.LockRetarget AndAlso Not copied.UseBlockList AndAlso copied.WhitelistOnly AndAlso copied.AllowedNames.SequenceEqual({"Frost Wolf"}),
                      "A combined match saves a private copy of the source filter and subsequent source edits stay local")
                formType.GetField("_settingsPath", members).SetValue(peer, IO.Path.Combine(peerPath, "invalid.json"))
                reason = CStr(match.Invoke(peer, {form, none, Array.Empty(Of KeyPresserRule)(), True}))
                Dim afterFailure = DirectCast(formType.GetField("_settings", members).GetValue(peer), KeyPresserSettings).MobFilter
                check(peerLoot.Checked AndAlso afterFailure.LootOnDeath, "A failed match restores the loot checkbox and its active setting")
                check(reason = "save failed" AndAlso Not afterFailure.UseBlockList AndAlso afterFailure.AllowedNames.SequenceEqual({"Frost Wolf"}),
                      "A failed combined match restores the destination's prior mob list and active policy")
            End Using
        End Using
    End Sub
End Module
