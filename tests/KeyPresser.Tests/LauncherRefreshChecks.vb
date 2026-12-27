Imports System.Diagnostics
Imports System.IO
Imports System.Security.Cryptography
Imports TantraBot

Friend Module LauncherRefreshChecks
    Private Sub CheckImperioOnline(check As Action(Of Boolean, String))
        Dim home = Directory.CreateTempSubdirectory("Manco-Online-")
        Try
            Dim v2 = Path.Combine(home.FullName, "Downloads", "ImperioV2.0", "ImperioV2.0", "HTLauncher.exe")
            Directory.CreateDirectory(Path.GetDirectoryName(v2))
            File.WriteAllText(v2, "old client")
            Dim v2Hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(v2)))
            Dim folder = home.CreateSubdirectory(Path.Combine("Desktop", "Imperio Online"))
            Dim source = Path.Combine(folder.FullName, "HTLauncher.exe")
            File.WriteAllText(source, "new client")
            Dim onlineHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source)))
            Dim config = Path.Combine(home.FullName, "settings.json")
            Dim settings As New KeyPresserSettings With {.LoginLauncherPath = v2, .LauncherPathConfirmed = True, .GameFpsLimit = 50}
            settings.LauncherAccounts(7) = "opaque account data"
            settings.LauncherProcessNames(7) = "Mage.exe"
            ImperioLauncher.SelectDefault(settings, home.FullName, v2Hash, onlineHash)
            check(settings.LoginLauncherPath = v2 AndAlso Not settings.ImperioOnlineUpgradeHandled,
                  "A partial Desktop installation leaves the confirmed V2 client selected")
            File.WriteAllText(Path.Combine(folder.FullName, "Imperio.exe"), "updater")
            File.WriteAllText(Path.Combine(folder.FullName, "HT3DHeaven.dll"), "renderer")
            File.WriteAllText(Path.Combine(folder.CreateSubdirectory("system").FullName, "HTStartup.cfg"), "windowed=true")
            File.WriteAllText(Path.Combine(folder.CreateSubdirectory(".imperio-update-v1").FullName, "installed.json"), "{}")
            ImperioLauncher.SelectDefault(settings, home.FullName, v2Hash)
            check(settings.LoginLauncherPath = v2 AndAlso Not settings.ImperioOnlineUpgradeHandled,
                  "The updater and manifest alone cannot redirect saved accounts to an unknown client")
            Using locked = File.Open(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None)
                ImperioLauncher.SelectDefault(settings, home.FullName, v2Hash, onlineHash)
                check(settings.LoginLauncherPath = v2 AndAlso Not settings.ImperioOnlineUpgradeHandled,
                      "An update in progress leaves the existing selection available for retry")
            End Using
            ImperioLauncher.SelectDefault(settings, home.FullName, v2Hash, onlineHash)
            settings.Save(config)
            settings = KeyPresserSettings.Load(config)
            check(settings.LoginLauncherPath = source AndAlso settings.LauncherPathConfirmed AndAlso
                  settings.ImperioOnlineUpgradeHandled AndAlso settings.LauncherAccounts(7) = "opaque account data" AndAlso
                  settings.LauncherProcessNames(7) = "Mage.exe" AndAlso settings.GameFpsLimit = 50,
                  "A confirmed V2 default upgrades to Desktop once and preserves the saved account, process name and frame cap")
            Dim fresh As New KeyPresserSettings()
            ImperioLauncher.SelectDefault(fresh, home.FullName, v2Hash, onlineHash)
            check(fresh.LoginLauncherPath = source AndAlso ImperioLauncher.VersionArguments(source) = "",
                  "A new profile prefers the installed game over Downloads and needs no batch file")
            Dim custom As New KeyPresserSettings With {.LoginLauncherPath = Path.Combine(home.FullName, "HTLauncher.exe")}
            ImperioLauncher.SelectDefault(custom, home.FullName, v2Hash, onlineHash)
            check(custom.LoginLauncherPath = Path.Combine(home.FullName, "HTLauncher.exe"),
                  "A custom game folder survives discovery of a verified Desktop build")
            settings.LoginLauncherPath = v2
            settings.Save(config)
            settings = KeyPresserSettings.Load(config)
            ImperioLauncher.SelectDefault(settings, home.FullName, v2Hash, onlineHash)
            check(settings.LoginLauncherPath = v2, "Switching back to V2 after the upgrade survives a restart")

            File.WriteAllText(source, "next patch")
            Dim numbered = ProcessRenameService.LauncherPath(source, 7, Nothing)
            Dim named = ProcessRenameService.LauncherPath(source, 8, "Mage")
            File.Copy(source, numbered)
            File.Copy(source, named)
            check(ImperioLauncher.UsesV2Login(source) AndAlso ImperioLauncher.UsesV2Login(numbered) AndAlso
                  ImperioLauncher.UsesV2Login(named) AndAlso ImperioLauncher.UsesV2Login(v2),
                  "The original, numbered and custom copies use the verified login form after in-place updates")
            File.Copy(source, custom.LoginLauncherPath)
            check(Not ImperioLauncher.UsesV2Login(custom.LoginLauncherPath),
                  "An unrelated launcher outside the game folder keeps its original login sequence")
        Finally
            home.Delete(recursive:=True)
        End Try
    End Sub

    Private Sub CheckImperioUpgrade(check As Action(Of Boolean, String))
        Dim home = Directory.CreateTempSubdirectory("Manco-Imperio-")
        Try
            Dim downloads = Path.Combine(home.FullName, "Downloads")
            Dim previous = Path.Combine(downloads, "ImperioV1.5", "ImperioV1.5", "HTLauncher.exe")
            Dim current = Path.Combine(downloads, "ImperioV2.0", "ImperioV2.0", "HTLauncher.exe")
            Dim settings As New KeyPresserSettings With {.LoginLauncherPath = previous}
            settings.LauncherAccounts(2) = "opaque account data"
            settings.LauncherProcessNames(2) = "Mage.exe"
            ImperioLauncher.SelectDefault(settings, home.FullName)
            check(settings.LoginLauncherPath = previous, "An absent V2 installation leaves the previous path intact")
            Directory.CreateDirectory(Path.GetDirectoryName(current))
            File.WriteAllText(current, "fixture")
            ImperioLauncher.SelectDefault(settings, home.FullName)
            check(settings.LoginLauncherPath = previous, "A filename alone cannot redirect saved logins to another executable")
            Dim image = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(current)))
            ImperioLauncher.SelectDefault(settings, home.FullName, image)
            check(settings.LoginLauncherPath = current AndAlso settings.LauncherPathConfirmed AndAlso
                  settings.LauncherAccounts(2) = "opaque account data" AndAlso settings.LauncherProcessNames(2) = "Mage.exe",
                  "Switching from V1.5 to V2 preserves the saved accounts and process names")
            Dim fresh As New KeyPresserSettings()
            ImperioLauncher.SelectDefault(fresh, home.FullName, image)
            check(fresh.LoginLauncherPath = current, "A new profile finds the nested ImperioV2.0 installation")
            Dim custom As New KeyPresserSettings With {.LoginLauncherPath = Path.Combine(home.FullName, "HTLauncher.exe")}
            ImperioLauncher.SelectDefault(custom, home.FullName, image)
            check(custom.LoginLauncherPath = Path.Combine(home.FullName, "HTLauncher.exe"), "An explicitly configured game folder stays selected")
            settings.LoginLauncherPath = previous
            Dim config = Path.Combine(home.FullName, "settings.json")
            settings.Save(config)
            settings = KeyPresserSettings.Load(config)
            ImperioLauncher.SelectDefault(settings, home.FullName, image)
            check(settings.LoginLauncherPath = previous, "Choosing the old game again survives a restart")

            Dim script = Path.Combine(Path.GetDirectoryName(current), "IniciarJuego.bat")
            check(ImperioLauncher.VersionArguments(current) = "", "A launcher without a startup script still starts directly")
            File.WriteAllLines(script, {"@echo off", "cd /d ""%~dp0"" || exit /b 1", "start """" "".\HTLauncher.exe"" 6.9.0.6 6.9.0.6"})
            check(ImperioLauncher.VersionArguments(current) = "6.9.0.6 6.9.0.6", "V2 uses both versions from the quoted start command")
            File.WriteAllText(script, "HTLauncher.exe 6.9.0.7 6.9.0.8")
            check(ImperioLauncher.VersionArguments(current) = "6.9.0.7 6.9.0.8", "Updated version pairs retain their order")
            File.WriteAllText(script, "HTLauncher.exe 6.9.0.6 6.9.0.6 & echo bad")
            check(ImperioLauncher.VersionArguments(current) = "", "Extra command text is never passed to a game process")
        Finally
            home.Delete(recursive:=True)
        End Try
    End Sub

    Friend Sub Run(check As Action(Of Boolean, String))
        CheckImperioUpgrade(check)
        CheckImperioOnline(check)
        ImperioPanelChecks.Run(check)
        Const slot As Long = 76061
        Dim folder = Directory.CreateTempSubdirectory("NeoBot-launcher-refresh-")
        Try
            Dim source = Path.Combine(folder.FullName, "HTLauncher.exe")
            Dim destination = Path.Combine(folder.FullName, "HTLauncher-76061.exe")
            Dim custom = Path.Combine(folder.FullName, "CustomLauncher.exe")
            File.Copy(Path.Combine(AppContext.BaseDirectory, "KeyPresser.Tests.exe"), source)
            Dim current = SHA256.HashData(File.ReadAllBytes(source))
            Dim older = File.GetLastWriteTimeUtc(source).AddDays(-1)

            check(ProcessRenameService.RefreshNumberedCopy(source, destination, slot) = "" AndAlso Not File.Exists(destination),
                  "A missing numbered copy is left for normal launcher creation")
            File.WriteAllText(destination, "unrelated")
            File.SetLastWriteTimeUtc(destination, older)
            check(ProcessRenameService.RefreshNumberedCopy(source, destination, slot) = "" AndAlso File.ReadAllText(destination) = "unrelated",
                  "The numbered filename and an old timestamp cannot authorize replacing an unrelated file")

            File.Copy(source, destination, overwrite:=True)
            File.SetLastWriteTimeUtc(destination, older)
            check(ProcessRenameService.RefreshNumberedCopy(source, destination, slot) = "" AndAlso
                  SHA256.HashData(File.ReadAllBytes(destination)).SequenceEqual(current) AndAlso folder.GetFiles().Length = 2,
                  "An identical numbered copy needs no replacement or backup")

            ' A PE overlay changes the hash while retaining the original apphost version resources.
            File.AppendAllText(destination, "previous build")
            File.SetLastWriteTimeUtc(destination, older)
            Dim oldBytes = File.ReadAllBytes(destination)
            Dim original = FileVersionInfo.GetVersionInfo(source), previous = FileVersionInfo.GetVersionInfo(destination)
            check(Not String.IsNullOrWhiteSpace(original.ProductName) AndAlso original.ProductName = previous.ProductName AndAlso
                  Not String.IsNullOrWhiteSpace(original.OriginalFilename) AndAlso original.OriginalFilename = previous.OriginalFilename,
                  "The old numbered copy has matching product and original filename metadata")
            File.Copy(destination, custom)
            check(ProcessRenameService.RefreshNumberedCopy(source, custom, slot) = "" AndAlso File.ReadAllBytes(custom).SequenceEqual(oldBytes) AndAlso
                  ProcessRenameService.RefreshNumberedCopy(source, destination, slot + 1) = "" AndAlso File.ReadAllBytes(destination).SequenceEqual(oldBytes),
                  "Custom names and another account's numbered copy are never refreshed")

            ' Permit inspection but deny writes and replacement, without starting a client.
            Dim refused As Boolean
            Using held = File.Open(destination, FileMode.Open, FileAccess.Read, FileShare.Read)
                Try
                    ProcessRenameService.RefreshNumberedCopy(source, destination, slot)
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is InvalidOperationException
                    refused = True
                End Try
            End Using
            check(refused AndAlso File.ReadAllBytes(destination).SequenceEqual(oldBytes),
                  "An in-use numbered copy remains intact and reports a retryable error")

            Dim backup = ProcessRenameService.RefreshNumberedCopy(source, destination, slot)
            check(File.Exists(backup) AndAlso File.ReadAllBytes(backup).SequenceEqual(oldBytes) AndAlso
                  SHA256.HashData(File.ReadAllBytes(destination)).SequenceEqual(current) AndAlso
                  SHA256.HashData(File.ReadAllBytes(source)).SequenceEqual(current),
                  "Refreshing the older copy preserves the previous bytes and installs the exact source image")
            check(ProcessRenameService.RefreshNumberedCopy(source, destination, slot) = "" AndAlso
                  File.Exists(backup) AndAlso File.ReadAllBytes(backup).SequenceEqual(oldBytes),
                  "Another refresh leaves the successful replacement and its backup alone")
        Finally
            folder.Delete(recursive:=True)
        End Try
    End Sub
End Module
