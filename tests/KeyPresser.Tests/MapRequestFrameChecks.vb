Imports System.Drawing
Imports TantraBot

Friend Module MapRequestFrameChecks
    Public Sub Run(check As Action(Of Boolean, String))
        Dim client = MapNavigator.GameSize
        Dim frame As New GameTextReading With {.ClientSize = client, .CapturedArea = New Rectangle(Point.Empty, client),
            .Pixels = New Integer(client.Width * client.Height - 1) {}}
        Dim assembly = GetType(MapRequestFrameChecks).Assembly
        Dim plan As New RespawnPlan
        Using hudStream = assembly.GetManifestResourceStream("CharacterHud.png"), hud As New Bitmap(hudStream),
              mapStream = assembly.GetManifestResourceStream("MapCompassSamples.png"), native As New Bitmap(mapStream),
              promptStream = assembly.GetManifestResourceStream("DeathDialogSample.png"), prompt As New Bitmap(promptStream)
            Stamp(frame, hud, New Rectangle(Point.Empty, hud.Size), New Point(80, 90))
            Stamp(frame, native, New Rectangle(0, 26, 24, 24), New Point(390, 200))
            check(MapNavigator.MapRequestCharacter(frame, plan) = "seiya",
                  "A living HUD can request M with an inventory open and no standard action bar")
            For Each y In {0, 13}
                Dim glyph As New Rectangle(0, y, 24, 13)
                Dim offset As New Point(628, 40 + y)
                Stamp(frame, native, glyph, offset)
                Dim visible As Boolean
                check(MapNavigator.FindMapReadout(frame, visible).IsEmpty AndAlso visible AndAlso MapNavigator.MapRequestCharacter(frame, plan) = "",
                      $"The map's {If(y = 0, "north", "south")} compass mark prevents M when the toolbar and X/Y are covered")
                For row = 0 To glyph.Height - 1
                    Array.Clear(frame.Pixels, (offset.Y + row) * client.Width + offset.X, glyph.Width)
                Next
            Next
            Dim messageAt As New Point((client.Width - prompt.Width) \ 2, (client.Height - prompt.Height) \ 2)
            Stamp(frame, prompt, New Rectangle(Point.Empty, prompt.Size), messageAt)
            check(MapNavigator.MapRequestCharacter(frame, plan) = "", "The centered death prompt prevents M even over a healthy-looking HUD")
        End Using
        CheckNativeReadouts(check)
    End Sub

    Private Sub CheckNativeReadouts(check As Action(Of Boolean, String))
        Dim client = MapNavigator.GameSize
        Dim frame As New GameTextReading With {.ClientSize = client, .CapturedArea = New Rectangle(Point.Empty, client),
            .Pixels = New Integer(client.Width * client.Height - 1) {}}
        Using stream = GetType(MapRequestFrameChecks).Assembly.GetManifestResourceStream("MapReadoutSamples.png"), samples As New Bitmap(stream)
            Dim compactBar As New Rectangle(0, 0, 76, 41), compactFoot As New Rectangle(0, 43, 84, 16)
            Dim visible As Boolean, compact As Boolean
            For Each origin In {New Point(848, 0), New Point(193, 318)}
                Array.Clear(frame.Pixels)
                Stamp(frame, samples, compactBar, origin)
                Stamp(frame, samples, compactFoot, origin + New Size(0, 158))
                Dim area = MapNavigator.FindMapReadout(frame, visible, compact)
                Dim cropped As New GameTextReading With {.ClientSize = client, .CapturedArea = New Rectangle(origin, MapNavigator.CompactMapSize),
                    .Pixels = New Integer(MapNavigator.CompactMapSize.Width * MapNavigator.CompactMapSize.Height - 1) {}}
                Stamp(cropped, samples, compactFoot, New Point(0, 158))
                check(visible AndAlso compact AndAlso area = cropped.CapturedArea AndAlso
                      MapNavigator.ReadMapPosition(cropped).Equals(New Point(97, 196)) AndAlso MapNavigator.IdentifyMap(frame, cropped, New RespawnPlan()) = "",
                      $"The compact map at {origin.X}/{origin.Y} reads native 97/196 independently of the expanded map name")
                For row = 164 To 171
                    Array.Clear(frame.Pixels, (origin.Y + row) * client.Width + origin.X + 30, 4)
                Next
                check(MapNavigator.FindMapReadout(frame, visible, compact).IsEmpty AndAlso visible AndAlso compact,
                      "Covering the compact coordinate separator preserves the detected map size and withholds X/Y")
            Next
            ' On Jina the map artwork can cover part of the compact Buscar NPC label.
            Dim blastBar As New Rectangle(0, 128, 176, 47), blastFoot As New Rectangle(0, 175, 84, 17)
            For Each origin In {New Point(848, 0), New Point(317, 230)}
                Array.Clear(frame.Pixels)
                Stamp(frame, samples, blastBar, origin)
                Stamp(frame, samples, blastFoot, origin + New Size(0, 157))
                Dim box As New Rectangle(origin, MapNavigator.CompactMapSize)
                Dim area = MapNavigator.FindMapReadout(frame, visible, compact)
                Dim cached As New GameTextReading With {.ClientSize = client, .CapturedArea = box,
                    .Pixels = New Integer(box.Width * box.Height - 1) {}}
                Stamp(cached, samples, blastBar, Point.Empty)
                Stamp(cached, samples, blastFoot, New Point(0, 157))
                check(visible AndAlso compact AndAlso area = box AndAlso MapNavigator.FindMapReadout(cached, visible, compact) = box AndAlso
                      compact AndAlso MapNavigator.ReadMapPosition(cached).Equals(New Point(335, 818)),
                      $"The native compact dropdown at {origin.X}/{origin.Y} reads 335/818 with artwork over its text")
                Array.Clear(cached.Pixels, 157 * box.Width, 17 * box.Width)
                check(MapNavigator.FindMapReadout(cached, visible, compact).IsEmpty AndAlso visible AndAlso compact AndAlso
                      Not MapNavigator.ReadMapPosition(cached).HasValue, "A compact toolbar alone cannot supply a position for movement")
            Next
            CheckCompactBorder(check, samples, frame)
            Array.Clear(frame.Pixels)
            Dim fullBar As New Rectangle(0, 59, 204, 32), fullFoot As New Rectangle(0, 91, 90, 19)
            Stamp(frame, samples, fullBar, New Point(510, 0))
            Stamp(frame, samples, fullFoot, New Point(510, 501))
            Stamp(frame, samples, New Rectangle(0, 110, 128, 18), RespawnPlan.MandaraVillage.Area.Location)
            Dim expanded As New GameTextReading With {.ClientSize = client, .CapturedArea = MapNavigator.MapArea,
                .Pixels = New Integer(MapNavigator.MapArea.Width * MapNavigator.MapArea.Height - 1) {}}
            Stamp(expanded, samples, fullFoot, New Point(0, 271))
            ' Cover the left edge so only the expanded native toolbar can locate the coordinate strip.
            frame.Pixels(517 * client.Width + 510) = 0
            expanded.Pixels(287 * expanded.CapturedArea.Width) = 0
            check(MapNavigator.FindMapReadout(frame, visible, compact) = MapNavigator.MapArea AndAlso visible AndAlso Not compact,
                  "The native expanded toolbar locates the readout when inventory covers the lower-left border")
            check(MapNavigator.ReadMapPosition(expanded).Equals(New Point(99, 178)) AndAlso
                  MapNavigator.IdentifyMap(frame, expanded, New RespawnPlan()) = RespawnPlan.BuiltInMap,
                  "The expanded real map reads Mandara 99/178 with inventory overlapping its original landmark")
        End Using
    End Sub

    Private Sub CheckCompactBorder(check As Action(Of Boolean, String), samples As Bitmap, frame As GameTextReading)
        Const startY As Integer = 192
        Dim origin As New Point(267, 195), box As New Rectangle(origin, MapNavigator.CompactMapSize)
        Dim leftTop As New Rectangle(0, startY, 12, 12), rightTop As New Rectangle(164, startY, 12, 12)
        Dim leftFoot As New Rectangle(0, startY + 162, 12, 12), rightFoot As New Rectangle(164, startY + 162, 12, 12)
        Dim digits As New Rectangle(6, startY + 158, 68, 16)
        Dim visible As Boolean, compact As Boolean
        For Each diagonal In {True, False}
            Array.Clear(frame.Pixels)
            For Each corner In If(diagonal, {leftTop, rightFoot}, {rightTop, leftFoot})
                Stamp(frame, samples, corner, origin + New Size(corner.X, corner.Y - startY))
            Next
            check(MapNavigator.FindMapReadout(frame, visible, compact).IsEmpty AndAlso visible AndAlso compact,
                  "Opposite compact map corners still identify the layout when the toolbar and digits are covered")
            Stamp(frame, samples, digits, origin + New Size(6, 158))
            Dim area = MapNavigator.FindMapReadout(frame, visible, compact)
            Dim cut As New GameTextReading With {.ClientSize = frame.ClientSize, .CapturedArea = box,
                .Pixels = New Integer(box.Width * box.Height - 1) {}}
            For y = 0 To box.Height - 1
                Array.Copy(frame.Pixels, (origin.Y + y) * frame.CapturedArea.Width + origin.X, cut.Pixels, y * box.Width, box.Width)
            Next
            check(area = box AndAlso MapNavigator.FindMapReadout(cut, visible, compact) = box AndAlso visible AndAlso compact AndAlso
                  MapNavigator.ReadMapPosition(cut).Equals(New Point(332, 814)),
                  "The native 332/814 readout works at a moved compact border and in a cached crop without a toolbar")
        Next
        Array.Clear(frame.Pixels)
        Stamp(frame, samples, leftTop, origin)
        Stamp(frame, samples, rightFoot, origin + New Size(165, 162))
        Stamp(frame, samples, digits, origin + New Size(6, 158))
        check(MapNavigator.FindMapReadout(frame, visible, compact).IsEmpty AndAlso Not visible AndAlso Not compact,
              "A coordinate strip and corners at the wrong width do not identify an open compact map")
        Array.Clear(frame.Pixels)
        Stamp(frame, samples, New Rectangle(0, startY, 176, 44), origin)
        Stamp(frame, samples, digits, origin + New Size(6, 158))
        check(MapNavigator.FindMapReadout(frame, visible, compact) = box AndAlso visible AndAlso compact,
              "The native tinted toolbar locates 332/814 even when the opposite border is hidden")
        Dim second As New Point(628, 70)
        Stamp(frame, samples, leftTop, second)
        Stamp(frame, samples, rightFoot, second + New Size(164, 162))
        check(MapNavigator.FindMapReadout(frame, visible, compact).IsEmpty AndAlso visible AndAlso Not compact,
              "Two different compact map origins withhold both the position and the layout choice")
    End Sub

    Private Sub Stamp(frame As GameTextReading, image As Bitmap, source As Rectangle, destination As Point)
        For y = 0 To source.Height - 1
            Dim start = (destination.Y + y) * frame.CapturedArea.Width + destination.X
            For x = 0 To source.Width - 1
                frame.Pixels(start + x) = image.GetPixel(source.X + x, source.Y + y).ToArgb()
            Next
        Next
    End Sub
End Module
