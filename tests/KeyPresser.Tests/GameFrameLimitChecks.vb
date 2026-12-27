Imports System.IO
Imports TantraBot

Friend Module GameFrameLimitChecks
    Friend Sub Run(check As Action(Of Boolean, String))
        Dim temp = Directory.CreateTempSubdirectory("Manco-Fps-")
        Try
            Dim folder = temp.FullName
            Dim source = Path.Combine(folder, "HTLauncher.exe")
            File.WriteAllText(source, "game fixture")
            Dim paths As New Dictionary(Of Long, String) From {
                {7, ProcessRenameService.LauncherPath(source, 7, Nothing)},
                {1, source}, {2, ProcessRenameService.LauncherPath(source, 2, Nothing)},
                {3, Path.Combine(folder, "Alias.exe")}, {4, Path.Combine(folder, "HTLauncher-4.exe")}}
            File.Copy(source, paths(2))
            File.Copy(source, paths(3))
            File.WriteAllText(paths(4), "unrelated file")
            Dim writes As New List(Of (Profile As String, Folder As String, Slots As Long(), Fps As Integer))
            Dim writer As GameFrameLimit.Configure =
                Function(key, directoryName, slots, count, fps)
                    writes.Add((key, directoryName, slots.ToArray(), fps))
                    Return count
                End Function
            Using cap As New GameFrameLimit(writer)
                cap.Apply(source, paths, 60)
                check(writes.Count = 0, "A launcher name alone cannot trigger a game FPS profile")
                File.WriteAllText(Path.Combine(folder, "HT3DHeaven.dll"), "fixture")
                File.WriteAllText(Path.Combine(temp.CreateSubdirectory("system").FullName, "HTVisualSettings.ini"), "[Visual]")
                Dim status = cap.Apply(source, paths, 60)
                check(writes.Count = 1 AndAlso writes(0).Folder = folder AndAlso writes(0).Fps = 60 AndAlso
                      writes(0).Slots.SequenceEqual({2L, 7L}) AndAlso status.Contains("next launch"),
                      "60 FPS covers verified and pending numbered copies, skipping the base, alias and mismatched copy")
                check(cap.Apply(source, paths, 60) = status AndAlso writes.Count = 1,
                      "Unchanged launcher polls reuse the previous FPS result")
                cap.Apply(source, paths, 60, launching:=True)
                check(writes.Count = 2, "An actual game launch rechecks the FPS profile before startup")
                cap.Apply(source, paths, 30)
                check(writes.Count = 3 AndAlso writes.Last().Fps = 30 AndAlso writes.Last().Slots.SequenceEqual({2L, 7L}),
                      "Selecting 30 FPS updates both managed slots")
                cap.Apply(source, paths, 0)
                check(writes.Count = 4 AndAlso writes.Last().Fps = 0 AndAlso writes.Last().Slots.Length = 0,
                      "Off removes the numbered game cap")
                cap.Apply(source, paths, 60)
            End Using
            check(writes.Count = 6 AndAlso writes(4).Fps = 60 AndAlso writes.Last().Fps = 0 AndAlso
                  writes.Last().Slots.Length = 0 AndAlso writes.All(Function(w) w.Profile = writes(0).Profile AndAlso w.Folder = folder),
                  "Disposing an active cap clears only the profile for its game folder")
            Using unavailable As New GameFrameLimit(Function(key, directoryName, slots, count, fps) -2)
                check(unavailable.Apply(source, paths, 60) = "NVIDIA driver unavailable",
                      "An unavailable NVIDIA driver reports a readable status without interrupting startup")
            End Using
            File.Delete(Path.Combine(folder, "system", "HTVisualSettings.ini"))
            File.WriteAllText(Path.Combine(folder, "system", "HTStartup.cfg"), "windowed=true")
            File.WriteAllText(Path.Combine(folder, "Imperio.exe"), "updater")
            writes.Clear()
            Using cap As New GameFrameLimit(writer)
                cap.Apply(source, paths, 50)
                check(writes.Count = 0, "A partial installation does not create an NVIDIA profile")
                File.WriteAllText(Path.Combine(temp.CreateSubdirectory(".imperio-update-v1").FullName, "installed.json"), "{}")
                cap.Apply(source, paths, 50)
                check(writes.Count = 1 AndAlso writes(0).Fps = 50 AndAlso writes(0).Slots.SequenceEqual({2L, 7L}),
                      "Imperio Online applies the saved cap to numbered copies before visual settings exist")
            End Using
        Finally
            temp.Delete(recursive:=True)
        End Try
    End Sub
End Module
