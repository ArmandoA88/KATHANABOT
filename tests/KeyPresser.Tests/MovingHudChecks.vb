Imports System.Drawing
Imports System.Reflection
Imports TantraBot

Friend Module MovingHudChecks
    Friend Sub Run(check As Action(Of Boolean, String))
        CheckImperioColors(check)
        Dim reader = GetType(BarCalibration).Assembly.GetType("TantraBot.CharacterNameReader", True)
        Dim inspect = reader.GetMethod("InspectStrip", BindingFlags.Static Or BindingFlags.NonPublic)
        Dim resultType = inspect.GetParameters()(0).ParameterType
        Using stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CharacterHud.png"), panel As New Bitmap(stream)
            Dim size As New Size(534, 170), stripY = 180
            For Each origin In {Point.Empty, New Point(123, 50), New Point(size.Width - panel.Width, size.Height - panel.Height)}
                Dim result = Activator.CreateInstance(resultType)
                Dim frame As New GameTextReading With {.CapturedArea = New Rectangle(0, stripY, size.Width, size.Height),
                    .ClientSize = New Size(size.Width, 480), .Pixels = New Integer(size.Width * size.Height - 1) {}}
                For y = 0 To panel.Height - 1
                    For x = 0 To panel.Width - 1
                        frame.Pixels((origin.Y + y) * size.Width + origin.X + x) = panel.GetPixel(x, y).ToArgb()
                    Next
                Next
                ' Clear HP and half of MP without disturbing the surrounding frame.
                Array.Clear(frame.Pixels, (origin.Y + 23) * size.Width + origin.X + 3, 164)
                Array.Clear(frame.Pixels, (origin.Y + 37) * size.Width + origin.X + 85, 82)
                resultType.GetField("Oro").SetValue(result, 1234L)
                inspect.Invoke(Nothing, {result, frame})
                Dim found = resultType.GetField("Panel").GetValue(result)
                check(found IsNot Nothing AndAlso CStr(resultType.GetField("CharacterName").GetValue(result)) = "seiya",
                      "Character name follows the HUD at " & origin.ToString())
                If found Is Nothing Then Continue For
                Dim hp = DirectCast(found.GetType().GetField("Health").GetValue(found), BarCalibration)
                Dim mp = DirectCast(found.GetType().GetField("Mana").GetValue(found), BarCalibration)
                Dim percent = found.GetType().GetMethod("Percent", BindingFlags.Instance Or BindingFlags.NonPublic)
                check(hp.StartX = origin.X + 3 AndAlso mp.SampleY.GetValueOrDefault(-1) = stripY + origin.Y + 37 AndAlso
                      CInt(percent.Invoke(found, {hp, 45})) = 0 AndAlso CInt(percent.Invoke(found, {mp, 45})) = 50,
                      "Moved HUD preserves full-client coordinates and distinguishes empty HP from half MP")
                check(CLng(resultType.GetField("Oro").GetValue(result)) = 1234L, "Finding HP/MP preserves Oro from an earlier strip")
                frame.Pixels(origin.Y * size.Width + origin.X + 167) = 0
                Dim hidden = Activator.CreateInstance(resultType)
                inspect.Invoke(Nothing, {hidden, frame})
                check(resultType.GetField("Panel").GetValue(hidden) Is Nothing, "A broken HUD frame cannot supply recovery coordinates")
            Next
        End Using
    End Sub

    Private Sub CheckImperioColors(check As Action(Of Boolean, String))
        Dim size As New Size(CharacterNameReader.FrameWidth, HudBarProposal.PanelHeight)
        Dim frame As New GameTextReading With {.CapturedArea = New Rectangle(Point.Empty, size), .ClientSize = size,
            .Pixels = New Integer(size.Width * size.Height - 1) {}}
        For Each marker In HudBarProposal.Markers
            frame.Pixels(marker.Y * size.Width + marker.X) = marker.Rgb
        Next
        Dim hpRow = size.Width * 23 + 3, mpRow = size.Width * 37 + 3
        ' Native near-identical pixels along each row, followed by a redraw
        ' where the texture is one pixel lower and both meters have dropped.
        For i = 0 To 163
            frame.Pixels(hpRow + i) = If(i Mod 2 = 0, &HB40C04, &HB50C03)
            frame.Pixels(mpRow + i) = If(i Mod 2 = 0, &H3636C0, &H3537BF)
        Next
        Dim original = HudBarProposal.Find(frame)
        check(original.Percent(original.Health, 0) = 100 AndAlso original.Percent(original.Mana, 0) = 100,
              "Imperio full HP and MP remain full on strict HUD reads")
        For i = 0 To 163
            frame.Pixels(hpRow + i) = If(i >= 41, 0, If(i Mod 2 = 0, &H940A03, &H930904))
            frame.Pixels(mpRow + i) = If(i >= 123, 0, If(i Mod 2 = 0, &H110E9F, &H100D9F))
        Next
        Dim shifted = HudBarProposal.Find(frame)
        check(original.Health.FillArgb = shifted.Health.FillArgb AndAlso original.Mana.FillArgb = shifted.Mana.FillArgb,
              "A meter redraw keeps the same calibration during recovery")
        For Each tolerance In {0, 15, 45, 255}
            check(shifted.Percent(original.Health, tolerance) = 25 AndAlso shifted.Percent(original.Mana, tolerance) = 75,
                  $"A saved V2 calibration reads partial HP and MP after a redraw at tolerance {tolerance}")
        Next
        Using watch As New PixelWatchControl("Mana", "0", Color.Blue, allowBar:=True, manaBar:=True),
              manual As New Bitmap(size.Width, size.Height)
            watch.SetDetectedBar(original.Mana, size)
            check(shifted.Percent(watch.ReadRule().Bar, 0) = 75,
                  "The runtime mana rule keeps both native shades")
            Dim label = DirectCast(GetType(PixelWatchControl).GetField("_pointLabel", BindingFlags.Instance Or BindingFlags.NonPublic).GetValue(watch), System.Windows.Forms.Label)
            Dim changes = 0
            AddHandler label.TextChanged, Sub() changes += 1
            For frameIndex = 1 To 10
                watch.SetTargetSize(size)
            Next
            check(changes = 0, "Unchanged game frames do not relayout the calibrated mana label on the combat timer")
            watch.SetTargetSize(New Size(1, 1))
            check(Not watch.IsCoordinateValid, "A real client resize still invalidates out-of-bounds calibration coordinates")
            watch.SetTargetSize(size)
            check(watch.IsCoordinateValid, "Restoring the client size restores valid calibration coordinates")
            manual.SetPixel(3, 37, Color.FromArgb(original.Mana.FillArgb))
            watch.SetBar(New Rectangle(3, 35, 164, 15), New Point(3, 37), manual)
            check(shifted.Percent(watch.ReadRule().Bar, 0) = 0,
                  "Manually marking the same area restores single-color matching")
        End Using
        Array.Clear(frame.Pixels, hpRow, 164)
        Array.Clear(frame.Pixels, mpRow, 164)
        Dim empty = HudBarProposal.Find(frame)
        check(empty.Percent(original.Health, 0) = 0 AndAlso empty.Percent(original.Mana, 255) = 0 AndAlso
              shifted.Percent(empty.Health, 0) = 25 AndAlso shifted.Percent(empty.Mana, 0) = 75,
              "Empty native meters remain empty and can recognize both shades when refilled")
    End Sub
End Module
