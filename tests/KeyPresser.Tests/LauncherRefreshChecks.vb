Imports System.Diagnostics
Imports System.IO
Imports System.Security.Cryptography
Imports TantraBot

Friend Module LauncherRefreshChecks
    Friend Sub Run(check As Action(Of Boolean, String))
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
