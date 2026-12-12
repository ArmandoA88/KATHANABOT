Imports System.Drawing
Imports TantraBot

Friend Module MobTargetReaderChecks
    Friend Sub Run(check As Action(Of Boolean, String))
        Using stream = GetType(MobTargetReaderChecks).Assembly.GetManifestResourceStream("MobTargetHudSamples.png"),
              native As New Bitmap(stream)
            Dim cases = {
                ("xBLASTx", "Zaku Gosu", True), ("xBLASTx", "", False), ("xBLASTx", "Fabric", False),
                ("xBLASTx", "xBLASTx", True), ("xBLASTx", "Ugra Ulkamukha Satvan", True),
                ("xHOMEROx", "Aprah Varaha Raja", True), ("xCOSMICGAROUx", "Ulkamukha Caura", True), ("xBLASTx", "Zaku", True)}
            For sample = 0 To cases.Length - 1
                Dim expected = cases(sample)
                Dim frame = NativeHud(native, sample, New Point(111 + sample * 13, 44 + sample * 19))
                Dim reading = MobTargetReader.Read(frame, HudBarProposal.Find(frame), 789)
                check(reading.State = If(expected.Item2.Length = 0, MobTargetState.Blank, MobTargetState.Named) AndAlso
                      reading.Character = expected.Item1 AndAlso reading.Name = expected.Item2 AndAlso reading.HasHealthBar = expected.Item3 AndAlso
                      reading.IsCombatTarget = (expected.Item3 AndAlso expected.Item1 <> expected.Item2) AndAlso reading.CapturedAt = 789,
                      $"Native moved HUD sample {sample + 1} expects {expected.Item1} / {If(expected.Item2 = "", "(blank)", expected.Item2)}; read {reading.Character} / {reading.Name} ({reading.State}, HP bar={reading.HasHealthBar})")
            Next
            Dim sampleFrame = NativeHud(native, 0, Point.Empty), w = sampleFrame.CapturedArea.Width
            Dim hud = HudBarProposal.Find(sampleFrame)
            ' Recompose the native uppercase K and the other archived glyphs on a copy of the target bar.
            For y = 54 To 66
                Array.Fill(sampleFrame.Pixels, &HFF202021, y * w + 4, 162)
            Next
            Dim columns As New List(Of Integer)
            For Each letter In "Avara Kara"
                If letter = " "c Then
                    columns.AddRange({0, 0, 0})
                Else
                    Dim symbol = letter.ToString()
                    Dim pattern = CharacterNameReader.Glyphs.Value.Single(Function(pair) pair.Value = symbol).Key
                    For i = 0 To pattern.Length - 1 Step 4
                        columns.Add(Convert.ToInt32(pattern.Substring(i, 4), 16))
                    Next
                    columns.Add(0)
                End If
            Next
            Dim start = (170 - columns.Count) \ 2
            For x = 0 To columns.Count - 1
                For y = 0 To 12
                    If (columns(x) And (1 << y)) <> 0 Then sampleFrame.Pixels((54 + y) * w + start + x) = -1
                Next
            Next
            Dim target = MobTargetReader.Read(sampleFrame, hud)
            check(target.State = MobTargetState.Named AndAlso target.Name = "Avara Kara" AndAlso target.IsCombatTarget,
                  "The configured two-word monster name Avara Kara reads in native target glyphs")
            sampleFrame.Pixels(54 * w + start) = -1
            check(MobTargetReader.Read(sampleFrame, hud).State = MobTargetState.Unreadable,
                  "Corrupt target glyphs cannot be guessed into an allowed monster name")
            sampleFrame = NativeHud(native, 0, Point.Empty)
            For y = 54 To 66
                Array.Fill(sampleFrame.Pixels, &HFF303031, y * w + 40, 90)
            Next
            check(MobTargetReader.Read(sampleFrame, hud).State = MobTargetState.Unreadable,
                  "Red target HP with covered text cannot be mistaken for an empty selection")
            sampleFrame = NativeHud(native, 1, Point.Empty)
            For y = 54 To 66
                Array.Clear(sampleFrame.Pixels, y * w + 50, 68)
            Next
            check(MobTargetReader.Read(sampleFrame, hud).State = MobTargetState.Unreadable,
                  "A black overlay across the target name with no red HP cannot authorize acquisition")
            sampleFrame = NativeHud(native, 0, Point.Empty)
            sampleFrame.Pixels(58 * w + 167) = 0
            check(MobTargetReader.Read(sampleFrame, hud).State = MobTargetState.Unreadable, "A covered target rail with legible text is unreadable")
            sampleFrame = NativeHud(native, 0, Point.Empty)
            sampleFrame.Pixels(23 * w + 3) = 0
            check(MobTargetReader.Read(sampleFrame, hud).State = MobTargetState.Unreadable, "Zero player HP cannot authorize the selected monster")
            sampleFrame = NativeHud(native, 0, Point.Empty)
            sampleFrame.CapturedArea = New Rectangle(0, 0, 170, 52)
            check(MobTargetReader.Read(sampleFrame, hud).State = MobTargetState.Unreadable, "A frame that ends at mana withholds the target result")
        End Using
    End Sub

    Private Function NativeHud(sheet As Bitmap, sample As Integer, origin As Point) As GameTextReading
        Dim box As New Rectangle(origin, New Size(170, 76))
        Dim frame As New GameTextReading With {.ClientSize = New Size(1024, 768), .CapturedArea = box, .Pixels = New Integer(170 * 76 - 1) {}}
        For y = 0 To 75
            For x = 0 To 169
                frame.Pixels(y * box.Width + x) = sheet.GetPixel(x, sample * box.Height + y).ToArgb()
            Next
        Next
        Return frame
    End Function
End Module
