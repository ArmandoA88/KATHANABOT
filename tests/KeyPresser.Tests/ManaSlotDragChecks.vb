Imports System.Drawing
Imports System.Windows.Forms
Imports TantraBot

Friend Module ManaSlotDragChecks
    Private ReadOnly Bottle As New Point(838, 214)
    Private ReadOnly Slot As New Point(20, 376)

    Private Class Receiver
        Inherits Form

        Friend ReadOnly Messages As New List(Of Message)

        Friend Sub New()
            ShowInTaskbar = False
            StartPosition = FormStartPosition.Manual
            Location = New Point(-20000, -20000)
            AutoScaleMode = AutoScaleMode.None
            FormBorderStyle = FormBorderStyle.None
            ClientSize = MapNavigator.GameSize
        End Sub

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg >= PreviewInput.MouseMove AndAlso m.Msg <= PreviewInput.Wheel Then
                Messages.Add(m)
                Return
            End If
            MyBase.WndProc(m)
        End Sub
    End Class

    Private Function Complete(action As Task(Of Boolean)) As Boolean
        Dim deadline = Environment.TickCount64 + 4000
        While Not action.IsCompleted
            If Environment.TickCount64 > deadline Then Throw New TimeoutException("Inventory drag timed out.")
            Application.DoEvents()
            Threading.Thread.Sleep(2)
        End While
        Application.DoEvents()
        Return action.GetAwaiter().GetResult()
    End Function

    Private Function AtPoint(m As Message, id As Integer, held As Boolean, location As Point) As Boolean
        Return m.Msg = id AndAlso m.WParam.ToInt32() = If(held, 1, 0) AndAlso
            New Point(m.LParam.ToInt32()) = location
    End Function

    Private Function IsDrag(messages As List(Of Message), destination As Point) As Boolean
        If messages.Count < 6 OrElse Not AtPoint(messages(0), PreviewInput.MouseMove, False, Bottle) OrElse
            Not AtPoint(messages(1), PreviewInput.LeftDown, True, Bottle) OrElse
            Not AtPoint(messages.Last(), PreviewInput.LeftUp, False, destination) Then Return False
        Dim previous = Bottle
        For Each m In messages.Skip(2).SkipLast(1)
            Dim p As New Point(m.LParam.ToInt32())
            If m.Msg <> PreviewInput.MouseMove OrElse m.WParam.ToInt32() <> 1 OrElse
                p.X >= previous.X OrElse Math.Abs(destination.Y - p.Y) >= Math.Abs(destination.Y - previous.Y) Then Return False
            previous = p
        Next
        Return previous = destination
    End Function

    Friend Sub Run(check As Action(Of Boolean, String))
        Using process = Diagnostics.Process.GetCurrentProcess(), game As New Receiver(), other As New Receiver()
            game.Show()
            other.Show()
            Application.DoEvents()
            Dim window As New LauncherWindowNumbering.NumberedLauncher With {
                .Handle = game.Handle, .Pid = process.Id, .Started = process.StartTime.ToUniversalTime().Ticks}
            Dim messages = game.Messages
            Dim send As Func(Of Func(Of Boolean), Boolean) =
                Function(ready) Complete(ManaSlotDrag.TryDragAsync(window, Bottle, Slot, ready))
            window.Started -= 1
            Dim stale = send(Function() True)
            window.Started += 1
            Dim outside = Complete(ManaSlotDrag.TryDragAsync(window, Bottle, New Point(-1, 100), Function() True))
            check(Not stale AndAlso Not outside AndAlso Not send(Function() False) AndAlso messages.Count = 0,
                  "Mana drag rejects stale windows, invalid points and unverified characters before sending input")

            Dim sent = send(Function() True)
            check(sent AndAlso IsDrag(messages, Slot) AndAlso NativeMethods.GetForegroundWindow() <> game.Handle,
                  "The covered game receives one held left drag from the mana bottle to slot 10 without activation")

            messages.Clear()
            Dim hpSlot = ManaSlotReader.DestinationFor(1)
            Dim hpSent = Complete(ManaSlotDrag.TryDragAsync(window, Bottle, hpSlot, Function() True))
            check(hpSent AndAlso IsDrag(messages, New Point(21, 34)) AndAlso NativeMethods.GetForegroundWindow() <> game.Handle,
                  "A covered game receives the red potion drag on slot 1 without activation")

            messages.Clear()
            Dim stopped = send(Function() messages.Count < 3)
            check(Not stopped AndAlso messages.Count = 5 AndAlso AtPoint(messages(3), PreviewInput.MouseMove, True, Bottle) AndAlso
                  AtPoint(messages(4), PreviewInput.LeftUp, False, Bottle),
                  "Stopping over the game world returns the held bottle to its source before release")

            messages.Clear()
            Dim changed = send(Function()
                                   If messages.Count >= 3 Then window.Handle = other.Handle
                                   Return True
                               End Function)
            check(Not changed AndAlso messages.Count >= 3 AndAlso AtPoint(messages.Last(), PreviewInput.LeftUp, False, Bottle) AndAlso
                  other.Messages.Count = 0, "A replacement window never inherits a pending mana drop")

            messages.Clear()
            window.Handle = game.Handle
            Dim closed = send(Function()
                                  If messages.Count >= 3 Then game.Close()
                                  Return True
                              End Function)
            check(Not closed AndAlso game.IsDisposed AndAlso other.Messages.Count = 0,
                  "Closing the original game cancels the mana drag without input to another window")
        End Using
    End Sub
End Module
