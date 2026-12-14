Imports System.ComponentModel
Imports System.Diagnostics
Imports System.Runtime.InteropServices

' One UI-thread owner polls this monitor for one numbered game window.
Friend NotInheritable Class FreezeMonitor
    <Flags>
    Friend Enum ProbeResult
        Unknown = 0
        Responsive = 1
        TimedOut = 2
        WindowsHung = 4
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
    Private _firstTimeout, _firstHung As Long?
    Private _lastSample As Long
    Private _trigger As ProbeResult

    Friend ReadOnly Property Trigger As ProbeResult
        Get
            Return _trigger
        End Get
    End Property

    Public Sub New(window As LauncherWindowNumbering.NumberedLauncher)
        _window = window
    End Sub

    Public Sub Reset()
        ClearEvidence()
        _discardPending = _pending IsNot Nothing
        _nextProbe = 0
    End Sub

    Private Sub ClearEvidence()
        _firstTimeout = Nothing
        _firstHung = Nothing
        _trigger = ProbeResult.Unknown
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
        If observedAt <= _lastSample OrElse observedAt - _lastSample > MaxGapMs Then ClearEvidence()
        _lastSample = observedAt
        ' Neither signal can borrow time from the other. Keep the qualifying signal
        ' for both subsequent checks, even if the other one appears during close.
        Dim timeout = Sustained(_firstTimeout, result.HasFlag(ProbeResult.TimedOut), observedAt)
        Dim hung = Sustained(_firstHung, result.HasFlag(ProbeResult.WindowsHung), observedAt)
        If Not timeout AndAlso Not hung Then
            _trigger = ProbeResult.Unknown
            Return False
        End If
        If _trigger <> ProbeResult.Unknown Then Return False
        _trigger = If(timeout, ProbeResult.TimedOut, ProbeResult.WindowsHung)
        Return True
    End Function

    Private Shared Function Sustained(ByRef first As Long?, present As Boolean, observedAt As Long) As Boolean
        If Not present Then
            first = Nothing
            Return False
        End If
        If Not first.HasValue Then first = observedAt
        Return observedAt - first.Value > FreezeMs
    End Function

    Friend Shared Function Confirms(result As ProbeResult, trigger As ProbeResult) As Boolean
        Return (trigger = ProbeResult.TimedOut OrElse trigger = ProbeResult.WindowsHung) AndAlso result.HasFlag(trigger)
    End Function

    Friend Shared Function Classify(delivered As Boolean, nativeError As Integer, windowsHung As Boolean) As ProbeResult
        ' A failed send may leave last-error at zero. Only an independent positive
        ' Windows hang report counts then. Explicit errors such as access denied veto both.
        If Not delivered AndAlso nativeError <> 0 AndAlso nativeError <> ErrorTimeout Then Return ProbeResult.Unknown
        Dim result = If(windowsHung, ProbeResult.WindowsHung, ProbeResult.Unknown)
        If delivered Then Return result Or ProbeResult.Responsive
        If nativeError = ErrorTimeout Then Return result Or ProbeResult.TimedOut
        Return result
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
                Dim windowsHung = NativeMethods.IsHungAppWindow(window.Handle)
                If instance.HasExited OrElse Not KeyPresserInput.IsValidTarget(window.Handle, window.Pid) OrElse
                    GetAncestor(window.Handle, 2UI) <> window.Handle Then Return ProbeResult.Unknown
                Return Classify(delivered <> IntPtr.Zero, nativeError, windowsHung)
            End Using
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException OrElse
                                   TypeOf ex Is Win32Exception OrElse TypeOf ex Is UnauthorizedAccessException
            ' Exit races and inaccessible processes break both streaks.
        End Try
        Return ProbeResult.Unknown
    End Function
End Class
