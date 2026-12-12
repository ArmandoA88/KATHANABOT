Imports System.Drawing
Imports TantraBot

Friend Module JinaLandmarkChecks
    Public Sub Run(check As Action(Of Boolean, String))
        CheckParkedJina(check)
        Using stream = GetType(JinaLandmarkChecks).Assembly.GetManifestResourceStream("MapLandmarkSamples.png"),
              samples As New Bitmap(stream)
            Dim plan As New RespawnPlan
            Dim frame = EmptyFrame(New Rectangle(510, 91, 345, 429))
            Dim readout = EmptyFrame(MapNavigator.MapArea)
            Dim town As New Rectangle(669, 363, 72, 18)
            Dim jinaTown As New Rectangle(0, 0, town.Width, town.Height)
            Dim shambalaTown As New Rectangle(0, 18, town.Width, town.Height)
            Dim mandaraTown As New Rectangle(0, 36, town.Width, town.Height)
            Dim shambalaPortal As New Rectangle(0, 54, 160, 22)
            Dim jinaFooter As New Rectangle(0, 76, 136, 19)
            Dim mandaraFooter As New Rectangle(0, 95, 136, 19)
            Dim mandaraHeader As New Rectangle(0, 114, 136, 9)
            Dim footer As New Point(510, 501)

            ' Only native artwork and coordinate strips are retained from the three game captures.
            Stamp(frame, samples, jinaTown, town.Location)
            Stamp(frame, samples, jinaFooter, footer)
            Stamp(readout, samples, jinaFooter, footer)
            check(MapNavigator.FindMapReadout(frame) = readout.CapturedArea AndAlso
                  MapNavigator.ReadMapPosition(readout).Equals(New Point(75, 808)) AndAlso
                  MapNavigator.IdentifyMap(frame, readout, plan) = RespawnPlan.JinaMap,
                  "The native JINA TOWN label and 75 / 808 readout identify Jina without learning a map")
            check(MapNavigator.IdentifyMap(frame, Nothing, plan) = "", "The Jina label alone cannot supply a map when its readout is hidden")

            Dim parked As New Rectangle(0, 0, 514, 520)
            Dim inventory As New Rectangle(138, 53, 280, 466)
            Dim townOnLeft = MapNavigator.RouteLandmarkArea(RespawnPlan.JinaMap, plan, parked)
            check(townOnLeft = New Rectangle(160, 363, 70, 17) AndAlso inventory.Contains(townOnLeft) AndAlso
                  Not inventory.IntersectsWith(New Rectangle(6, 503, 80, 13)),
                  "The parked Jina label falls behind Inventario even when its coordinate strip stays exposed")

            Dim offset As New Size(-283, 61)
            frame.CapturedArea = New Rectangle(frame.CapturedArea.Location + offset, frame.CapturedArea.Size)
            readout.CapturedArea = New Rectangle(readout.CapturedArea.Location + offset, readout.CapturedArea.Size)
            check(MapNavigator.FindMapReadout(frame) = readout.CapturedArea AndAlso
                  MapNavigator.IdentifyMap(frame, readout, plan) = RespawnPlan.JinaMap,
                  "Dragging the map keeps the Jina label anchored to its relocated native readout")
            frame.CapturedArea = New Rectangle(frame.CapturedArea.Location - offset, frame.CapturedArea.Size)
            readout.CapturedArea = MapNavigator.MapArea

            Dim learned = PromptPattern.Learn(samples, jinaTown)
            learned.Area = town
            Dim oldRoute As New List(Of Point) From {New Point(75, 808), New Point(87, 808)}
            plan.OtherMaps.Add("Old farming map", New ReturnMap With {.Landmark = learned, .Route = oldRoute})
            check(MapNavigator.RouteLandmarkArea("Old farming map", plan, parked) = New Rectangle(159, 363, 72, 18) AndAlso
                  MapNavigator.RouteLandmarkArea("Unknown", plan, parked).IsEmpty,
                  "Parking a learned map protects its saved landmark at the translated panel position")
            Dim restored = System.Text.Json.JsonSerializer.Deserialize(Of RespawnPlan)(System.Text.Json.JsonSerializer.Serialize(plan))
            Dim name = MapNavigator.IdentifyMap(frame, readout, restored)
            check(name = "Old farming map" AndAlso restored.ForMap(name).Route.SequenceEqual(oldRoute),
                  "A previously learned Jina name keeps its own saved waypoints after restart")
            restored.OtherMaps.Add("Duplicate", restored.ForMap(name))
            check(MapNavigator.IdentifyMap(frame, readout, restored) = "", "Two learned names for the same Jina artwork remain ambiguous")

            Dim portal As New Point(695, 91)
            Dim otherLandmark = PromptPattern.Learn(samples, shambalaPortal)
            otherLandmark.Area = New Rectangle(portal, shambalaPortal.Size)
            plan.OtherMaps.Clear()
            plan.OtherMaps.Add("jINA", New ReturnMap With {.Landmark = otherLandmark, .Route = oldRoute})
            check(MapNavigator.IdentifyMap(frame, readout, plan) = "", "A saved custom Jina name cannot lend its route to different artwork")
            plan.OtherMaps.Clear()
            For y = town.Top To town.Bottom - 1
                Array.Clear(frame.Pixels, (y - frame.CapturedArea.Y) * frame.CapturedArea.Width + town.X - frame.CapturedArea.X, town.Width \ 2)
            Next
            check(MapNavigator.IdentifyMap(frame, readout, plan) = "",
                  "Covering half the Jina label stops recognition while its coordinates remain readable")
            Stamp(frame, samples, shambalaTown, town.Location)
            Stamp(frame, samples, shambalaPortal, portal)
            check(MapNavigator.IdentifyMap(frame, readout, plan) = "",
                  "Shambala's JINA TOWN PORTAL at another location cannot identify it as Jina")

            Stamp(frame, samples, mandaraTown, town.Location)
            Stamp(readout, samples, mandaraHeader, readout.CapturedArea.Location)
            Stamp(readout, samples, mandaraFooter, footer)
            Stamp(frame, samples, mandaraHeader, readout.CapturedArea.Location)
            Stamp(frame, samples, mandaraFooter, footer)
            check(MapNavigator.Coordinates(readout).Equals(New Point(486, 301)) AndAlso
                  MapNavigator.IdentifyMap(frame, readout, plan) = RespawnPlan.BuiltInMap,
                  "Native Mandara artwork and 486 / 301 still select the Mandara route")
            Stamp(frame, samples, jinaTown, town.Location)
            check(MapNavigator.IdentifyMap(frame, readout, plan) = "",
                  "Conflicting Jina and Mandara landmarks cannot authorize either route")
        End Using
    End Sub

    Private Sub CheckParkedJina(check As Action(Of Boolean, String))
        Using labelStream = GetType(JinaLandmarkChecks).Assembly.GetManifestResourceStream("JinaParkedLabelSamples.png"),
              labels As New Bitmap(labelStream),
              readoutStream = GetType(JinaLandmarkChecks).Assembly.GetManifestResourceStream("MapLandmarkSamples.png"),
              strips As New Bitmap(readoutStream)
            Dim plan As New RespawnPlan()
            plan.OtherMaps.Add(RespawnPlan.JinaMap, New ReturnMap With {.Landmark = RespawnPlan.JinaLabel})
            plan = System.Text.Json.JsonSerializer.Deserialize(Of RespawnPlan)(System.Text.Json.JsonSerializer.Serialize(plan))
            Dim readout = EmptyFrame(New Rectangle(0, MapNavigator.MapArea.Y, MapNavigator.MapArea.Width, MapNavigator.MapArea.Height))
            Stamp(readout, strips, New Rectangle(0, 76, 136, 19), New Point(0, 501))
            ' Each pair contains the same two native map locations: unobstructed Jina, parked Jina, then Shambala.
            For Each pair In {0, 1, 2}
                Dim frame = EmptyFrame(New Rectangle(Point.Empty, MapNavigator.GameSize))
                Stamp(frame, labels, New Rectangle(0, pair * 40, 96, 20), New Point(52, 228))
                check(MapNavigator.IdentifyMap(frame, readout, plan) = "", "A single alternate label cannot identify the map")
                Stamp(frame, labels, New Rectangle(0, pair * 40 + 20, 89, 19), New Point(328, 310))
                Dim result = MapNavigator.IdentifyMap(frame, readout, plan)
                Select Case pair
                    Case 0
                        check(result = RespawnPlan.JinaMap, "Two independent labels identify the unobstructed Jina artwork")
                    Case 1
                        check(result = RespawnPlan.JinaMap, "The real parked view recognizes Jina through inventory while JINA TOWN is covered")
                        Dim custom As New RespawnPlan()
                        custom.OtherMaps.Add("jINA", New ReturnMap With {.Landmark = RespawnPlan.MandaraVillage})
                        check(MapNavigator.IdentifyMap(frame, readout, custom) = "", "A custom route named Jina keeps its own landmark requirement")
                    Case 2
                        check(result = "", "The same two locations on Shambala's native map cannot select Jina")
                End Select
            Next
        End Using
    End Sub

    Private Function EmptyFrame(area As Rectangle) As GameTextReading
        Return New GameTextReading With {.ClientSize = MapNavigator.GameSize, .CapturedArea = area,
            .Pixels = New Integer(area.Width * area.Height - 1) {}}
    End Function

    Private Sub Stamp(frame As GameTextReading, samples As Bitmap, source As Rectangle, destination As Point)
        For y = 0 To source.Height - 1
            Dim index = (destination.Y - frame.CapturedArea.Y + y) * frame.CapturedArea.Width + destination.X - frame.CapturedArea.X
            For x = 0 To source.Width - 1
                frame.Pixels(index + x) = samples.GetPixel(source.X + x, source.Y + y).ToArgb()
            Next
        Next
    End Sub
End Module
