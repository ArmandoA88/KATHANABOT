Imports System.Drawing.Drawing2D
Imports System.Runtime.InteropServices
Imports System.Threading

Friend NotInheritable Class LivePreviewPage
    Inherits TabPage
    Implements IMessageFilter

    Private Shared ReadOnly Grids As Integer() = {2, 4, 6, 9, 12}
    Private Shared ReadOnly Intervals As Integer() = {500, 1000, 2000, 5000}
    Private ReadOnly _activate As Action(Of Long)
    Private ReadOnly _save As Action
    Private ReadOnly _grid As New ModernComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 106, .AccessibleName = "Games per page"}
    Private ReadOnly _refresh As New ModernComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 96, .AccessibleName = "Preview refresh interval"}
    Private ReadOnly _back As New ModernButton With {.Text = "Previous", .Size = New Size(88, 32)}
    Private ReadOnly _next As New ModernButton With {.Text = "Next", .Size = New Size(70, 32)}
    Private ReadOnly _range As New Label With {.AutoSize = True, .Margin = New Padding(10, 9, 10, 0), .Tag = "muted"}
    Private ReadOnly _board As New Panel With {.Dock = DockStyle.Fill, .Tag = "canvas"}
    Private ReadOnly _empty As New Label With {.Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleCenter, .Tag = "muted",
        .Text = "No open games" & vbCrLf & "Open a game to see its live preview here."}
    Private ReadOnly _cards As New List(Of PreviewTile)
    Private ReadOnly _timer As New System.Windows.Forms.Timer()
    Private ReadOnly _feedback As New System.Windows.Forms.Timer With {.Interval = 150}
    Private ReadOnly _hint As New Label With {.AutoSize = True, .Margin = New Padding(8, 9, 4, 0), .Tag = "muted",
        .Text = "Click to control · Double-click to open"}
    Private _games As GameOverview() = Array.Empty(Of GameOverview)()
    Private _page As Integer
    Private _host As Form
    Private _loading As Boolean
    Private _closed As Boolean
    Private _watchWheel As Boolean
    Friend Event TargetSelectionChanged(slot As Long)
    Friend PointerBusy As Func(Of Long, Boolean)

    Friend Sub New(activate As Action(Of Long), save As Action)
        MyBase.New("Live preview")
        _activate = activate
        _save = save
        Dim bar As New FlowLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .WrapContents = False, .Padding = New Padding(5, 4, 5, 4)}
        For Each n In Grids
            _grid.Items.Add($"{n} games")
        Next
        _refresh.Items.AddRange({"0.5 sec", "1 sec", "2 sec", "5 sec"})
        bar.Controls.AddRange({New Label With {.Text = "Grid", .AutoSize = True, .Margin = New Padding(4, 9, 2, 0)}, _grid,
            New Label With {.Text = "Refresh", .AutoSize = True, .Margin = New Padding(12, 9, 2, 0)}, _refresh,
            _range, _back, _next, _hint})
        AddHandler bar.Layout, Sub() UpdateHint()
        _board.Controls.Add(_empty)
        Controls.AddRange({_board, bar})
        AddHandler _back.Click, Sub() ShowPage(_page - 1)
        AddHandler _next.Click, Sub() ShowPage(_page + 1)
        AddHandler _grid.SelectedIndexChanged, AddressOf ChangePreferences
        AddHandler _refresh.SelectedIndexChanged, AddressOf ChangePreferences
        AddHandler _board.Resize, Sub() ArrangeTiles()
        AddHandler _timer.Tick, Sub() RefreshTiles()
        AddHandler _feedback.Tick, AddressOf RefreshInteraction
        AddHandler VisibleChanged, AddressOf SyncVisibility
        AddHandler HandleCreated, AddressOf SyncVisibility
        AddHandler HandleDestroyed, Sub()
                                        If Not _closed Then StopPreviews()
                                    End Sub
        LoadPreferences(4, 1000)
        UiTheme.Apply(Me)
    End Sub

    Friend ReadOnly Property GridCount As Integer
        Get
            Return If(_grid.SelectedIndex < 0, 4, Grids(_grid.SelectedIndex))
        End Get
    End Property

    Friend ReadOnly Property RefreshMs As Integer
        Get
            Return If(_refresh.SelectedIndex < 0, 1000, Intervals(_refresh.SelectedIndex))
        End Get
    End Property

    Friend Sub LoadPreferences(grid As Integer, refreshMs As Integer)
        _loading = True
        _grid.SelectedIndex = Array.IndexOf(Grids, If(Grids.Contains(grid), grid, 4))
        _refresh.SelectedIndex = Array.IndexOf(Intervals, If(Intervals.Contains(refreshMs), refreshMs, 1000))
        _loading = False
        _timer.Interval = Me.RefreshMs
        ShowPage(0)
    End Sub

    Private Sub ChangePreferences(sender As Object, e As EventArgs)
        If _loading OrElse _closed Then Return
        _timer.Interval = RefreshMs
        If sender Is _grid Then ShowPage(0)
        _save()
    End Sub

    Friend Sub UpdateGames(games As IReadOnlyList(Of GameOverview))
        If _closed Then Return
        _games = games.Where(Function(g) g.Window IsNot Nothing).OrderBy(Function(g) g.Slot).ToArray()
        ShowPage(_page)
    End Sub

    Private Sub ShowPage(index As Integer)
        Dim last = Math.Max(0, _games.Length - 1) \ GridCount
        _page = Math.Clamp(index, 0, last)
        Dim start = _page * GridCount, count = Math.Min(GridCount, _games.Length - start)
        _range.Text = If(last = 0, If(count = 1, "1 open game", $"{count} open games"), $"{start + 1}–{start + count} of {_games.Length}")
        _back.Visible = last > 0
        _next.Visible = last > 0
        _back.Enabled = _page > 0
        _next.Enabled = _page < last
        _empty.Visible = count = 0
        Dim changed = False
        For i = _cards.Count - 1 To 0 Step -1
            If i < count AndAlso _cards(i).Matches(_games(start + i)) Then Continue For
            _cards(i).Dispose()
            _cards.RemoveAt(i)
            changed = True
        Next
        For i = 0 To count - 1
            Dim game = _games(start + i)
            If i >= _cards.Count OrElse Not _cards(i).Matches(game) Then
                Dim card As New PreviewTile(game) With {.PointerBusy = PointerBusy}
                AddHandler card.DoubleClick, AddressOf OpenGame
                AddHandler card.InputChanged, AddressOf UpdateInput
                AddHandler card.TargetSelectionChanged, Sub(slot) RaiseEvent TargetSelectionChanged(slot)
                AddHandler card.AspectChanged, Sub() ArrangeTiles()
                _cards.Insert(i, card)
                _board.Controls.Add(card)
                changed = True
            End If
            _cards(i).TabIndex = i
            _cards(i).ShowInfo(game)
        Next
        If changed Then
            ArrangeTiles()
            SyncVisibility(Me, EventArgs.Empty)
        End If
    End Sub

    Private Sub OpenGame(sender As Object, e As EventArgs)
        Dim card = DirectCast(sender, PreviewTile)
        If _cards.Contains(card) Then _activate(card.Slot)
    End Sub

    Friend ReadOnly Property ControlledSlot As Long
        Get
            Dim active = _cards.FirstOrDefault(Function(card) card.Controlling)
            Return If(active Is Nothing, 0L, active.Slot)
        End Get
    End Property

    ' A passive preview of one game must not suspend every inventory.
    ' Pointer motion reaches the game even before a click arms the tile.
    Friend Function UsingBagPointer(slot As Long) As Boolean
        Return Visible AndAlso _cards.Any(Function(card) card.Slot = slot AndAlso card.UsingPointer)
    End Function

    Private Sub UpdateInput(sender As Object, e As EventArgs)
        If _closed Then Return
        UpdateHint()
        If _timer.Enabled Then _feedback.Start()
    End Sub

    Private Sub UpdateHint()
        ' Keep the toolbar from taking a second row just for a usage hint.
        Dim bar = TryCast(_hint.Parent, FlowLayoutPanel)
        If _closed OrElse bar Is Nothing OrElse Not bar.Visible Then Return
        Dim room = bar.DisplayRectangle.Width - _hint.Margin.Horizontal
        For Each item As Control In bar.Controls
            If item IsNot _hint AndAlso item.Visible Then room -= item.Width + item.Margin.Horizontal
        Next
        Dim active = ControlledSlot
        Dim text = If(active = 0, "Click to control", $"Controlling {active}")
        Const suffix As String = " · Double-click to open"
        If TextRenderer.MeasureText("Controlling 99" & suffix, _hint.Font).Width <= room Then text &= suffix
        _hint.Text = text
        _hint.Visible = TextRenderer.MeasureText(text, _hint.Font).Width <= room
        bar.WrapContents = room < -_hint.Margin.Horizontal
    End Sub

    Private Sub RefreshInteraction(sender As Object, e As EventArgs)
        Dim busy As Boolean
        For Each card In _cards
            If Not card.NeedsFeedback Then Continue For
            busy = True
            card.RefreshPreview()
        Next
        If Not busy Then _feedback.Stop()
    End Sub

    ' Depending on the Windows wheel preference, the focused control may receive
    ' the wheel instead of the tile under the pointer. Only handle our own form.
    Private Function PreFilterMessage(ByRef m As Message) As Boolean Implements IMessageFilter.PreFilterMessage
        If m.Msg <> PreviewInput.Wheel AndAlso m.Msg <> PreviewInput.HorizontalWheel Then Return False
        If _host Is Nothing OrElse Not _host.IsHandleCreated OrElse
            (m.HWnd <> _host.Handle AndAlso Not NativeMethods.IsChild(_host.Handle, m.HWnd)) Then Return False
        Dim screen = PreviewTile.MessagePoint(m.LParam)
        For Each tile In _cards
            If Not tile.IsHandleCreated OrElse Not tile.Visible Then Continue For
            Dim local = tile.PointToClient(screen)
            If Not tile.ClientRectangle.Contains(local) Then Continue For
            If Not _cards.Any(Function(other) other IsNot tile AndAlso other.Capture) Then
                tile.ForwardPointer(m.Msg, m.WParam, local)
            End If
            Return True
        Next
        Return False
    End Function

    Private Sub WatchWheel(enabled As Boolean)
        If enabled = _watchWheel Then Return
        _watchWheel = enabled
        If enabled Then
            Application.AddMessageFilter(Me)
        Else
            Application.RemoveMessageFilter(Me)
        End If
    End Sub

    Friend Sub ReleaseInput()
        For Each card In _cards
            card.ReleaseInput()
        Next
    End Sub

    Private Sub HostDeactivated(sender As Object, e As EventArgs)
        ReleaseInput()
    End Sub

    Private Sub DetachHost()
        If _host Is Nothing Then Return
        RemoveHandler _host.Resize, AddressOf SyncVisibility
        RemoveHandler _host.Deactivate, AddressOf HostDeactivated
        _host = Nothing
    End Sub

    Private Sub ArrangeTiles()
        If _closed OrElse _cards.Count = 0 Then Return
        Dim w = _board.ClientSize.Width, h = _board.ClientSize.Height
        If w <= 0 OrElse h <= 0 Then Return
        Dim gap = Math.Max(2, DeviceDpi \ 32)
        Dim count = _cards.Count
        Dim bestHeight As Integer
        Dim best As Rectangle() = Nothing
        Dim compact As Boolean

        ' Balance the row lengths and maximize the shortest complete game image.
        ' The page limit does not reserve any space for unopened games.
        For Each singleLine In {True, False}
            Dim chrome = 4 + _cards(0).CaptionHeight(singleLine)
            For rows = 1 To count
                Dim available = h - rows * (chrome + gap) - gap
                If available \ rows <= bestHeight Then Exit For
                Dim starts(rows), limits(rows - 1) As Integer
                For row = 0 To rows - 1
                    Dim columns = count \ rows + If(row < count Mod rows, 1, 0)
                    starts(row + 1) = starts(row) + columns
                    Dim aspectSum As Double = 0
                    For i = starts(row) To starts(row + 1) - 1
                        aspectSum += _cards(i).Aspect
                    Next
                    limits(row) = CInt(Math.Floor((w - gap - columns * (gap + 4)) / aspectSum))
                Next
                Dim shortest = Math.Min(available \ rows, limits.Min())
                If shortest <= bestHeight Then Continue For
                If singleLine AndAlso shortest * _cards.Min(Function(card) card.Aspect) < _cards(0).Font.Height * 18 Then Continue For

                ' Give width-limited rows their maximum height first. A shorter
                ' last row can use any remaining height without shrinking others.
                Dim heights(rows - 1) As Integer
                Dim remaining = rows
                For Each row In Enumerable.Range(0, rows).OrderBy(Function(r) limits(r))
                    heights(row) = Math.Min(limits(row), available \ remaining)
                    available -= heights(row)
                    remaining -= 1
                Next
                Dim y = gap + available \ 2
                Dim layout(count - 1) As Rectangle
                For row = 0 To rows - 1
                    Dim width As Integer = 0
                    For i = starts(row) To starts(row + 1) - 1
                        Dim tileWidth = 4 + Math.Max(1, CInt(Math.Floor(heights(row) * _cards(i).Aspect)))
                        layout(i) = New Rectangle(width, y, tileWidth, heights(row) + chrome)
                        width += tileWidth + gap
                    Next
                    Dim left = (w - width + gap) \ 2
                    For i = starts(row) To starts(row + 1) - 1
                        layout(i).Offset(left, 0)
                    Next
                    y += heights(row) + chrome + gap
                Next
                best = layout
                bestHeight = shortest
                compact = singleLine
            Next
        Next
        If best Is Nothing Then Return
        _board.SuspendLayout()
        Try
            For i = 0 To count - 1
                _cards(i).SetLayout(best(i), compact)
            Next
        Finally
            _board.ResumeLayout(False)
        End Try
    End Sub

    Private Sub SyncVisibility(sender As Object, e As EventArgs)
        If _closed Then Return
        Dim host = FindForm()
        If host IsNot _host Then
            DetachHost()
            _host = host
            If _host IsNot Nothing Then
                AddHandler _host.Resize, AddressOf SyncVisibility
                AddHandler _host.Deactivate, AddressOf HostDeactivated
            End If
        End If
        If Not IsHandleCreated OrElse Not Visible OrElse _host Is Nothing OrElse _host.WindowState = FormWindowState.Minimized OrElse _cards.Count = 0 Then
            StopPreviews()
        ElseIf Not _timer.Enabled OrElse sender Is Me Then
            WatchWheel(True)
            _timer.Start()
            RefreshTiles()
        End If
    End Sub

    Private Sub RefreshTiles()
        For Each card In _cards
            card.RefreshPreview()
        Next
    End Sub

    Private Sub StopPreviews()
        WatchWheel(False)
        _timer.Stop()
        _feedback.Stop()
        For Each card In _cards
            card.StopCapture()
        Next
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing AndAlso Not _closed Then
            _closed = True
            WatchWheel(False)
            DetachHost()
            _timer.Dispose()
            _feedback.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

    Friend NotInheritable Class PreviewTile
        Inherits Control

        ' Limit simultaneous full-client transfers, including while paging.
        Private Shared ReadOnly Readers As New SemaphoreSlim(2)
        Friend ReadOnly Slot As Long
        Friend PointerBusy As Func(Of Long, Boolean)
        Private ReadOnly _pid As Integer
        Private ReadOnly _started As Long
        Private ReadOnly _hwnd As IntPtr
        Private _capture As BackgroundPixelCapture
        Private _pending As CancellationTokenSource
        Private _preview As Bitmap
        Private _frameSize As Size
        Private _aspect As Double = 4 / 3
        Private _singleLine As Boolean
        Friend Event AspectChanged As EventHandler
        Private _lastFrameAt As Long
        Private ReadOnly _input As PreviewInput
        Private _blocked, _armed, _opening As Boolean
        Private _feedbackUntil As Long
        Private _pointerUntil As Long
        Friend Event InputChanged As EventHandler
        Friend Event TargetSelectionChanged(slot As Long)
        Private _message As String = "Waiting for a frame"
        Private _name, _health, _map, _status As String
        Private _accent As Color

        Friend Sub New(game As GameOverview)
            Slot = game.Slot
            _pid = game.Window.Pid
            _started = game.Window.Started
            _hwnd = game.Window.Handle
            Dim client As NativeMethods.RECT
            If KeyPresserInput.IsValidTarget(_hwnd, _pid) AndAlso NativeMethods.GetClientRect(_hwnd, client) AndAlso
                client.Right > 0 AndAlso client.Bottom > 0 Then _aspect = client.Right / client.Bottom
            _input = New PreviewInput(game.Window)
            AccessibleDescription = "Click the image to control the game. Double-click to open its window."
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw Or ControlStyles.Selectable Or ControlStyles.StandardDoubleClick, True)
        End Sub

        Friend Function Matches(game As GameOverview) As Boolean
            Return Slot = game.Slot AndAlso _pid = game.Window.Pid AndAlso _started = game.Window.Started AndAlso _hwnd = game.Window.Handle
        End Function

        Friend Sub ShowInfo(game As GameOverview)
            _blocked = game.BlockPreviewInput
            If _blocked Then ReleaseInput()
            _name = If(String.IsNullOrWhiteSpace(game.Name) OrElse game.Name = $"Game {Slot}", $"Game {Slot}", $"{Slot} · {game.Name}")
            _health = If(game.Hp.HasValue, $"HP {game.Hp.Value}%", "HP —")
            _map = If(String.IsNullOrWhiteSpace(game.MapName), "—", game.MapName)
            _status = If(String.IsNullOrWhiteSpace(game.Alert), game.Status, game.Alert)
            _accent = If(game.Accent.IsEmpty, UiTheme.Muted, game.Accent)
            AccessibleName = $"{_name}, {_health}, {_map}, {_status}"
            Invalidate()
        End Sub

        Private Shared Function Fit(size As Size, area As Rectangle) As Rectangle
            Dim scale = Math.Min(area.Width / size.Width, area.Height / size.Height)
            Dim w = Math.Max(1, CInt(size.Width * scale)), h = Math.Max(1, CInt(size.Height * scale))
            Return New Rectangle(area.Left + (area.Width - w) \ 2, area.Top + (area.Height - h) \ 2, w, h)
        End Function

        Friend Shared Function Thumbnail(frame As GameTextReading, bounds As Size) As Bitmap
            If frame?.Pixels Is Nothing Then Return Nothing
            Dim original = frame.CapturedArea.Size
            Dim box As New Rectangle(0, 0, Math.Min(original.Width, bounds.Width), Math.Min(original.Height, bounds.Height))
            If box.Width <= 0 OrElse box.Height <= 0 OrElse frame.Pixels.Length <> CLng(original.Width) * original.Height Then Return Nothing
            ' Borrow the input buffer only during scaling. Retain just the
            ' thumbnail, without allocating a second full-size client image.
            Dim pin = GCHandle.Alloc(frame.Pixels, GCHandleType.Pinned)
            Try
                Using source As New Bitmap(original.Width, original.Height, original.Width * 4, Imaging.PixelFormat.Format32bppRgb, pin.AddrOfPinnedObject())
                    Return New Bitmap(source, Fit(original, box).Size)
                End Using
            Finally
                pin.Free()
            End Try
        End Function

        Private Function ReadFrame(source As BackgroundPixelCapture, bounds As Size, token As CancellationToken) As (Image As Bitmap, Message As String, Client As Size)
            Dim client As NativeMethods.RECT
            If Not KeyPresserInput.IsValidTarget(_hwnd, _pid) OrElse Not NativeMethods.GetClientRect(_hwnd, client) Then Return (Nothing, "Window unavailable", Size.Empty)
            If NativeMethods.IsIconic(_hwnd) Then Return (Nothing, "Minimized", Size.Empty)
            Dim box As New Rectangle(0, 0, client.Right, client.Bottom)
            If box.Width < 1 OrElse box.Height < 1 OrElse CLng(box.Width) * box.Height > 2048L * 1024 Then Return (Nothing, "Preview unavailable", Size.Empty)
            Dim frame = source.ReadRegion(box)
            ' Opening the native capture session precedes its first frame.
            ' Give it one short retry instead of waiting an entire refresh.
            If frame.Pixels Is Nothing AndAlso Not token.WaitHandle.WaitOne(80) Then frame = source.ReadRegion(box)
            If token.IsCancellationRequested OrElse frame.ClientSize <> box.Size Then Return (Nothing, "Waiting for a frame", Size.Empty)
            If frame.Pixels Is Nothing AndAlso frame.Status <> "Waiting for a readable game frame." Then Return (Nothing, "Preview unavailable", Size.Empty)
            Return (Thumbnail(frame, bounds), "Waiting for a frame", box.Size)
        End Function

        Friend Async Sub RefreshPreview()
            If _pending IsNot Nothing OrElse IsDisposed OrElse _hwnd = IntPtr.Zero Then Return
            If _capture Is Nothing Then _capture = New BackgroundPixelCapture(_hwnd, _pid)
            Dim source = _capture, bounds = ViewBounds.Size
            _pending = New CancellationTokenSource()
            Dim token = _pending.Token
            Try
                Await Readers.WaitAsync(token)
                Try
                    Dim result = Await Task.Run(Function() ReadFrame(source, bounds, token), token)
                    If token.IsCancellationRequested Then
                        result.Image?.Dispose()
                    ElseIf result.Image IsNot Nothing OrElse Not KeepLastFrame(result.Client) Then
                        SetPreview(result.Image, result.Message, result.Client)
                    End If
                Finally
                    Readers.Release()
                End Try
            Catch ex As OperationCanceledException When token.IsCancellationRequested
            Catch ex As Exception
                If Not token.IsCancellationRequested Then SetPreview(Nothing, "Preview unavailable")
            Finally
                If token.IsCancellationRequested Then source.Dispose()
                _pending.Dispose()
                _pending = Nothing
            End Try
        End Sub

        ' Windows can stop producing frames when a covered surface is unchanged.
        ' A poll without new pixels is not a button-up. Actual errors, resize,
        ' minimize and loss of the original receiver still cancel the gesture.
        Private Function KeepLastFrame(size As Size) As Boolean
            Return _preview IsNot Nothing AndAlso size = _frameSize AndAlso
                (_input.Holding OrElse Environment.TickCount64 - _lastFrameAt < 1500) AndAlso _input.Ready(size)
        End Function

        Friend Sub SetPreview(image As Bitmap, Optional message As String = "Waiting for a frame", Optional frameSize As Size = Nothing)
            If image Is Nothing OrElse _frameSize <> frameSize Then ReleaseInput()
            _lastFrameAt = Environment.TickCount64
            _frameSize = frameSize
            _preview?.Dispose()
            _preview = image
            _message = message
            If image IsNot Nothing Then
                Dim source = If(frameSize.IsEmpty, image.Size, frameSize)
                Dim ratio = source.Width / source.Height
                If Math.Abs(_aspect - ratio) > 0.001 Then
                    _aspect = ratio
                    RaiseEvent AspectChanged(Me, EventArgs.Empty)
                End If
            End If
            Invalidate()
        End Sub

        Friend Sub StopCapture()
            If _pending IsNot Nothing Then
                _pending.Cancel()
            Else
                _capture?.Dispose()
            End If
            _capture = Nothing
            SetPreview(Nothing)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                StopCapture()
                _input.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub

        Friend ReadOnly Property Aspect As Double
            Get
                Return _aspect
            End Get
        End Property

        Friend Function CaptionHeight(singleLine As Boolean) As Integer
            Return If(singleLine, Font.Height, (Font.Height + 1) * 2) + Math.Max(4, DeviceDpi \ 16)
        End Function

        Friend Sub SetLayout(area As Rectangle, singleLine As Boolean)
            If _singleLine <> singleLine Then
                _singleLine = singleLine
                Invalidate()
            End If
            Bounds = area
        End Sub

        Private ReadOnly Property ViewBounds As Rectangle
            Get
                Return New Rectangle(2, 2, Math.Max(1, Width - 4), Math.Max(1, Height - CaptionHeight(_singleLine) - 4))
            End Get
        End Property

        Friend ReadOnly Property ImageBounds As Rectangle
            Get
                Return If(_preview Is Nothing, Rectangle.Empty, Fit(If(_frameSize.IsEmpty, _preview.Size, _frameSize), ViewBounds))
            End Get
        End Property

        Friend ReadOnly Property Controlling As Boolean
            Get
                Return _armed AndAlso Focused
            End Get
        End Property

        Friend ReadOnly Property NeedsFeedback As Boolean
            Get
                Return _input.Holding OrElse Environment.TickCount64 < _feedbackUntil
            End Get
        End Property

        Friend ReadOnly Property UsingPointer As Boolean
            Get
                Return Controlling OrElse NeedsFeedback OrElse _opening OrElse Environment.TickCount64 < _pointerUntil
            End Get
        End Property

        Private Sub RequestFeedback()
            Dim idle = Environment.TickCount64 >= _feedbackUntil
            _feedbackUntil = Environment.TickCount64 + 1200
            If idle Then RaiseEvent InputChanged(Me, EventArgs.Empty)
        End Sub

        Friend Sub ReleaseInput()
            _opening = False
            _feedbackUntil = 0
            _pointerUntil = 0
            _input.ReleaseAll()
            If IsHandleCreated AndAlso Capture Then Capture = False
            If Not _armed Then Return
            _armed = False
            Invalidate()
            RaiseEvent InputChanged(Me, EventArgs.Empty)
        End Sub

        Protected Overrides Sub OnLostFocus(e As EventArgs)
            ReleaseInput()
            MyBase.OnLostFocus(e)
        End Sub

        Protected Overrides Sub OnVisibleChanged(e As EventArgs)
            If Not Visible Then ReleaseInput()
            MyBase.OnVisibleChanged(e)
        End Sub

        Protected Overrides Sub OnMouseCaptureChanged(e As EventArgs)
            If Not Capture AndAlso (_opening OrElse _input.Dragging) Then ReleaseInput()
            MyBase.OnMouseCaptureChanged(e)
        End Sub

        Protected Overrides Sub OnHandleDestroyed(e As EventArgs)
            ReleaseInput()
            MyBase.OnHandleDestroyed(e)
        End Sub

        Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
            If Controlling AndAlso (keyData And Keys.Alt) = 0 AndAlso keyData <> (Keys.Control Or Keys.Tab) Then Return True
            Return MyBase.IsInputKey(keyData)
        End Function

        Friend Shared Function MessagePoint(lp As IntPtr) As Drawing.Point
            Dim bits = lp.ToInt64()
            Return New Drawing.Point(CInt((bits And &HFFFFL) Xor &H8000L) - &H8000,
                             CInt(((bits >> 16) And &HFFFFL) Xor &H8000L) - &H8000)
        End Function

        Friend Sub ForwardPointer(msg As Integer, wp As IntPtr, local As Drawing.Point)
            ' A drag can begin and end between dashboard refreshes.
            If PointerBusy IsNot Nothing AndAlso PointerBusy(Slot) Then Return
            Dim image = ImageBounds
            Dim inside = image.Contains(local)
            Dim down = msg = PreviewInput.LeftDown OrElse msg = PreviewInput.RightDown OrElse msg = PreviewInput.MiddleDown
            Dim wheel = msg = PreviewInput.Wheel OrElse msg = PreviewInput.HorizontalWheel
            If msg = PreviewInput.MouseMove Then Cursor = If(inside AndAlso Not _blocked, Cursors.Cross, Cursors.Hand)
            ' Clicking a different tile must disarm the previous one, even
            ' when the new click lands on a margin or an unavailable frame.
            If down AndAlso Not Focused AndAlso Not Focus() Then Return
            If Not inside AndAlso (Not _input.Dragging OrElse down OrElse wheel) Then
                If down AndAlso Not _input.Dragging Then ReleaseInput()
                Return
            End If
            If _blocked OrElse Not Visible OrElse _preview Is Nothing OrElse Not _input.Ready(_frameSize) Then
                ReleaseInput()
                Return
            End If
            Dim point = PreviewInput.MapPoint(local, image, _frameSize)
            If Not _input.Pointer(msg, wp, point) Then
                If _input.Dragging Then ReleaseInput()
                Return
            End If
            If down Then
                If msg = PreviewInput.LeftDown OrElse msg = PreviewInput.RightDown Then RaiseEvent TargetSelectionChanged(Slot)
                _armed = True
                Capture = True
                Invalidate()
                RaiseEvent InputChanged(Me, EventArgs.Empty)
            ElseIf Not _input.Dragging AndAlso Capture Then
                Capture = False
            End If
            If msg = PreviewInput.MouseMove Then
                _pointerUntil = Environment.TickCount64 + 1200
            Else
                RequestFeedback()
            End If
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            Select Case m.Msg
                Case PreviewInput.LeftDouble
                    ' The first click has already reached the game. The second
                    ' opens its window on release without sending another press.
                    ReleaseInput()
                    _opening = True
                    Capture = True
                    Return
                Case PreviewInput.MouseMove To PreviewInput.MiddleDouble
                    Dim location = MessagePoint(m.LParam)
                    If _opening Then
                        If m.Msg = PreviewInput.LeftUp Then
                            _opening = False
                            Capture = False
                            If ClientRectangle.Contains(location) Then OnDoubleClick(EventArgs.Empty)
                        End If
                        Return
                    End If
                    Dim id = m.Msg
                    If id = PreviewInput.RightDouble Then id = PreviewInput.RightDown
                    If id = PreviewInput.MiddleDouble Then id = PreviewInput.MiddleDown
                    ForwardPointer(id, m.WParam, location)
                    Return
                Case PreviewInput.Wheel, PreviewInput.HorizontalWheel
                    ForwardPointer(m.Msg, m.WParam, PointToClient(MessagePoint(m.LParam)))
                    Return
                Case NativeMethods.WM_KEYDOWN
                    Dim key = m.WParam.ToInt32()
                    If Controlling AndAlso key <> Keys.F8 AndAlso key <> Keys.F10 AndAlso key <> Keys.LWin AndAlso key <> Keys.RWin Then
                        If _blocked OrElse Not _input.Ready(_frameSize) Then
                            ReleaseInput()
                        ElseIf _input.KeyDown(key, m.LParam) Then
                            If key = Keys.E Then RaiseEvent TargetSelectionChanged(Slot)
                            RequestFeedback()
                        End If
                        Return
                    End If
                Case NativeMethods.WM_KEYUP, &H105 ' WM_SYSKEYUP after switching modifiers
                    _input.KeyUp(m.WParam.ToInt32())
                    If Controlling Then RequestFeedback()
                Case &H102 ' WM_CHAR is translated by the receiving game's message loop.
                    If Controlling Then Return
                Case &H1F ' WM_CANCELMODE
                    ReleaseInput()
            End Select
            MyBase.WndProc(m)
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Const flags As TextFormatFlags = TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix
            Dim g = e.Graphics
            g.Clear(UiTheme.Surface)
            If Width < 12 OrElse Height < 12 Then Return
            Dim line = Font.Height + 1, pad = Math.Max(5, DeviceDpi \ 14)
            Dim view = ViewBounds
            Using fill As New SolidBrush(UiTheme.Canvas)
                g.FillRectangle(fill, view)
            End Using
            If _preview Is Nothing Then
                TextRenderer.DrawText(g, _message, Font, view, UiTheme.Muted, flags Or TextFormatFlags.HorizontalCenter)
            Else
                g.InterpolationMode = InterpolationMode.Bilinear
                g.DrawImage(_preview, ImageBounds)
            End If
            Dim space = Math.Max(2, Width - 2 * pad)
            Dim hpWidth = Math.Min(space \ 2, TextRenderer.MeasureText(g, _health, Font).Width + 2)
            Dim y = view.Bottom + (CaptionHeight(_singleLine) - If(_singleLine, line, line * 2)) \ 2
            If _singleLine Then
                Dim remaining = space - hpWidth - 3 * pad
                Dim nameWidth = remaining * 45 \ 100, mapWidth = remaining \ 4
                Dim mapX = pad * 2 + nameWidth, hpX = mapX + mapWidth + pad
                TextRenderer.DrawText(g, _name, Font, New Rectangle(pad, y, nameWidth, line), UiTheme.Text, flags)
                TextRenderer.DrawText(g, _map, Font, New Rectangle(mapX, y, mapWidth, line), UiTheme.Muted, flags)
                TextRenderer.DrawText(g, _health, Font, New Rectangle(hpX, y, hpWidth, line), UiTheme.Text, flags)
                TextRenderer.DrawText(g, _status, Font, New Rectangle(hpX + hpWidth + pad, y, remaining - nameWidth - mapWidth, line), _accent, flags Or TextFormatFlags.Right)
            Else
                TextRenderer.DrawText(g, _name, Font, New Rectangle(pad, y, space - hpWidth, line), UiTheme.Text, flags)
                TextRenderer.DrawText(g, _health, Font, New Rectangle(Width - pad - hpWidth, y, hpWidth, line), UiTheme.Text, flags Or TextFormatFlags.Right)
                Dim mapWidth = Math.Min(space \ 2, TextRenderer.MeasureText(g, _map, Font).Width + 4)
                TextRenderer.DrawText(g, _map, Font, New Rectangle(pad, y + line, mapWidth, line), UiTheme.Muted, flags)
                TextRenderer.DrawText(g, _status, Font, New Rectangle(pad + mapWidth, y + line, space - mapWidth, line), _accent, flags Or TextFormatFlags.Right)
            End If
            Using border As New Pen(_accent, 2)
                g.DrawRectangle(border, 1, 1, Width - 2, Height - 2)
            End Using
            If Controlling Then
                Dim image = ImageBounds
                g.DrawRectangle(Pens.White, image.Left - 1, image.Top - 1, image.Width + 1, image.Height + 1)
            ElseIf Focused Then
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -1, -1), UiTheme.Text, UiTheme.Surface)
            End If
        End Sub
    End Class
End Class
