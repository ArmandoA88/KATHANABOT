Imports System.Diagnostics
Imports System.Threading

Friend Module CharacterEntry
    Private Enum StepKind
        Wait
        SelectServer
        EnterServer
        AtPicker
        ChooseCharacter
        ReturnToPicker
        AcceptCharacter
        InWorld
        OtherCharacter
    End Enum

    Private Structure Observation
        Public Kind As StepKind
        Public Target As Drawing.Point
        Public ClientSize As Size
        Public Name As String
    End Structure

    Friend Enum ServerAction
        Wait
        SelectRow
        Enter
        Confirm
    End Enum

    ' Called only for two matching reads of the intended online server. A posted
    ' click can be missed while several clients are loading at the same time.
    Friend Class ServerEntry
        Private _nextSelect, _nextEnter As Long
        Private _selects, _enters As Integer
        Private _confirmPending As Boolean

        Friend Function NextAction(selected As Boolean, hasAccept As Boolean, now As Long) As ServerAction
            If Not selected Then
                If now < _nextSelect OrElse _selects >= 3 Then Return ServerAction.Wait
                _selects += 1
                _nextSelect = now + 3500
                _confirmPending = False
                Return ServerAction.SelectRow
            End If
            If now < _nextEnter Then Return ServerAction.Wait
            If _confirmPending AndAlso hasAccept Then
                _confirmPending = False
                _nextEnter = now + 7000
                Return ServerAction.Confirm
            End If
            If _enters >= 3 Then Return ServerAction.Wait
            _enters += 1
            _confirmPending = True
            _nextEnter = now + 3500
            _nextSelect = _nextEnter
            Return ServerAction.Enter
        End Function
    End Class

    ' A new profile can join the server but must stop at the picker.
    Friend Async Function JoinServerAsync(window As LauncherWindowNumbering.NumberedLauncher, token As CancellationToken) As Task(Of Boolean)
        Return (Await NavigateAsync(window, "", token).ConfigureAwait(False)) = ""
    End Function

    ' Empty means two reads of the expected native in-world nameplate.
    Friend Async Function RunAsync(window As LauncherWindowNumbering.NumberedLauncher, expectedName As String,
                                   token As CancellationToken) As Task(Of String)
        If String.IsNullOrWhiteSpace(expectedName) Then Return "Set the usual character in Profile"
        Return Await NavigateAsync(window, expectedName, token).ConfigureAwait(False)
    End Function

    Private Async Function NavigateAsync(window As LauncherWindowNumbering.NumberedLauncher, expectedName As String,
                                         token As CancellationToken) As Task(Of String)
        Using instance = Process.GetProcessById(window.Pid)
            Dim last As New Observation
            Dim server As New ServerEntry()
            Dim choseCharacter, returnedToPicker, accepted As Boolean
            Dim deadline = Environment.TickCount64 + 90000
            Dim status = "Waiting for server or character selection"
            While Environment.TickCount64 < deadline
                token.ThrowIfCancellationRequested()
                If Not IsCurrent(instance, window) Then Return "Game window closed or changed"
                Dim size = ClientSize(window.Handle)
                Dim seen As New Observation
                If Not size.IsEmpty Then
                    seen = Await Task.Run(Function() Observe(window, size, expectedName, token), token).ConfigureAwait(False)
                End If
                token.ThrowIfCancellationRequested()
                Dim stable = seen.Kind <> StepKind.Wait AndAlso seen.Kind = last.Kind AndAlso
                    seen.ClientSize = last.ClientSize AndAlso seen.Target = last.Target AndAlso seen.Name = last.Name
                last = seen
                If stable AndAlso IsCurrent(instance, window) AndAlso ClientSize(window.Handle) = size Then
                    Select Case seen.Kind
                        Case StepKind.InWorld, StepKind.AtPicker
                            Return ""
                        Case StepKind.OtherCharacter
                            Return "Different character in game: " & seen.Name
                        Case StepKind.SelectServer, StepKind.EnterServer
                            If Not choseCharacter AndAlso Not accepted Then
                                Select Case server.NextAction(seen.Kind = StepKind.EnterServer, Not seen.Target.IsEmpty, Environment.TickCount64)
                                    Case ServerAction.SelectRow
                                        If Not KeyPresserInput.TryClickBackground(window.Handle, window.Pid, seen.Target) Then Return "Could not select server"
                                        status = "Waiting for selected server"
                                    Case ServerAction.Enter
                                        Dim reason As String = Nothing
                                        If Not KeyPresserInput.TryPressBackgroundKey(window.Handle, window.Pid, CUInt(Keys.Enter), reason) Then Return "Could not enter server"
                                        status = "Waiting for character picker"
                                    Case ServerAction.Confirm
                                        If Not KeyPresserInput.TryClickBackground(window.Handle, window.Pid, seen.Target) Then Return "Could not confirm selected server"
                                End Select
                            End If
                        Case StepKind.ChooseCharacter
                            If Not choseCharacter AndAlso Not accepted Then
                                If Not KeyPresserInput.TryClickBackground(window.Handle, window.Pid, seen.Target) Then Return "Could not select " & expectedName
                                choseCharacter = True
                                status = "Waiting for selected character " & expectedName
                            End If
                        Case StepKind.ReturnToPicker
                            If Not returnedToPicker AndAlso Not accepted Then
                                If Not KeyPresserInput.TryClickBackground(window.Handle, window.Pid, seen.Target) Then Return "Could not return to character selection"
                                returnedToPicker = True
                                choseCharacter = False
                                status = "Looking for " & expectedName & " in the picker"
                            End If
                        Case StepKind.AcceptCharacter
                            If Not accepted Then
                                If Not KeyPresserInput.TryClickBackground(window.Handle, window.Pid, seen.Target) Then Return "Could not click Aceptar"
                                accepted = True
                                status = "Waiting for in-game character " & expectedName
                            End If
                    End Select
                End If
                Await Task.Delay(400, token).ConfigureAwait(False)
            End While
            Return status & " · check game"
        End Using
    End Function

    Private Function Observe(window As LauncherWindowNumbering.NumberedLauncher, size As Size, expected As String,
                             token As CancellationToken) As Observation
        Using capture As New BackgroundPixelCapture(window.Handle, window.Pid)
            Dim frame = CaptureFrame(capture, size, token)
            If frame Is Nothing Then Return Nothing
            Dim seen As New Observation With {.ClientSize = size}
            Dim panel = HudBarProposal.Find(frame)
            If panel IsNot Nothing Then
                seen.Name = CharacterNameReader.Decode(panel.Frame.Pixels, CharacterNameReader.FrameWidth, 0)
                If seen.Name.Length > 0 Then seen.Kind = If(String.Equals(seen.Name, expected, StringComparison.Ordinal),
                                                           StepKind.InWorld, StepKind.OtherCharacter)
                Return seen
            End If
            Dim selection = CharacterSelectionReader.Inspect(frame, expected)
            If selection.PickerVisible AndAlso expected.Length = 0 Then
                seen.Kind = StepKind.AtPicker
            ElseIf selection.AcceptButton.HasValue Then
                seen.Kind = StepKind.AcceptCharacter
                seen.Target = selection.AcceptButton.Value
            ElseIf selection.BackToPicker.HasValue Then
                seen.Kind = StepKind.ReturnToPicker
                seen.Target = selection.BackToPicker.Value
            ElseIf selection.CharacterButton.HasValue Then
                seen.Kind = StepKind.ChooseCharacter
                seen.Target = selection.CharacterButton.Value
            ElseIf selection.ServerRow.HasValue AndAlso Not selection.ServerSelected Then
                seen.Kind = StepKind.SelectServer
                seen.Target = selection.ServerRow.Value
            ElseIf selection.ServerSelected Then
                seen.Kind = StepKind.EnterServer
                seen.Target = selection.ServerAccept.GetValueOrDefault()
            End If
            Return seen
        End Using
    End Function

    Private Function CaptureFrame(capture As BackgroundPixelCapture, size As Size, token As CancellationToken) As GameTextReading
        ' The native capture API reads at most two megapixels per request.
        Dim rows = Math.Max(1, (2048 * 1024) \ size.Width)
        Dim full As GameTextReading = Nothing
        For top = 0 To size.Height - 1 Step rows
            token.ThrowIfCancellationRequested()
            Dim area As New Rectangle(0, top, size.Width, Math.Min(rows, size.Height - top))
            Dim strip = CharacterNameReader.CaptureRegion(capture, area, size)
            If strip Is Nothing Then Return Nothing
            If area.Size = size Then Return strip
            If full Is Nothing Then full = New GameTextReading With {.CapturedArea = New Rectangle(Drawing.Point.Empty, size),
                .ClientSize = size, .Pixels = New Integer(size.Width * size.Height - 1) {}}
            Array.Copy(strip.Pixels, 0, full.Pixels, top * size.Width, strip.Pixels.Length)
        Next
        Return full
    End Function

    Private Function ClientSize(hwnd As IntPtr) As Size
        Dim bounds As NativeMethods.RECT
        If NativeMethods.IsIconic(hwnd) OrElse Not NativeMethods.GetClientRect(hwnd, bounds) OrElse
            bounds.Right <= 0 OrElse bounds.Bottom <= 0 Then Return Size.Empty
        Return New Size(bounds.Right, bounds.Bottom)
    End Function

    Private Function IsCurrent(instance As Process, window As LauncherWindowNumbering.NumberedLauncher) As Boolean
        instance.Refresh()
        Return Not instance.HasExited AndAlso instance.StartTime.ToUniversalTime().Ticks = window.Started AndAlso
            instance.MainWindowHandle = window.Handle AndAlso KeyPresserInput.IsValidTarget(window.Handle, window.Pid)
    End Function
End Module
