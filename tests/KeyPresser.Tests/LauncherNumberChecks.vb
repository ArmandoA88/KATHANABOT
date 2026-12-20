Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Windows.Forms
Imports TantraBot

Friend Module LauncherNumberChecks
    <StructLayout(LayoutKind.Sequential)>
    Private Structure NativeMessage
        Public Window As IntPtr
        Public Id As UInteger
        Public WParam, LParam As IntPtr
        Public Timestamp As UInteger
        Public Position As Point
        Public PrivateData As UInteger
    End Structure

    <DllImport("user32.dll", EntryPoint:="PeekMessageW")>
    Private Function PeekMessage(ByRef message As NativeMessage, hwnd As IntPtr, first As UInteger,
                                 last As UInteger, remove As UInteger) As Boolean
    End Function

    ' Observe only this test process's message queue. The probe compares
    ' synthetic text in memory and returns a pass/fail marker to its parent.
    Private Class LoginProbe
        Implements IMessageFilter
        Public Window As Form
        Private ReadOnly _sequence As New System.Text.StringBuilder
        Private ReadOnly _username As New System.Text.StringBuilder
        Private ReadOnly _password As New System.Text.StringBuilder
        Private _inPassword As Boolean
        Private _caret As Integer
        Private _enterCount As Integer
        Private ReadOnly _sinceSubmit As New Stopwatch()
        Public Function PreFilterMessage(ByRef m As Message) As Boolean Implements IMessageFilter.PreFilterMessage
            If Not Window.IsHandleCreated OrElse m.HWnd <> Window.Handle Then Return False
            If m.Msg = &H100 Then
                Select Case CType(m.WParam.ToInt32(), Keys)
                    Case Keys.Space
                        _sequence.Append("[space]")
                        ' One launcher consumes Space to open the form. The other inserts it.
                        If Window.Text = "2" Then
                            _username.Append(" "c)
                            _caret = _username.Length
                        End If
                    Case Keys.Tab
                        _sequence.Append("[tab]")
                        _inPassword = True
                        If Window.Text = "2" Then _password.Append("x"c)
                        _caret = _password.Length
                    Case Keys.Home
                        _caret = 0
                    Case Keys.Delete
                        Dim field = If(_inPassword, _password, _username)
                        If _caret < field.Length Then field.Remove(_caret, 1)
                    Case Keys.Enter
                        _sequence.Append("[enter]")
                        _enterCount += 1
                        If _enterCount = 1 Then
                            _sinceSubmit.Start()
                            Console.WriteLine("submitted")
                            Console.Out.Flush()
                        ElseIf _enterCount = 2 Then
                            Const expected As String = "[space][tab][enter][enter]"
                            Dim usernameMatches = _username.ToString() = If(Window.Text = "2", "demo2", " demo3")
                            Dim passwordMatches = _password.ToString() = " Demo!é" & Window.Text
                            Console.WriteLine(If(_sequence.ToString() = expected AndAlso usernameMatches AndAlso passwordMatches AndAlso
                                _sinceSubmit.Elapsed >= TimeSpan.FromSeconds(10), "sequence-ok", "sequence-mismatch"))
                            Console.Out.Flush()
                        End If
                End Select
                Return True
            ElseIf m.Msg = &H102 Then
                Dim ch = ChrW(m.WParam.ToInt32())
                Dim field = If(_inPassword, _password, _username)
                If ch = ChrW(8) Then
                    If _caret > 0 Then
                        _caret -= 1
                        field.Remove(_caret, 1)
                    End If
                Else
                    field.Insert(_caret, ch)
                    _caret += 1
                End If
                Return True
            End If
            Return False
        End Function
    End Class

    Private Class ProbeWindow
        Inherits Form
        Protected Overrides ReadOnly Property CreateParams As CreateParams
            Get
                Dim style = MyBase.CreateParams
                ' Keep an unowned main HWND off the taskbar without giving
                ' it the hidden owner WinForms uses for ShowInTaskbar=False.
                style.ExStyle = (style.ExStyle And Not &H40000) Or &H80 Or &H8000000
                Return style
            End Get
        End Property
        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property
    End Class

    Public Sub RunProbe()
        Using probe As New ProbeWindow With {.StartPosition = FormStartPosition.Manual, .Location = New Point(-22000, -22000),
                                             .Text = "Test launcher"}
            AddHandler probe.Shown, Async Sub()
                                        Console.WriteLine("ready")
                                        Console.Out.Flush()
                                        If Await Task.Run(Function() Console.ReadLine()) = "pause" Then
                                            Console.WriteLine("blocked")
                                            Console.Out.Flush()
                                            ' Deliberately stop pumping this test window until the parent releases it.
                                            If Console.ReadLine() = "resume" Then
                                                Dim pending As NativeMessage
                                                Dim queued = PeekMessage(pending, probe.Handle, &H100UI, &H109UI, 0UI)
                                                Console.WriteLine(If(queued, "early-input", "no-early-input"))
                                                Console.Out.Flush()
                                                Await Task.Run(Function() Console.ReadLine())
                                            End If
                                        End If
                                        probe.Close()
                                    End Sub
            Dim filter As New LoginProbe With {.Window = probe}
            Application.AddMessageFilter(filter)
            Try
                Application.Run(probe)
            Finally
                Application.RemoveMessageFilter(filter)
            End Try
        End Using
    End Sub

    Public Sub RunNamedProbe()
        Using probe As New ProbeWindow With {.StartPosition = FormStartPosition.Manual, .Location = New Point(-22000, -22000), .Text = "Starting"},
              expiry As New System.Windows.Forms.Timer With {.Interval = 20000}
            AddHandler expiry.Tick, Sub() probe.Close()
            expiry.Start()
            Application.Run(probe)
        End Using
    End Sub

    Private Sub CheckNamedLaunch(source As String, check As Action(Of Boolean, String))
        Dim originalName = Path.GetFileNameWithoutExtension(source)
        Dim name = originalName & "-mage"
        Dim destination = ProcessRenameService.LauncherPath(source, 7, name)
        Dim paths As New Dictionary(Of Long, String) From {{7, destination}}
        Dim scanner As New LauncherWindowNumbering
        Dim pid As Integer
        Try
            check(Path.GetFileName(ProcessRenameService.LauncherPath(source, 7, "")) = "HTLauncher-7.exe",
                "A blank process name defaults to the account number")
            Dim started = scanner.Scan(CancellationToken.None, originalName, launchSlots:={7L}, launcherPaths:=paths,
                startInstance:=Function(slot)
                                   Dim child = ProcessRenameService.StartLauncher(source, paths(slot), "--named-game-probe")
                                   pid = child.Id
                                   Return child
                               End Function)
            check(started.LaunchStatus(7) = "Starting", "Launcher login starts the prepared account executable")
            Using child = Process.GetProcessById(pid)
                If Not SpinWait.SpinUntil(Function() Caption(child) = "Starting", 8000) Then Throw New TimeoutException("Named launcher did not open.")
                Dim external = New LauncherWindowNumbering().Scan(CancellationToken.None, originalName, launcherPaths:=paths, sourceExecutable:=source)
                check(external.OpenWindows.Any(Function(w) w.Pid = pid AndAlso w.Number = 7 AndAlso w.LaunchedPath = destination),
                      "Cold discovery reserves the saved slot from its verified executable before it has a numbered title")
                Dim timeout = Stopwatch.StartNew()
                Dim window As LauncherWindowNumbering.NumberedLauncher = Nothing
                Do
                    window = scanner.Scan(CancellationToken.None, originalName, assignNumbers:=False, launcherPaths:=paths).NewLaunchers.FirstOrDefault()
                    If window IsNot Nothing Then Exit Do
                    Thread.Sleep(80)
                Loop While timeout.ElapsedMilliseconds < 8000
                check(window IsNot Nothing AndAlso window.Number = 7 AndAlso window.Pid = pid AndAlso window.LaunchedPath = destination AndAlso
                    child.ProcessName = name AndAlso Caption(child) = "7", "The Windows process name, numbered tab and login executable match the selected account")
                Dim reopened = New LauncherWindowNumbering().Scan(CancellationToken.None, originalName, launcherPaths:=paths, sourceExecutable:=source)
                check(reopened.OpenWindows.Any(Function(w) w.Number = 7 AndAlso w.Pid = pid AndAlso w.ProcessName = name AndAlso w.LaunchedPath = destination),
                      "A fresh scanner rediscovers a renamed game and retains the verified executable for its login")
                CheckInstallationChange(scanner, source, destination, check)
            End Using
        Finally
            If pid <> 0 Then
                Using child = Process.GetProcessById(pid)
                    child.CloseMainWindow()
                    If Not child.WaitForExit(3000) Then child.Kill()
                    child.WaitForExit()
                End Using
            End If
            If File.Exists(destination) Then File.Delete(destination)
        End Try
        File.WriteAllText(destination, "unrelated")
        Try
            Try
                ProcessRenameService.StartLauncher(source, destination)
                check(False, "A different executable cannot be launched as an account")
            Catch ex As IOException
                check(File.ReadAllText(destination) = "unrelated", "An existing file with different content is preserved and rejected")
            End Try
        Finally
            File.Delete(destination)
        End Try
    End Sub

    Private Sub CheckInstallationChange(scanner As LauncherWindowNumbering, source As String, running As String, check As Action(Of Boolean, String))
        Dim folder = Directory.CreateTempSubdirectory("LauncherInstall-")
        Dim newSource = Path.Combine(folder.FullName, Path.GetFileName(source))
        Dim newCopy = Path.Combine(folder.FullName, Path.GetFileName(running))
        Try
            File.Copy(source, newSource)
            File.Copy(running, newCopy)
            ' Treat the running probe's filename as the original launcher in the new installation.
            Dim plain = New LauncherWindowNumbering().Scan(CancellationToken.None, Path.GetFileNameWithoutExtension(newCopy), sourceExecutable:=newCopy)
            check(plain.OpenWindows.Count = 0 AndAlso plain.NewLaunchers.Count = 0,
                  "A same-named launcher in a different installation cannot claim a tab by its numbered title")
            Dim attempted As Boolean
            Dim changed = scanner.Scan(CancellationToken.None, Path.GetFileNameWithoutExtension(newSource), sourceExecutable:=newSource,
                launcherPaths:=New Dictionary(Of Long, String) From {{7, newCopy}}, launchSlots:={7L}, automaticSlots:={7L},
                startInstance:=Function(slot)
                                   attempted = True
                                   Return Nothing
                               End Function)
            check(changed.OpenWindows.Count = 0 AndAlso changed.WindowsChanged AndAlso attempted,
                  "Switching game folders releases a previously launched account for recovery in the new installation")
        Finally
            File.Delete(newCopy)
            File.Delete(newSource)
            folder.Delete()
        End Try
    End Sub

    Private Sub CheckAutomaticLaunch(source As String, executable As String, children As List(Of Process),
                                     check As Action(Of Boolean, String))
        Dim child = StartProbe(executable, children, deferWindow:=True)
        Dim name = Path.GetFileNameWithoutExtension(executable)
        Dim calls As New List(Of Long)
        Dim attempt As Func(Of Long, Process) = Function(slot)
                                                    calls.Add(slot)
                                                    Return Nothing
                                                End Function
        Dim paths As New Dictionary(Of Long, String) From {{7, executable}, {8, executable}, {9, executable & "-other.exe"}}
        Dim sharedScan = New LauncherWindowNumbering().Scan(CancellationToken.None, name, assignNumbers:=False,
            launchSlots:={7L, 8L, 9L}, automaticSlots:={7L, 9L}, startInstance:=attempt, launcherPaths:=paths, sourceExecutable:=executable)
        check(calls.SequenceEqual({8L, 9L}) AndAlso Not sharedScan.LaunchStatus.ContainsKey(7),
              "An unclaimed client delays automatic recovery on its shared path without blocking manual or unrelated launches")
        calls.Clear()
        paths.Remove(8)
        Dim scanner As New LauncherWindowNumbering()
        Dim waiting = scanner.Scan(CancellationToken.None, name & "-source", launchSlots:={7L}, automaticSlots:={7L},
            startInstance:=attempt, launcherPaths:=paths, sourceExecutable:=source)
        check(calls.Count = 0 AndAlso waiting.LaunchStatus.Count = 0 AndAlso waiting.OpenWindows.Count = 0,
              "An external verified renamed process reserves its path before its first window appears")
        child.StandardInput.WriteLine("open")
        Dim ready = child.StandardOutput.ReadLineAsync()
        If Not ready.Wait(5000) OrElse ready.Result <> "ready" Then Throw New TimeoutException("Recovery probe did not open.")
        Dim sharedPaths As New Dictionary(Of Long, String) From {{7, executable}, {8, executable}}
        Dim uncertain As New LauncherWindowNumbering()
        For pass = 1 To 2
            Dim seen = uncertain.Scan(CancellationToken.None, name, reservedSlots:={7L}, launchSlots:={7L}, automaticSlots:={7L},
                startInstance:=attempt, launcherPaths:=sharedPaths, sourceExecutable:=executable)
            check(calls.Count = 0 AndAlso seen.OpenWindows.Count = 0 AndAlso seen.NewLaunchers.Count = 0,
                  $"Shared client without a slot prevents duplicate startup and guessed login on scan {pass}")
        Next
        child.StandardInput.WriteLine("pause")
        Dim blocked = child.StandardOutput.ReadLineAsync()
        If Not blocked.Wait(5000) OrElse blocked.Result <> "blocked" Then Throw New TimeoutException("Recovery probe did not pause.")
        Dim failed = scanner.Scan(CancellationToken.None, name & "-source", launchSlots:={7L}, automaticSlots:={7L},
            startInstance:=attempt, launcherPaths:=paths, sourceExecutable:=source)
        check(calls.Count = 0 AndAlso failed.LaunchStatus.Count = 0 AndAlso failed.OpenWindows.Count = 0 AndAlso
              failed.NewLaunchers.Count = 0 AndAlso failed.FreezeCandidates.Count = 1 AndAlso
              failed.FreezeCandidates(0).Number = 7 AndAlso failed.FreezeCandidates(0).Pid = child.Id,
              "A verified first-caption timeout allows only freeze monitoring, never duplicate startup or login")
        Dim untrusted = New LauncherWindowNumbering().Scan(CancellationToken.None, name)
        check(untrusted.FreezeCandidates.Count = 0 AndAlso untrusted.OpenWindows.Count = 0,
              "An arbitrary numbered client cannot become a freeze target on a failed first caption")
        child.StandardInput.WriteLine("exit")
        If Not child.WaitForExit(5000) Then Throw New TimeoutException("Recovery probe did not exit.")
        Dim gone = scanner.Scan(CancellationToken.None, name & "-source", launchSlots:={7L}, automaticSlots:={7L},
            startInstance:=attempt, launcherPaths:=paths, sourceExecutable:=source)
        check(calls.SequenceEqual({7L}) AndAlso gone.LaunchStatus.ContainsKey(7),
              "A confirmed exit releases the old process reservation for the next recovery check")
    End Sub

    Public Sub Run(check As Action(Of Boolean, String))
        CheckLoginControls(check)
        CheckNativePasswordEntry(check)
        Dim name = "LauncherProbe-" & Guid.NewGuid().ToString("N")
        Dim host = Path.Combine(AppContext.BaseDirectory, "KeyPresser.Tests.exe")
        Dim executable = ProcessRenameService.PrepareExecutable(host, name, ExecutableRenameMode.CreateCopy)
        Dim children As New List(Of Process)
        Try
            CheckNamedLaunch(executable, check)
            CheckAutomaticLaunch(host, executable, children, check)
            Dim scanner As New LauncherWindowNumbering()
            Dim first = StartProbe(executable, children)
            Dim second = StartProbe(executable, children)
            Using bot As New SimpleKeyPresserForm()
                Const flags = BindingFlags.NonPublic Or BindingFlags.Instance
                Dim refresh = bot.GetType().GetMethod("RefreshWindows", flags)
                Dim list = DirectCast(bot.GetType().GetField("_targets", flags).GetValue(bot), ComboBox)
                refresh.Invoke(bot, Nothing)
                list.SelectedItem = list.Items.Cast(Of Object)().Single(Function(item) item.ToString().Contains($"({second.Id})"))
                Dim result = scanner.Scan(CancellationToken.None, name)
                check(result.FailedCount = 0 AndAlso Caption(first) = "1" AndAlso Caption(second) = "2",
                      $"Startup numbers existing launcher windows in launch order (observed '{Caption(first)}', '{Caption(second)}')")
                refresh.Invoke(bot, Nothing)
                check(list.SelectedItem IsNot Nothing AndAlso list.SelectedItem.ToString().Contains($"({second.Id})") AndAlso
                      list.SelectedItem.ToString().EndsWith("2"), "Refreshing renamed titles preserves the selected game")
            End Using
            Dim third = StartProbe(executable, children)
            scanner.Scan(New CancellationToken(True), name)
            check(Caption(third) = "Test launcher", "A disabled watch leaves new window titles alone")
            Dim observed = scanner.Scan(CancellationToken.None, name, assignNumbers:=False)
            check(observed.OpenWindows.Select(Function(w) w.Number).Order().SequenceEqual({1L, 2L}) AndAlso
                  observed.NewLaunchers.Count = 0 AndAlso Caption(third) = "Test launcher",
                  "With numbering off the tab list includes existing numbered games and leaves other titles alone")
            Dim discovery = scanner.Scan(CancellationToken.None, name)
            Dim idle = scanner.Scan(CancellationToken.None, name)
            check(Caption(third) = "3" AndAlso Not idle.WindowsChanged AndAlso idle.NewLaunchers.Count = 0,
                  "A new launcher gets 3 and an idle scan leaves the titles alone")
            check(idle.OpenWindows.Count = 3 AndAlso idle.OpenWindows.Any(Function(w) w.Number = 3 AndAlso w.Handle = third.MainWindowHandle),
                  "An unchanged scan supplies a complete live tab list without repeating logins")
            Dim newWindow = discovery.NewLaunchers.Single()
            Dim cipher = New LauncherAccount With {.Username = " demo3", .Password = " Demo!é3"}.Protect()
            check(LauncherAccount.Unprotect(cipher).Password = " Demo!é3" AndAlso Not cipher.Contains("demo3"),
                  "Account data round-trips under current-user Windows encryption")
            Dim slot2 As New LauncherWindowNumbering.NumberedLauncher With {.Number = 2, .Pid = second.Id,
                .Started = second.StartTime.ToUniversalTime().Ticks, .Handle = second.MainWindowHandle}
            Dim cipher2 = New LauncherAccount With {.Username = "demo2", .Password = " Demo!é2"}.Protect()
            third.StandardInput.WriteLine("pause")
            Dim blocked = third.StandardOutput.ReadLineAsync()
            If Not blocked.Wait(5000) OrElse blocked.Result <> "blocked" Then Throw New TimeoutException("Test launcher did not pause.")
            Dim submitted2 = second.StandardOutput.ReadLineAsync()
            Dim sent2 = Task.Run(Function() LauncherLogin.SendAsync(slot2, executable, cipher2, CancellationToken.None))
            Dim sent3 = Task.Run(Function() LauncherLogin.SendAsync(newWindow, executable, cipher, CancellationToken.None))
            Dim wrongPath = Task.Run(Function() LauncherLogin.SendAsync(newWindow, host, cipher, CancellationToken.None))
            Using cancel As New CancellationTokenSource(600)
                Dim canceled = Task.Run(Function() LauncherLogin.SendAsync(newWindow, executable, cipher, cancel.Token))
                check(Task.WhenAny(canceled, Task.Delay(3000)).Result Is canceled AndAlso canceled.IsCanceled,
                      "A pending login can be canceled while its launcher is unresponsive")
            End Using
            check(submitted2.Wait(6000) AndAlso submitted2.Result = "submitted" AndAlso Not sent2.IsCompleted AndAlso Not sent3.IsCompleted,
                  "A responsive launcher submits promptly and waits for the follow-up while the other launcher is stalled")
            Dim received2 = second.StandardOutput.ReadLineAsync()
            Dim slot1 = idle.OpenWindows.Single(Function(w) w.Number = 1)
            Using cancelAfterSubmit As New CancellationTokenSource()
                Dim submitted1 = first.StandardOutput.ReadLineAsync()
                Dim pending = Task.Run(Function() LauncherLogin.SendAsync(slot1, executable, cipher, cancelAfterSubmit.Token))
                check(submitted1.Wait(6000) AndAlso submitted1.Result = "submitted", "The first Enter submits before the follow-up delay")
                cancelAfterSubmit.Cancel()
                check(Task.WhenAny(pending, Task.Delay(3000)).Result Is pending AndAlso pending.IsCanceled,
                      "Canceling a login after submission interrupts its pending Enter")
            End Using
            third.StandardInput.WriteLine("resume")
            Dim queueCheck = third.StandardOutput.ReadLineAsync()
            check(queueCheck.Wait(3000) AndAlso queueCheck.Result = "no-early-input", "No keyboard input was queued while the window was stalled")
            Dim submitted3 = third.StandardOutput.ReadLineAsync()
            check(submitted3.Wait(6000) AndAlso submitted3.Result = "submitted", "The second account submits independently")
            Dim received3 = third.StandardOutput.ReadLineAsync()
            check(Task.WaitAll({sent2, sent3, wrongPath}, 30000) AndAlso sent2.Result AndAlso sent3.Result AndAlso Not wrongPath.Result,
                  "Login resumes after the launcher responds and still rejects an executable mismatch")
            check(Task.WaitAll({received2, received3}, 2500) AndAlso received2.Result = "sequence-ok" AndAlso received3.Result = "sequence-ok",
                  "Both games receive exact credentials and the follow-up Enter at least ten seconds after submission")
            second.StandardInput.WriteLine("exit")
            If Not second.WaitForExit(5000) Then Throw New TimeoutException("Window 2 did not close.")
            Dim replacement = StartProbe(executable, children)
            Dim replacementScan = scanner.Scan(CancellationToken.None, name)
            check(Caption(first) = "1" AndAlso Caption(third) = "3" AndAlso Caption(replacement) = "2" AndAlso
                  replacementScan.NewLaunchers.Single().Number = 2 AndAlso replacementScan.NewLaunchers.Single().Pid = replacement.Id,
                  "Closing 2 preserves 1 and 3 and routes login slot 2 to the replacement process")
            Dim submittedOnly = replacement.StandardOutput.ReadLineAsync()
            Dim namedEntry = Task.Run(Function() LauncherLogin.SendAsync(replacementScan.NewLaunchers.Single(), executable, cipher2,
                                                                          CancellationToken.None, sendFollowUp:=False))
            check(namedEntry.Wait(7000) AndAlso namedEntry.Result AndAlso submittedOnly.Wait(2000) AndAlso submittedOnly.Result = "submitted",
                  "A login with character verification returns after the credential Enter and leaves the picker to the screen reader")
            Dim fourth = StartProbe(executable, children)
            scanner.Scan(CancellationToken.None, name)
            check(Caption(fourth) = "4", "The next launcher gets 4 when 1, 2 and 3 are occupied")
            first.StandardInput.WriteLine("exit")
            If Not first.WaitForExit(5000) Then Throw New TimeoutException("Window 1 did not close.")
            Dim fresh = StartProbe(executable, children)
            Dim restarted As New LauncherWindowNumbering()
            restarted.Scan(CancellationToken.None, name)
            check(Caption(fresh) = "1" AndAlso Caption(replacement) = "2" AndAlso Caption(third) = "3" AndAlso Caption(fourth) = "4",
                  "Restarting preserves numbered windows and reuses the lowest available number")
            Dim batchChildren As New List(Of Process)
            Dim launch As Func(Of Long, Process) =
                Function(slot)
                    Dim child = StartProbe(executable, children, deferWindow:=True)
                    batchChildren.Add(child)
                    Return Process.GetProcessById(child.Id)
                End Function
            Dim batch = restarted.Scan(CancellationToken.None, name, launchSlots:={2L, 9L, 7L}, startInstance:=launch)
            check(batchChildren.Count = 2 AndAlso batch.LaunchStatus(2) = "Already open or starting",
                  "Batch launch starts only requested accounts without an existing game")
            Dim duplicate = restarted.Scan(CancellationToken.None, name, launchSlots:={7L, 9L}, startInstance:=launch)
            check(batchChildren.Count = 2 AndAlso duplicate.LaunchStatus.Values.All(Function(s) s = "Already open or starting"),
                  "A repeated launch cannot duplicate a process still creating its window")
            Dim automatic = restarted.Scan(CancellationToken.None, name, launchSlots:={7L, 9L, 2L},
                                           automaticSlots:={7L, 9L, 2L}, startInstance:=launch)
            check(batchChildren.Count = 2 AndAlso automatic.LaunchStatus.Count = 0,
                  "Automatic recovery leaves live and starting accounts and their existing statuses alone")
            For Each child In batchChildren.AsEnumerable().Reverse()
                child.StandardInput.WriteLine("open")
                Dim ready = child.StandardOutput.ReadLineAsync()
                If Not ready.Wait(5000) OrElse ready.Result <> "ready" Then Throw New TimeoutException("Batch probe did not open.")
                Dim discovered = restarted.Scan(CancellationToken.None, name, assignNumbers:=False).NewLaunchers.Single()
                Dim expected = If(child Is batchChildren(0), 9, 7)
                check(discovered.Pid = child.Id AndAlso discovered.Number = expected AndAlso Caption(child) = expected.ToString(),
                      "Out-of-order batch window keeps its selected account and tab even with automatic numbering off")
            Next
            CheckCharacterTitles(restarted, name, batchChildren(0), batchChildren(1), check)
            Dim failure = restarted.Scan(CancellationToken.None, name, launchSlots:={8L},
                startInstance:=Function(slot) As Process
                                   Throw New System.ComponentModel.Win32Exception()
                               End Function)
            check(failure.LaunchStatus(8) = "Launch failed", "A failed start reports the affected slot")
        Finally
            For Each child In children
                Using child
                    If Not child.HasExited Then
                        child.StandardInput.WriteLine("exit")
                        If Not child.WaitForExit(5000) Then
                            child.Kill()
                            child.WaitForExit()
                        End If
                    End If
                End Using
            Next
            File.Delete(executable)
        End Try
    End Sub

    Private Sub CheckCharacterTitles(scanner As LauncherWindowNumbering, processName As String, slot9 As Process, slot7 As Process,
                                     check As Action(Of Boolean, String))
        Dim window9 = (Pid:=slot9.Id, Started:=slot9.StartTime.ToUniversalTime().Ticks, Handle:=slot9.MainWindowHandle)
        Dim window7 = (Pid:=slot7.Id, Started:=slot7.StartTime.ToUniversalTime().Ticks, Handle:=slot7.MainWindowHandle)
        Dim names As New Dictionary(Of (Pid As Integer, Started As Long, Handle As IntPtr), String) From {
            {window9, "xBlástX"}, {window7, "xMágEx"}}
        Dim named = scanner.Scan(CancellationToken.None, processName, characterNames:=names)
        check(Caption(slot9) = "xBlástX" AndAlso Caption(slot7) = "xMágEx" AndAlso named.NewLaunchers.Count = 0,
              "Windows shows each confirmed character's exact name without repeating a launcher login")

        names.Clear()
        names.Add((window9.Pid, window9.Started + 1, window9.Handle), "OldProcess")
        names.Add((window7.Pid, window7.Started, window9.Handle), "OldWindow")
        Dim stale = scanner.Scan(CancellationToken.None, processName, characterNames:=names)
        check(Caption(slot9) = "xBlástX" AndAlso Caption(slot7) = "xMágEx" AndAlso Not stale.WindowsChanged,
              "Late character readings for a different process start or window handle leave the titles intact")

        Dim restarted As New LauncherWindowNumbering()
        Dim resumed = restarted.Scan(CancellationToken.None, processName)
        check(resumed.OpenWindows.Any(Function(w) w.Number = 9 AndAlso w.Pid = slot9.Id) AndAlso
              resumed.OpenWindows.Any(Function(w) w.Number = 7 AndAlso w.Pid = slot7.Id) AndAlso
              Caption(slot9) = "xBlástX" AndAlso Caption(slot7) = "xMágEx",
              "Restarting with character titles preserves slots 9 and 7 even though slot 9 started first")

        names.Clear()
        names.Add(window9, "xBLÁSTx")
        Dim disabled = New LauncherWindowNumbering().Scan(CancellationToken.None, processName, assignNumbers:=False, characterNames:=names)
        check(disabled.OpenWindows.Any(Function(w) w.Number = 9 AndAlso w.Pid = slot9.Id) AndAlso
              disabled.OpenWindows.Any(Function(w) w.Number = 7 AndAlso w.Pid = slot7.Id) AndAlso
              disabled.NewLaunchers.Count = 0 AndAlso Caption(slot9) = "xBlástX",
              "With automatic naming off a fresh scanner retains existing character-titled tabs and leaves captions alone")
        restarted.Scan(CancellationToken.None, processName, characterNames:=names)
        check(Caption(slot9) = "xBLÁSTx" AndAlso Caption(slot7) = "xMágEx",
              "A newly confirmed spelling updates only the matching character window, including case-only changes")
        names(window7) = "9"
        restarted.Scan(CancellationToken.None, processName, characterNames:=names)
        Dim numericName = New LauncherWindowNumbering().Scan(CancellationToken.None, processName)
        check(Caption(slot7) = "9" AndAlso numericName.OpenWindows.Any(Function(w) w.Pid = slot7.Id AndAlso w.Number = 7),
              "A numeric character name cannot claim another account's slot after restarting")
    End Sub

    Private Sub CheckNativePasswordEntry(check As Action(Of Boolean, String))
        Using username As New TextBox(), password As New TextBox With {.UseSystemPasswordChar = True, .Text = "old text"}
            password.SelectionStart = 2
            Dim target As New LauncherWindowNumbering.NumberedLauncher With {.Handle = password.Handle, .Pid = Environment.ProcessId}
            Dim prepare = GetType(LauncherLogin).GetMethod("PrepareLoginField", BindingFlags.NonPublic Or BindingFlags.Static)
            check(Not CBool(prepare.Invoke(Nothing, {target, password.Handle, CancellationToken.None, password.Handle})),
                  "An unchanged native username field after Tab cannot receive password edits")
            Dim ready = CBool(prepare.Invoke(Nothing, {target, password.Handle, CancellationToken.None, username.Handle}))
            Const expected As String = " aA!é "
            If ready Then
                For Each ch In expected
                    NativeMethods.PostMessage(password.Handle, &H102, New IntPtr(Convert.ToInt32(ch)), New IntPtr(1))
                Next
                Application.DoEvents()
            End If
            check(ready AndAlso password.Text = expected, "A native masked edit replaces its entire prefilled value and preserves exact saved characters")
        End Using
    End Sub

    Private Sub CheckLoginControls(check As Action(Of Boolean, String))
        Using panel As New LauncherLoginControl
            Dim settings As New KeyPresserSettings With {.LoginLauncherPath = "C:\Example\HTLauncher.exe"}
            For Each slot In {1L, 3L}
                settings.LauncherAccounts(slot) = New LauncherAccount With {.Username = $"demo{slot}", .Password = $"test{slot}"}.Protect()
            Next
            panel.LoadAccounts(settings)
            Dim controls As New List(Of Control) From {panel}
            Dim index = 0
            While index < controls.Count
                controls.AddRange(controls(index).Controls.Cast(Of Control)())
                index += 1
            End While
            Dim boxes = controls.OfType(Of TextBox)().Where(Function(box) If(box.AccessibleName, "").StartsWith("Window ", StringComparison.Ordinal)).ToArray()
            check(boxes.Length = 6 AndAlso boxes.All(Function(box) box.UseSystemPasswordChar), "Usernames and passwords both start hidden")
            Dim toggle = controls.OfType(Of CheckBox)().Single(Function(box) box.Text = "Show usernames and passwords")
            toggle.Checked = True
            check(boxes.All(Function(box) Not box.UseSystemPasswordChar), "The visibility toggle reveals both fields")
            toggle.Checked = False
            check(boxes.All(Function(box) box.UseSystemPasswordChar), "The visibility toggle masks both fields again")
            Dim selected As Long() = {}
            AddHandler panel.LaunchRequested, Sub(slots) selected = slots
            controls.OfType(Of CheckBox)().Single(Function(box) box.AccessibleName = "Select account 3").Checked = True
            controls.OfType(Of Button)().Single(Function(button) button.Text = "Launch selected").PerformClick()
            check(selected.SequenceEqual({3L}), "Launch selected uses only checked saved accounts")
            controls.OfType(Of Button)().Single(Function(button) button.Text = "Launch all saved").PerformClick()
            check(selected.SequenceEqual({1L, 3L}), "Launch all uses all saved accounts and skips empty rows")
            Dim directory = IO.Directory.CreateTempSubdirectory("NeoBot-launcher-names-")
            Try
                Dim source = Path.Combine(directory.FullName, "HTLauncher.exe")
                File.WriteAllText(source, "launcher fixture")
                controls.OfType(Of TextBox)().Single(Function(box) box.AccessibleName = "HTLauncher executable").Text = source
                Dim nameBox = controls.OfType(Of TextBox)().Single(Function(box) box.AccessibleName = "Process name for account 3")
                nameBox.Text = "Mage"
                Dim accounts As Dictionary(Of Long, String) = Nothing
                Dim names As Dictionary(Of Long, String) = Nothing
                Dim savedPath As String = Nothing
                check(panel.TryReadAccounts(accounts, savedPath, names) AndAlso names.Count = 1 AndAlso names(3) = "Mage.exe" AndAlso
                    LauncherAccount.Unprotect(accounts(3)).Username = "demo3", "A custom process name saves with its account and blank names keep numbered defaults")
                nameBox.Text = "..\another"
                check(Not panel.TryReadAccounts(accounts, savedPath, names), "A process name cannot address another directory")
            Finally
                File.Delete(Path.Combine(directory.FullName, "HTLauncher.exe"))
                directory.Delete()
            End Try
        End Using
    End Sub

    Private Function StartProbe(executable As String, children As List(Of Process), Optional deferWindow As Boolean = False) As Process
        Dim start As New ProcessStartInfo(executable, If(deferWindow, "--launcher-window-probe --defer-window", "--launcher-window-probe")) With {
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardInput = True, .RedirectStandardOutput = True
        }
        Dim child = Process.Start(start)
        children.Add(child)
        Dim ready = child.StandardOutput.ReadLineAsync()
        If Not ready.Wait(10000) OrElse ready.Result <> If(deferWindow, "waiting", "ready") Then Throw New TimeoutException("Launcher test did not start.")
        Return child
    End Function

    Private Function Caption(child As Process) As String
        child.Refresh()
        Return child.MainWindowTitle
    End Function
End Module
