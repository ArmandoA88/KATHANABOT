Imports System.Diagnostics
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading
Imports Microsoft.Win32.SafeHandles

Partial Friend NotInheritable Class DisconnectRecovery
    Friend Enum FreezeState
        Monitoring
        Closing
        Closed
        Recovered
        Failed
    End Enum

    Private ReadOnly _freeze As FreezeMonitor
    Private ReadOnly _freezeAction As New Object()
    Private _freezeCancel As CancellationTokenSource
    Private _freezeTask As Task(Of FreezeState)
    Private _freezePath As String
    Private _watchingExit As Boolean
    Private _retryLaunchAfter As Long
    Private Const MaximumDelayMs As Integer = 8000

    Friend ReadOnly Property FreezePending As Boolean
        Get
            Return _freezeTask IsNot Nothing AndAlso Not _freezeCancel.IsCancellationRequested AndAlso
                (Not _freezeTask.IsCompleted OrElse (_freezeTask.IsCompletedSuccessfully AndAlso _freezeTask.Result = FreezeState.Closed))
        End Get
    End Property

    Friend Sub DeferRelaunch()
        _retryLaunchAfter = Environment.TickCount64 + 10000
    End Sub

    Friend Sub ResetFreeze()
        _freeze.Reset()
        _watchingExit = False
        Dim source = _freezeCancel, work = _freezeTask
        If source Is Nothing Then Return
        ' A cancellation returning to the UI guarantees no later close/kill can be committed.
        SyncLock _freezeAction
            source.Cancel()
        End SyncLock
        _freezeCancel = Nothing
        _freezeTask = Nothing
        _freezePath = Nothing
        If work.IsCompleted Then
            source.Dispose()
        Else
            work.ContinueWith(Sub(t) source.Dispose(), TaskScheduler.Default)
        End If
    End Sub

    Private Function DisconnectProcessGone() As Boolean
        Return Clicked AndAlso (_exitHandle.IsInvalid OrElse WaitForSingleObject(_exitHandle, 0) <> 258UI)
    End Function

    Friend Function PollFreeze(verifiedExecutable As String, token As CancellationToken) As FreezeState
        If DisconnectProcessGone() OrElse token.IsCancellationRequested OrElse (_freezeCancel IsNot Nothing AndAlso _freezeCancel.IsCancellationRequested) OrElse
            String.IsNullOrWhiteSpace(verifiedExecutable) OrElse
            (_freezeTask IsNot Nothing AndAlso Not String.Equals(verifiedExecutable, _freezePath, StringComparison.OrdinalIgnoreCase)) Then
            ResetFreeze()
            Return FreezeState.Monitoring
        End If
        If Clicked AndAlso Not _watchingExit Then
            ' Aceptar may start a normal shutdown. Only fresh evidence gathered
            ' while the same client is still alive can establish an exit hang.
            _freeze.Reset()
            _watchingExit = True
        End If
        If _freezeTask Is Nothing AndAlso _freeze.Poll() Then BeginFrozenClose(verifiedExecutable, token, _freeze.Trigger)
        If _freezeTask Is Nothing Then Return FreezeState.Monitoring
        If Not _freezeTask.IsCompleted Then Return FreezeState.Closing
        Dim outcome = If(_freezeTask.IsCompletedSuccessfully, _freezeTask.Result, FreezeState.Failed)
        If outcome <> FreezeState.Closed Then ResetFreeze()
        Return outcome
    End Function

    Friend Sub BeginFrozenClose(verifiedExecutable As String, token As CancellationToken,
                                Optional trigger As FreezeMonitor.ProbeResult = FreezeMonitor.ProbeResult.TimedOut)
        If _freezeTask IsNot Nothing OrElse DisconnectProcessGone() OrElse token.IsCancellationRequested OrElse String.IsNullOrWhiteSpace(verifiedExecutable) OrElse
            (_window.LaunchedPath IsNot Nothing AndAlso Not String.Equals(verifiedExecutable, _window.LaunchedPath, StringComparison.OrdinalIgnoreCase)) Then Return
        _freezeCancel = CancellationTokenSource.CreateLinkedTokenSource(token)
        _freezePath = verifiedExecutable
        Dim cancel = _freezeCancel.Token
        Dim confirmedAt = Environment.TickCount64
        _freezeTask = Task.Run(Function() CloseFrozenAsync(verifiedExecutable, trigger, confirmedAt, cancel))
    End Sub

    Private Async Function CloseFrozenAsync(executable As String, trigger As FreezeMonitor.ProbeResult, confirmedAt As Long,
                                            cancel As CancellationToken) As Task(Of FreezeState)
        Const queryAndWait As UInteger = &H1000UI Or &H100000UI ' QUERY_LIMITED_INFORMATION | SYNCHRONIZE
        Using handle = OpenProcess(queryAndWait, False, _window.Pid)
            If Not IsGameTarget(_window, handle, executable) Then Return FreezeState.Failed
            If Not FreezeMonitor.Confirms(FreezeMonitor.Probe(_window), trigger) Then Return FreezeState.Recovered
            SyncLock _freezeAction
                cancel.ThrowIfCancellationRequested()
                If Environment.TickCount64 - confirmedAt > MaximumDelayMs OrElse Not IsGameTarget(_window, handle, executable) Then Return FreezeState.Recovered
                ' A full message queue can itself be a consequence of the freeze.
                ' Access-denied or other posting errors do not authorize escalation.
                If Not NativeMethods.PostMessage(_window.Handle, &H10, IntPtr.Zero, IntPtr.Zero) AndAlso
                    Marshal.GetLastPInvokeError() <> 1816 Then Return FreezeState.Failed ' WM_CLOSE / ERROR_NOT_ENOUGH_QUOTA
            End SyncLock

            Dim requestedAt = Environment.TickCount64
            Await Task.Delay(3000, cancel).ConfigureAwait(False)
            If WaitForSingleObject(handle, 0) = 0 Then Return FreezeState.Closed
            If Not KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) Then Return Await WaitForCloseAsync(handle, cancel).ConfigureAwait(False)
            ' A long scheduling/sleep gap invalidates the earlier evidence.
            If Environment.TickCount64 - requestedAt > MaximumDelayMs Then Return FreezeState.Recovered
            If Not IsGameTarget(_window, handle, executable) OrElse Not FreezeMonitor.Confirms(FreezeMonitor.Probe(_window), trigger) Then
                Return Await WaitForCloseAsync(handle, cancel).ConfigureAwait(False)
            End If
            ' Acquire only the additional right now required. The original handle stays
            ' open until exit, so neither PID reuse nor a caption change can redirect termination.
            Dim windowChanged As Boolean
            Using terminateHandle = OpenProcess(queryAndWait Or 1UI, False, _window.Pid)
                SyncLock _freezeAction
                    cancel.ThrowIfCancellationRequested()
                    If WaitForSingleObject(handle, 0) = 0 Then Return FreezeState.Closed
                    If Environment.TickCount64 - requestedAt > MaximumDelayMs Then Return FreezeState.Recovered
                    If terminateHandle.IsInvalid Then Return FreezeState.Failed
                    windowChanged = Not IsGameTarget(_window, terminateHandle, executable)
                    If Not windowChanged AndAlso Not TerminateProcess(terminateHandle, 1UI) AndAlso WaitForSingleObject(handle, 0) <> 0 Then Return FreezeState.Failed
                End SyncLock
            End Using
            If windowChanged Then Return Await WaitForCloseAsync(handle, cancel).ConfigureAwait(False)
            While WaitForSingleObject(handle, 0) = 258UI ' WAIT_TIMEOUT
                Await Task.Delay(200, cancel).ConfigureAwait(False)
            End While
            Return If(WaitForSingleObject(handle, 0) = 0, FreezeState.Closed, FreezeState.Failed)
        End Using
    End Function

    Private Async Function WaitForCloseAsync(handle As SafeProcessHandle, cancel As CancellationToken) As Task(Of FreezeState)
        ' The main window may already be destroyed while the game is saving and exiting.
        ' Retain the slot until the process signals, or it resumes with a real window.
        While WaitForSingleObject(handle, 0) = 258UI
            Try
                Using current = Process.GetProcessById(_window.Pid)
                    If LauncherWindowNumbering.ResolveGameHandle(current.MainWindowHandle, _window.Handle, _window.Pid) <> IntPtr.Zero Then Return FreezeState.Recovered
                End Using
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ComponentModel.Win32Exception
                ' During shutdown the PID can stop resolving before our process
                ' handle signals. Keep waiting on the original handle in that gap.
            End Try
            Await Task.Delay(250, cancel).ConfigureAwait(False)
        End While
        Return If(WaitForSingleObject(handle, 0) = 0, FreezeState.Closed, FreezeState.Failed)
    End Function

    ' A user-confirmed close can include responsive games. Validate and terminate
    ' on the same process handle so PID reuse cannot redirect the operation.
    Friend Shared Function ForceCloseGame(window As LauncherWindowNumbering.NumberedLauncher, executable As String) As Boolean
        If window Is Nothing OrElse window.Pid <= 0 OrElse window.Pid = Environment.ProcessId OrElse
            String.IsNullOrWhiteSpace(executable) OrElse Not IO.Path.IsPathFullyQualified(executable) Then Return False
        Const access As UInteger = &H1000UI Or &H100000UI Or 1UI ' QUERY_LIMITED_INFORMATION | SYNCHRONIZE | TERMINATE
        Using handle = OpenProcess(access, False, window.Pid)
            If Not IsGameTarget(window, handle, executable) Then Return False
            If Not TerminateProcess(handle, 1UI) Then Return False
            Return WaitForSingleObject(handle, 3000UI) = 0
        End Using
    End Function

    Private Shared Function IsGameTarget(window As LauncherWindowNumbering.NumberedLauncher,
                                         handle As SafeProcessHandle, executable As String) As Boolean
        If handle.IsInvalid OrElse WaitForSingleObject(handle, 0) <> 258UI OrElse
            Not KeyPresserInput.IsValidTarget(window.Handle, window.Pid) OrElse GetAncestor(window.Handle, 2UI) <> window.Handle Then Return False
        Dim created, ended, kernel, user As Long
        If Not GetProcessTimes(handle, created, ended, kernel, user) OrElse DateTime.FromFileTimeUtc(created).Ticks <> window.Started Then Return False
        Dim path As New StringBuilder(32768)
        Dim count = path.Capacity
        If Not QueryFullProcessImageName(handle, 0, path, count) OrElse Not String.Equals(path.ToString(), executable, StringComparison.OrdinalIgnoreCase) Then Return False
        Try
            Using current = Process.GetProcessById(window.Pid)
                Return LauncherWindowNumbering.ResolveGameHandle(current.MainWindowHandle, window.Handle, window.Pid) = window.Handle
            End Using
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is ComponentModel.Win32Exception
            Return False
        End Try
    End Function

    <DllImport("kernel32.dll", ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function OpenProcess(access As UInteger, inherit As Boolean, id As Integer) As SafeProcessHandle
    End Function

    <DllImport("kernel32.dll", ExactSpelling:=True)>
    Private Shared Function GetProcessTimes(handle As SafeProcessHandle, ByRef created As Long, ByRef ended As Long, ByRef kernel As Long, ByRef user As Long) As Boolean
    End Function

    <DllImport("kernel32.dll", EntryPoint:="QueryFullProcessImageNameW", ExactSpelling:=True, CharSet:=CharSet.Unicode)>
    Private Shared Function QueryFullProcessImageName(handle As SafeProcessHandle, flags As Integer, path As StringBuilder, ByRef count As Integer) As Boolean
    End Function

    <DllImport("kernel32.dll", ExactSpelling:=True)>
    Private Shared Function TerminateProcess(handle As SafeProcessHandle, exitCode As UInteger) As Boolean
    End Function

    <DllImport("kernel32.dll", ExactSpelling:=True)>
    Private Shared Function WaitForSingleObject(handle As SafeProcessHandle, milliseconds As UInteger) As UInteger
    End Function
End Class
