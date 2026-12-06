Imports System.Diagnostics
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms
Imports TantraBot

Friend Module ProcessRenameChecks
    Public Sub Run(check As Action(Of Boolean, String))
        Dim directoryPath = Path.Combine(Path.GetTempPath(), "NeoBot.Rename.Tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(directoryPath)
        Dim source = Path.Combine(directoryPath, "source-" & Guid.NewGuid().ToString("N") & ".exe")
        Dim bytes As Byte() = {77, 90, 1, 2, 3, 4}
        File.WriteAllBytes(source, bytes)
        Try
            check(ProcessRenameService.GetDestinationPath(source, "New runner") = Path.Combine(directoryPath, "New runner.exe"),
                  "A process name becomes an EXE in the source directory")
            check(ProcessRenameService.GetDestinationPath(source, "New.EXE") = Path.Combine(directoryPath, "New.EXE"),
                  "An existing EXE extension is not duplicated")
            For Each invalid In {"", " ", "..", "../outside", "other\name", "bad:name", "bad|name", "bad?.exe", "CON", "CON.txt", "COM1", "LPT²", ".exe", "trailing .exe", New String("x"c, 252)}
                CheckThrows(Of ArgumentException)(Sub() ProcessRenameService.GetDestinationPath(source, invalid), check,
                                                 $"Invalid process filename is rejected: {invalid}")
            Next
            CheckThrows(Of ArgumentException)(Sub() ProcessRenameService.GetDestinationPath(source, Path.GetFileName(source).ToUpperInvariant()), check,
                                             "The current name cannot overwrite its own executable")
            CheckThrows(Of FileNotFoundException)(Sub() ProcessRenameService.PrepareExecutable(Path.Combine(directoryPath, "missing.exe"), "new", ExecutableRenameMode.CreateCopy), check,
                                                 "A missing source produces no renamed executable")
            Dim wrongType = Path.Combine(directoryPath, "source.txt")
            File.WriteAllText(wrongType, "test")
            CheckThrows(Of ArgumentException)(Sub() ProcessRenameService.PrepareExecutable(wrongType, "new", ExecutableRenameMode.CreateCopy), check,
                                             "The rename tool accepts EXE sources only")

            Dim copy = ProcessRenameService.PrepareExecutable(source, "Copy & runner", ExecutableRenameMode.CreateCopy)
            check(File.Exists(source) AndAlso File.ReadAllBytes(copy).SequenceEqual(bytes) AndAlso File.ReadAllBytes(source).SequenceEqual(bytes),
                  "Creating a renamed copy preserves the original and exact executable bytes")
            check(Directory.GetFiles(directoryPath, ".neobot-rename-*.tmp").Length = 0, "Copy preparation leaves no temporary executable")
            CheckThrows(Of IOException)(Sub() ProcessRenameService.PrepareExecutable(source, "Copy & runner", ExecutableRenameMode.CreateCopy), check,
                                      "An existing destination is never overwritten")
            check(File.ReadAllBytes(copy).SequenceEqual(bytes), "Rejected overwriting leaves the prepared executable intact")
            Dim reservedFolder = Path.Combine(directoryPath, "folder.exe")
            Directory.CreateDirectory(reservedFolder)
            CheckThrows(Of IOException)(Sub() ProcessRenameService.PrepareExecutable(source, "folder", ExecutableRenameMode.RenameOriginal), check,
                                      "A destination directory is not replaced by an executable")
            Directory.Delete(reservedFolder)
            CheckThrows(Of ArgumentException)(Sub() ProcessRenameService.PrepareExecutable(source, "unused", CType(999, ExecutableRenameMode)), check,
                                             "An invalid rename operation changes no files")
            check(File.Exists(source) AndAlso Not File.Exists(Path.Combine(directoryPath, "unused.exe")), "Invalid mode preserves the source")
            Dim moved = ProcessRenameService.PrepareExecutable(source, "Moved source", ExecutableRenameMode.RenameOriginal)
            check(Not File.Exists(source) AndAlso File.ReadAllBytes(moved).SequenceEqual(bytes), "Renaming an inactive EXE moves it without changing its contents")
            Dim launch = ProcessRenameService.BuildLaunchInfo(moved)
            check(launch.FileName = moved AndAlso launch.WorkingDirectory = directoryPath AndAlso launch.UseShellExecute,
                  "Prepared programs launch directly from their original dependency directory")
        Finally
            For Each testFile In Directory.GetFiles(directoryPath)
                File.Delete(testFile)
            Next
            For Each childDirectory In Directory.GetDirectories(directoryPath)
                Directory.Delete(childDirectory)
            Next
            Directory.Delete(directoryPath)
        End Try
        CheckRealProcessName(check)
    End Sub

    Private Sub CheckRealProcessName(check As Action(Of Boolean, String))
        Dim testHost = Path.Combine(AppContext.BaseDirectory, "KeyPresser.Tests.exe")
        Dim chosenName = "NeoBot name probe-" & Guid.NewGuid().ToString("N")
        Dim prepared As String = Nothing
        Dim moved As String = Nothing
        Try
            prepared = ProcessRenameService.PrepareExecutable(testHost, chosenName, ExecutableRenameMode.CreateCopy)
            Dim start = ProcessRenameService.BuildLaunchInfo(prepared)
            start.UseShellExecute = False
            start.CreateNoWindow = True
            start.RedirectStandardOutput = True
            start.RedirectStandardInput = True
            start.ArgumentList.Add("--process-name-probe")
            Using child = Process.Start(start)
                Try
                    Dim nameRead = child.StandardOutput.ReadLineAsync()
                    If Not nameRead.Wait(TimeSpan.FromSeconds(10)) Then Throw New TimeoutException("Process name probe did not start.")
                    check(nameRead.Result = chosenName AndAlso child.ProcessName = chosenName,
                          "Launching the renamed EXE gives Windows the requested actual process name")
                    check(ProcessRenameService.FindRunningProcessIds(prepared).Contains(child.Id), "The running renamed executable is detected by its full path")
                    CheckThrows(Of InvalidOperationException)(Sub() ProcessRenameService.PrepareExecutable(prepared, chosenName & "-moved", ExecutableRenameMode.RenameOriginal), check,
                                                             "The tool refuses to rename an active executable")
                    check(Not child.HasExited AndAlso File.Exists(prepared), "An active source process is never stopped by rename preparation")
                    child.StandardInput.WriteLine("exit")
                    If Not child.WaitForExit(5000) Then Throw New TimeoutException("Process name probe did not exit.")
                    check(child.ExitCode = 0, "The isolated renamed process exits normally")
                Finally
                    If Not child.HasExited Then
                        child.Kill()
                        child.WaitForExit(5000)
                    End If
                End Try
            End Using
            moved = ProcessRenameService.PrepareExecutable(prepared, chosenName & "-moved", ExecutableRenameMode.RenameOriginal)
            check(File.Exists(moved) AndAlso Not File.Exists(prepared), "An EXE can be renamed after its process has closed")
        Finally
            If prepared IsNot Nothing AndAlso File.Exists(prepared) Then File.Delete(prepared)
            If moved IsNot Nothing AndAlso File.Exists(moved) Then File.Delete(moved)
        End Try
    End Sub

    Private Sub CheckThrows(Of T As Exception)(action As Action, check As Action(Of Boolean, String), label As String)
        Try
            action()
            check(False, label)
        Catch ex As T
            check(True, label)
        End Try
    End Sub
End Module
