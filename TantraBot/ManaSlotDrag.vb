Imports DragPoint = System.Drawing.Point

Friend NotInheritable Class ManaSlotDrag
    Private Sub New()
    End Sub

    Private Shared Function OnGameSurface(hwnd As IntPtr, pid As Integer, location As DragPoint) As Boolean
        Dim p As New NativeMethods.POINT With {.X = location.X, .Y = location.Y}
        Return KeyPresserInput.MouseReceiver(hwnd, pid, p) = hwnd
    End Function

    Friend Shared Async Function TryDragAsync(window As LauncherWindowNumbering.NumberedLauncher,
                                               source As DragPoint, destination As DragPoint,
                                               ready As Func(Of Boolean), Optional onButtonDown As Action = Nothing) As Task(Of Boolean)
        Dim client As New Rectangle(DragPoint.Empty, MapNavigator.GameSize)
        If window Is Nothing OrElse ready Is Nothing OrElse source = destination OrElse
            Not client.Contains(source) OrElse Not client.Contains(destination) Then Return False

        Dim hwnd = window.Handle, pid = window.Pid, started = window.Started
        Dim deadline = Environment.TickCount64 + 1500
        Using drag As New PreviewInput(window)
            Dim canSend As Func(Of Boolean) =
                Function() ready() AndAlso Environment.TickCount64 <= deadline AndAlso
                    window.Handle = hwnd AndAlso window.Pid = pid AndAlso window.Started = started AndAlso
                    drag.Ready(client.Size) AndAlso KeyPresserInput.BackgroundReceiver(hwnd, pid) = hwnd AndAlso
                    OnGameSurface(hwnd, pid, source) AndAlso OnGameSurface(hwnd, pid, destination)
            Try
                If Not canSend() OrElse Not drag.Pointer(PreviewInput.MouseMove, IntPtr.Zero, source) Then Return False
                Await Task.Delay(60)
                If Not canSend() OrElse Not drag.Pointer(PreviewInput.LeftDown, IntPtr.Zero, source) Then Return False
                onButtonDown?.Invoke()
                Const steps As Integer = 7
                For part = 1 To steps
                    Await Task.Delay(If(part = 1, 80, 40))
                    Dim p As New DragPoint(source.X + (destination.X - source.X) * part \ steps,
                                           source.Y + (destination.Y - source.Y) * part \ steps)
                    If Not canSend() OrElse Not drag.Pointer(PreviewInput.MouseMove, IntPtr.Zero, p) Then Return False
                Next
                Await Task.Delay(80)
                Return canSend() AndAlso drag.Pointer(PreviewInput.LeftUp, IntPtr.Zero, destination)
            Catch ex As Exception When TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is OperationCanceledException
                Return False
            Finally
                If drag.Dragging Then
                    ' Never finish an interrupted drag at a point over the world.
                    ' PreviewInput pins cleanup to the original process and receiver.
                    If drag.Ready(client.Size) Then drag.Pointer(PreviewInput.MouseMove, IntPtr.Zero, source)
                    drag.Pointer(PreviewInput.LeftUp, IntPtr.Zero, source)
                End If
            End Try
        End Using
    End Function
End Class
