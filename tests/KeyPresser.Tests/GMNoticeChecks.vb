Imports System.Drawing
Imports System.Reflection
Imports TantraBot

Friend Module GMNoticeChecks
    Private ReadOnly Detect As Func(Of GameTextReading, Point, Rectangle) =
        GetType(MapNavigator).GetMethod("GameNoticeBounds", BindingFlags.Static Or BindingFlags.NonPublic).
            CreateDelegate(Of Func(Of GameTextReading, Point, Rectangle))()

    Friend Sub Run(check As Action(Of Boolean, String))
        Using stream = GetType(GMNoticeChecks).Assembly.GetManifestResourceStream("GMNoticeSamples.png"), native As New Bitmap(stream)
            For Each origin In {Point.Empty, New Point(516, 220)}
                Dim footprint As New Rectangle(origin, New Size(330, 466))
                Dim area = If(origin.IsEmpty, New Rectangle(Point.Empty, MapNavigator.GameSize), footprint)
                Dim frame As New GameTextReading With {.ClientSize = MapNavigator.GameSize, .CapturedArea = area,
                    .Pixels = New Integer(area.Width * area.Height - 1) {}}
                Dim offsets = {New Point(55, 37), Point.Empty, New Point(320, 0), New Point(0, 456), New Point(320, 456)}
                For sample = 0 To offsets.Length - 1
                    Dim at = origin + New Size(offsets(sample).X - area.X, offsets(sample).Y - area.Y)
                    For y = 0 To 9
                        For x = 0 To If(sample = 0, 55, 9)
                            frame.Pixels((at.Y + y) * area.Width + at.X + x) = native.GetPixel(x, 10 * sample + y).ToArgb()
                        Next
                    Next
                Next
                Dim panel = Detect(frame, origin)
                check(Not MapNavigator.FindGameNoticeButton(frame).HasValue, "The panel alone cannot authorize a notice click")
                Using button = GMNoticeButton.Create()
                    For y = 0 To button.Height - 1
                        For x = 0 To button.Width - 1
                            frame.Pixels((origin.Y - area.Y + 430 + y) * area.Width + origin.X - area.X + 130 + x) = button.GetPixel(x, y).ToArgb()
                        Next
                    Next
                End Using
                check(MapNavigator.FindGameNoticeButton(frame).Equals(origin + New Size(162, 440)),
                      "A native GM notice targets the center of its own Aceptar button")
                check(panel = footprint AndAlso panel.Contains(origin + New Size(162, 440)) AndAlso
                      panel.Contains(origin + New Size(329, 465)) AndAlso Not panel.Contains(origin + New Size(330, 465)),
                      $"The complete native GM notice bounds at {origin.X}/{origin.Y} include Aceptar and the outer rails")
                Dim first = (origin.Y - area.Y) * area.Width + origin.X - area.X
                Dim letter = first + 37 * area.Width + 55, white = frame.Pixels(letter)
                frame.Pixels(letter) = 0
                check(Detect(frame, origin).IsEmpty AndAlso Not MapNavigator.FindGameNoticeButton(frame).HasValue,
                      "A damaged GM title is insufficient to classify an ornate game panel")
                frame.Pixels(letter) = white
                For Each corner In {New Point(6, 7), New Point(328, 0), New Point(0, 465), New Point(321, 459)}
                    Dim i = first + corner.Y * area.Width + corner.X, saved = frame.Pixels(i)
                    frame.Pixels(i) = 0
                    check(Detect(frame, origin).IsEmpty, $"A hidden notice border at {corner.X}/{corner.Y} keeps its extent unknown")
                    frame.Pixels(i) = saved
                Next
                Dim clipped As New GameTextReading With {.ClientSize = frame.ClientSize,
                    .CapturedArea = New Rectangle(origin.X, origin.Y, 329, 466), .Pixels = New Integer(329 * 466 - 1) {}}
                check(Detect(clipped, origin).IsEmpty AndAlso Detect(frame, origin + New Size(1, 0)).IsEmpty,
                      "A clipped notice or a different ornate origin cannot claim a known clear rectangle")
                frame.Pixels = {0}
                check(Detect(frame, origin).IsEmpty, "A short frame buffer cannot supply GM notice bounds")
            Next
        End Using
    End Sub
End Module

Friend Module GMNoticeButton
    Friend Function Create() As Bitmap
        ' White pixels from the native 64 by 20 Aceptar button at 130/430.
        Dim ink = {
            "...#......................#...........",
            "..#.#.....................#...........",
            "..#.#....###...###..#.##..##..###..#.#",
            "..#.#...#...#.#...#.##..#.#..#...#.##.",
            ".#...#..#.....#####.#...#.#...####.#..",
            ".#####..#.....#.....#...#.#..#...#.#..",
            "#.....#.#...#.#...#.##..#.#..#..##.#..",
            "#.....#..###...###..#.##..##..##.#.#..",
            "....................#.................",
            "....................#................."}
        Dim button As New Bitmap(64, 20)
        For y = 0 To ink.Length - 1
            For x = 0 To ink(y).Length - 1
                If ink(y)(x) = "#"c Then button.SetPixel(x + 12, y + 6, Color.White)
            Next
        Next
        Return button
    End Function
End Module
