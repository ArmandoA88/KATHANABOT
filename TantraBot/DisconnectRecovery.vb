Imports System.Diagnostics
Imports System.Runtime.InteropServices
Imports System.Text
Imports Microsoft.Win32.SafeHandles

' One monitor owns one launcher process, even if its numbered tab disappears.
Partial Friend NotInheritable Class DisconnectRecovery
    Implements IDisposable

    Private ReadOnly _process As Process
    Private ReadOnly _exitHandle As SafeProcessHandle
    Private ReadOnly _window As LauncherWindowNumbering.NumberedLauncher
    Private ReadOnly _capture As BackgroundPixelCapture
    Private _read As Task(Of DialogReading)
    Private _readAt, _nextRead As Long
    Private _previous As DialogReading
    Private _previousReadAt As Long
    Private _readForDeath As Boolean
    Private _readForNotices As Boolean
    Private _readMayRespawn As Boolean
    Private ReadOnly _death As DeathEpisode
    Private _deathAbsentReads As Integer
    Private _clickedAt As Long?
    Private _lastExpiryButton As IntPtr
    Private _previousPixels As Integer()
    Private _previousArea As Rectangle
    Private _cachedDialog As DialogReading
    Private Shared ReadOnly Failure As New TextMatchState("conexion al servidor")
    Private Shared ReadOnly InternetFailure As New TextMatchState("fallo la conexion de internet")
    Private Shared ReadOnly RetryMessage As New TextMatchState("favor de intentar de nuevo")
    Private Shared ReadOnly PartyMessage As New TextMatchState("ha invitado a su party")

    Friend Enum DialogKind
        None
        Disconnect
        PartyInvite
        Death
        GameNotice
    End Enum

    Private Enum OcrPass
        Original
        Bright
        AboveKnownButton
        NeutralLettering
    End Enum

    Private Class DialogReading
        Public Kind As DialogKind
        Public Size As Size
        Public Button As Drawing.Point
    End Class

    ' The game tab retains these two decisions while F10 or a preference change
    ' recreates its monitor. Each new monitor still collects its own fresh frames.
    Friend NotInheritable Class DeathEpisode
        Public Confirmed As Boolean
        Public RespawnClicked As Boolean
    End Class

    Public Sub New(window As LauncherWindowNumbering.NumberedLauncher)
        Me.New(window, Nothing)
    End Sub

    Friend Sub New(window As LauncherWindowNumbering.NumberedLauncher, episode As DeathEpisode)
        _death = If(episode, New DeathEpisode())
        _window = New LauncherWindowNumbering.NumberedLauncher With {
            .Number = window.Number, .Pid = window.Pid, .Started = window.Started, .Handle = window.Handle,
            .ProcessName = window.ProcessName, .LaunchedPath = window.LaunchedPath}
        _process = Process.GetProcessById(_window.Pid)
        If _process.StartTime.ToUniversalTime().Ticks <> _window.Started Then
            _process.Dispose()
            Throw New InvalidOperationException("Game instance changed.")
        End If
        ' Hold the original process identity so an abnormal exit remains readable
        ' after Windows has removed its window and taskbar button.
        _exitHandle = OpenProcess(&H101000UI, False, _window.Pid) ' SYNCHRONIZE | QUERY_LIMITED_INFORMATION
        _freeze = New FreezeMonitor(_window)
        _capture = New BackgroundPixelCapture(_window.Handle, _window.Pid)
    End Sub

    <DllImport("kernel32.dll", ExactSpelling:=True)>
    Private Shared Function GetExitCodeProcess(handle As SafeProcessHandle, ByRef code As UInteger) As Boolean
    End Function

    Friend Function ExitedUnexpectedly() As Boolean
        If Clicked OrElse FreezePending OrElse _exitHandle.IsInvalid OrElse WaitForSingleObject(_exitHandle, 0) <> 0 Then Return False
        Dim created, ended, kernel, user As Long
        Dim code As UInteger
        Return GetProcessTimes(_exitHandle, created, ended, kernel, user) AndAlso
            DateTime.FromFileTimeUtc(created).Ticks = _window.Started AndAlso
            GetExitCodeProcess(_exitHandle, code) AndAlso code <> 0
    End Function

    Public Function Matches(window As LauncherWindowNumbering.NumberedLauncher) As Boolean
        Return window IsNot Nothing AndAlso window.Pid = _window.Pid AndAlso window.Started = _window.Started AndAlso window.Handle = _window.Handle
    End Function

    Public ReadOnly Property Clicked As Boolean
        Get
            Return _clickedAt.HasValue
        End Get
    End Property

    Public ReadOnly Property ReadyToLaunch As Boolean
        Get
            If Environment.TickCount64 < _retryLaunchAfter Then Return False
            Return (Clicked AndAlso _process.HasExited) OrElse
                (_freezeTask IsNot Nothing AndAlso _freezeTask.IsCompletedSuccessfully AndAlso _freezeTask.Result = FreezeState.Closed AndAlso
                 Not _freezeCancel.IsCancellationRequested)
        End Get
    End Property

    Public ReadOnly Property ExitDelayed As Boolean
        Get
            Return Clicked AndAlso Environment.TickCount64 - _clickedAt.Value > 30000
        End Get
    End Property

    ' A stop or preference change invalidates any death evidence already in flight.
    Public Sub ResetRespawn()
        _readForDeath = False
        _readMayRespawn = False
        If _previous IsNot Nothing AndAlso _previous.Kind = DialogKind.Death Then _previous = Nothing
        _deathAbsentReads = 0
    End Sub

    ' The learned map prompt and the native prompt can confirm the same death.
    Friend Function TryMarkDeathReported() As Boolean
        If _death.Confirmed Then Return False
        _death.Confirmed = True
        _deathAbsentReads = 0
        If _read IsNot Nothing Then _readForDeath = False
        Return True
    End Function

    Friend Sub ResetNotices()
        _readForNotices = False
        If _previous?.Kind = DialogKind.GameNotice Then _previous = Nothing
    End Sub

    Public Function Poll(reconnect As Boolean, acceptParty As Boolean, Optional autoRespawn As Boolean = False,
                         Optional reportDeath As Action = Nothing, Optional reportDeathCleared As Action = Nothing,
                         Optional acceptNotices As Boolean = False) As DialogKind
        If Clicked OrElse FreezePending Then Return DialogKind.None
        Dim watchDeath = autoRespawn OrElse reportDeath IsNot Nothing OrElse reportDeathCleared IsNot Nothing
        If Not watchDeath Then ResetRespawn()
        If Not acceptNotices Then ResetNotices()
        If Not (reconnect OrElse acceptParty OrElse watchDeath OrElse acceptNotices) Then
            _previous = Nothing
            _readAt = -10000
            _lastExpiryButton = IntPtr.Zero
            Return DialogKind.None
        End If
        Dim now = Environment.TickCount64
        Dim expiryButton = If(reconnect AndAlso Not _process.HasExited, FindExpiryButton(_window.Handle, _window.Pid), IntPtr.Zero)
        If expiryButton <> IntPtr.Zero Then
            If expiryButton = _lastExpiryButton AndAlso NativeMethods.PostMessage(expiryButton, &HF5, IntPtr.Zero, IntPtr.Zero) Then ' BM_CLICK
                _clickedAt = now
                Return DialogKind.Disconnect
            End If
            _lastExpiryButton = expiryButton
            _previous = Nothing
            Return DialogKind.None
        End If
        _lastExpiryButton = IntPtr.Zero
        Dim size = ClientSize()
        If size.IsEmpty Then
            _previous = Nothing
            _readAt = -10000
            _deathAbsentReads = 0
            Return DialogKind.None
        End If
        If _read IsNot Nothing Then
            If Not _read.IsCompleted Then Return DialogKind.None
            Dim reading = If(_read.Status = TaskStatus.RanToCompletion AndAlso now - _readAt < 5000, _read.Result, Nothing)
            _read = Nothing
            If reading IsNot Nothing AndAlso reading.Size <> size Then reading = Nothing
            If Not watchDeath OrElse Not _readForDeath OrElse reading Is Nothing OrElse
                reading.Kind = DialogKind.Death OrElse reading.Kind = DialogKind.GameNotice Then
                _deathAbsentReads = 0
            ElseIf _death.Confirmed Then
                _deathAbsentReads += 1
                If _deathAbsentReads >= 2 Then
                    _death.Confirmed = False
                    _death.RespawnClicked = False
                    reportDeathCleared?.Invoke()
                End If
            End If
            If reading IsNot Nothing AndAlso ((reading.Kind = DialogKind.PartyInvite AndAlso Not acceptParty) OrElse
                (reading.Kind = DialogKind.GameNotice AndAlso (Not acceptNotices OrElse Not _readForNotices)) OrElse
                (reading.Kind = DialogKind.Disconnect AndAlso Not reconnect) OrElse reading.Kind = DialogKind.None OrElse
                (reading.Kind = DialogKind.Death AndAlso (Not watchDeath OrElse Not _readForDeath OrElse
                    (_death.Confirmed AndAlso (Not autoRespawn OrElse _death.RespawnClicked))))) Then reading = Nothing
            If reading IsNot Nothing AndAlso _previous IsNot Nothing AndAlso now - _previousReadAt < 5000 AndAlso
                reading.Kind = _previous.Kind AndAlso reading.Size = _previous.Size AndAlso
                reading.Button = _previous.Button Then
                If reading.Kind = DialogKind.Death Then
                    If TryMarkDeathReported() Then reportDeath?.Invoke()
                    _previous = Nothing
                    _nextRead = now + 1000
                    If autoRespawn AndAlso _readMayRespawn AndAlso KeyPresserInput.TryClickBackground(_window.Handle, _window.Pid, reading.Button) Then
                        _death.RespawnClicked = True
                        Return DialogKind.Death
                    End If
                    Return DialogKind.None
                End If
                If KeyPresserInput.TryClickBackground(_window.Handle, _window.Pid, reading.Button) Then
                    If reading.Kind = DialogKind.Disconnect Then _clickedAt = now
                    _previous = Nothing
                    _nextRead = now + 2000
                    Return reading.Kind
                End If
            End If
            _previous = reading
            _previousReadAt = _readAt
        End If
        If _previous IsNot Nothing OrElse (_death.Confirmed AndAlso _deathAbsentReads = 1) OrElse now >= _nextRead Then
            _readAt = now
            _nextRead = now + 3000
            _readForDeath = watchDeath
            _readMayRespawn = autoRespawn
            _readForNotices = acceptNotices
            _read = Task.Run(Function() ReadDialog(size, reconnect OrElse acceptParty, acceptNotices))
        End If
        Return DialogKind.None
    End Function

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function GetLastActivePopup(owner As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function GetAncestor(hwnd As IntPtr, flags As UInteger) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="GetClassNameW", CharSet:=CharSet.Unicode)>
    Private Shared Function GetClassName(hwnd As IntPtr, name As StringBuilder, capacity As Integer) As Integer
    End Function

    <DllImport("user32.dll", EntryPoint:="SendMessageTimeoutW", CharSet:=CharSet.Unicode)>
    Private Shared Function ReadControlText(hwnd As IntPtr, message As UInteger, capacity As UIntPtr, text As StringBuilder,
                                           flags As UInteger, timeout As UInteger, ByRef result As UIntPtr) As IntPtr
    End Function

    Private Shared Function ControlText(hwnd As IntPtr) As String
        Dim text As New StringBuilder(128), result As UIntPtr
        If ReadControlText(hwnd, &HDUI, New UIntPtr(CUInt(text.Capacity)), text, &H22UI, 100UI, result) = IntPtr.Zero Then Return ""
        Return text.ToString().Trim()
    End Function

    Friend Shared Function FindExpiryButton(game As IntPtr, pid As Integer) As IntPtr
        If Not KeyPresserInput.IsValidTarget(game, pid) Then Return IntPtr.Zero
        Dim dialog = GetLastActivePopup(game)
        If Not KeyPresserInput.IsValidTarget(dialog, pid) OrElse Not NativeMethods.IsWindowVisible(dialog) OrElse
            (dialog <> game AndAlso GetAncestor(dialog, 3UI) <> game) Then Return IntPtr.Zero
        Dim className As New StringBuilder(32)
        If GetClassName(dialog, className, className.Capacity) = 0 OrElse className.ToString() <> "#32770" Then Return IntPtr.Zero
        Dim button = NativeMethods.FindWindowEx(dialog, IntPtr.Zero, "Button", Nothing)
        If Not KeyPresserInput.IsValidTarget(button, pid) OrElse Not NativeMethods.IsWindowVisible(button) OrElse
            NativeMethods.FindWindowEx(dialog, button, "Button", Nothing) <> IntPtr.Zero OrElse ControlText(button) <> "OK" Then Return IntPtr.Zero
        Dim label = NativeMethods.FindWindowEx(dialog, IntPtr.Zero, "Static", Nothing)
        Const expired = "El tiempo de Juego se a excedido, el Juego a terminado"
        While label <> IntPtr.Zero
            If KeyPresserInput.IsValidTarget(label, pid) AndAlso NativeMethods.IsWindowVisible(label) AndAlso
                String.Equals(ControlText(label), expired, StringComparison.OrdinalIgnoreCase) Then Return button
            label = NativeMethods.FindWindowEx(dialog, label, "Static", Nothing)
        End While
        Return IntPtr.Zero
    End Function

    Private Function ClientSize() As Size
        Dim rect As NativeMethods.RECT
        If _process.HasExited OrElse Not KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) OrElse
            NativeMethods.IsIconic(_window.Handle) OrElse Not NativeMethods.GetClientRect(_window.Handle, rect) Then Return Size.Empty
        Return New Size(rect.Right, rect.Bottom)
    End Function

    <DllImport("NeoWindowPixels.dll", ExactSpelling:=True, CharSet:=CharSet.Unicode)>
    Private Shared Function ReadGameDialog(pixels As Integer(), width As Integer, height As Integer,
        output As StringBuilder, capacity As Integer, ByRef accept As NativeMethods.POINT, pass As OcrPass) As Integer
    End Function

    Private Shared Function Classify(message As String) As DialogKind
        ' Windows OCR reads the accented ó in the game font as a 6.
        message = message.Replace(vbLf, " ").Replace("conexi6n", "conexion", StringComparison.OrdinalIgnoreCase)
        If InternetFailure.MatchingLines(message).Any() Then Return DialogKind.Disconnect
        If Failure.MatchingLines(message).Any() AndAlso RetryMessage.MatchingLines(message).Any() Then Return DialogKind.Disconnect
        If PartyMessage.MatchingLines(message).Any() Then Return DialogKind.PartyInvite
        Return DialogKind.None
    End Function

    Private Function ReadDialog(size As Size, readOtherDialogs As Boolean, acceptNotices As Boolean) As DialogReading
        Dim width = Math.Min(size.Width, Math.Clamp(size.Width \ 2, 520, 800))
        Dim height = Math.Min(size.Height, Math.Clamp(size.Height \ 3, 200, 250))
        Dim area As New Rectangle((size.Width - width) \ 2, (size.Height - height) \ 2, width, height)
        If Not readOtherDialogs Then area = DeathDialogReader.CaptureArea(size)
        ' GM notices can be dragged anywhere. Keep the other dialog readers
        ' on their original centered region within the same capture.
        Dim scanNotices = acceptNotices AndAlso size = MapNavigator.GameSize
        Dim region = If(scanNotices, New Rectangle(Drawing.Point.Empty, size), area)
        Dim frame = _capture.ReadRegion(region)
        ' The periodic scan may first drain frames older than the capture
        ' freshness limit. Give the game time to supply a current frame.
        For attempt = 1 To 5
            If frame.Pixels IsNot Nothing OrElse frame.ClientSize <> size OrElse frame.Status <> "Waiting for a readable game frame." Then Exit For
            Threading.Thread.Sleep(80)
            frame = _capture.ReadRegion(region)
        Next
        If frame.Pixels Is Nothing AndAlso frame.ClientSize = size AndAlso frame.Status = "Waiting for a readable game frame." Then
            ' A static dialog can stop producing frames. A new capture provides
            ' a current snapshot even while another application covers the game.
            Using snapshot As New BackgroundPixelCapture(_window.Handle, _window.Pid)
                For attempt = 1 To 10
                    frame = snapshot.ReadRegion(region)
                    If frame.Pixels IsNot Nothing OrElse frame.ClientSize <> size OrElse frame.Status <> "Waiting for a readable game frame." Then Exit For
                    Threading.Thread.Sleep(80)
                Next
            End Using
        End If
        If frame.ClientSize <> size OrElse frame.Pixels Is Nothing Then Return Nothing
        Dim deathButton = DeathDialogReader.FindButton(frame)
        If deathButton.HasValue Then Return New DialogReading With {.Kind = DialogKind.Death, .Size = size, .Button = deathButton.Value}
        If scanNotices Then
            Dim notice = MapNavigator.FindGameNoticeButton(frame)
            If notice.HasValue Then Return New DialogReading With {.Kind = DialogKind.GameNotice, .Size = size, .Button = notice.Value}
        End If
        If Not readOtherDialogs Then Return New DialogReading With {.Size = size}
        If scanNotices Then frame = MapNavigator.Crop(frame, area)
        If area <> _previousArea OrElse (_cachedDialog IsNot Nothing AndAlso _cachedDialog.Size <> size) OrElse
            _previousPixels Is Nothing OrElse Not frame.Pixels.SequenceEqual(_previousPixels) Then
            Dim words As New StringBuilder(8192)
            Dim hit As NativeMethods.POINT
            _cachedDialog = Nothing
            For Each pass In {OcrPass.Original, OcrPass.NeutralLettering, OcrPass.Bright}
                words.Clear()
                If ReadGameDialog(frame.Pixels, width, height, words, words.Capacity, hit, pass) <> 0 Then Return New DialogReading With {.Size = size}
                Dim kind = Classify(words.ToString())
                Dim hasButton = hit.X >= 0 AndAlso hit.X < width AndAlso hit.Y >= 0 AndAlso hit.Y < height
                If hasButton Then
                    If kind = DialogKind.None AndAlso pass <> OcrPass.Original Then
                        ' Filtering may clean up the label but erase part of the message.
                        words.Clear()
                        If ReadGameDialog(frame.Pixels, width, height, words, words.Capacity, hit, OcrPass.AboveKnownButton) <> 0 Then Return New DialogReading With {.Size = size}
                        kind = Classify(words.ToString())
                    End If
                    If kind <> DialogKind.None Then
                        _cachedDialog = New DialogReading With {.Kind = kind, .Size = size, .Button = New Drawing.Point(area.X + hit.X, area.Y + hit.Y)}
                        Exit For
                    End If
                End If
                If pass = OcrPass.Original AndAlso kind = DialogKind.None Then Exit For
            Next
            _previousArea = area
            _previousPixels = frame.Pixels
        End If
        ' A readable scene without a warning can re-arm the next death. A failed capture cannot.
        Return If(_cachedDialog, New DialogReading With {.Size = size})
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        ResetFreeze()
        _exitHandle.Dispose()
        _process.Dispose()
        If _read IsNot Nothing AndAlso Not _read.IsCompleted Then
            _read.ContinueWith(Sub(t) _capture.Dispose(), TaskScheduler.Default)
        Else
            _capture.Dispose()
        End If
    End Sub
End Class
