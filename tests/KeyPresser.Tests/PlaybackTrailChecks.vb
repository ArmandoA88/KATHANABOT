Imports System.Drawing
Imports System.IO
Imports System.Text.Json
Imports System.Windows.Forms
Imports TantraBot

Partial Friend Module RespawnRouteRecordingChecks
    Private Sub CheckPlaybackTrail(check As Action(Of Boolean, String), folder As String)
        Dim start As New Point(100, 100), bend As New Point(106, 106), resumed As New Point(118, 106), last As New Point(123, 106)
        Dim mapName = RespawnPlan.BuiltInMap
        Dim plan As New RespawnPlan With {.Route = New List(Of Point) From {start, New Point(130, 100)}}
        File.WriteAllText(Path.Combine(folder, "return-8.json"), JsonSerializer.Serialize(plan))
        Using nav As New MapNavigator(New LauncherWindowNumbering.NumberedLauncher With {.Number = 8}, Path.Combine(folder, "map-8.json"), Function() True)
            nav.BindReturn(Function() False, Function() Rectangle.Empty, Function() 0, Function() False, Function() False, Function() "seiya")
            Dim navType = GetType(MapNavigator)
            Dim saved = DirectCast(navType.GetField("_returnPlan", Members).GetValue(nav), RespawnPlan).Route
            Dim at = Environment.TickCount64
            Dim follow As Action = Sub()
                Dim freshAt = Environment.TickCount64
                navType.GetField("_latestReading", Members).SetValue(nav, RouteReading(freshAt, start, mapName, "seiya"))
                navType.GetField("_position", Members).SetValue(nav, start)
                navType.GetField("_readAt", Members).SetValue(nav, freshAt)
                navType.GetField("_currentMap", Members).SetValue(nav, mapName)
                navType.GetMethod("TestReturnRoute", Members).Invoke(nav, Nothing)
            End Sub
            follow()
            navType.GetMethod("UpdateReading", Members).Invoke(nav, Nothing)
            Dim label = DirectCast(navType.GetField("_reading", Members).GetValue(nav), System.Windows.Forms.Label)
            Dim pending = DirectCast(navType.GetField("_targets", Members).GetValue(nav), Queue(Of Point))
            Dim waypoint = pending.Peek()
            check(waypoint <> saved.Last() AndAlso label.Text.Contains($"Next waypoint {waypoint.X} / {waypoint.Y}") AndAlso
                  label.Text.Contains("Destination 130 / 100"), "Following the saved farm route shows both the next waypoint and the final farm destination")
            Dim observe = navType.GetMethod("ObservePlaybackTrail", Members)
            Dim feed As Action(Of Point?, String, String) = Sub(p, map, who)
                at += 400
                observe.Invoke(nav, {RouteReading(at, p, map, who), at})
            End Sub
            feed(start, mapName, "seiya")
            feed(bend, mapName, "seiya")
            feed(bend, mapName, "seiya")
            feed(New Point(620, 300), mapName, "Another")
            feed(New Point(730, 400), "Jina", "seiya")
            feed(Nothing, mapName, "seiya")
            feed(resumed, mapName, "seiya")
            feed(last, mapName, "seiya")
            Dim trail = FindTrail(nav)
            Dim traveled = DirectCast(navType.GetField("_traveled", Members).GetValue(nav), List(Of Point?))
            check(traveled.SequenceEqual(New Point?() {start, bend, Nothing, resumed, last}) AndAlso saved.Count = 2,
                  "Playback keeps the observed detour separate from the saved route and skips wrong maps, other characters and duplicate readings")

            Using canvas As New Bitmap(trail.Width, trail.Height)
                trail.DrawToBitmap(canvas, trail.ClientRectangle)
                Dim inset = trail.LogicalToDeviceUnits(8), row = trail.Font.Height + trail.LogicalToDeviceUnits(6)
                Dim area As New Rectangle(inset, row, trail.Width - 2 * inset, trail.Height - 2 * row)
                area.Inflate(-trail.LogicalToDeviceUnits(12), -trail.LogicalToDeviceUnits(12))
                Dim project = DirectCast(GetType(FarmBreadcrumbTrail).GetMethod("TrailProjection", Members).Invoke(trail, {area}), Func(Of Point, PointF))
                Dim hasGold As Func(Of Point, Boolean) = Function(p)
                    Dim center = Point.Round(project(p))
                    For y = center.Y - 1 To center.Y + 1
                        For x = center.X - 1 To center.X + 1
                            Dim color = canvas.GetPixel(x, y)
                            If color.R >= 180 AndAlso color.G >= 145 AndAlso color.B < 75 Then Return True
                        Next
                    Next
                    Return False
                End Function
                check(hasGold(New Point(103, 103)) AndAlso hasGold(New Point(120, 106)) AndAlso Not hasGold(New Point(112, 106)),
                      "The route chart paints a yellow line along both observed legs and leaves the unseen crossing blank")
            End Using

            nav.Halt("Route complete.")
            feed(New Point(129, 106), mapName, "seiya")
            check(trail.AccessibleDescription.Contains("Last verified X 123, Y 106") AndAlso traveled.Last().Value = last,
                  "The last traveled coordinate stays visible after playback finishes")
            follow()
            feed(start, mapName, "seiya")
            check(trail.AccessibleDescription.Contains("Last verified X 100, Y 100") AndAlso
                  DirectCast(navType.GetField("_traveled", Members).GetValue(nav), List(Of Point?)).Count = 1,
                  "Starting the next playback clears the preceding yellow trace")

            Using host As New UserControl With {.Size = New Size(540, 320)}, tabs As New TabControl With {.Dock = DockStyle.Fill}
                host.Controls.Add(tabs)
                tabs.TabPages.Add(nav)
                host.CreateControl()
                Dim status = DirectCast(navType.GetField("_notice", Members).GetValue(nav), Label)
                Dim recording = DirectCast(navType.GetField("_farmNotice", Members).GetValue(nav), Label)
                Dim editor = nav.Controls.OfType(Of FlowLayoutPanel)().Single()
                status.Text = "Waiting for the next clear reading. Close the inventory to uncover the coordinates on the map. " &
                              "Waypoint 2 of 12 on Mandara. Last verified position 100 / 100. Destination 130 / 100."
                editor.AutoScrollPosition = New Point(0, 250)
                Dim viewport = nav.RectangleToScreen(nav.ClientRectangle)
                check(editor.AutoScrollPosition.Y < 0 AndAlso status.Visible AndAlso Not recording.Visible AndAlso
                      viewport.Contains(status.RectangleToScreen(status.ClientRectangle)) AndAlso
                      viewport.Contains(label.RectangleToScreen(label.ClientRectangle)) AndAlso
                      status.Height >= status.GetPreferredSize(New Size(status.Width, 0)).Height,
                      "The full route explanation and coordinates stay visible when the narrow editor is scrolled")
                nav.RecordFarmFromHere()
                check(recording.Visible AndAlso Not status.Visible, "Recording replaces the previous route message")
                nav.CancelRespawnRecording()
                check(status.Visible AndAlso Not recording.Visible AndAlso status.Text.Contains("canceled"),
                      "Canceling a recording restores the status bar without stale directions")
                tabs.TabPages.Remove(nav)
            End Using
        End Using
    End Sub
End Module
