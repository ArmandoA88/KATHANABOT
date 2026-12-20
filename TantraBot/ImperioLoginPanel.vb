Imports System.Drawing
Imports System.Threading

' Imperio draws both fields in one window. The focused field depends on Guardar ID.
Friend NotInheritable Class ImperioLoginPanel
    Private Sub New()
    End Sub

    Friend Shared ReadOnly Area As New Rectangle(405, 570, 222, 60)
    Friend Shared ReadOnly UsernamePoint As New Drawing.Point(609, 587)
    Friend Shared ReadOnly PasswordPoint As New Drawing.Point(609, 616)
    Friend Shared ReadOnly AcceptPoint As New Drawing.Point(465, 687)

    Friend Enum Field
        NotVisible
        Waiting
        Username
        Password
        Filled
    End Enum

    Friend Shared Function Inspect(frame As GameTextReading) As Field
        If frame Is Nothing OrElse frame.ClientSize <> MapNavigator.GameSize OrElse frame.CapturedArea <> Area OrElse
            frame.Pixels Is Nothing OrElse frame.Pixels.Length <> Area.Width * Area.Height Then Return Field.NotVisible
        Dim pixels = frame.Pixels
        ' Sky and lava show through the translucent left side of each label.
        ' Require contrast with the divider without assuming a fixed scene behind it.
        For Each y In {10, 39}
            Dim divider = Red(pixels, 79, y)
            If divider < 155 OrElse divider - Red(pixels, 15, y) < 50 OrElse Red(pixels, 72, y) > 100 OrElse
                Red(pixels, 93, y) > 100 OrElse Red(pixels, 195, y) > 100 OrElse
                Red(pixels, 93, y + 19) < 155 OrElse Red(pixels, 70, y + 19) < 155 Then Return Field.NotVisible
        Next
        ' The empty field's blinking underline is eight pixels wide. Read only
        ' presence of text and focus, never the contents of either field.
        Dim usernamePresent = HasText(pixels, 13)
        If HasText(pixels, 42) Then Return If(usernamePresent, Field.Filled, Field.Waiting)
        Dim userCaret = HasCaret(pixels, 24)
        Dim passwordCaret = HasCaret(pixels, 53)
        If userCaret = passwordCaret Then Return Field.Waiting
        If userCaret AndAlso Not usernamePresent Then Return Field.Username
        If passwordCaret AndAlso usernamePresent Then Return Field.Password
        Return Field.Waiting
    End Function

    Private Shared Function Red(pixels As Integer(), x As Integer, y As Integer) As Integer
        Return (pixels(y * Area.Width + x) >> 16) And 255
    End Function

    Private Shared Function HasCaret(pixels As Integer(), y As Integer) As Boolean
        For x = 88 To 95
            If Red(pixels, x, y) < 190 Then Return False
        Next
        Return True
    End Function

    Private Shared Function HasText(pixels As Integer(), top As Integer) As Boolean
        For y = top To top + 9
            For x = 88 To 201
                If Red(pixels, x, y) >= 190 Then Return True
            Next
        Next
        Return False
    End Function

    Friend Shared Async Function EmptyLoginAsync(window As LauncherWindowNumbering.NumberedLauncher, token As CancellationToken) As Task(Of Boolean)
        Using capture As New BackgroundPixelCapture(window.Handle, window.Pid)
            Return Await WaitAsync(capture, token, Field.Username, 4000).ConfigureAwait(False)
        End Using
    End Function

    Friend Shared Async Function WaitAsync(capture As BackgroundPixelCapture, token As CancellationToken,
                                           Optional target As Field = Field.Waiting, Optional timeoutMs As Integer = 0) As Task(Of Boolean)
        Dim deadline = Environment.TickCount64 + If(timeoutMs > 0, timeoutMs, If(target = Field.Waiting, 45000, 12000))
        Do
            token.ThrowIfCancellationRequested()
            Dim frame = capture.ReadRegion(Area)
            Dim seen = Inspect(frame)
            If seen = target OrElse (target = Field.Waiting AndAlso seen <> Field.NotVisible) Then Return True
            Await Task.Delay(100, token).ConfigureAwait(False)
        Loop While Environment.TickCount64 < deadline
        Return False
    End Function
End Class
