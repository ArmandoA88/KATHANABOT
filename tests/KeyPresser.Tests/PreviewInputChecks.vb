Imports System.Diagnostics
Imports System.Drawing
Imports System.Windows.Forms
Imports TantraBot
Imports Tile = TantraBot.LivePreviewPage.PreviewTile

Friend Module PreviewInputChecks
    Private Const MoveMouse As Integer = &H200, Wheel As Integer = &H20A

    Private Class Offscreen
        Inherits Form

        Public Sub New(x As Integer, size As Size)
            ShowInTaskbar = False
            StartPosition = FormStartPosition.Manual
            Location = New Point(x, -20000)
            AutoScaleMode = AutoScaleMode.None
            FormBorderStyle = FormBorderStyle.None
            ClientSize = size
        End Sub

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property
    End Class

    Private NotInheritable Class Receiver
        Inherits Offscreen
        Public ReadOnly Received As New List(Of Message)

        Public Sub New(x As Integer)
            MyBase.New(x, New Size(1024, 768))
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            If (m.Msg >= MoveMouse AndAlso m.Msg <= Wheel) OrElse m.Msg = NativeMethods.WM_KEYDOWN OrElse m.Msg = NativeMethods.WM_KEYUP Then
                Received.Add(m)
                Return
            End If
            MyBase.WndProc(m)
        End Sub
    End Class

    Private Function MakeTile(target As Receiver, slot As Long, self As Process) As Tile
        Dim game As New GameOverview With {.Slot = slot, .Name = $"Probe{slot}", .Window = New LauncherWindowNumbering.NumberedLauncher With {
            .Number = slot, .Handle = target.Handle, .Pid = self.Id, .Started = self.StartTime.ToUniversalTime().Ticks}}
        Dim card As New Tile(game) With {.Size = New Size(540, 380)}
        card.ShowInfo(game)
        card.SetPreview(New Bitmap(320, 240), frameSize:=target.ClientSize)
        Return card
    End Function

    Private Sub Pointer(card As Tile, id As Integer, flags As Integer, p As Point)
        If id = Wheel Then p = card.PointToScreen(p)
        NativeMethods.SendMessage(card.Handle, id, New IntPtr(flags), New IntPtr((p.Y << 16) Or (p.X And &HFFFF)))
    End Sub

    Private Function SignedWord(value As Long) As Integer
        Return CInt((value And &HFFFFL) Xor &H8000L) - &H8000
    End Function

    Private Function AtPoint(message As Message, target As Receiver, image As Rectangle, local As Point) As Boolean
        Dim p As New Point(SignedWord(message.LParam.ToInt64()), SignedWord(message.LParam.ToInt64() >> 16))
        If message.Msg = Wheel Then p = target.PointToClient(p)
        Dim x = (local.X - image.X) * target.ClientSize.Width / image.Width
        Dim y = (local.Y - image.Y) * target.ClientSize.Height / image.Height
        Return Math.Abs(p.X - x) <= 2 AndAlso Math.Abs(p.Y - y) <= 2
    End Function

    Friend Sub Run(check As Action(Of Boolean, String))
        Using self = Process.GetCurrentProcess(), first As New Receiver(-18000), second As New Receiver(-15000),
              host As New Offscreen(-22000, New Size(1080, 380))
            first.Show()
            second.Show()
            Dim a = MakeTile(first, 1, self), b = MakeTile(second, 2, self)
            Dim selections As New List(Of Long)
            AddHandler a.TargetSelectionChanged, Sub(slot) selections.Add(slot)
            AddHandler b.TargetSelectionChanged, Sub(slot) selections.Add(slot)
            b.Left = a.Right
            host.Controls.AddRange({a, b})
            host.Show()
            a.Focus()
            Application.DoEvents()
            first.Received.Clear()
            second.Received.Clear()
            Dim box = a.ImageBounds
            Dim origin As New Point(box.X + box.Width \ 4, box.Y + box.Height \ 3)
            Dim finish As New Point(box.X + 3 * box.Width \ 4, box.Y + 2 * box.Height \ 3)
            Dim busy = True
            a.PointerBusy = Function(slot) busy AndAlso slot = 1
            Pointer(a, MoveMouse, 0, origin)
            Pointer(a, &H201, 1, origin)
            Pointer(a, &H202, 0, origin)
            Pointer(a, Wheel, 120 << 16, origin)
            Application.DoEvents()
            check(first.Received.Count = 0 AndAlso Not a.Capture AndAlso Not a.Controlling,
                  "Preview input cannot interrupt a mana drag between dashboard updates")
            busy = False
            For Each margin In {New Point(box.Left \ 2, origin.Y), New Point(origin.X, a.Height - 5)}
                Pointer(a, MoveMouse, 0, margin)
                Pointer(a, &H201, 1, margin)
                Pointer(a, &H202, 0, margin)
                Pointer(a, Wheel, 120 << 16, margin)
            Next
            Application.DoEvents()
            check(box.Width > 0 AndAlso box.Left > 0 AndAlso first.Received.Count = 0 AndAlso Not a.Capture,
                  "Letterboxing and preview metadata never forward pointer input")
            For Each button In {(Down:=&H201, Mask:=1, Label:="left"), (Down:=&H204, Mask:=2, Label:="right"), (Down:=&H207, Mask:=16, Label:="middle")}
                first.Received.Clear()
                Pointer(a, button.Down, button.Mask, origin)
                Dim captured = a.Capture
                Pointer(a, MoveMouse, button.Mask, finish)
                Pointer(a, button.Down + 1, 0, finish)
                Application.DoEvents()
                Dim events = first.Received
                Dim down = events.FindIndex(Function(m) m.Msg = button.Down)
                Dim drag = events.FindIndex(Function(m) m.Msg = MoveMouse AndAlso (m.WParam.ToInt64() And button.Mask) <> 0)
                Dim release = events.FindIndex(Function(m) m.Msg = button.Down + 1)
                check(captured AndAlso Not a.Capture AndAlso down >= 0 AndAlso drag > down AndAlso release > drag AndAlso
                      (events(down).WParam.ToInt64() And button.Mask) <> 0 AndAlso (events(release).WParam.ToInt64() And button.Mask) = 0 AndAlso
                      AtPoint(events(down), first, box, origin) AndAlso AtPoint(events(drag), first, box, finish) AndAlso
                      AtPoint(events(release), first, box, finish),
                      $"The {button.Label} button captures, drags and releases at scaled game-client coordinates")
            Next
            first.Received.Clear()
            For Each delta In {120, -120}
                Pointer(a, Wheel, delta << 16, origin)
                Application.DoEvents()
                Dim wheelEvents = first.Received.Where(Function(m) m.Msg = Wheel).ToArray()
                check(wheelEvents.Length = 1 AndAlso SignedWord(wheelEvents(0).WParam.ToInt64() >> 16) = delta AndAlso
                      AtPoint(wheelEvents(0), first, box, origin), $"Wheel delta {delta} reaches the matching point in receiver screen coordinates")
                first.Received.Clear()
            Next
            a.Focus()
            NativeMethods.SendMessage(a.Handle, NativeMethods.WM_KEYDOWN, New IntPtr(CInt(Keys.W)), New IntPtr(&H110001))
            Application.DoEvents()
            check(a.Focused AndAlso first.Received.Count = 1 AndAlso first.Received(0).Msg = NativeMethods.WM_KEYDOWN AndAlso
                  first.Received(0).WParam.ToInt32() = CInt(Keys.W), "A focused tile keeps W held until release")
            NativeMethods.SendMessage(a.Handle, NativeMethods.WM_KEYUP, New IntPtr(CInt(Keys.W)), New IntPtr(&HC0110001))
            NativeMethods.SendMessage(a.Handle, NativeMethods.WM_KEYDOWN, New IntPtr(CInt(Keys.A)), New IntPtr(&H1E0001))
            b.Focus()
            Application.DoEvents()
            check(b.Focused AndAlso first.Received.Select(Function(m) m.Msg).SequenceEqual({&H100, &H101, &H100, &H101}) AndAlso
                  first.Received.Select(Function(m) m.WParam.ToInt32()).SequenceEqual({CInt(Keys.W), CInt(Keys.W), CInt(Keys.A), CInt(Keys.A)}) AndAlso
                  second.Received.Count = 0, "Key-up and focus loss release only the original game's held keys without leaking any input")
            first.Received.Clear()
            Pointer(b, &H201, 1, origin)
            Pointer(b, &H202, 0, origin)
            Application.DoEvents()
            second.Received.Clear()
            NativeMethods.SendMessage(b.Handle, NativeMethods.WM_KEYDOWN, New IntPtr(CInt(Keys.D)), New IntPtr(&H200001))
            NativeMethods.SendMessage(b.Handle, NativeMethods.WM_KEYUP, New IntPtr(CInt(Keys.D)), New IntPtr(&HC0200001))
            Application.DoEvents()
            check(first.Received.Count = 0 AndAlso second.Received.Select(Function(m) m.Msg).SequenceEqual({&H100, &H101}) AndAlso
                  second.Received.All(Function(m) m.WParam.ToInt32() = CInt(Keys.D)), "A new key pair goes only to the newly focused tile")
            NativeMethods.SendMessage(b.Handle, NativeMethods.WM_KEYDOWN, New IntPtr(CInt(Keys.E)), New IntPtr(&H120001))
            NativeMethods.SendMessage(b.Handle, NativeMethods.WM_KEYUP, New IntPtr(CInt(Keys.E)), New IntPtr(&HC0120001))
            Application.DoEvents()
            check(selections.SequenceEqual({1L, 1L, 2L, 2L}), "Only forwarded left and right clicks and E invalidate that character's target evidence")

            second.Received.Clear()
            NativeMethods.SendMessage(b.Handle, NativeMethods.WM_KEYDOWN, New IntPtr(CInt(Keys.A)), New IntPtr(&H401E0001))
            For Each key In {Keys.F8, Keys.F10}
                NativeMethods.SendMessage(b.Handle, NativeMethods.WM_KEYDOWN, New IntPtr(CInt(key)), New IntPtr(1))
                NativeMethods.SendMessage(b.Handle, NativeMethods.WM_KEYUP, New IntPtr(CInt(key)), New IntPtr(&HC0000001))
            Next
            Application.DoEvents()
            check(second.Received.Count = 0, "An inherited key repeat and NeoBot hotkeys are never sent to the game")

            Pointer(b, &H204, 2, origin)
            Pointer(b, MoveMouse, 2, New Point(-40, b.Height + 12))
            Pointer(b, &H205, 0, New Point(-40, b.Height + 12))
            Application.DoEvents()
            Dim corner = second.Received.Last()
            check(corner.Msg = &H205 AndAlso SignedWord(corner.LParam.ToInt64()) = 0 AndAlso
                  SignedWord(corner.LParam.ToInt64() >> 16) = second.ClientSize.Height - 1 AndAlso first.Received.Count = 0,
                  "Dragging outside the image still releases at the edge of the original game")

            second.Received.Clear()
            Pointer(b, &H201, 1, origin)
            NativeMethods.SendMessage(b.Handle, NativeMethods.WM_KEYDOWN, New IntPtr(CInt(Keys.Space)), New IntPtr(&H390001))
            b.Capture = False
            Application.DoEvents()
            check(second.Received.Select(Function(m) m.Msg).SequenceEqual({&H201, &H100, &H202, &H101}) AndAlso Not b.Controlling,
                  "Losing mouse capture releases the held click and Space without opening a game")

            second.Received.Clear()
            Pointer(b, &H201, 1, origin)
            second.ClientSize = New Size(800, 600)
            Pointer(b, MoveMouse, 1, finish)
            Pointer(b, &H202, 0, finish)
            Pointer(b, &H201, 1, origin)
            Pointer(b, &H202, 0, origin)
            Application.DoEvents()
            check(second.Received.Select(Function(m) m.Msg).SequenceEqual({&H201, &H202}) AndAlso Not b.Capture,
                  "A resized game releases the original drag and rejects clicks against the stale frame")

            second.Received.Clear()
            b.SetPreview(New Bitmap(160, 120), frameSize:=second.ClientSize)
            Dim opened As Integer
            AddHandler b.DoubleClick, Sub() opened += 1
            Pointer(b, &H201, 1, origin)
            Pointer(b, &H202, 0, origin)
            Pointer(b, &H203, 1, origin)
            Pointer(b, &H202, 0, origin)
            Application.DoEvents()
            check(second.Received.Select(Function(m) m.Msg).SequenceEqual({&H201, &H202}) AndAlso opened = 1 AndAlso Not b.Controlling,
                  "A double-click opens once and the second click sends no game action")
            second.Received.Clear()
            b.ShowInfo(New GameOverview With {.Slot = 2, .Status = "Logging in", .BlockPreviewInput = True})
            Pointer(b, &H201, 1, origin)
            Pointer(b, &H202, 0, origin)
            Pointer(b, Wheel, -120 << 16, origin)
            Application.DoEvents()
            check(second.Received.Count = 0 AndAlso Not b.Controlling, "Automatic login excludes preview input")
            Dim stale As New GameOverview With {.Slot = 3, .Window = New LauncherWindowNumbering.NumberedLauncher With {
                .Number = 3, .Handle = first.Handle, .Pid = self.Id, .Started = self.StartTime.ToUniversalTime().Ticks - 1}}
            Using oldCard As New Tile(stale) With {.Bounds = a.Bounds}
                host.Controls.Add(oldCard)
                oldCard.SetPreview(New Bitmap(320, 240), frameSize:=first.ClientSize)
                Pointer(oldCard, &H201, 1, origin)
                Pointer(oldCard, &H202, 0, origin)
                Pointer(oldCard, Wheel, 120 << 16, origin)
                Application.DoEvents()
                check(Not oldCard.Controlling AndAlso first.Received.Count = 0, "A reused PID and handle with a different start time cannot receive input")
            End Using
        End Using
    End Sub
End Module
