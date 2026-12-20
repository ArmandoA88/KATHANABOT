Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class MapNavigator
    Private _routeCameraPending As Boolean
    Private _cameraReleasedAt As Long
    Private _cameraDrag As PreviewInput
    Private _zoomNotchesRemaining As Integer
    Private Const CameraStartY As Integer = 96
    Private Const CameraTravel As Integer = 400
    Private Const ZoomInNotches As Integer = 32
    ' Leave more ground visible around the character for the first movement click.
    Private Const ZoomOutNotches As Integer = 8

    Private Shared Function CameraColumn(sample As NavigationReading) As Integer?
        ' Stay above chat and away from the side hotbars. Check the entire
        ' stroke, since the map and status panel can be moved by the player.
        For offset = 64 To 384 Step 16
            For Each x In {GameSize.Width \ 2 - offset, GameSize.Width \ 2 + offset}
                Dim strip As New Rectangle(x - 4, CameraStartY, 9, CameraTravel + 1)
                If Not sample.MapPanel.IntersectsWith(strip) AndAlso Not sample.HudPanel.IntersectsWith(strip) AndAlso
                    Not sample.Inventory.IntersectsWith(strip) AndAlso Not sample.NoticePanels.Any(Function(p) p.IntersectsWith(strip)) Then Return x
            Next
        Next
        Return Nothing
    End Function

    Private Function CameraReady(sample As NavigationReading, current As MapPoint, generation As Integer) As Boolean
        If generation <> _generation Then Return False
        If ReadyForRouteDrag(sample, current, _playbackOwner) AndAlso
            sample.MapPanelVisible AndAlso Not sample.OtherPanelOpen AndAlso sample.Portal = PortalView.None AndAlso
            NativeMethods.IsWindowEnabled(_window.Handle) AndAlso Not NativeMethods.IsHungAppWindow(_window.Handle) Then Return True
        RouteStatus(If(_routeCameraPending, "Camera tilt paused. ", "Camera zoom paused. ") & RouteInputWait(sample))
        Return False
    End Function

    Private Async Function TiltRouteCamera(sample As NavigationReading, current As MapPoint) As Task
        Dim generation = _generation
        Dim ready As Func(Of Boolean) = Function() _routeCameraPending AndAlso CameraReady(sample, current, generation)
        If Not ready() Then Return
        Dim x = CameraColumn(sample)
        If Not x.HasValue Then
            RouteStatus("Camera blocked. Move the panels to leave room for a downward drag.")
            Return
        End If

        ' Use the same per-window right-button capture as the live preview.
        ' A fixed X changes pitch without turning the character's view.
        Const travelMs As Integer = 450
        Dim point As New MapPoint(x.Value, CameraStartY)
        RouteStatus("Tilting the camera to the overhead view.")
        Using drag As New PreviewInput(_window)
            _cameraDrag = drag
            Try
                If Not drag.Pointer(PreviewInput.MouseMove, IntPtr.Zero, point) Then
                    Halt("Could not position the mouse for the camera drag.")
                    Return
                End If
                Await Task.Delay(60)
                If Not ready() Then Return
                If Not drag.Pointer(PreviewInput.RightDown, IntPtr.Zero, point) Then
                    Halt("The game did not accept the camera drag.")
                    Return
                End If
                ' A busy UI may take several frames to resume an await. Use
                ' elapsed time so the stroke still fits a fresh map reading,
                ' but keep at least four distinct moves for the game to sample.
                Dim started = Environment.TickCount64
                Do
                    Await Task.Delay(45)
                    If Not ready() Then Return
                    Dim elapsed = Math.Min(travelMs, Environment.TickCount64 - started)
                    Dim y = CameraStartY + CInt(CameraTravel * elapsed \ travelMs)
                    point.Y = Math.Min(y, point.Y + CameraTravel \ 4)
                    If Not drag.Pointer(PreviewInput.MouseMove, IntPtr.Zero, point) Then
                        Halt("The game window changed during the camera drag.")
                        Return
                    End If
                Loop Until point.Y = CameraStartY + CameraTravel
                Await Task.Delay(60)
                If Not ready() Then Return
                If Not drag.Pointer(PreviewInput.RightUp, IntPtr.Zero, point) Then
                    Halt("Could not release the camera drag.")
                    Return
                End If
                _cameraReleasedAt = Environment.TickCount64
                _routeCameraPending = False
                If _walkingFarm IsNot Nothing Then
                    _zoomNotchesRemaining = ZoomInNotches + ZoomOutNotches
                    RouteStatus("Camera tilted. Waiting for fresh X/Y before zooming.")
                Else
                    RouteStatus("Camera tilted. Waiting for fresh X/Y before walking.")
                End If
            Finally
                ' Dispose releases any interrupted drag at its last posted point.
                _cameraDrag = Nothing
            End Try
        End Using
    End Function

    Private Async Function ZoomFarmCamera(sample As NavigationReading, current As MapPoint) As Task
        Dim generation = _generation
        If Not CameraReady(sample, current, generation) Then Return
        Dim x = CameraColumn(sample)
        If Not x.HasValue Then
            RouteStatus("Camera zoom blocked. Move panels away from the center of the game.")
            Return
        End If
        Dim point As New MapPoint(x.Value, CameraStartY + CameraTravel)
        ' The game has no numeric zoom readout. Scroll toward the near limit
        ' first so repeated routes do not keep moving the view farther out.
        ' Keep batches short enough to recheck the HUD and map between them.
        Using wheel As New PreviewInput(_window)
            For notch = 1 To 16
                If Not CameraReady(sample, current, generation) Then Return
                Dim inward = _zoomNotchesRemaining > ZoomOutNotches
                If notch = 1 OrElse _zoomNotchesRemaining = ZoomOutNotches Then
                    RouteStatus(If(inward, $"Zooming in. {_zoomNotchesRemaining - ZoomOutNotches} notches left.",
                                   $"Zooming back out. {_zoomNotchesRemaining} notches left."))
                End If
                Dim delta = If(inward, 120, -120)
                If Not wheel.Pointer(PreviewInput.Wheel, New IntPtr(delta << 16), point) Then
                    Halt("The game window changed while setting the camera zoom.")
                    Return
                End If
                _zoomNotchesRemaining -= 1
                _cameraReleasedAt = Environment.TickCount64
                If _zoomNotchesRemaining = 0 Then
                    RouteStatus("Camera ready. Waiting for fresh X/Y before walking.")
                    Return
                End If
                Await Task.Delay(If(inward, 30, 70))
            Next
        End Using
        If generation = _generation Then RouteStatus($"Rechecking X/Y before continuing the zoom ({_zoomNotchesRemaining} notches left).")
    End Function
End Class
