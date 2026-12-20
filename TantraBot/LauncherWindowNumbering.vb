Imports System.Diagnostics
Imports System.Globalization
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading

Public NotInheritable Class LauncherWindowNumbering
    Public Class ScanResult
        Public WindowsChanged As Boolean
        Public FailedCount As Integer
        Public ReadOnly NewLaunchers As New List(Of NumberedLauncher)
        Public ReadOnly OpenWindows As New List(Of NumberedLauncher)
        ' A verified window that did not accept its initial caption can be
        ' checked for a freeze, but must not receive login or game input.
        Public ReadOnly FreezeCandidates As New List(Of NumberedLauncher)
        Public ReadOnly PreviousVersionSlots As New Dictionary(Of Long, Long)
        Public ReadOnly LaunchStatus As New Dictionary(Of Long, String)
    End Class

    Public Class NumberedLauncher
        Public Property Number As Long
        Public Property Pid As Integer
        Public Property Started As Long
        Public Property Handle As IntPtr
        Public Property ProcessName As String
        Public Property LaunchedPath As String
    End Class

    Private Class LauncherWindow
        Public Id As (Pid As Integer, Started As Long)
        Public Handle As IntPtr
        Public Title As String
        Public ProcessName As String
        Public VerifiedPath As String
        Public CharacterTitleSlot As Long
    End Class

    Private Const CharacterTitleSlotProperty As String = "NeoBot.CharacterTitle.Slot"
    Private ReadOnly _numbers As New Dictionary(Of (Pid As Integer, Started As Long), Long)
    Private ReadOnly _handles As New Dictionary(Of (Pid As Integer, Started As Long), IntPtr)
    Private ReadOnly _reported As New Dictionary(Of (Pid As Integer, Started As Long), IntPtr)
    Private ReadOnly _starting As New HashSet(Of (Pid As Integer, Started As Long))
    Private ReadOnly _launchedPaths As New Dictionary(Of (Pid As Integer, Started As Long), String)
    Private ReadOnly _verifiedCopies As New Dictionary(Of (Pid As Integer, Started As Long), String)

    <DllImport("user32.dll", EntryPoint:="SendMessageTimeoutW", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Shared Function SendMessageTimeout(hwnd As IntPtr, message As UInteger, wParam As IntPtr,
                                               title As String, flags As UInteger, timeout As UInteger,
                                               ByRef result As UIntPtr) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="GetClassNameW", ExactSpelling:=True, CharSet:=CharSet.Unicode)>
    Private Shared Function GetClassName(hwnd As IntPtr, name As StringBuilder, capacity As Integer) As Integer
    End Function

    <DllImport("user32.dll", EntryPoint:="GetPropW", ExactSpelling:=True, CharSet:=CharSet.Unicode)>
    Private Shared Function GetWindowProperty(hwnd As IntPtr, name As String) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="SetPropW", ExactSpelling:=True, CharSet:=CharSet.Unicode)>
    Private Shared Function SetWindowProperty(hwnd As IntPtr, name As String, value As IntPtr) As Boolean
    End Function

    Friend Shared Function ResolveGameHandle(reported As IntPtr, known As IntPtr, pid As Integer) As IntPtr
        If KeyPresserInput.IsValidTarget(reported, pid) Then
            If reported = known Then Return reported
            Dim name As New StringBuilder(256)
            If GetClassName(reported, name, name.Capacity) > 0 AndAlso name.ToString() <> "Ghost" Then Return reported
        End If
        ' Windows may hide a hung window behind a ghost while its message pump is blocked.
        Return If(KeyPresserInput.IsValidTarget(known, pid), known, IntPtr.Zero)
    End Function

    ' Called serially on a worker. A process keeps its number if the game
    ' replaces its main window, changes its caption, or another instance exits.
    Public Function Scan(cancellation As CancellationToken, Optional processName As String = "HTLauncher",
                         Optional assignNumbers As Boolean = True, Optional launchSlots As Long() = Nothing,
                         Optional startInstance As Func(Of Long, Process) = Nothing,
                         Optional launcherPaths As IReadOnlyDictionary(Of Long, String) = Nothing,
                         Optional sourceExecutable As String = Nothing, Optional reservedSlots As Long() = Nothing,
                         Optional characterNames As IReadOnlyDictionary(Of (Pid As Integer, Started As Long, Handle As IntPtr), String) = Nothing,
                         Optional automaticSlots As Long() = Nothing) As ScanResult
        Dim result As New ScanResult()
        Dim windows As New List(Of LauncherWindow)
        Dim live As New HashSet(Of (Pid As Integer, Started As Long))
        Dim paths As New HashSet(Of String)(_launchedPaths.Values, StringComparer.OrdinalIgnoreCase)
        Dim slotsByPath As New Dictionary(Of String, Long)(StringComparer.OrdinalIgnoreCase)
        Dim automatic As New HashSet(Of Long)(If(automaticSlots, Array.Empty(Of Long)()))
        Dim reserved As New HashSet(Of Long)(If(reservedSlots, Array.Empty(Of Long)()))
        Dim pending As New Dictionary(Of (Pid As Integer, Started As Long), String)
        Dim deferredImages As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If launcherPaths IsNot Nothing Then
            For Each entry In launcherPaths
                If String.IsNullOrWhiteSpace(entry.Value) Then Continue For
                paths.Add(entry.Value)
                ' Several accounts can share the original executable.
                If Not slotsByPath.TryAdd(entry.Value, entry.Key) Then slotsByPath(entry.Value) = 0
            Next
        End If
        ' A changed game folder invalidates cached launches from the previous installation,
        ' even when both installations use identical filenames and launcher binaries.
        If Not String.IsNullOrEmpty(sourceExecutable) Then
            Dim folder = IO.Path.GetDirectoryName(sourceExecutable)
            paths.RemoveWhere(Function(path) Not String.Equals(IO.Path.GetDirectoryName(path), folder, StringComparison.OrdinalIgnoreCase))
        End If
        Dim imageNames As New HashSet(Of String)(paths.Select(Function(path) IO.Path.GetFileNameWithoutExtension(path)), StringComparer.OrdinalIgnoreCase) From {processName}
        For Each instance In Process.GetProcesses()
            Using instance
                If cancellation.IsCancellationRequested Then Continue For
                Dim candidateName As String = Nothing
                Try
                    Dim actualName = instance.ProcessName
                    If Not imageNames.Contains(actualName) Then Continue For
                    candidateName = actualName
                    Dim identity = (Pid:=instance.Id, Started:=instance.StartTime.ToUniversalTime().Ticks)
                    Dim verifiedPath As String = _launchedPaths.GetValueOrDefault(identity)
                    If verifiedPath IsNot Nothing Then
                        If Not paths.Contains(verifiedPath) Then Continue For
                    ElseIf Not String.Equals(actualName, processName, StringComparison.OrdinalIgnoreCase) Then
                        Dim image = instance.MainModule?.FileName
                        If String.IsNullOrEmpty(image) OrElse (paths.Contains(image) AndAlso String.IsNullOrEmpty(sourceExecutable)) Then
                            deferredImages.Add(actualName)
                            Continue For
                        End If
                        If Not paths.Contains(image) Then Continue For
                        If Not String.Equals(_verifiedCopies.GetValueOrDefault(identity), sourceExecutable, StringComparison.OrdinalIgnoreCase) Then
                            Using original = IO.File.OpenRead(sourceExecutable), candidate = IO.File.OpenRead(image)
                                If Not ProcessRenameService.SameImage(original, candidate) Then
                                    ' A launcher patch may leave the previous build running. Reserve it,
                                    ' but do not give an unmatched executable login or game input.
                                    deferredImages.Add(actualName)
                                    Dim priorSlot = slotsByPath.GetValueOrDefault(image)
                                    If ProcessRenameService.IsOlderNumberedCopy(sourceExecutable, image, priorSlot) Then
                                        result.PreviousVersionSlots(priorSlot) = identity.Started
                                    End If
                                    Continue For
                                End If
                            End Using
                            _verifiedCopies(identity) = sourceExecutable
                        End If
                        verifiedPath = image
                    ElseIf Not String.IsNullOrEmpty(sourceExecutable) Then
                        Dim image = instance.MainModule?.FileName
                        If String.IsNullOrEmpty(image) Then
                            deferredImages.Add(actualName)
                            Continue For
                        End If
                        If Not String.Equals(image, sourceExecutable, StringComparison.OrdinalIgnoreCase) Then Continue For
                        If slotsByPath.GetValueOrDefault(sourceExecutable) > 0 Then verifiedPath = sourceExecutable
                    End If
                    live.Add(identity)
                    If automatic.Count > 0 OrElse reserved.Count > 0 Then
                        ' A process can still be opening its first window. Never infer
                        ' a login slot just from a matching process name.
                        If verifiedPath IsNot Nothing AndAlso slotsByPath.GetValueOrDefault(verifiedPath) > 0 Then
                            deferredImages.Add(actualName)
                        ElseIf Not _numbers.ContainsKey(identity) Then
                            pending(identity) = actualName
                        End If
                    End If
                    Dim hwnd = ResolveGameHandle(instance.MainWindowHandle, _handles.GetValueOrDefault(identity), instance.Id)
                    If hwnd = IntPtr.Zero Then Continue For
                    Dim title As New StringBuilder(256)
                    NativeMethods.GetWindowText(hwnd, title, title.Capacity)
                    windows.Add(New LauncherWindow With {.Id = identity, .Handle = hwnd, .Title = title.ToString(),
                        .ProcessName = actualName, .VerifiedPath = verifiedPath,
                        .CharacterTitleSlot = GetWindowProperty(hwnd, CharacterTitleSlotProperty).ToInt64()})
                Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ComponentModel.Win32Exception OrElse
                    TypeOf ex Is NotSupportedException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    If TypeOf ex Is ComponentModel.Win32Exception Then result.FailedCount += 1
                    If candidateName IsNot Nothing Then deferredImages.Add(candidateName)
                End Try
            End Using
        Next
        If cancellation.IsCancellationRequested Then Return result
        For Each id In _numbers.Keys.ToArray()
            ' A game may briefly have no HWND while switching between login and play.
            If live.Contains(id) Then Continue For
            If _starting.Contains(id) Then
                result.LaunchStatus(_numbers(id)) = "Closed before ready"
                _starting.Remove(id)
            End If
            _numbers.Remove(id)
            _handles.Remove(id)
            _launchedPaths.Remove(id)
            _reported.Remove(id)
            result.WindowsChanged = True
        Next
        For Each id In _verifiedCopies.Keys.Where(Function(key) Not live.Contains(key)).ToArray()
            _verifiedCopies.Remove(id)
        Next
        Dim ordered = windows.OrderBy(Function(window) window.Id.Started).ThenBy(Function(window) window.Id.Pid).ToList()
        Dim used As New HashSet(Of Long)(_numbers.Values)
        used.UnionWith(result.PreviousVersionSlots.Keys)
        ' Reserve known account slots before interpreting old numeric captions or assigning new slots.
        For Each group In ordered.Where(Function(window) window.VerifiedPath IsNot Nothing).
            GroupBy(Function(window) window.VerifiedPath, StringComparer.OrdinalIgnoreCase)
            If group.Count() = 1 Then ClaimSlot(group.First(), slotsByPath.GetValueOrDefault(group.Key), used)
        Next
        For Each window In ordered
            ClaimSlot(window, window.CharacterTitleSlot, used)
        Next
        For Each window In ordered
            Dim existing As Integer
            If window.CharacterTitleSlot <= 0 AndAlso Integer.TryParse(window.Title, NumberStyles.None, CultureInfo.InvariantCulture, existing) AndAlso
                (assignNumbers OrElse window.Title = existing.ToString(CultureInfo.InvariantCulture)) Then
                ClaimSlot(window, existing, used)
            End If
        Next
        ' Only identities still unclaimed after path, window-property and
        ' numeric-title matching make their shared executable ambiguous.
        For Each candidate In pending
            If Not _numbers.ContainsKey(candidate.Key) Then deferredImages.Add(candidate.Value)
        Next
        Dim nextFree As Long = 1
        Dim unclaimedImages As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If launcherPaths IsNot Nothing Then
            For Each slot In reserved.Union(automatic).Except(used)
                Dim path = launcherPaths.GetValueOrDefault(slot)
                If Not String.IsNullOrEmpty(path) Then unclaimedImages.Add(IO.Path.GetFileNameWithoutExtension(path))
            Next
        End If
        used.UnionWith(reserved)
        For Each window In ordered
            If cancellation.IsCancellationRequested Then Exit For
            Dim number As Long
            If Not _numbers.TryGetValue(window.Id, number) Then
                If Not assignNumbers Then Continue For
                ' A shared launcher with no slot identity may already be the missing game.
                ' A guessed number would incorrectly release the reservation next scan.
                If pending.ContainsKey(window.Id) AndAlso unclaimedImages.Contains(window.ProcessName) Then Continue For
                While used.Contains(nextFree)
                    nextFree += 1
                End While
                number = nextFree
                used.Add(number)
                _numbers.Add(window.Id, number)
            End If
            Dim previous As IntPtr
            If Not _handles.TryGetValue(window.Id, previous) OrElse previous <> window.Handle Then
                _handles(window.Id) = window.Handle
                result.WindowsChanged = True
            End If
            If Not KeyPresserInput.IsValidTarget(window.Handle, window.Id.Pid) Then Continue For
            Dim manageTitle = assignNumbers OrElse _starting.Contains(window.Id)
            Dim title = number.ToString(CultureInfo.InvariantCulture)
            Dim character As String = Nothing
            If assignNumbers AndAlso characterNames IsNot Nothing AndAlso
                characterNames.TryGetValue((window.Id.Pid, window.Id.Started, window.Handle), character) AndAlso
                KeyPresserSettings.IsCharacterName(character) Then
                ' Persist the slot on this HWND before replacing its numeric title. The property
                ' survives a bot restart and Windows drops it when this game window closes.
                If window.CharacterTitleSlot = number OrElse SetWindowProperty(window.Handle, CharacterTitleSlotProperty, New IntPtr(number)) Then
                    title = character
                Else
                    result.FailedCount += 1
                End If
            ElseIf window.CharacterTitleSlot = number AndAlso KeyPresserSettings.IsCharacterName(window.Title) Then
                title = window.Title
            End If
            Dim launcher As New NumberedLauncher With {
                .Number = number, .Pid = window.Id.Pid, .Started = window.Id.Started, .Handle = window.Handle,
                .ProcessName = window.ProcessName, .LaunchedPath = window.VerifiedPath}
            If manageTitle AndAlso Not String.Equals(window.Title, title, StringComparison.Ordinal) Then
                Dim accepted As UIntPtr
                ' WM_SETTEXT, SMTO_ABORTIFHUNG | SMTO_ERRORONEXIT. No activation.
                If SendMessageTimeout(window.Handle, &HCUI, IntPtr.Zero, title, &H22UI, 150UI, accepted) = IntPtr.Zero OrElse accepted = UIntPtr.Zero Then
                    result.FailedCount += 1
                    ' A replacement HWND must pass its own first title check.
                    If _reported.GetValueOrDefault(window.Id) <> window.Handle Then
                        Dim verifiedSlot = window.VerifiedPath IsNot Nothing AndAlso slotsByPath.GetValueOrDefault(window.VerifiedPath) = number
                        If (verifiedSlot OrElse _starting.Contains(window.Id) OrElse _launchedPaths.ContainsKey(window.Id)) AndAlso
                            KeyPresserInput.IsValidTarget(window.Handle, window.Id.Pid) Then result.FreezeCandidates.Add(launcher)
                        Continue For
                    End If
                Else
                    result.WindowsChanged = True
                End If
            End If
            result.OpenWindows.Add(launcher)
            _starting.Remove(window.Id)
            If manageTitle Then
                If Not _reported.ContainsKey(window.Id) Then result.NewLaunchers.Add(launcher)
                _reported(window.Id) = window.Handle
            End If
        Next
        If launchSlots IsNot Nothing AndAlso startInstance IsNot Nothing Then
            ' Reserve the selected number by process identity before scanning again.
            ' Windows can finish opening the games in any order.
            Dim occupied As New HashSet(Of Long)(_numbers.Values)
            occupied.UnionWith(result.PreviousVersionSlots.Keys)
            For Each slot In launchSlots.Distinct()
                If cancellation.IsCancellationRequested Then Exit For
                If automatic.Contains(slot) Then
                    Dim path = launcherPaths?.GetValueOrDefault(slot)
                    Dim imageName = If(String.IsNullOrWhiteSpace(path), processName, IO.Path.GetFileNameWithoutExtension(path))
                    If occupied.Contains(slot) OrElse deferredImages.Contains(imageName) Then Continue For
                ElseIf occupied.Contains(slot) Then
                    result.LaunchStatus(slot) = "Already open or starting"
                    Continue For
                End If
                Try
                    Using child = startInstance(slot)
                        If child Is Nothing Then Throw New InvalidOperationException("Launcher did not start.")
                        Dim id = (Pid:=child.Id, Started:=child.StartTime.ToUniversalTime().Ticks)
                        _numbers.Add(id, slot)
                        If launcherPaths IsNot Nothing Then _launchedPaths.Add(id, launcherPaths(slot))
                        _starting.Add(id)
                        occupied.Add(slot)
                        If cancellation.IsCancellationRequested Then _reported(id) = IntPtr.Zero
                    End Using
                    result.LaunchStatus(slot) = "Starting"
                Catch ex As OperationCanceledException
                    If cancellation.IsCancellationRequested Then Exit For
                    result.LaunchStatus(slot) = "Recovery canceled"
                Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException
                    result.LaunchStatus(slot) = "Launch failed: " & ex.Message
                Catch ex As Exception When TypeOf ex Is ComponentModel.Win32Exception OrElse TypeOf ex Is InvalidOperationException
                    result.LaunchStatus(slot) = "Launch failed"
                End Try
            Next
        End If
        Return result
    End Function

    Private Sub ClaimSlot(window As LauncherWindow, slot As Long, used As HashSet(Of Long))
        If slot > 0 AndAlso Not _numbers.ContainsKey(window.Id) AndAlso used.Add(slot) Then _numbers.Add(window.Id, slot)
    End Sub
End Class
