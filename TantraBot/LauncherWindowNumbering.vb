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
    End Class

    Private ReadOnly _numbers As New Dictionary(Of (Pid As Integer, Started As Long), Long)
    Private ReadOnly _handles As New Dictionary(Of (Pid As Integer, Started As Long), IntPtr)
    Private ReadOnly _reported As New HashSet(Of (Pid As Integer, Started As Long))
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
                         Optional sourceExecutable As String = Nothing, Optional reservedSlots As Long() = Nothing) As ScanResult
        Dim result As New ScanResult()
        Dim windows As New List(Of LauncherWindow)
        Dim live As New HashSet(Of (Pid As Integer, Started As Long))
        Dim paths As New HashSet(Of String)(_launchedPaths.Values, StringComparer.OrdinalIgnoreCase)
        If launcherPaths IsNot Nothing Then paths.UnionWith(launcherPaths.Values)
        Dim imageNames As New HashSet(Of String)(paths.Select(Function(path) IO.Path.GetFileNameWithoutExtension(path)), StringComparer.OrdinalIgnoreCase) From {processName}
        For Each instance In Process.GetProcesses()
            Using instance
                If cancellation.IsCancellationRequested Then Continue For
                Try
                    Dim actualName = instance.ProcessName
                    If Not imageNames.Contains(actualName) Then Continue For
                    Dim identity = (Pid:=instance.Id, Started:=instance.StartTime.ToUniversalTime().Ticks)
                    Dim verifiedPath As String = Nothing
                    If Not String.Equals(actualName, processName, StringComparison.OrdinalIgnoreCase) AndAlso Not _launchedPaths.ContainsKey(identity) Then
                        Dim image = instance.MainModule?.FileName
                        If Not paths.Contains(image) OrElse String.IsNullOrEmpty(sourceExecutable) Then Continue For
                        If Not String.Equals(_verifiedCopies.GetValueOrDefault(identity), sourceExecutable, StringComparison.OrdinalIgnoreCase) Then
                            Using original = IO.File.OpenRead(sourceExecutable), candidate = IO.File.OpenRead(image)
                                If Not ProcessRenameService.SameImage(original, candidate) Then Continue For
                            End Using
                            _verifiedCopies(identity) = sourceExecutable
                        End If
                        verifiedPath = image
                    End If
                    live.Add(identity)
                    Dim hwnd = ResolveGameHandle(instance.MainWindowHandle, _handles.GetValueOrDefault(identity), instance.Id)
                    If hwnd = IntPtr.Zero Then Continue For
                    Dim title As New StringBuilder(256)
                    NativeMethods.GetWindowText(hwnd, title, title.Capacity)
                    windows.Add(New LauncherWindow With {.Id = identity, .Handle = hwnd, .Title = title.ToString(),
                        .ProcessName = actualName, .VerifiedPath = verifiedPath})
                Catch ex As InvalidOperationException
                    ' The launcher exited during discovery.
                Catch ex As ComponentModel.Win32Exception
                    result.FailedCount += 1
                Catch ex As NotSupportedException
                    ' An inaccessible system process cannot be a game target.
                Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    ' An unverified copy cannot be claimed as a game window.
                End Try
            End Using
        Next
        If cancellation.IsCancellationRequested Then Return result
        Dim visibleIds = windows.Select(Function(window) window.Id).ToHashSet()
        For Each id In _numbers.Keys.ToArray()
            If visibleIds.Contains(id) Then Continue For
            If _starting.Contains(id) Then
                If live.Contains(id) Then Continue For
                result.LaunchStatus(_numbers(id)) = "Closed before ready"
                _starting.Remove(id)
            End If
            Dim oldHandle As IntPtr
            If live.Contains(id) AndAlso _handles.TryGetValue(id, oldHandle) AndAlso
                KeyPresserInput.IsValidTarget(oldHandle, id.Pid) Then Continue For
            _numbers.Remove(id)
            _handles.Remove(id)
            _launchedPaths.Remove(id)
            result.WindowsChanged = True
        Next
        _reported.RemoveWhere(Function(id) Not live.Contains(id))
        For Each id In _handles.Keys.Where(Function(key) Not live.Contains(key)).ToArray()
            _handles.Remove(id)
        Next
        For Each id In _verifiedCopies.Keys.Where(Function(key) Not live.Contains(key)).ToArray()
            _verifiedCopies.Remove(id)
        Next
        Dim ordered = windows.OrderBy(Function(window) window.Id.Started).ThenBy(Function(window) window.Id.Pid).ToList()
        If Not assignNumbers Then
            Dim observed As New HashSet(Of Long)
            For Each window In ordered
                If _starting.Contains(window.Id) Then Continue For
                Dim number As Integer
                If Integer.TryParse(window.Title, NumberStyles.None, CultureInfo.InvariantCulture, number) AndAlso
                    number > 0 AndAlso window.Title = number.ToString(CultureInfo.InvariantCulture) AndAlso observed.Add(number) Then
                    _handles(window.Id) = window.Handle
                    result.OpenWindows.Add(New NumberedLauncher With {
                        .Number = number, .Pid = window.Id.Pid, .Started = window.Id.Started, .Handle = window.Handle,
                        .ProcessName = window.ProcessName, .LaunchedPath = If(_launchedPaths.GetValueOrDefault(window.Id), window.VerifiedPath)})
                End If
            Next
            ' Explicit launches keep their selected slot even with automatic naming off.
            ordered = ordered.Where(Function(window) _starting.Contains(window.Id)).ToList()
        End If
        Dim used As New HashSet(Of Long)(_numbers.Values)
        Dim openSlots = result.OpenWindows.Select(Function(window) window.Number).ToHashSet()
        ' After restarting NeoBot, reserve existing numbered captions before
        ' assigning anything to newly discovered processes.
        For Each window In ordered
            Dim existing As Integer
            If Not _numbers.ContainsKey(window.Id) AndAlso
                Integer.TryParse(window.Title, NumberStyles.None, CultureInfo.InvariantCulture, existing) AndAlso
                existing > 0 AndAlso used.Add(existing) Then
                _numbers.Add(window.Id, existing)
            End If
        Next
        Dim nextFree As Long = 1
        If reservedSlots IsNot Nothing Then used.UnionWith(reservedSlots)
        For Each window In ordered
            If cancellation.IsCancellationRequested Then Exit For
            Dim number As Long
            If Not _numbers.TryGetValue(window.Id, number) Then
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
            Dim title = number.ToString(CultureInfo.InvariantCulture)
            If openSlots.Contains(number) Then Continue For
            If Not KeyPresserInput.IsValidTarget(window.Handle, window.Id.Pid) Then Continue For
            If window.Title <> title Then
                Dim accepted As UIntPtr
                ' WM_SETTEXT, SMTO_ABORTIFHUNG | SMTO_ERRORONEXIT. No activation.
                If SendMessageTimeout(window.Handle, &HCUI, IntPtr.Zero, title, &H22UI, 150UI, accepted) = IntPtr.Zero OrElse accepted = UIntPtr.Zero Then
                    result.FailedCount += 1
                    If previous <> window.Handle OrElse Not _reported.Contains(window.Id) Then Continue For
                Else
                    result.WindowsChanged = True
                End If
            End If
            Dim launcher As New NumberedLauncher With {
                .Number = number, .Pid = window.Id.Pid, .Started = window.Id.Started, .Handle = window.Handle,
                .ProcessName = window.ProcessName, .LaunchedPath = If(_launchedPaths.GetValueOrDefault(window.Id), window.VerifiedPath)}
            result.OpenWindows.Add(launcher)
            openSlots.Add(number)
            _starting.Remove(window.Id)
            If _reported.Add(window.Id) Then result.NewLaunchers.Add(launcher)
        Next
        If launchSlots IsNot Nothing AndAlso startInstance IsNot Nothing Then
            ' Reserve the selected number by process identity before scanning again.
            ' Windows can finish opening the games in any order.
            Dim occupied As New HashSet(Of Long)(_numbers.Values)
            occupied.UnionWith(openSlots)
            For Each slot In launchSlots.Distinct()
                If cancellation.IsCancellationRequested Then Exit For
                If occupied.Contains(slot) Then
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
                        If cancellation.IsCancellationRequested Then _reported.Add(id)
                    End Using
                    result.LaunchStatus(slot) = "Starting"
                Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException
                    result.LaunchStatus(slot) = "Launch failed: " & ex.Message
                Catch ex As Exception When TypeOf ex Is ComponentModel.Win32Exception OrElse TypeOf ex Is InvalidOperationException
                    result.LaunchStatus(slot) = "Launch failed"
                End Try
            Next
        End If
        Return result
    End Function
End Class
