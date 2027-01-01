Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports TantraBot

Partial Friend Module RespawnRouteRecordingChecks
    ' A dim fork in a road, with no text and less contrast than a label stroke.
    Private Function UnlabeledMap(origin As Point, position As Point, Optional road As Boolean = True) As GameTextReading
        Dim size = MapNavigator.GameSize
        Dim frame As New GameTextReading With {.ClientSize = size, .CapturedArea = New Rectangle(Point.Empty, size),
            .Pixels = New Integer(size.Width * size.Height - 1) {}}
        Using game As New MapWindow(position, origin) With {.UnknownMap = True}, image As New Bitmap(size.Width, size.Height)
            game.DrawToBitmap(image, frame.CapturedArea)
            If road Then
                Using g = Graphics.FromImage(image), pen As New Pen(Color.FromArgb(94, 94, 94), 5)
                    g.TranslateTransform(origin.X + 155, origin.Y - 148)
                    g.DrawLines(pen, {New Point(5, 10), New Point(54, 53), New Point(100, 120)})
                    g.DrawLine(pen, 54, 53, 100, 25)
                End Using
            End If
            MapRequestFrameChecks.Stamp(frame, image, frame.CapturedArea, Point.Empty)
        End Using
        Using stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CharacterHud.png"), hud As New Bitmap(stream)
            MapRequestFrameChecks.Stamp(frame, hud, New Rectangle(Point.Empty, hud.Size), New Point(40, 60))
        End Using
        Return frame
    End Function

    Private Sub RenderMapDialog(form As Form, fileName As String)
        Dim folder = Environment.GetEnvironmentVariable("NEOBOT_RENDER_CHECKS")
        If String.IsNullOrEmpty(folder) Then Return
        Using image As New Bitmap(form.Width, form.Height)
            form.DrawToBitmap(image, New Rectangle(Point.Empty, image.Size))
            image.Save(Path.Combine(folder, fileName & ".png"), Imaging.ImageFormat.Png)
        End Using
    End Sub

    ' Exercise both modal forms on the test UI thread, with no desktop input.
    Private Sub MarkTestMap(nav As MapNavigator, frame As GameTextReading, check As Action(Of Boolean, String))
        nav.CreateControl()
        nav.BeginInvoke(New Action(Sub()
            Dim dialog = Application.OpenForms.OfType(Of MapLearningDialog)().Single()
            Try
                Dim name = ModernUiChecks.Descendants(dialog).OfType(Of TextBox)().Single()
                Dim mark = DirectCast(dialog.AcceptButton, Button)
                check(Not mark.Enabled AndAlso name.Text = "", "An unlabeled map opens the native name prompt without assuming Mandara")
                For Each reserved In {"  ", "mandara ", "JINA", "Shambala"}
                    name.Text = reserved
                    check(Not mark.Enabled, $"The map prompt rejects reserved or blank name '{reserved}'")
                Next
                name.Text = " Exilio "
                RenderMapDialog(dialog, "learn-map")
                check(mark.Enabled AndAlso dialog.MapName = "Exilio", "Exilio is accepted as a user-supplied map name")
                For Each selection In {New Rectangle(305, 40, 75, 70), New Rectangle(149, 44, 114, 130)}
                    Dim box = selection
                    dialog.BeginInvoke(New Action(Sub()
                        Dim picker = Application.OpenForms.OfType(Of PixelPickerForm)().Single()
                        Try
                            Dim preview = ModernUiChecks.Descendants(picker).OfType(Of PictureBox)().Single()
                            check(preview.Image.Size = New Size(502, 460) AndAlso preview.AccessibleName.Contains("road junction"),
                                  "The map picker shows only the artwork and explains what to mark")
                            RenderMapDialog(picker, "mark-landmark")
                            picker.BarArea = box
                            picker.DialogResult = DialogResult.OK
                        Finally
                            If picker.DialogResult = DialogResult.None Then picker.DialogResult = DialogResult.Cancel
                        End Try
                    End Sub))
                    mark.PerformClick()
                    If box.X = 305 Then
                        check(dialog.DialogResult = DialogResult.None AndAlso dialog.Landmark Is Nothing AndAlso name.Text.Trim() = "Exilio",
                              "A blank selection allows another attempt without losing the map name")
                    End If
                Next
            Finally
                If dialog.DialogResult = DialogResult.None Then dialog.DialogResult = DialogResult.Cancel
            End Try
        End Sub))
        nav.LearnMapFromCapture(Function() Task.FromResult(frame)).GetAwaiter().GetResult()
    End Sub

    Private Sub ObserveLearnedFrame(nav As MapNavigator, plan As RespawnPlan, frame As GameTextReading, now As Long)
        Dim inspect = GetType(MapNavigator).GetMethod("InspectNavigationFrame", BindingFlags.Static Or BindingFlags.NonPublic)
        Dim reading = inspect.Invoke(Nothing, {frame, True, False, Rectangle.Empty, plan, 45, False})
        reading.GetType().GetField("CapturedAt").SetValue(reading, now)
        GetType(MapNavigator).GetMethod("ObserveFarmRecording", Members).Invoke(nav, {reading, now})
    End Sub

    Friend Sub CheckMapLearning(check As Action(Of Boolean, String))
        Dim folder = Directory.CreateTempSubdirectory("map-learning-")
        Try
            Dim library As New FarmRouteStore.SharedRoutes(folder.FullName)
            Dim mandara = Path.Combine(folder.FullName, "routes", "shared", "route-Mandara.json")
            Dim original = File.ReadAllText(mandara)
            Dim spawn As New Point(538, 772), bend As New Point(544, 772), farm As New Point(551, 772)
            Dim moved As New Point(283, 269)
            Dim frame = UnlabeledMap(moved, spawn), readout = MapNavigator.FindMapReadout(frame)
            Dim normal = UnlabeledMap(MapNavigator.MapArea.Location, spawn)
            Dim other = UnlabeledMap(MapNavigator.MapArea.Location, spawn, road:=False)
            Dim mapFrame = MapNavigator.Crop(frame, readout)
            Using nav As New MapNavigator(New LauncherWindowNumbering.NumberedLauncher With {.Number = 7},
                        Path.Combine(folder.FullName, "map-7.json"), Function() True, sharedRoutes:=library)
                nav.BindReturn(Function() False, Function() Rectangle.Empty, Function() 45, Function() False, Function() False, Function() "seiya")
                Dim current = Function() DirectCast(GetType(MapNavigator).GetField("_returnPlan", Members).GetValue(nav), RespawnPlan)
                Dim trail = FindTrail(nav)
                check(readout.Location = moved AndAlso MapNavigator.ReadMapPosition(mapFrame).Equals(spawn) AndAlso
                      MapNavigator.IdentifyMap(frame, mapFrame, current()) = "", "Game 7 reads 538/772 but cannot identify an unlabeled map by X/Y alone")
                nav.RecordFarmFromHere()
                ObserveLearnedFrame(nav, current(), frame, Environment.TickCount64)
                check(nav.RecordingRespawnRoute AndAlso trail.BreadcrumbCount = 0 AndAlso nav.RespawnRecordingNotice.Contains("Learn map"),
                      "Unknown map keeps the recorder waiting and points to Learn map")
                MarkTestMap(nav, frame, check)
                Dim learned = library.Read("Exilio")
                check(learned IsNot Nothing AndAlso learned.Landmark.Artwork AndAlso learned.Landmark.Area = New Rectangle(665, 82, 114, 130) AndAlso
                      nav.RecordingRespawnRoute AndAlso nav.RespawnRecordingNotice.Contains("Exilio"),
                      "Learning a moved, unlabeled map keeps Game 7's pending Record from here request")
                If learned Is Nothing Then Return
                Dim identify = Function(view As GameTextReading) MapNavigator.IdentifyMap(view, MapNavigator.Crop(view, MapNavigator.FindMapReadout(view)), current())
                check(identify(frame) = "Exilio" AndAlso identify(normal) = "Exilio" AndAlso identify(other) = "",
                      "The Exilio landmark follows a moved map and rejects different terrain at the same coordinates")
                Dim now = Environment.TickCount64
                ObserveLearnedFrame(nav, current(), other, now)
                ObserveLearnedFrame(nav, current(), normal, now + 200)
                check(trail.BreadcrumbCount = 0 AndAlso nav.RespawnRecordingNotice.Contains("1/2"),
                      "The first verified Exilio reading cannot start recording alone")
                ObserveLearnedFrame(nav, current(), normal, now + 400)
                check(trail.BreadcrumbCount = 1 AndAlso trail.LastBreadcrumb.Equals(spawn),
                      "The second verified Exilio reading starts the trail at 538/772")
                ObserveLearnedFrame(nav, current(), UnlabeledMap(MapNavigator.MapArea.Location, bend), now + 1100)
                ObserveLearnedFrame(nav, current(), UnlabeledMap(MapNavigator.MapArea.Location, farm), now + 1800)
                check(trail.BreadcrumbCount = 3 AndAlso trail.LastBreadcrumb.Equals(farm),
                      "Walking through 544/772 to 551/772 retains the Exilio landmark as X/Y changes")
                check(nav.CanFinishRespawnRoute AndAlso nav.FinishRespawnRecording(), "Game 7 can finish an Exilio walk after learning its artwork")
            End Using
            Dim reopened As New FarmRouteStore.SharedRoutes(folder.FullName)
            Dim second = New FarmRouteStore(Path.Combine(folder.FullName, "return-8.json")).Load(reopened)
            check(second.ForMap("Exilio").Route.SequenceEqual({spawn, bend, farm}) AndAlso MapNavigator.IdentifyMap(frame, mapFrame, second) = "Exilio" AndAlso
                  File.ReadAllText(mandara) = original, "Another character loads Exilio and its trail after restart with Mandara unchanged")
        Finally
            folder.Delete(True)
        End Try
    End Sub
End Module
