Imports System.Diagnostics
Imports System.Runtime.InteropServices
Imports System.Text

' One monitor owns one launcher process, even if its numbered tab disappears.
Friend NotInheritable Class DisconnectRecovery
    Implements IDisposable

    Private ReadOnly _process As Process
    Private ReadOnly _window As LauncherWindowNumbering.NumberedLauncher
    Private ReadOnly _capture As BackgroundPixelCapture
    Private _read As Task(Of DialogReading)
    Private _readAt, _nextRead As Long
    Private _previous As DialogReading
    Private _clickedAt As Long?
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

    Public Sub New(window As LauncherWindowNumbering.NumberedLauncher)
        _window = window
        _process = Process.GetProcessById(window.Pid)
        If _process.StartTime.ToUniversalTime().Ticks <> window.Started Then
            _process.Dispose()
            Throw New InvalidOperationException("Game instance changed.")
        End If
        _capture = New BackgroundPixelCapture(window.Handle, window.Pid)
    End Sub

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
            Return Clicked AndAlso _process.HasExited
        End Get
    End Property

    Public ReadOnly Property ExitDelayed As Boolean
        Get
            Return Clicked AndAlso Environment.TickCount64 - _clickedAt.Value > 30000
        End Get
    End Property

    Public Function Poll(reconnect As Boolean, acceptParty As Boolean) As DialogKind
        If Clicked Then Return DialogKind.None
        Dim now = Environment.TickCount64
        Dim size = ClientSize()
        If size.IsEmpty Then
            _previous = Nothing
            _readAt = -10000
            Return DialogKind.None
        End If
        If _read IsNot Nothing Then
            If Not _read.IsCompleted Then Return DialogKind.None
            Dim reading = If(_read.Status = TaskStatus.RanToCompletion AndAlso now - _readAt < 5000, _read.Result, Nothing)
            _read = Nothing
            If reading IsNot Nothing AndAlso ((reading.Kind = DialogKind.PartyInvite AndAlso Not acceptParty) OrElse
                (reading.Kind = DialogKind.Disconnect AndAlso Not reconnect)) Then reading = Nothing
            If reading IsNot Nothing AndAlso reading.Size = size AndAlso _previous IsNot Nothing AndAlso
                reading.Kind = _previous.Kind AndAlso reading.Size = _previous.Size AndAlso
                reading.Button = _previous.Button AndAlso ClickButton(reading.Button) Then
                If reading.Kind = DialogKind.Disconnect Then _clickedAt = now
                _previous = Nothing
                _nextRead = now + 2000
                Return reading.Kind
            End If
            _previous = reading
        End If
        If _previous IsNot Nothing OrElse now >= _nextRead Then
            _readAt = now
            _nextRead = now + 3000
            _read = Task.Run(Function() ReadDialog(size))
        End If
        Return DialogKind.None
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

    Private Function ReadDialog(size As Size) As DialogReading
        Dim width = Math.Min(size.Width, Math.Clamp(size.Width \ 2, 520, 800))
        Dim height = Math.Min(size.Height, Math.Clamp(size.Height \ 3, 200, 250))
        Dim area As New Rectangle((size.Width - width) \ 2, (size.Height - height) \ 2, width, height)
        Dim frame = _capture.ReadRegion(area)
        ' The periodic scan may first drain frames older than the capture
        ' freshness limit. Give the game time to supply a current frame.
        For attempt = 1 To 5
            If frame.Pixels IsNot Nothing OrElse frame.ClientSize <> size OrElse frame.Status <> "Waiting for a readable game frame." Then Exit For
            Threading.Thread.Sleep(80)
            frame = _capture.ReadRegion(area)
        Next
        If frame.Pixels Is Nothing AndAlso frame.ClientSize = size AndAlso frame.Status = "Waiting for a readable game frame." Then
            ' A static dialog can stop producing frames. A new capture provides
            ' a current snapshot even while another application covers the game.
            Using snapshot As New BackgroundPixelCapture(_window.Handle, _window.Pid)
                For attempt = 1 To 10
                    frame = snapshot.ReadRegion(area)
                    If frame.Pixels IsNot Nothing OrElse frame.ClientSize <> size OrElse frame.Status <> "Waiting for a readable game frame." Then Exit For
                    Threading.Thread.Sleep(80)
                Next
            End Using
        End If
        If frame.ClientSize <> size OrElse frame.Pixels Is Nothing Then Return Nothing
        If area <> _previousArea OrElse (_cachedDialog IsNot Nothing AndAlso _cachedDialog.Size <> size) OrElse
            _previousPixels Is Nothing OrElse Not frame.Pixels.SequenceEqual(_previousPixels) Then
            Dim words As New StringBuilder(8192)
            Dim hit As NativeMethods.POINT
            _cachedDialog = Nothing
            For Each pass In {OcrPass.Original, OcrPass.NeutralLettering, OcrPass.Bright}
                words.Clear()
                If ReadGameDialog(frame.Pixels, width, height, words, words.Capacity, hit, pass) <> 0 Then Return Nothing
                Dim kind = Classify(words.ToString())
                Dim hasButton = hit.X >= 0 AndAlso hit.X < width AndAlso hit.Y >= 0 AndAlso hit.Y < height
                If hasButton Then
                    If kind = DialogKind.None AndAlso pass <> OcrPass.Original Then
                        ' Filtering may clean up the label but erase part of the message.
                        words.Clear()
                        If ReadGameDialog(frame.Pixels, width, height, words, words.Capacity, hit, OcrPass.AboveKnownButton) <> 0 Then Return Nothing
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
        Return _cachedDialog
    End Function

    <DllImport("user32.dll")>
    Private Shared Function ChildWindowFromPointEx(parent As IntPtr, point As NativeMethods.POINT, flags As UInteger) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function MapWindowPoints(source As IntPtr, destination As IntPtr, ByRef point As NativeMethods.POINT, count As UInteger) As Integer
    End Function

    Private Function ClickButton(button As Drawing.Point) As Boolean
        Dim receiver = _window.Handle
        Dim p As New NativeMethods.POINT With {.X = button.X, .Y = button.Y}
        Do
            Dim child = ChildWindowFromPointEx(receiver, p, 7UI)
            If child = receiver OrElse child = IntPtr.Zero Then Exit Do
            If Not KeyPresserInput.IsValidTarget(child, _window.Pid) Then Return False
            MapWindowPoints(receiver, child, p, 1UI)
            receiver = child
        Loop
        If Not KeyPresserInput.IsValidTarget(receiver, _window.Pid) OrElse
            (receiver <> _window.Handle AndAlso Not NativeMethods.IsChild(_window.Handle, receiver)) Then Return False
        Dim location As New IntPtr((p.Y << 16) Or (p.X And &HFFFF))
        Return NativeMethods.PostMessage(receiver, &H201, New IntPtr(1), location) AndAlso NativeMethods.PostMessage(receiver, &H202, IntPtr.Zero, location)
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        _process.Dispose()
        If _read IsNot Nothing AndAlso Not _read.IsCompleted Then
            _read.ContinueWith(Sub(t) _capture.Dispose(), TaskScheduler.Default)
        Else
            _capture.Dispose()
        End If
    End Sub
End Class
