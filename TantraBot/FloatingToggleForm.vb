Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Linq
Imports System.Windows.Forms

Public Class FloatingToggleForm
    Inherits Form

    Private Const NoActivateStyle As Integer = &H8000000
    Private Const ToolWindowStyle As Integer = &H80
    Private Const MouseActivateMessage As Integer = &H21
    Private Const DoNotActivate As Integer = 3
    Private Const GripHeight As Integer = 22
    Private Const MinimumOverlayWidth As Integer = 148
    Private Const MinimumOverlayHeight As Integer = 62
    Private Const MaximumOverlayWidth As Integer = 600
    Private Const MaximumOverlayHeight As Integer = 240
    Public Const DefaultOffLabel As String = "BOT OFF - Start"
    Public Const DefaultOnLabel As String = "BOT ON - Stop"

    Private ReadOnly _headerFont As New Font("Segoe UI", 8.0F)
    Private ReadOnly _bodyFont As New Font("Segoe UI", 10.5F, FontStyle.Bold)
    Private _isRunning As Boolean
    Private _canToggle As Boolean = True
    Private _offLabel As String = DefaultOffLabel
    Private _onLabel As String = DefaultOnLabel
    Private _dragging As Boolean
    Private _dragStartMouse As System.Drawing.Point
    Private _dragStartLocation As System.Drawing.Point
    Private _dragStartOffset As System.Drawing.Point
    Private _dragMoved As Boolean
    Private _resizing As Boolean
    Private _resizeStartMouse As System.Drawing.Point
    Private _resizeStartSize As Size
    Private _resizeMoved As Boolean
    Private _gameBounds As Rectangle
    Private _gameOffset As System.Drawing.Point
    Private _hasGameOffset As Boolean
    Private _preferredSize As New Size(300, 160)
    Private _info As New WidgetInfo
    Private _infoSignature As String = String.Empty
    Private _bodyMouseDown As Boolean
    Private _bodyPressed As Boolean

    Public Event ToggleRequested As EventHandler
    Public Event PositionChanged As EventHandler
    Public Event SizeChangedByUser As EventHandler

    Public Sub New()
        FormBorderStyle = FormBorderStyle.None
        ShowInTaskbar = False
        TopMost = True
        StartPosition = FormStartPosition.Manual
        AutoScaleMode = AutoScaleMode.Dpi
        Font = New Font("Segoe UI", 10.0F)
        ClientSize = New Size(300, 160)
        BackColor = UiTheme.Canvas
        TabStop = False
        DoubleBuffered = True
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer, True)
        SetStyle(ControlStyles.Selectable, False)
        AccessibleRole = AccessibleRole.PushButton
        AccessibleDescription = "Bot toggle inside the selected game. Drag the header to move it or the lower-right corner to resize it. Clicking does not take focus from the game."
        UpdateState(False, True)
    End Sub

    Protected Overrides ReadOnly Property CreateParams As CreateParams
        Get
            Dim parameters = MyBase.CreateParams
            parameters.ExStyle = parameters.ExStyle Or NoActivateStyle Or ToolWindowStyle
            Return parameters
        End Get
    End Property

    Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
        Get
            Return True
        End Get
    End Property

    Public ReadOnly Property IsRunning As Boolean
        Get
            Return _isRunning
        End Get
    End Property

    Public ReadOnly Property CanToggle As Boolean
        Get
            Return _canToggle
        End Get
    End Property

    Public ReadOnly Property OffLabel As String
        Get
            Return _offLabel
        End Get
    End Property

    Public ReadOnly Property OnLabel As String
        Get
            Return _onLabel
        End Get
    End Property

    Public Shared Function NormalizeLabel(text As String, fallback As String) As String
        Dim normalized = If(text, String.Empty).Replace(vbCr, " ").Replace(vbLf, " ").Replace(vbTab, " ").Trim()
        If String.IsNullOrWhiteSpace(normalized) Then
            normalized = If(fallback, String.Empty).Replace(vbCr, " ").Replace(vbLf, " ").Replace(vbTab, " ").Trim()
        End If
        If String.IsNullOrWhiteSpace(normalized) Then normalized = "Toggle bot"
        If normalized.Length > 80 Then normalized = normalized.Substring(0, 80)
        normalized = normalized.TrimEnd()
        While normalized.Length > 0 AndAlso Char.IsHighSurrogate(normalized(normalized.Length - 1))
            normalized = normalized.Substring(0, normalized.Length - 1).TrimEnd()
        End While
        If normalized.Length = 0 Then Return NormalizeLabel(fallback, "Toggle bot")
        Return normalized
    End Function

    Public Sub SetLabels(offText As String, onText As String)
        _offLabel = NormalizeLabel(offText, DefaultOffLabel)
        _onLabel = NormalizeLabel(onText, DefaultOnLabel)
        UpdateDisplay()
    End Sub

    Public Sub SetInfo(info As WidgetInfo)
        If info Is Nothing Then info = New WidgetInfo
        Dim snapshot As New WidgetInfo With {
            .TargetName = NormalizeLabel(info.TargetName, "Choose a game"),
            .DeliveryMode = NormalizeLabel(info.DeliveryMode, "BACKGROUND"),
            .Activity = NormalizeLabel(info.Activity, "READY").ToUpperInvariant(),
            .ActiveKeyCount = Math.Clamp(info.ActiveKeyCount, 0, KeyPresserSettings.SupportedKeys.Count),
            .SentCount = Math.Max(0L, info.SentCount),
            .Elapsed = If(info.Elapsed < TimeSpan.Zero, TimeSpan.Zero, info.Elapsed),
            .Health = NormalizeLabel(info.Health, "OFF"),
            .Mana = NormalizeLabel(info.Mana, "OFF"),
            .Breadcrumbs = If(info.Breadcrumbs, "")
        }
        Dim signature = String.Join("|", snapshot.TargetName, snapshot.DeliveryMode, snapshot.Activity,
                                    snapshot.ActiveKeyCount.ToString(), snapshot.SentCount.ToString(), FormatElapsed(snapshot.Elapsed), snapshot.Health, snapshot.Mana, snapshot.Breadcrumbs)
        If signature = _infoSignature Then Return
        Dim activityChanged = snapshot.Activity <> _info.Activity
        _info = snapshot
        _infoSignature = signature
        If activityChanged Then UpdateDisplay()
        Invalidate()
    End Sub

    Public Shared Function FormatElapsed(elapsed As TimeSpan) As String
        If elapsed < TimeSpan.Zero Then elapsed = TimeSpan.Zero
        If elapsed.TotalHours >= 1 Then Return $"{CLng(Math.Floor(elapsed.TotalHours)):00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}"
        Return $"{elapsed.Minutes:00}:{elapsed.Seconds:00}"
    End Function

    Public ReadOnly Property GameOffset As System.Drawing.Point
        Get
            Return _gameOffset
        End Get
    End Property

    Public Sub SetGameBounds(bounds As Rectangle, Optional savedOffset As System.Drawing.Point? = Nothing)
        If bounds.Width <= 0 OrElse bounds.Height <= 0 Then
            _gameBounds = Rectangle.Empty
            Return
        End If
        _gameBounds = bounds
        Dim offset As System.Drawing.Point
        If savedOffset.HasValue Then
            offset = savedOffset.Value
        ElseIf _hasGameOffset Then
            offset = _gameOffset
        Else
            Dim fitted = ConstrainToGame(bounds, System.Drawing.Point.Empty, _preferredSize)
            offset = New System.Drawing.Point(Math.Max(0, bounds.Width - fitted.Width - 16),
                                               Math.Min(16, Math.Max(0, bounds.Height - fitted.Height)))
        End If
        ApplyGameRectangle(offset, _preferredSize)
    End Sub

    Public Sub RestoreOverlaySize(savedSize As Size?)
        Dim proposed = If(savedSize.HasValue, savedSize.Value, New Size(300, 160))
        _preferredSize = New Size(Math.Clamp(proposed.Width, MinimumOverlayWidth, MaximumOverlayWidth),
                                  Math.Clamp(proposed.Height, MinimumOverlayHeight, MaximumOverlayHeight))
        If HasGameBounds() Then
            ApplyGameRectangle(_gameOffset, _preferredSize)
        Else
            Size = _preferredSize
        End If
        Invalidate()
    End Sub

    ' Returns screen coordinates while accepting a client-relative offset.
    ' Tiny game clients take precedence over the normal usable minimum size.
    Public Shared Function ConstrainToGame(bounds As Rectangle, proposedOffset As System.Drawing.Point,
                                           proposedSize As Size) As Rectangle
        If bounds.Width <= 0 OrElse bounds.Height <= 0 Then Return Rectangle.Empty
        Dim width = Math.Min(bounds.Width, Math.Clamp(proposedSize.Width, MinimumOverlayWidth, MaximumOverlayWidth))
        Dim height = Math.Min(bounds.Height, Math.Clamp(proposedSize.Height, MinimumOverlayHeight, MaximumOverlayHeight))
        Dim x As Long = Math.Clamp(CLng(proposedOffset.X), 0L, CLng(bounds.Width) - width)
        Dim y As Long = Math.Clamp(CLng(proposedOffset.Y), 0L, CLng(bounds.Height) - height)
        Dim screenX = Math.Clamp(CLng(bounds.X) + x, CLng(Integer.MinValue), CLng(Integer.MaxValue) - width)
        Dim screenY = Math.Clamp(CLng(bounds.Y) + y, CLng(Integer.MinValue), CLng(Integer.MaxValue) - height)
        Return New Rectangle(CInt(screenX), CInt(screenY), width, height)
    End Function

    Private Function HasGameBounds() As Boolean
        Return _gameBounds.Width > 0 AndAlso _gameBounds.Height > 0
    End Function

    Private Sub ApplyGameRectangle(offset As System.Drawing.Point, proposedSize As Size)
        Dim fitted = ConstrainToGame(_gameBounds, offset, proposedSize)
        If fitted.IsEmpty Then Return
        _gameOffset = New System.Drawing.Point(CInt(CLng(fitted.Left) - _gameBounds.Left),
                                               CInt(CLng(fitted.Top) - _gameBounds.Top))
        _hasGameOffset = True
        If Bounds <> fitted Then
            Bounds = fitted
            Invalidate()
        End If
    End Sub

    Public Sub UpdateState(isRunning As Boolean, canToggle As Boolean)
        _isRunning = isRunning
        _canToggle = canToggle
        If Not canToggle Then _bodyPressed = False
        UpdateDisplay()
    End Sub

    Private Sub UpdateDisplay()
        Dim label = If(_isRunning, _onLabel, _offLabel)
        Dim state = If(_isRunning, "BOT ON", "BOT OFF")
        If _isRunning AndAlso (_info.Activity = "ROUTE" OrElse _info.Activity = "PAUSED") Then
            state = If(_info.Activity = "ROUTE", "Returning", "Combat paused")
            If _onLabel = DefaultOnLabel Then label = state & " · Stop"
        End If
        Dim displayText = label & If(_canToggle, String.Empty, " (busy)")
        Dim accessibleText = $"{BotName}: {state} - {displayText}"
        If Text = displayText AndAlso AccessibleName = accessibleText Then Return
        Text = displayText
        AccessibleName = accessibleText
        Invalidate()
        If IsHandleCreated Then
            AccessibilityNotifyClients(AccessibleEvents.NameChange, -1)
            AccessibilityNotifyClients(AccessibleEvents.StateChange, -1)
        End If
    End Sub

    Public Sub RestorePosition(savedLocation As System.Drawing.Point?)
        Dim workAreas = Screen.AllScreens.Select(Function(display) display.WorkingArea).ToArray()
        Dim proposed As System.Drawing.Point
        If savedLocation.HasValue Then
            proposed = savedLocation.Value
        Else
            Dim primary = Screen.PrimaryScreen
            Dim workArea = If(primary Is Nothing, workAreas.FirstOrDefault(), primary.WorkingArea)
            proposed = New System.Drawing.Point(workArea.Right - Width - 16, workArea.Top + 16)
        End If
        Location = ConstrainLocation(proposed, Size, workAreas)
    End Sub

    ' Pure monitor constraint helper: no screen APIs are used here. Prefer the
    ' monitor containing most of the proposed window, otherwise the nearest fit.
    Public Shared Function ConstrainLocation(proposed As System.Drawing.Point, size As Size,
                                             workAreas As IEnumerable(Of Rectangle)) As System.Drawing.Point
        If workAreas Is Nothing Then Return proposed
        Dim width As Long = Math.Max(1, size.Width)
        Dim height As Long = Math.Max(1, size.Height)
        Dim bestPoint = proposed
        Dim largestOverlap As Double = -1
        Dim smallestDistance As Double = Double.PositiveInfinity
        For Each area In workAreas
            If area.Width <= 0 OrElse area.Height <= 0 Then Continue For
            Dim left As Long = area.Left
            Dim top As Long = area.Top
            Dim right As Long = left + area.Width
            Dim bottom As Long = top + area.Height
            Dim x As Long = Math.Clamp(CLng(proposed.X), left, Math.Max(left, right - width))
            Dim y As Long = Math.Clamp(CLng(proposed.Y), top, Math.Max(top, bottom - height))
            Dim overlapWidth = Math.Max(0L, Math.Min(CLng(proposed.X) + width, right) - Math.Max(CLng(proposed.X), left))
            Dim overlapHeight = Math.Max(0L, Math.Min(CLng(proposed.Y) + height, bottom) - Math.Max(CLng(proposed.Y), top))
            Dim overlap = CDbl(overlapWidth) * overlapHeight
            Dim distanceX = CDbl(proposed.X) - x
            Dim distanceY = CDbl(proposed.Y) - y
            Dim distance = distanceX * distanceX + distanceY * distanceY
            If overlap > largestOverlap OrElse (overlap = largestOverlap AndAlso distance < smallestDistance) Then
                largestOverlap = overlap
                smallestDistance = distance
                bestPoint = New System.Drawing.Point(CInt(x), CInt(y))
            End If
        Next
        Return bestPoint
    End Function

    Private Function BodyBounds() As Rectangle
        Dim pad = If(ClientSize.Height >= ScalePixels(120), ScalePixels(10), ScalePixels(6))
        Dim targetHeight = If(HasTargetLine(), ScalePixels(20), 0)
        Dim footerHeight = If(HasStatsLine(), ScalePixels(18), 0)
        Dim vitalsHeight = If(HasVitalsLine(), ScalePixels(22), 0)
        Dim top = HeaderHeight() + ScalePixels(5) + targetHeight
        Dim bottom = ClientSize.Height - pad - footerHeight - vitalsHeight
        Return New Rectangle(pad, top, Math.Max(1, ClientSize.Width - pad * 2), Math.Max(18, bottom - top))
    End Function

    Private Function HeaderHeight() As Integer
        Return Math.Min(ScalePixels(28), Math.Max(16, ClientSize.Height \ 4))
    End Function

    Private Function HasTargetLine() As Boolean
        Return ClientSize.Height >= ScalePixels(115) AndAlso ClientSize.Width >= ScalePixels(220)
    End Function

    Private Function HasStatsLine() As Boolean
        Return ClientSize.Height >= ScalePixels(78)
    End Function

    Private Function HasVitalsLine() As Boolean
        Return ClientSize.Height >= ScalePixels(146) AndAlso ClientSize.Width >= ScalePixels(220)
    End Function

    Private Function ResizeGripBounds() As Rectangle
        Dim grip = Math.Min(ScalePixels(14), Math.Min(ClientSize.Width, ClientSize.Height))
        Return New Rectangle(ClientSize.Width - grip, ClientSize.Height - grip, grip, grip)
    End Function

    Private Function ScalePixels(value As Integer) As Integer
        Return CInt(Math.Round(value * DeviceDpi / 96.0))
    End Function

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
        e.Graphics.Clear(UiTheme.Canvas)
        Using card = UiTheme.RoundedPath(New RectangleF(0.5F, 0.5F, Math.Max(1, Width - 1), Math.Max(1, Height - 1)), ScalePixels(12)),
            fill As New SolidBrush(UiTheme.Surface), border As New Pen(UiTheme.Border)
            e.Graphics.FillPath(fill, card)
            e.Graphics.DrawPath(border, card)
        End Using
        Dim stateColor = If(_isRunning, UiTheme.Success, UiTheme.Muted)
        Dim stateText = If(_isRunning, "RUNNING", "OFF")
        If _isRunning AndAlso _info.Activity = "ROUTE" Then
            stateColor = UiTheme.Accent
            stateText = _info.Activity
        ElseIf _isRunning AndAlso (_info.Activity = "PAUSED" OrElse _info.Activity = "WAITING") Then
            stateColor = UiTheme.Warning
            stateText = _info.Activity
        ElseIf _info.Activity = "ERROR" Then
            stateColor = UiTheme.Health
            stateText = "ERROR"
        End If
        If Not _canToggle Then
            stateText = "BUSY"
            stateColor = UiTheme.Warning
        End If
        Dim small = ClientSize.Width < ScalePixels(220)
        If small AndAlso stateText = "RUNNING" Then stateText = "ON"
        Dim badgeWidth = If(small, ScalePixels(48), ScalePixels(83))
        Dim badge As New Rectangle(ClientSize.Width - badgeWidth - ScalePixels(10), ScalePixels(5), badgeWidth, Math.Max(13, HeaderHeight() - ScalePixels(7)))
        Using path = UiTheme.RoundedPath(badge, ScalePixels(6)), fill As New SolidBrush(UiTheme.Tint(stateColor))
            e.Graphics.FillPath(fill, path)
        End Using
        DrawFittedText(e.Graphics, stateText, _headerFont, badge, stateColor, True)
        Dim nameLeft = ScalePixels(23)
        If badge.Left - nameLeft - ScalePixels(5) >= TextRenderer.MeasureText(e.Graphics, BotName, _headerFont).Width Then
            Using dot As New SolidBrush(UiTheme.Accent)
                e.Graphics.FillEllipse(dot, ScalePixels(10), Math.Max(6, HeaderHeight() \ 2 - ScalePixels(3)), ScalePixels(6), ScalePixels(6))
            End Using
        Else
            nameLeft = ScalePixels(5)
        End If
        DrawFittedText(e.Graphics, BotName, _headerFont,
                       New Rectangle(nameLeft, 0, Math.Max(1, badge.Left - nameLeft - ScalePixels(3)), HeaderHeight()), UiTheme.Text, False)
        If HasTargetLine() Then
            DrawFittedText(e.Graphics, _info.TargetName & "  /  " & _info.DeliveryMode, _headerFont,
                           New Rectangle(ScalePixels(10), HeaderHeight() + ScalePixels(1), ClientSize.Width - ScalePixels(20), ScalePixels(19)), UiTheme.Muted, False)
        End If
        Dim body = BodyBounds()
        Dim actionColor = If(_isRunning, stateColor, UiTheme.Accent)
        If Not _canToggle Then actionColor = UiTheme.Muted
        Dim actionBack = UiTheme.Tint(actionColor, If(_bodyPressed, 0.4, 0.23))
        Using path = UiTheme.RoundedPath(body, ScalePixels(8)), fill As New SolidBrush(actionBack), border As New Pen(actionColor)
            e.Graphics.FillPath(fill, path)
            e.Graphics.DrawPath(border, path)
        End Using
        Dim textScale = Math.Max(1.0, Math.Sqrt((body.Width / CDbl(Math.Max(1, ScalePixels(280)))) *
                                               (body.Height / CDbl(Math.Max(1, ScalePixels(48))))))
        Using bodyFont As New Font(_bodyFont.FontFamily, CSng(Math.Min(30.0, _bodyFont.SizeInPoints * textScale)),
                                   _bodyFont.Style, GraphicsUnit.Point)
            DrawFittedText(e.Graphics, Text, bodyFont, Rectangle.Inflate(body, -ScalePixels(5), -ScalePixels(2)), UiTheme.Text, True)
        End Using
        If HasStatsLine() Then
            Dim stats = If(small, $"{_info.SentCount:N0} sent  ·  {FormatElapsed(_info.Elapsed)}",
                                 $"{_info.SentCount:N0} SENT    {_info.ActiveKeyCount} KEYS    {FormatElapsed(_info.Elapsed)}")
            If _info.Breadcrumbs.Length > 0 Then stats = _info.Breadcrumbs
            DrawFittedText(e.Graphics, stats, _headerFont,
                           New Rectangle(ScalePixels(10), body.Bottom + ScalePixels(3), ClientSize.Width - ScalePixels(26), ScalePixels(16)), UiTheme.Muted, False)
        End If
        If HasVitalsLine() Then
            Dim width = (ClientSize.Width - ScalePixels(30)) \ 2
            Dim top = ClientSize.Height - ScalePixels(25)
            DrawVitalChip(e.Graphics, New Rectangle(ScalePixels(10), top, width, ScalePixels(17)), "HP  " & _info.Health, UiTheme.Health)
            DrawVitalChip(e.Graphics, New Rectangle(ScalePixels(16) + width, top, width, ScalePixels(17)), "MP  " & _info.Mana, UiTheme.Mana)
        End If
        Dim corner = ResizeGripBounds()
        Using grip As New Pen(UiTheme.Accent)
            For index = 1 To 3
                Dim inset = Math.Min(corner.Width - 1, ScalePixels(index * 3))
                e.Graphics.DrawLine(grip, corner.Right - 2 - inset, corner.Bottom - 3,
                                    corner.Right - 3, corner.Bottom - 2 - inset)
            Next
        End Using
    End Sub

    Private Sub DrawVitalChip(graphics As Graphics, bounds As Rectangle, text As String, accent As Color)
        Using path = UiTheme.RoundedPath(bounds, ScalePixels(5)), fill As New SolidBrush(UiTheme.Tint(accent))
            graphics.FillPath(fill, path)
        End Using
        DrawFittedText(graphics, text, _headerFont, Rectangle.Inflate(bounds, -ScalePixels(4), 0), accent, False)
    End Sub

    Private Shared Sub DrawFittedText(graphics As Graphics, text As String, baseFont As Font,
                                      bounds As Rectangle, color As Color, centered As Boolean)
        Dim flags = TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or
            TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or
            If(centered, TextFormatFlags.HorizontalCenter, TextFormatFlags.Left)
        Dim pointSize = baseFont.SizeInPoints
        Dim adjusted As Font = Nothing
        Try
            Dim selectedFont = baseFont
            While pointSize > 6.0F
                Dim measured = TextRenderer.MeasureText(graphics, text, selectedFont, System.Drawing.Size.Empty, TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix)
                If measured.Width <= bounds.Width AndAlso measured.Height <= bounds.Height Then Exit While
                pointSize -= 0.5F
                adjusted?.Dispose()
                adjusted = New Font(baseFont.FontFamily, pointSize, baseFont.Style, GraphicsUnit.Point)
                selectedFont = adjusted
            End While
            TextRenderer.DrawText(graphics, text, selectedFont, bounds, color, flags)
        Finally
            adjusted?.Dispose()
        End Try
    End Sub

    Protected Overrides Sub WndProc(ByRef message As Message)
        If message.Msg = MouseActivateMessage Then
            message.Result = New IntPtr(DoNotActivate)
            Return
        End If
        MyBase.WndProc(message)
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If e.Button <> MouseButtons.Left Then Return
        If ResizeGripBounds().Contains(e.Location) Then
            _resizing = True
            _resizeMoved = False
            _resizeStartMouse = System.Windows.Forms.Cursor.Position
            _resizeStartSize = Size
            Cursor = Cursors.SizeNWSE
            Capture = True
        ElseIf e.Y < HeaderHeight() Then
            _dragging = True
            _dragMoved = False
            _dragStartMouse = System.Windows.Forms.Cursor.Position
            _dragStartLocation = Location
            _dragStartOffset = _gameOffset
            Cursor = Cursors.SizeAll
            Capture = True
        ElseIf BodyBounds().Contains(e.Location) AndAlso _canToggle Then
            _bodyMouseDown = True
            _bodyPressed = True
            Capture = True
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        If _resizing Then
            Dim mouse = System.Windows.Forms.Cursor.Position
            Dim deltaX = mouse.X - _resizeStartMouse.X
            Dim deltaY = mouse.Y - _resizeStartMouse.Y
            If deltaX <> 0 OrElse deltaY <> 0 Then _resizeMoved = True
            ResizeFromUser(New Size(CInt(Math.Clamp(CLng(_resizeStartSize.Width) + deltaX, 1L, CLng(MaximumOverlayWidth))),
                                     CInt(Math.Clamp(CLng(_resizeStartSize.Height) + deltaY, 1L, CLng(MaximumOverlayHeight)))))
        ElseIf _dragging Then
            Dim mouse = System.Windows.Forms.Cursor.Position
            Dim deltaX = mouse.X - _dragStartMouse.X
            Dim deltaY = mouse.Y - _dragStartMouse.Y
            If deltaX <> 0 OrElse deltaY <> 0 Then _dragMoved = True
            If HasGameBounds() Then
                ApplyGameRectangle(New System.Drawing.Point(
                    CInt(Math.Clamp(CLng(_dragStartOffset.X) + deltaX, CLng(Integer.MinValue), CLng(Integer.MaxValue))),
                    CInt(Math.Clamp(CLng(_dragStartOffset.Y) + deltaY, CLng(Integer.MinValue), CLng(Integer.MaxValue)))), _preferredSize)
            Else
                Location = New System.Drawing.Point(_dragStartLocation.X + deltaX, _dragStartLocation.Y + deltaY)
            End If
        Else
            Cursor = If(ResizeGripBounds().Contains(e.Location), Cursors.SizeNWSE,
                        If(e.Y < HeaderHeight(), Cursors.SizeAll,
                           If(_canToggle AndAlso BodyBounds().Contains(e.Location), Cursors.Hand, Cursors.Default)))
            Dim pressed = _bodyMouseDown AndAlso _canToggle AndAlso BodyBounds().Contains(e.Location) AndAlso
                Not ResizeGripBounds().Contains(e.Location)
            If pressed <> _bodyPressed Then
                _bodyPressed = pressed
                Invalidate()
            End If
        End If
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        If e.Button <> MouseButtons.Left Then Return
        If _resizing Then
            FinishResize()
            Return
        End If
        If _dragging Then
            FinishDrag()
            Return
        End If
        Dim invoke = _bodyMouseDown AndAlso _canToggle AndAlso BodyBounds().Contains(e.Location) AndAlso
            Not ResizeGripBounds().Contains(e.Location)
        _bodyMouseDown = False
        _bodyPressed = False
        Capture = False
        Invalidate()
        If invoke Then RequestToggle()
    End Sub

    Protected Overrides Sub OnMouseCaptureChanged(e As EventArgs)
        MyBase.OnMouseCaptureChanged(e)
        If Capture Then Return
        If _resizing Then FinishResize()
        If _dragging Then FinishDrag()
        _bodyMouseDown = False
        _bodyPressed = False
        Invalidate()
    End Sub

    Private Sub FinishDrag()
        _dragging = False
        Capture = False
        Cursor = Cursors.Default
        If HasGameBounds() Then
            ApplyGameRectangle(_gameOffset, _preferredSize)
            If _dragMoved AndAlso _gameOffset <> _dragStartOffset Then RaiseEvent PositionChanged(Me, EventArgs.Empty)
        Else
            Location = ConstrainLocation(Location, Size, Screen.AllScreens.Select(Function(display) display.WorkingArea))
            If _dragMoved AndAlso Location <> _dragStartLocation Then RaiseEvent PositionChanged(Me, EventArgs.Empty)
        End If
    End Sub

    Private Sub ResizeFromUser(proposed As Size)
        Dim width = Math.Clamp(proposed.Width, MinimumOverlayWidth, MaximumOverlayWidth)
        Dim height = Math.Clamp(proposed.Height, MinimumOverlayHeight, MaximumOverlayHeight)
        If HasGameBounds() Then
            ' The upper-left corner stays in place while the lower-right moves.
            width = Math.Min(width, Math.Max(1, _gameBounds.Width - _gameOffset.X))
            height = Math.Min(height, Math.Max(1, _gameBounds.Height - _gameOffset.Y))
            _preferredSize = New Size(width, height)
            ApplyGameRectangle(_gameOffset, _preferredSize)
        Else
            _preferredSize = New Size(width, height)
            Size = _preferredSize
        End If
        Invalidate()
    End Sub

    Private Sub FinishResize()
        _resizing = False
        Capture = False
        Cursor = Cursors.Default
        If HasGameBounds() Then ApplyGameRectangle(_gameOffset, _preferredSize)
        Invalidate()
        If _resizeMoved AndAlso Size <> _resizeStartSize Then RaiseEvent SizeChangedByUser(Me, EventArgs.Empty)
    End Sub

    Private Sub RequestToggle()
        If _canToggle AndAlso Not IsDisposed AndAlso Not Disposing Then RaiseEvent ToggleRequested(Me, EventArgs.Empty)
    End Sub

    Protected Overrides Function CreateAccessibilityInstance() As AccessibleObject
        Return New ToggleAccessibleObject(Me)
    End Function

    Private NotInheritable Class ToggleAccessibleObject
        Inherits Control.ControlAccessibleObject

        Private ReadOnly _owner As FloatingToggleForm

        Public Sub New(owner As FloatingToggleForm)
            MyBase.New(owner)
            _owner = owner
        End Sub

        Public Overrides ReadOnly Property Role As AccessibleRole
            Get
                Return AccessibleRole.PushButton
            End Get
        End Property

        Public Overrides ReadOnly Property DefaultAction As String
            Get
                If Not _owner.CanToggle Then Return String.Empty
                Return If(_owner.IsRunning, "Stop bot", "Start bot")
            End Get
        End Property

        Public Overrides ReadOnly Property State As AccessibleStates
            Get
                Dim current = MyBase.State And Not (AccessibleStates.Focusable Or AccessibleStates.Focused)
                If Not _owner.CanToggle Then current = current Or AccessibleStates.Unavailable
                Return current
            End Get
        End Property

        Public Overrides Sub DoDefaultAction()
            _owner.RequestToggle()
        End Sub
    End Class

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _headerFont.Dispose()
            _bodyFont.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
