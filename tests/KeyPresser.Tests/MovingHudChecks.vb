Imports System.Drawing
Imports System.Reflection
Imports TantraBot

Friend Module MovingHudChecks
    Friend Sub Run(check As Action(Of Boolean, String))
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
End Module
