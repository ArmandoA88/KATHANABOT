Imports System.Text
Imports MapPoint = System.Drawing.Point

Friend Enum MobTargetState
    Unreadable
    Blank
    Named
End Enum

Friend NotInheritable Class MobTargetReading
    Friend Const LifetimeMs As Long = 650
    Friend Property State As MobTargetState
    Friend Property Name As String = ""
    Friend Property Character As String = ""
    Friend Property CapturedAt As Long
    Friend Property HasHealthBar As Boolean
    ' Nothing means that the lower bar is covered or inconsistent. Zero requires its exposed frame.
    Friend Property HealthPixels As Integer?
    Friend ReadOnly Property IsCombatTarget As Boolean
        Get
            Return State = MobTargetState.Named AndAlso HasHealthBar AndAlso
                Not String.Equals(Name, Character, StringComparison.OrdinalIgnoreCase)
        End Get
    End Property
End Class

Friend Module MobTargetReader
    Private Const TargetHeight As Integer = 76
    Private Const TextTop As Integer = 54
    Private Const TextLeft As Integer = 4
    Private Const TextRight As Integer = 165
    Friend Const HealthWidth As Integer = 165
    ' V2 has a gold left edge and the original right edge. Match one whole
    ' frame style so that a partially covered rail cannot switch styles mid-row.
    Private ReadOnly Rails As (Y As Integer, Color As Integer, V2Left As Integer)() = {
        (52, &HA18B86, &HAB9C6C), (55, &HA58F8A, &HA09568), (58, &HA08A85, &H978D65),
        (62, &H978581, &H898160), (64, &HA2928D, &H817C5D)}

    Friend Function Capture(window As LauncherWindowNumbering.NumberedLauncher, Optional knownHud As Rectangle = Nothing) As MobTargetReading
        If window Is Nothing Then Return New MobTargetReading()
        Using session As New BackgroundPixelCapture(window.Handle, window.Pid)
            Return Capture(window, session, knownHud)
        End Using
    End Function

    Friend Function Capture(window As LauncherWindowNumbering.NumberedLauncher, session As BackgroundPixelCapture, knownHud As Rectangle) As MobTargetReading
        If window Is Nothing OrElse session Is Nothing Then Return New MobTargetReading()
        Dim rect As NativeMethods.RECT
        If Not KeyPresserInput.IsValidTarget(window.Handle, window.Pid) OrElse NativeMethods.IsIconic(window.Handle) OrElse
            Not NativeMethods.GetClientRect(window.Handle, rect) Then Return New MobTargetReading()
        Dim size As New Size(rect.Right, rect.Bottom), full As New Rectangle(MapPoint.Empty, size)
        If size.Width < CharacterNameReader.FrameWidth OrElse size.Height < TargetHeight Then Return New MobTargetReading()
        Dim area As New Rectangle(knownHud.Location, New Size(CharacterNameReader.FrameWidth, TargetHeight))
        Dim frame As GameTextReading = Nothing, hud As HudBarProposal = Nothing
        If Not knownHud.IsEmpty AndAlso full.Contains(area) Then
            frame = CharacterNameReader.CaptureRegion(session, area, size)
            If frame IsNot Nothing Then hud = HudBarProposal.Find(frame)
        End If
        If hud Is Nothing Then
            frame = CharacterNameReader.CaptureRegion(session, full, size)
            If frame IsNot Nothing Then hud = HudBarProposal.Find(frame)
        End If
        Dim readAt = Environment.TickCount64
        If hud Is Nothing OrElse Not KeyPresserInput.IsValidTarget(window.Handle, window.Pid) OrElse NativeMethods.IsIconic(window.Handle) OrElse
            Not NativeMethods.GetClientRect(window.Handle, rect) OrElse rect.Right <> size.Width OrElse rect.Bottom <> size.Height Then Return New MobTargetReading()
        Return Read(frame, hud, readAt)
    End Function

    Friend Function Read(frame As GameTextReading, hud As HudBarProposal, Optional capturedAt As Long? = Nothing) As MobTargetReading
        Dim result As New MobTargetReading()
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse hud Is Nothing Then Return result
        Dim area = frame.CapturedArea, origin = hud.Frame.CapturedArea.Location
        Dim box As New Rectangle(origin, New Size(CharacterNameReader.FrameWidth, TargetHeight))
        If Not area.Contains(box) OrElse Not New Rectangle(MapPoint.Empty, frame.ClientSize).Contains(area) OrElse
            CLng(area.Width) * area.Height > frame.Pixels.LongLength Then Return result
        Dim w = area.Width, px = frame.Pixels, i = (origin.Y - area.Y) * w + origin.X - area.X
        For Each marker In HudBarProposal.Markers
            If (px(i + marker.Y * w + marker.X) And &HFFFFFF) <> marker.Rgb Then Return result
        Next
        Dim hp = Color.FromArgb(px(i + 23 * w + 3))
        If CInt(hp.R) - Math.Max(hp.B, hp.G) < 80 Then Return result
        result.Character = CharacterNameReader.Decode(px, w, i)
        If Not KeyPresserSettings.IsCharacterName(result.Character) Then Return result
        result.CapturedAt = capturedAt.GetValueOrDefault(Environment.TickCount64)
        Dim v2 = (px(i + Rails(0).Y * w) And &HFFFFFF) = Rails(0).V2Left
        For Each mark In Rails
            Dim row = i + mark.Y * w
            If (px(row) And &HFFFFFF) <> If(v2, mark.V2Left, mark.Color) OrElse
                (px(row + 167) And &HFFFFFF) <> mark.Color Then Return result
        Next
        ' Native target HP begins with two identical dark-red rows, even with very little HP.
        result.HasHealthBar = (px(i + 65 * w + 3) And &HFFFFFF) = &H500000 AndAlso (px(i + 66 * w + 3) And &HFFFFFF) = &H500000
        Dim health = ReadHealthPixels(px, w, i, result.HasHealthBar)
        If v2 AndAlso Not health.HasValue Then Return result
        Dim text = DecodeTarget(px, w, i + TextTop * w, v2)
        If text Is Nothing Then Return result
        If text.Length > 0 Then
            result.Name = text
            result.State = MobTargetState.Named
        ElseIf Not result.HasHealthBar Then
            result.State = MobTargetState.Blank
        End If
        result.HealthPixels = health
        Return result
    End Function

    Private Function ReadHealthPixels(px As Integer(), stride As Integer, origin As Integer, hasBar As Boolean) As Integer?
        ' The native red strip paints over the bottom border from x=3 to x=167.
        ' Its uncovered portion exactly repeats the top border, independent of the scenery.
        ' Use rows below the name shadows and require a single contiguous fill.
        Dim bottom = origin + 73 * stride, fill = 0
        If (px(bottom) And &HFFFFFF) <> (px(origin) And &HFFFFFF) Then Return Nothing
        For x = 3 To 2 + HealthWidth
            Dim edge = px(bottom + x) And &HFFFFFF
            Dim body = px(bottom - 3 * stride + x) And &HFFFFFF
            Dim red = (body >> 16) >= 220 AndAlso ((body >> 8) And 255) <= 25 AndAlso (body And 255) <= 20
            If edge = (px(origin + x) And &HFFFFFF) Then
                ' A partial overlay can uncover the border without clearing the red meter above it.
                If red OrElse (px(bottom - 8 * stride + x) And &HFFFFFF) = &H500000 Then Return Nothing
            ElseIf red AndAlso x = 3 + fill AndAlso (edge >> 16) >= 180 AndAlso
                ((edge >> 8) And 255) <= 30 AndAlso (edge And 255) <= 30 Then
                fill += 1
            Else
                Return Nothing
            End If
        Next
        If hasBar <> (fill > 0) Then Return Nothing
        Return fill
    End Function

    Private Function DecodeTarget(px As Integer(), w As Integer, top As Integer, v2 As Boolean) As String
        Dim name As New StringBuilder(), glyph As New StringBuilder()
        Dim first = -1, last = -1, gaps As Integer = 0, backgroundVaries As Boolean
        Dim coveredColumns As Integer = 0, background = px(top + 16) And &HFFFFFF
        For x = TextLeft To TextRight + 1
            Dim bits As Integer = 0
            If x <= TextRight Then
                Dim allBlack As Boolean = True
                For y = 0 To 12
                    Dim rgb = px(top + y * w + x) And &HFFFFFF
                    ' V2 leaves solid black columns beyond the red strip. The
                    ' eleven rows above that strip contain only white text on black.
                    If v2 AndAlso y < 11 AndAlso rgb <> 0 AndAlso rgb <> &HFFFFFF Then Return Nothing
                    If rgb = &HFFFFFF Then bits = bits Or (1 << y)
                    If rgb <> 0 Then allBlack = False
                    If x > 15 AndAlso x < 150 AndAlso rgb <> background Then backgroundVaries = True
                Next
                coveredColumns = If(allBlack, coveredColumns + 1, 0)
                If Not v2 AndAlso coveredColumns >= 12 Then Return Nothing
            End If
            If bits = 0 Then
                If glyph.Length > 0 Then
                    Dim key = glyph.ToString(), letters As String = Nothing
                    If key = "0FE8" Then
                        letters = "j"
                    ElseIf key = "07F80420" Then
                        letters = "t"
                    ElseIf Not CharacterNameReader.Glyphs.Value.TryGetValue(key, letters) Then
                        Return Nothing
                    End If
                    name.Append(If(letters = "Il", "?"c, letters(0)))
                    glyph.Clear()
                End If
                gaps += 1
            Else
                If first < 0 Then first = x
                last = x
                If glyph.Length = 0 AndAlso name.Length > 0 Then
                    If gaps > 6 Then Return Nothing
                    If gaps >= 4 Then name.Append(" "c)
                End If
                gaps = 0
                glyph.Append(bits.ToString("X4"))
            End If
        Next
        If first < 0 Then Return If(v2 OrElse backgroundVaries, "", Nothing)
        ' Game centers the full name in this bar. A surviving word at one end of a covered label is insufficient.
        If Math.Abs(first + last - 168) > 2 Then Return Nothing
        For at = 0 To name.Length - 1
            If name(at) <> "?"c Then Continue For
            Dim beginsWord = at = 0 OrElse name(at - 1) = " "c
            Dim upperWord = at + 1 < name.Length AndAlso Char.IsUpper(name(at + 1))
            name(at) = If(beginsWord OrElse upperWord, "I"c, "l"c)
        Next
        Return name.ToString()
    End Function
End Module
