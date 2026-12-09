Imports System.ComponentModel
Imports System.Diagnostics
Imports System.Runtime.InteropServices

' One UI-thread owner polls this monitor for one numbered game window.
Friend NotInheritable Class FreezeMonitor
    Friend Enum ProbeResult
        Unknown
        Responsive
        TimedOut
    End Enum

    Private Const IntervalMs As Long = 2000
    Private Const MaxGapMs As Long = 8000
    Private Const FreezeMs As Long = 60000
    Private Const ErrorTimeout As Integer = 1460
    Private ReadOnly _window As LauncherWindowNumbering.NumberedLauncher
    Private _pending As Task(Of (Result As ProbeResult, At As Long))
    Private _startedAt As Long
    Private _nextProbe As Long
    Private _discardPending As Boolean
    Private _firstTimeout As Long?
    Private _lastTimeout As Long
    Private _reported As Boolean

    Public Sub New(window As LauncherWindowNumbering.NumberedLauncher)
        _window = window
    End Sub

    Public Sub Reset()
        _firstTimeout = Nothing
        _reported = False
        _discardPending = _pending IsNot Nothing
        _nextProbe = 0
    End Sub

    Public Function Poll() As Boolean
        Dim now = Environment.TickCount64
        Dim frozen As Boolean
        If _pending IsNot Nothing Then
            If Not _pending.IsCompleted Then Return False
            If Not _discardPending Then
                If _pending.IsCompletedSuccessfully AndAlso now - _startedAt <= MaxGapMs Then
                    Dim sample = _pending.Result
                    frozen = Observe(sample.Result, sample.At)
                Else
                    Observe(ProbeResult.Unknown, now)
                End If
            End If
            _pending = Nothing
            _discardPending = False
        End If
        If Not frozen AndAlso now >= _nextProbe Then
            _startedAt = now
            _nextProbe = now + IntervalMs
            _pending = Task.Run(Function()
                                    Dim result = Probe(_window)
                                    Return (result, Environment.TickCount64)
                                End Function)
        End If
        Return frozen
    End Function

    Friend Function Observe(result As ProbeResult, observedAt As Long) As Boolean
        If result <> ProbeResult.TimedOut Then
            _firstTimeout = Nothing
            _reported = False
            Return False
        End If
        If Not _firstTimeout.HasValue OrElse observedAt <= _lastTimeout OrElse observedAt - _lastTimeout > MaxGapMs Then
            _firstTimeout = observedAt
            _reported = False
        End If
        _lastTimeout = observedAt
        If _reported OrElse observedAt - _firstTimeout.Value <= FreezeMs Then Return False
        _reported = True
        Return True
    End Function

    <DllImport("user32.dll", ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function SendMessageTimeoutW(hwnd As IntPtr, message As UInteger, wParam As IntPtr, lParam As IntPtr,
                                                flags As UInteger, timeout As UInteger, ByRef reply As UIntPtr) As IntPtr
    End Function

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function GetAncestor(hwnd As IntPtr, flags As UInteger) As IntPtr
    End Function

    ' Call from a worker. WM_NULL tests the message pump without changing the game.
    Friend Shared Function Probe(window As LauncherWindowNumbering.NumberedLauncher) As ProbeResult
        If window Is Nothing OrElse Not KeyPresserInput.IsValidTarget(window.Handle, window.Pid) OrElse
            GetAncestor(window.Handle, 2UI) <> window.Handle Then Return ProbeResult.Unknown
        Try
            Using instance = Process.GetProcessById(window.Pid)
                If instance.StartTime.ToUniversalTime().Ticks <> window.Started OrElse instance.HasExited Then Return ProbeResult.Unknown
                Dim reply As UIntPtr
                ' SMTO_BLOCK | SMTO_ERRORONEXIT. Enforce the timeout even if the game was recently responsive.
                Dim delivered = SendMessageTimeoutW(window.Handle, 0UI, IntPtr.Zero, IntPtr.Zero, &H21UI, 500UI, reply)
                Dim nativeError = Marshal.GetLastPInvokeError()
                If instance.HasExited OrElse Not KeyPresserInput.IsValidTarget(window.Handle, window.Pid) Then Return ProbeResult.Unknown
                If delivered <> IntPtr.Zero Then Return ProbeResult.Responsive
                If nativeError = ErrorTimeout Then Return ProbeResult.TimedOut
            End Using
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException OrElse
                                   TypeOf ex Is Win32Exception OrElse TypeOf ex Is UnauthorizedAccessException
            ' Exit races and inaccessible processes break the timeout streak.
        End Try
        Return ProbeResult.Unknown
    End Function
End Class
