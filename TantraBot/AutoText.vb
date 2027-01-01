Imports GameWindow = TantraBot.LauncherWindowNumbering.NumberedLauncher

Public NotInheritable Class AutoTextSettings
    Public Const DefaultSeconds As Integer = 60
    Public Const MaxSeconds As Integer = 86400
    Public Property Enabled As Boolean
    Public Property Messages As String = ""
    Public Property IntervalSeconds As Integer = DefaultSeconds

    Friend Function Lines() As String()
        ' Clipboard line breaks and tabs are spaces, never extra keyboard actions.
        Dim singleLine = Text.RegularExpressions.Regex.Replace(If(Messages, ""), "[\p{Cc}\p{Zl}\p{Zp}]+", " ")
        Return singleLine.Split(","c, StringSplitOptions.TrimEntries Or StringSplitOptions.RemoveEmptyEntries)
    End Function

    Friend Sub Normalize()
        Messages = If(Messages, "")
        If IntervalSeconds < 1 OrElse IntervalSeconds > MaxSeconds Then IntervalSeconds = DefaultSeconds
        If Lines().Length = 0 Then Enabled = False
    End Sub
End Class

' Each character has a separate clock and cursor. Missed ticks never accumulate.
Friend NotInheritable Class AutoTextCycle
    Private ReadOnly _messages As String()
    Private ReadOnly _interval As Long
    Friend ReadOnly Enabled As Boolean
    Friend Property Index As Integer
    Friend Property DueAt As Long

    Friend Sub New(config As AutoTextSettings, now As Long)
        config.Normalize()
        _messages = config.Lines()
        _interval = config.IntervalSeconds * 1000L
        Enabled = config.Enabled
        DueAt = now + _interval
    End Sub

    Friend ReadOnly Property Count As Integer
        Get
            Return _messages.Length
        End Get
    End Property

    Friend ReadOnly Property Current As String
        Get
            Return If(Count = 0, "", _messages(Index))
        End Get
    End Property

    Friend Function Due(now As Long) As Boolean
        Return Enabled AndAlso now >= DueAt
    End Function

    Friend Sub Complete(now As Long, submitted As Boolean)
        If submitted AndAlso Count > 0 Then Index = (Index + 1) Mod Count
        DueAt = now + _interval
    End Sub
End Class

Friend Enum AutoTextResult
    Deferred
    Submitted
    CheckChat
End Enum

Friend Module GameChat
    Private Const CharMessage As Integer = &H102

    ' Only the normal, unaddressed chat field in the game's own HUD. The
    ' destination box can be blank or show "Todos". Whispers have a name here.
    Friend Function LocalChat(frame As GameTextReading, owner As String) As Boolean
        If Not SecondBagDrop.FullFrame(frame) OrElse Not KeyPresserSettings.IsCharacterName(owner) OrElse
            BagDropDialog.HasFrame(frame) OrElse DeathDialogReader.FindButton(frame).HasValue OrElse
            LootHover.Owner(frame) <> owner Then Return False
        Dim p = frame.Pixels, w = frame.ClientSize.Width
        If (p(703 * w + 8) And &HFFFFFF) <> &H8D7E64 OrElse
            (p(706 * w + 73) And &HFFFFFF) <> &H9D8657 OrElse
            (p(717 * w + 73) And &HFFFFFF) <> &HA38D88 OrElse
            (p(707 * w + 362) And &HFFFFFF) <> &H60482A OrElse
            (p(735 * w + 89) And &HFFFFFF) <> &HFFFFFF OrElse
            (p(737 * w + 91) And &HFFFFFF) <> &HE6D4D4 Then Return False
        If Not HasInk(frame, 4, 71, 721) Then Return True
        Dim destination = LootInventory.Crop(frame, New Rectangle(4, 708, 68, 13))
        Return LootTooltip.ReadLine(destination, 33, 0) = "Todos"
    End Function

    Private Function HasInk(frame As GameTextReading, left As Integer, right As Integer, bottom As Integer) As Boolean
        For y = 707 To bottom
            For x = left To right
                Dim color = frame.Pixels(y * frame.ClientSize.Width + x)
                If (color And 255) >= 160 OrElse ((color >> 8) And 255) >= 160 OrElse ((color >> 16) And 255) >= 160 Then Return True
            Next
        Next
        Return False
    End Function

    Friend Function EmptyInput(frame As GameTextReading) As Boolean
        Return Not HasInk(frame, 76, 360, 721)
    End Function

    Friend Function DraftVisible(frame As GameTextReading, message As String) As Boolean
        ' The blinking underline on an empty input is on row 721.
        If Not HasInk(frame, 76, 360, 720) Then Return False
        ' For short ordinary words require a positive match, including case.
        ' The HUD alphabet cannot read arbitrary punctuation or scrolled text.
        If message.Length < 2 OrElse message.Length > 30 OrElse Not message.Any(AddressOf Char.IsAsciiLetter) OrElse
            Not message.All(Function(c) Char.IsAsciiLetterOrDigit(c) OrElse c = " "c) Then Return True
        Dim expected = String.Join(" ", message.Split(" "c, StringSplitOptions.RemoveEmptyEntries)).Replace("I"c, "l"c)
        For Each top In {709, 708}
            Dim input = LootInventory.Crop(frame, New Rectangle(76, top, 285, 13))
            ' Strip the flashing underline after the last letter, leaving descenders intact.
            For x = 284 To 0 Step -1
                Dim letter = False
                For y = 0 To 11
                    If (input.Pixels(y * 285 + x) And &HFFFFFF) = &HFFFFFF Then letter = True
                Next
                If letter Then Exit For
                input.Pixels(12 * 285 + x) = 0
            Next
            If LootTooltip.ReadLine(input, 142, 0).Replace("I"c, "l"c) = expected Then Return True
        Next
        Return False
    End Function

    Private Function Capture(window As GameWindow) As Task(Of GameTextReading)
        Return Task.Run(Function()
            Using reader As New BackgroundPixelCapture(window.Handle, window.Pid)
                Dim size = MapNavigator.GameSize
                Return CharacterNameReader.CaptureRegion(reader, New Rectangle(Drawing.Point.Empty, size), size)
            End Using
        End Function)
    End Function

    ' The caller reserves just this game's input for the duration of the send.
    ' No focus changes, global keystrokes, or shared clipboard are involved.
    Friend Async Function SubmitAsync(window As GameWindow, owner As String, message As String,
                                      allowed As Func(Of Boolean)) As Task(Of AutoTextResult)
        If String.IsNullOrWhiteSpace(message) OrElse message.Any(AddressOf Char.IsControl) Then Return AutoTextResult.Deferred
        Dim hwnd = window.Handle, pid = window.Pid
        Using receiver As New PreviewInput(window)
            Dim ready As Func(Of Boolean) = Function() allowed() AndAlso receiver.Ready(MapNavigator.GameSize) AndAlso
                KeyPresserInput.BackgroundReceiver(hwnd, pid) = hwnd AndAlso NativeMethods.GetAsyncKeyState(CInt(Keys.Enter)) >= 0
            If Not ready() Then Return AutoTextResult.Deferred
            Dim before = Await Capture(window)
            If Not LocalChat(before, owner) OrElse Not EmptyInput(before) OrElse Not ready() Then Return AutoTextResult.Deferred
            Dim foreground = KeyPresserInput.IsTargetForeground(hwnd, pid)
            Dim sameTarget As Func(Of Boolean) = Function() ready() AndAlso KeyPresserInput.IsTargetForeground(hwnd, pid) = foreground
            Dim reason As String = Nothing
            If Not KeyPresserInput.TryPressBackgroundKey(hwnd, pid, CUInt(Keys.Enter), reason, hwnd) Then Return AutoTextResult.CheckChat
            Await Task.Delay(140)
            For Each ch In message
                If Not sameTarget() OrElse Not NativeMethods.PostMessage(hwnd, CharMessage, New IntPtr(AscW(ch)), New IntPtr(1)) Then Return AutoTextResult.CheckChat
            Next
            For attempt = 1 To 3
                Await Task.Delay(100)
                If Not sameTarget() Then Return AutoTextResult.CheckChat
                Dim draft = Await Capture(window)
                If draft Is Nothing Then Continue For
                If Not LocalChat(draft, owner) OrElse Not sameTarget() Then Return AutoTextResult.CheckChat
                If Not DraftVisible(draft, message) Then Continue For
                If Not KeyPresserInput.TryPressBackgroundKey(hwnd, pid, CUInt(Keys.Enter), reason, hwnd) Then Return AutoTextResult.CheckChat
                ' Observe only after submission. Never resend an uncertain Enter.
                For observation = 1 To 2
                    Await Task.Delay(120)
                    Dim after = Await Capture(window)
                    If LocalChat(after, owner) AndAlso EmptyInput(after) Then Return AutoTextResult.Submitted
                Next
                Return AutoTextResult.CheckChat
            Next
            Return AutoTextResult.CheckChat
        End Using
    End Function
End Module
