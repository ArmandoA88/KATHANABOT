Imports System.IO
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class MapNavigator
    Inherits TabPage

    Public Class SavedRoute
        Public Property Spot As MapPoint?
        Public Property RouteMap As String = "Mandara"
        Public Property Waypoints As New List(Of MapPoint)
    End Class

    ' Window 6's 1024 x 768 Mandara layout, measured in client pixels.
    Friend Shared ReadOnly GameSize As New Size(1024, 768)
    Friend Shared ReadOnly MapArea As New Rectangle(510, 230, 136, 290)
    Private Const ArrivalRadius As Double = 1.5
    ' Pairs of ground clicks and observed world deltas for the calibrated camera in window 6.
    Private Shared ReadOnly GroundSteps As (Click As MapPoint, Delta As MapPoint)() = {
        (New MapPoint(420, 405), New MapPoint(1, -1)),
        (New MapPoint(603, 405), New MapPoint(-1, 2)),
        (New MapPoint(495, 325), New MapPoint(3, 2)),
        (New MapPoint(495, 506), New MapPoint(-1, -1))}
    Private ReadOnly _window As LauncherWindowNumbering.NumberedLauncher
    Private ReadOnly _canWalk As Func(Of Boolean)
    Private ReadOnly _file As String
    Private _saved As SavedRoute
    Private ReadOnly _timer As New System.Windows.Forms.Timer With {.Interval = 400}
    Private _capture As BackgroundPixelCapture
    Private _busy As Boolean
    Private _position As MapPoint?
    Private _currentMap As String = ""
    Private _manualMap As String = ""
    Private _readAt As Long
    Private _draft As List(Of MapPoint)
    Private _targets As Queue(Of MapPoint)
    Private _stepFrom As MapPoint?
    Private _stepAt As Long
    Private _lastPosition As MapPoint?
    Private _stillSince As Long
    Private _generation As Integer
    Private ReadOnly _useKeys As New CheckBox With {.Text = "Use WASD (window 6 in front)", .AutoSize = True}
    Private _steering As MapKeyboardSteering
    Private _heldScan As UShort
    Private _focusDeadline As Long
    Private ReadOnly _x As New NumericUpDown With {.Maximum = 9999, .Width = 70, .AccessibleName = "Destination X"}
    Private ReadOnly _y As New NumericUpDown With {.Maximum = 9999, .Width = 70, .AccessibleName = "Destination Y"}
    Private ReadOnly _reading As New Label With {.AutoSize = True, .Tag = "accent"}
    Private ReadOnly _notice As New Label With {.AutoSize = True, .MaximumSize = New Size(690, 0)}
    Private ReadOnly _record As New ModernButton With {.Text = "Record route", .AutoSize = True}

    Public Sub New(window As LauncherWindowNumbering.NumberedLauncher, file As String, canWalk As Func(Of Boolean))
        MyBase.New("Map")
        _window = window
        _file = file
        _canWalk = canWalk
        _saved = New SavedRoute()
        Try
            If IO.File.Exists(file) Then _saved = If(JsonSerializer.Deserialize(Of SavedRoute)(IO.File.ReadAllText(file)), New SavedRoute())
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException
            _notice.Text = "Could not load the saved route."
        End Try
        If _saved.Waypoints Is Nothing Then _saved.Waypoints = New List(Of MapPoint)
        If _saved.Spot.HasValue AndAlso Valid(_saved.Spot.Value) Then SetDestination(_saved.Spot.Value)
        Dim layout As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoScroll = True, .FlowDirection = FlowDirection.TopDown,
            .WrapContents = False, .Padding = New Padding(10)}
        Dim coords As New FlowLayoutPanel With {.AutoSize = True}
        Dim spot = ActionButton("Save this spot", AddressOf SaveSpot)
        Dim go = ActionButton("Go to X/Y", Sub() StartWalk({Destination()}))
        coords.Controls.AddRange({New Label With {.Text = "X", .AutoSize = True}, _x, New Label With {.Text = "Y", .AutoSize = True}, _y, go, spot})
        Dim actions As New FlowLayoutPanel With {.AutoSize = True}
        AddHandler _record.Click, Sub() ToggleRecording()
        actions.Controls.AddRange({_record, ActionButton("Follow route", Sub()
            If _currentMap = _saved.RouteMap Then
                StartWalk(_saved.Waypoints)
            Else
                _notice.Text = $"Open the recorded map: {_saved.RouteMap}."
            End If
        End Sub),
            ActionButton("Stop navigation", Sub()
                If BlocksCombat Then
                    HaltReturn("Return stopped manually. Stop and start the account to reset.")
                Else
                    Halt("Navigation stopped.")
                End If
            End Sub)})
        AddHandler _useKeys.CheckedChanged, Sub() Halt("Movement mode changed.")
        layout.Controls.AddRange({_reading, coords, actions, _useKeys, New Label With {.AutoSize = True, .MaximumSize = New Size(690, 0), .Tag = "muted",
            .Text = "Keep the map open on the right at 1024 × 768. Record each map separately. Ground clicks use the calibrated camera view."}, _notice})
        Controls.Add(layout)
        BuildReturnControls(layout)
        If _notice.Text = "" Then _notice.Text = $"Saved route: {_saved.Waypoints.Count} waypoints."
        UpdateReading()
        AddHandler _x.ValueChanged, Sub() UpdateReading()
        AddHandler _y.ValueChanged, Sub() UpdateReading()
        AddHandler _timer.Tick, AddressOf Poll
        AddHandler VisibleChanged, Sub()
            If (Visible OrElse ReturnPolling()) AndAlso Not IsDisposed Then
                _timer.Start()
            Else
                _timer.Stop()
                Halt("Navigation stopped.")
                _position = Nothing
                If Not _busy Then ReleaseCapture()
            End If
        End Sub
    End Sub

    Private Shared Function ActionButton(label As String, action As Action) As ModernButton
        Dim button As New ModernButton With {.Text = label, .AutoSize = True}
        AddHandler button.Click, Sub() action()
        Return button
    End Function

    Private Shared Function Valid(p As MapPoint) As Boolean
        Return p.X >= 0 AndAlso p.X <= 9999 AndAlso p.Y >= 0 AndAlso p.Y <= 9999
    End Function

    Private Function Destination() As MapPoint
        Return New MapPoint(CInt(_x.Value), CInt(_y.Value))
    End Function

    Private Sub SetDestination(p As MapPoint)
        _x.Value = p.X
        _y.Value = p.Y
    End Sub

    Private Shared Function Distance(a As MapPoint, b As MapPoint) As Double
        Return Math.Sqrt((CDbl(a.X) - b.X) ^ 2 + (CDbl(a.Y) - b.Y) ^ 2)
    End Function

    Private Sub UpdateReading()
        Dim target = If(_targets IsNot Nothing AndAlso _targets.Count > 0, _targets.Peek(), Destination())
        Dim current = If(_position.HasValue, $"{_position.GetValueOrDefault().X} / {_position.GetValueOrDefault().Y}", "—")
        Dim remaining = If(_position.HasValue, Distance(_position.GetValueOrDefault(), target).ToString("0.0"), "—")
        _reading.Text = $"Map {If(_currentMap = "", "—", _currentMap)}     Current {current}     Destination {target.X} / {target.Y}     Distance {remaining}"
        Dim forward = _steering?.ForwardDelta
        If forward.HasValue Then _reading.Text &= $"     Forward ΔX {forward.Value.X:+0;-0;0}  ΔY {forward.Value.Y:+0;-0;0}"
    End Sub

    Friend Shared Function Coordinates(frame As GameTextReading) As MapPoint?
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse frame.ClientSize <> GameSize OrElse frame.CapturedArea <> MapArea Then Return Nothing
        Dim pixels = frame.Pixels, w = MapArea.Width
        ' Artwork in the Tomb of Avatara label and the coordinate frame identify Mandara.
        If (pixels(36) And &HFFFFFF) <> &HD8CDAB OrElse (pixels(2 * w + 42) And &HFFFFFF) <> &HE6E6D8 OrElse
            (pixels(6 * w + 112) And &HFFFFFF) <> &HD8DBC8 OrElse (pixels(287 * w) And &HFFFFFF) <> &H8D7E64 OrElse
            (pixels(289 * w) And &HFFFFFF) <> &H564D46 Then Return Nothing
        Return ReadMapPosition(frame)
    End Function

    Friend Shared Function ReadMapPosition(frame As GameTextReading) As MapPoint?
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse frame.ClientSize <> GameSize OrElse frame.CapturedArea <> MapArea Then Return Nothing
        Dim w = MapArea.Width
        Dim words = CharacterNameReader.ReadHudText(frame.Pixels, w, 273 * w + 10, 80)
        Dim m = Regex.Match(words, "^([0-9]{1,4})/([0-9]{1,4})$")
        If Not m.Success Then Return Nothing
        Return New MapPoint(Integer.Parse(m.Groups(1).Value), Integer.Parse(m.Groups(2).Value))
    End Function

    Private Function Ready() As Boolean
        If _position.HasValue AndAlso Environment.TickCount64 - _readAt < 1600 Then Return True
        _notice.Text = "Open a recognized map with readable coordinates."
        Return False
    End Function

    Private Function Persist(data As SavedRoute) As Boolean
        Dim temp = _file & ".tmp"
        Try
            Directory.CreateDirectory(Path.GetDirectoryName(_file))
            File.WriteAllText(temp, JsonSerializer.Serialize(data))
            File.Move(temp, _file, True)
            _saved = data
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            _notice.Text = "Could not save the map route: " & ex.Message
            Return False
        End Try
    End Function

    Private Sub SaveSpot()
        If Not Ready() Then Return
        Dim p = _position.Value
        If Persist(New SavedRoute With {.Spot = p, .RouteMap = _saved.RouteMap, .Waypoints = _saved.Waypoints}) Then
            SetDestination(p)
            _notice.Text = $"Saved spot {p.X} / {p.Y}."
        End If
    End Sub

    Private Sub ToggleRecording()
        If ReturnPolling() Then Return
        If Not Ready() Then Return
        If _draft Is Nothing Then
            Halt("")
            _manualMap = _currentMap
            _draft = New List(Of MapPoint) From {_position.Value}
            _record.Text = "Finish and save"
            _notice.Text = "Recording. Walk the route in window 6."
        Else
            Dim points = New List(Of MapPoint)(_draft)
            If points.Last() <> _position.Value Then points.Add(_position.Value)
            If points.Count < 2 Then
                _notice.Text = "Walk to another point before saving."
            ElseIf Persist(New SavedRoute With {.Spot = _saved.Spot, .RouteMap = _manualMap, .Waypoints = points}) Then
                _mapChoice.SelectedItem = _manualMap
                Halt($"Saved {points.Count} waypoints on {_manualMap}. Use recorded return route to assign them to this map.")
            End If
        End If
    End Sub

    Private Sub StartWalk(points As IEnumerable(Of MapPoint))
        BeginWalk(points, _useKeys.Checked)
    End Sub

    Private Sub BeginWalk(points As IEnumerable(Of MapPoint), useKeyboard As Boolean)
        If ReturnPolling() Then Return
        If Not Ready() Then Return
        Halt("")
        Dim route = New Queue(Of MapPoint)(points)
        If Not _canWalk() Then
            _notice.Text = "Stop this account's bot before navigating."
        ElseIf route.Count = 0 OrElse route.Any(Function(p) Not Valid(p)) Then
            _notice.Text = "Record a route first."
        Else
            _targets = route
            _manualMap = _currentMap
            _notice.Text = "Following coordinates…"
            If useKeyboard Then
                _steering = New MapKeyboardSteering()
                _focusDeadline = Environment.TickCount64 + 15000
                _notice.Text = "Activate window 6 within 15 seconds to begin WASD navigation."
                If KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) Then NativeMethods.SetForegroundWindow(_window.Handle)
            End If
        End If
    End Sub

    Public Sub Halt(reason As String)
        If _returnState.Phase = RespawnPhase.Walking Then _returnState.Pause(reason)
        _generation += 1
        ReleaseMovementKey()
        _steering = Nothing
        _focusDeadline = 0
        If _targets IsNot Nothing OrElse _draft IsNot Nothing OrElse reason <> "Navigation stopped." Then _notice.Text = reason
        _targets = Nothing
        _draft = Nothing
        _stepFrom = Nothing
        _record.Text = "Record route"
    End Sub

    Private Async Sub Poll(sender As Object, e As EventArgs)
        If _busy OrElse _learningPrompt OrElse IsDisposed OrElse (Not Visible AndAlso Not ReturnPolling()) Then Return
        If ReturnPolling() AndAlso _returnState.Phase = RespawnPhase.Paused Then
            _notice.Text = RecoveryNotice
            ReleaseCapture()
            Return
        End If
        _busy = True
        Dim generation = _generation
        Try
            If _capture Is Nothing Then _capture = New BackgroundPixelCapture(_window.Handle, _window.Pid)
            Dim capture = _capture
            Dim returning = ReturnPolling()
            Dim hud = If(returning, _hudLocation(), Rectangle.Empty)
            Dim plan = _returnPlan
            Dim tolerance = If(returning, _hpTolerance(), 45)
            Dim readMap = Visible OrElse returning
            Dim sample = Await Task.Run(Function() ReadNavigation(capture, readMap, returning, hud, plan, tolerance))
            If IsDisposed OrElse (Not Visible AndAlso Not ReturnPolling()) OrElse generation <> _generation Then Return
            _position = sample.Position
            _currentMap = sample.MapName
            If Not returning AndAlso (_draft IsNot Nothing OrElse _targets IsNot Nothing) AndAlso _currentMap <> _manualMap Then
                Halt("Map changed or became unreadable. Record and follow one map at a time.")
            End If
            Dim now = Environment.TickCount64
            If _position.HasValue Then
                _readAt = now
                If Not _lastPosition.HasValue OrElse _position.Value <> _lastPosition.Value Then _stillSince = now
                _lastPosition = _position
                If _draft IsNot Nothing AndAlso Distance(_draft.Last(), _position.Value) >= 4 Then
                    If Distance(_draft.Last(), _position.Value) > 25 Then
                        Halt("Recording stopped: the character changed position too quickly.")
                    Else
                        _draft.Add(_position.Value)
                        _notice.Text = $"Recording · {_draft.Count} waypoints"
                    End If
                End If
            Else
                _lastPosition = Nothing
                If Not returning AndAlso (_draft IsNot Nothing OrElse _targets IsNot Nothing) Then Halt("Waiting for a readable map in window 6.")
            End If
            If returning Then
                Await HandleReturn(sample, now)
            ElseIf _targets IsNot Nothing AndAlso _position.HasValue Then
                Await Advance(_position.Value, now)
            End If
            UpdateReading()
        Catch ex As Exception
            If Not IsDisposed Then
                _position = Nothing
                If ReturnPolling() Then _returnState.Pause("Recovery capture failed: " & ex.Message)
                Halt("Map unavailable: " & ex.Message)
                UpdateReading()
            End If
        Finally
            _busy = False
            If IsDisposed OrElse (Not Visible AndAlso Not ReturnPolling()) Then ReleaseCapture()
        End Try
    End Sub

    Private Async Function Advance(current As MapPoint, now As Long) As Task
        If Not _canWalk() AndAlso _returnState.Phase <> RespawnPhase.Walking Then
            Halt("Navigation stopped: combat automation is running.")
            Return
        End If
        If _steering IsNot Nothing Then
            If Not KeyPresserInput.IsTargetForeground(_window.Handle, _window.Pid) Then
                If now >= _focusDeadline Then Halt("WASD stopped: window 6 needs focus.")
                Return
            End If
            _focusDeadline = 0
        End If
        Dim target = _targets.Peek()
        If _stepFrom.HasValue Then
            If Distance(current, _stepFrom.Value) > 10 Then
                Halt("Navigation stopped: unexpected change in position.")
                Return
            End If
            If now - _stepAt < 900 OrElse (now - _stillSince < 500 AndAlso now - _stepAt < 4000) Then Return
            If current = _stepFrom.Value AndAlso Not (_steering IsNot Nothing AndAlso _steering.TurnInPlace) AndAlso now - _stepAt < 3000 Then Return
            If _steering IsNot Nothing AndAlso now - _stillSince >= 500 Then
                _steering.Observe(_stepFrom.Value, current)
            ElseIf Distance(current, target) >= Distance(_stepFrom.Value, target) OrElse now - _stillSince < 500 Then
                Halt("Navigation stopped: no progress toward the waypoint. Check terrain, camera and combat.")
                Return
            End If
            _stepFrom = Nothing
        End If
        While Distance(current, _targets.Peek()) <= If(_returnState.Phase = RespawnPhase.Walking AndAlso _targets.Count = 1, _returnState.ActiveRoute.FarmRadius, ArrivalRadius)
            _targets.Dequeue()
            If _targets.Count = 0 Then
                If _returnState.Phase = RespawnPhase.Walking Then _returnState.Arrived(now)
                Halt($"Arrived at {current.X} / {current.Y}.")
                Return
            End If
        End While
        target = _targets.Peek()
        Dim length = Distance(current, target)
        If length > 30 Then
            Halt("Waypoint is too far for one local leg. Start near the recorded route or use intermediate points.")
            Return
        End If
        If now - _stillSince < 500 Then Return
        If _steering IsNot Nothing Then
            Dim key = _steering.Choose(current, target)
            If key = Keys.None Then
                Halt("WASD stopped: no measured direction makes progress. Check the path and try again.")
                Return
            End If
            _stepFrom = current
            _stepAt = now
            Await PulseMovementKey(key)
            Return
        End If
        Dim selected = GroundSteps.OrderBy(Function(stepChoice)
            Dim nextPoint = New MapPoint(current.X + stepChoice.Delta.X, current.Y + stepChoice.Delta.Y)
            Return Distance(nextPoint, target)
        End Function).First()
        Dim rect As NativeMethods.RECT
        If Not KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) OrElse NativeMethods.IsIconic(_window.Handle) OrElse
            Not NativeMethods.GetClientRect(_window.Handle, rect) OrElse rect.Right <> GameSize.Width OrElse rect.Bottom <> GameSize.Height Then
            Halt("Game window changed. Navigation stopped.")
            Return
        End If
        Dim location As New IntPtr((selected.Click.Y << 16) Or selected.Click.X)
        If Not NativeMethods.PostMessage(_window.Handle, &H200, IntPtr.Zero, location) OrElse
            Not NativeMethods.PostMessage(_window.Handle, &H201, New IntPtr(1), location) OrElse
            Not NativeMethods.PostMessage(_window.Handle, &H202, IntPtr.Zero, location) Then
            Halt("Game did not accept the movement message.")
            Return
        End If
        _stepFrom = current
        _stepAt = now
    End Function

    Private Async Function PulseMovementKey(key As Keys) As Task
        Dim generation = _generation
        Dim virtualKey = CUInt(key)
        Dim targetPid As UInteger
        Dim thread = NativeMethods.GetWindowThreadProcessId(_window.Handle, targetPid)
        Dim scan = CUShort(NativeMethods.MapVirtualKeyEx(virtualKey, 0UI, NativeMethods.GetKeyboardLayout(thread)) And &HFFUI)
        If scan = 0 OrElse targetPid <> _window.Pid OrElse Not KeyPresserInput.IsTargetForeground(_window.Handle, _window.Pid) OrElse
            KeyPresserInput.IsModifierPressed() OrElse {Keys.W, Keys.A, Keys.S, Keys.D}.Any(Function(k) (CInt(NativeMethods.GetAsyncKeyState(CInt(k))) And &H8000) <> 0) Then
            Halt("WASD stopped: focus window 6 and release the movement and modifier keys.")
            Return
        End If
        If Not SendScan(scan, NativeMethods.KEYEVENTF_SCANCODE) Then
            Halt("WASD stopped: Windows could not send the movement key.")
            Return
        End If
        _heldScan = scan
        _notice.Text = If(_steering.TurnInPlace, $"Turning with {key}.", $"Measuring forward movement from {_stepFrom.Value.X} / {_stepFrom.Value.Y}.")
        Try
            Dim finish = Environment.TickCount64 + _steering.HoldMilliseconds
            While Environment.TickCount64 < finish
                Await Task.Delay(15)
                If generation <> _generation Then Return
                If Not _canWalk() OrElse Not KeyPresserInput.IsTargetForeground(_window.Handle, _window.Pid) Then
                    Halt("WASD stopped: window 6 lost focus or combat started.")
                    Return
                End If
            End While
        Finally
            ReleaseMovementKey()
            If _heldScan <> 0 Then Halt("WASD stopped: Windows could not release the movement key.")
        End Try
    End Function

    Private Shared Function SendScan(scan As UShort, flags As UInteger) As Boolean
        Dim input As New NativeMethods.INPUT With {.type = NativeMethods.INPUT_KEYBOARD,
            .ki = New NativeMethods.KEYBDINPUT With {.wScan = scan, .dwFlags = flags}}
        Return NativeMethods.SendInput(1UI, input, Runtime.InteropServices.Marshal.SizeOf(Of NativeMethods.INPUT)()) = 1
    End Function

    Private Sub ReleaseMovementKey()
        If _heldScan = 0 Then Return
        If SendScan(_heldScan, NativeMethods.KEYEVENTF_SCANCODE Or NativeMethods.KEYEVENTF_KEYUP) Then _heldScan = 0
    End Sub

    Private Sub ReleaseCapture()
        _capture?.Dispose()
        _capture = Nothing
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _generation += 1
            ReleaseMovementKey()
            _timer.Dispose()
            If Not _busy Then ReleaseCapture()
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
