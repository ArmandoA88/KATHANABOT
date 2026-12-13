Imports System.Drawing
Imports TantraBot

Friend Module ShambalaPortalReaderChecks
    Friend Sub Run(check As Action(Of Boolean, String))
        Dim size = MapNavigator.GameSize
        Dim frame As New GameTextReading With {.ClientSize = size, .CapturedArea = New Rectangle(Point.Empty, size),
                                              .Pixels = New Integer(size.Width * size.Height - 1) {}}
        check(ShambalaPortalReader.Inspect(frame) = PortalView.None, "Clear ground has no portal menu")

        ' Frame 470, cropped to the dialog and aligned to the 1024 x 768 client.
        Using stream = GetType(ShambalaPortalReaderChecks).Assembly.GetManifestResourceStream("ShambalaPortal.png"),
              menu As New Bitmap(stream)
            For y = 0 To menu.Height - 1
                For x = 0 To menu.Width - 1
                    frame.Pixels((259 + y) * size.Width + 312 + x) = menu.GetPixel(x, y).ToArgb()
                Next
            Next
        End Using
        check(ShambalaPortalReader.Inspect(frame) = PortalView.Destination AndAlso
              ShambalaPortalReader.Target = New Point(538, 353),
              "Only Entrada a Shambala in the Ciudad Anu portal selects the first row")
        CheckMapUnderPortal(check, frame)
        Dim original = DirectCast(frame.Pixels.Clone(), Integer())
        ' Restore the native solid glyph colors in place of the video's softened edges.
        For Each top In {294, 324, 349, 374, 399, 424, 449}
            For y = top To top + 7
                For x = 319 To 704
                    Dim index = y * size.Width + x
                    If ((original(index) >> 8) And 255) > 190 Then frame.Pixels(index) = If(top = 324, Color.Yellow, Color.White).ToArgb()
                Next
            Next
        Next
        check(ShambalaPortalReader.Inspect(frame) = PortalView.Destination, "Solid native white and yellow portal text is readable")
        For Each missing In {New Rectangle(464, 349, 95, 8), New Rectangle(484, 324, 55, 8),
                             New Rectangle(382, 294, 26, 8), New Rectangle(570, 449, 18, 8), New Rectangle(312, 259, 20, 20)}
            Array.Copy(original, frame.Pixels, original.Length)
            For y = missing.Top To missing.Bottom - 1
                Array.Clear(frame.Pixels, y * size.Width + missing.Left, missing.Width)
            Next
            check(ShambalaPortalReader.Inspect(frame) = PortalView.Blocked,
                  $"A portal missing menu evidence at {missing.Location} blocks selection and walking")
        Next
        Array.Copy(original, frame.Pixels, original.Length)
        frame.Pixels(349 * size.Width + 464) = Color.Black.ToArgb()
        check(ShambalaPortalReader.Inspect(frame) = PortalView.Blocked, "A damaged first-row glyph cannot select a destination")
        Array.Copy(original, frame.Pixels, original.Length)
        For y = 349 To 356
            ' Copy the price from the second row after the intact free label.
            Array.Copy(original, (y + 25) * size.Width + 480, frame.Pixels, y * size.Width + 563, 86)
        Next
        check(ShambalaPortalReader.Inspect(frame) = PortalView.Blocked, "An appended cost disqualifies the first row")
        Array.Copy(original, 0, frame.Pixels, 18 * size.Width + 30, original.Length - 18 * size.Width - 30)
        check(ShambalaPortalReader.Inspect(frame) = PortalView.Blocked AndAlso
              ShambalaPortalReader.Inspect(frame, New Rectangle(0, 0, 514, 520)) = PortalView.Blocked,
              "A moved Portal menu cannot authorize the original target or a map adjustment")
        frame.Pixels = original
        frame.ClientSize = New Size(1016, 782)
        check(ShambalaPortalReader.Inspect(frame) = PortalView.Blocked, "Video dimensions cannot be used as game client dimensions")
    End Sub

    Private Sub CheckMapUnderPortal(check As Action(Of Boolean, String), menu As GameTextReading)
        Dim frame As New GameTextReading With {.ClientSize = menu.ClientSize, .CapturedArea = menu.CapturedArea,
                                               .Pixels = DirectCast(menu.Pixels.Clone(), Integer())}
        ' The recorded portal covers three of the eight digit rows. Use the
        ' actual surviving pixels plus the native toolbar and map lettering.
        Using stream = GetType(ShambalaPortalReaderChecks).Assembly.GetManifestResourceStream("ShambalaMapSamples.png"),
              strips As New Bitmap(stream)
            Dim stamp As Action(Of Rectangle, Point) =
                Sub(source, dest)
                    For y = 0 To source.Height - 1
                        For x = 0 To source.Width - 1
                            frame.Pixels((dest.Y + y) * 1024 + dest.X + x) = strips.GetPixel(source.X + x, source.Y + y).ToArgb()
                        Next
                    Next
                End Sub
            stamp(New Rectangle(0, 0, 212, 32), New Point(510, 0))
            stamp(New Rectangle(0, 32, 194, 20), New Point(731, 18))
            stamp(New Rectangle(0, 52, 68, 5), New Point(516, 509))
        End Using
        Dim plan As New RespawnPlan
        plan.OtherMaps.Add(ShambalaRoute.MapName, ShambalaRoute.Create())
        Dim inspect = GetType(MapNavigator).GetMethod("InspectNavigationFrame", Reflection.BindingFlags.Static Or Reflection.BindingFlags.NonPublic)
        Dim read As Func(Of Object) = Function() inspect.Invoke(Nothing, {frame, True, True, Rectangle.Empty, plan, 45, True})
        Dim sample = read()
        Dim field As Func(Of String, Object) = Function(name) sample.GetType().GetField(name).GetValue(sample)
        check(PortalView.Destination.Equals(field("Portal")) AndAlso New Rectangle(510, 0, 514, 520).Equals(field("MapPanel")) AndAlso
              CStr(field("MapName")) = ShambalaRoute.MapName AndAlso field("DisplayPosition") Is Nothing AndAlso field("Position") Is Nothing,
              "The right-docked map's five exposed rows cannot imply 78/513 under the portal")
        sample = inspect.Invoke(Nothing, {frame, True, True, Rectangle.Empty, plan, 45, False})
        check(PortalView.None.Equals(field("Portal")) AndAlso field("Position") Is Nothing,
              "Saving Shambala in this account cannot enable portal recognition during another route")
        Dim original = frame.Pixels
        frame.Pixels = DirectCast(original.Clone(), Integer())
        For y = 259 To 508
            Array.Clear(frame.Pixels, y * 1024 + 510, 202)
        Next
        sample = read()
        check(PortalView.MapOverlap.Equals(field("Portal")) AndAlso CStr(field("MapName")) = ShambalaRoute.MapName AndAlso
              field("Position") Is Nothing, "Only a map move is possible when the right dock obscures the portal and X/Y")
        check(ShambalaPortalReader.Inspect(frame, New Rectangle(510, 1, 514, 520)) = PortalView.MapOverlap,
              "The live right dock one pixel below the corner still allows a map move")
        frame.Pixels = original

        ' Move only the native toolbar and landmark. The portal stays centered,
        ' leaving all eight rows of coordinate ink visible on the left.
        For y = 0 To 37
            Array.Copy(frame.Pixels, y * 1024 + 510, frame.Pixels, y * 1024, 514)
            Array.Clear(frame.Pixels, y * 1024 + 514, 510)
        Next
        For y = 509 To 513
            Array.Clear(frame.Pixels, y * 1024 + 516, 68)
        Next
        DrawCoordinates(frame, "82/511")
        sample = read()
        Dim early As New Point(82, 511)
        check(PortalView.Destination.Equals(field("Portal")) AndAlso New Rectangle(0, 0, 514, 520).Equals(field("MapPanel")) AndAlso
              CStr(field("MapName")) = ShambalaRoute.MapName AndAlso early.Equals(field("DisplayPosition")) AndAlso
              early.Equals(field("Position")) AndAlso Not CBool(field("OtherPanelOpen")),
              "The left-docked map reads 82/511 when the Ciudad Anu portal opens early")
        sample = inspect.Invoke(Nothing, {frame, True, True, Rectangle.Empty, plan, 45, False})
        check(PortalView.None.Equals(field("Portal")) AndAlso early.Equals(field("Position")),
              "Readable Shambala coordinates do not enable the portal outside this route")

        original = frame.Pixels
        frame.Pixels = DirectCast(original.Clone(), Integer())
        For y = 503 To 515
            Array.Clear(frame.Pixels, y * 1024 + 6, 68)
        Next
        DrawCoordinates(frame, "82/512")
        ' Put native map lettering through the first row, then cover the
        ' entire left side of the dialog as far as the dock's right rail.
        For y = 0 To 19
            Array.Copy(original, (18 + y) * 1024 + 221, frame.Pixels, (345 + y) * 1024 + 319, 194)
        Next
        sample = read()
        check(PortalView.MapOverlap.Equals(field("Portal")) AndAlso New Point(82, 512).Equals(field("Position")),
              "Map lettering through Entrada at 82/512 requests a clear view before selection")
        For y = 259 To 508
            If y < 345 OrElse y >= 365 Then Array.Clear(frame.Pixels, y * 1024 + 312, 202)
        Next
        ' The native dialog ornament can still be visible through the map.
        frame.Pixels(266 * 1024 + 318) = &HFFC08B59
        frame.Pixels(267 * 1024 + 320) = &HFF855320
        sample = read()
        check(PortalView.MapOverlap.Equals(field("Portal")) AndAlso New Point(82, 512).Equals(field("Position")) AndAlso
              Not CBool(field("OtherPanelOpen")) AndAlso ShambalaPortalReader.Inspect(frame) = PortalView.Blocked,
              "Only a verified left dock explains a partially covered Ciudad Anu menu")
        check(ShambalaPortalReader.Inspect(frame, New Rectangle(2, 1, 514, 520)) = PortalView.MapOverlap AndAlso
              ShambalaPortalReader.Inspect(frame, New Rectangle(25, 0, 514, 520)) = PortalView.Blocked,
              "Minor dock offsets can be cleared but a map over the click target is rejected")
        Dim overlap = frame.Pixels
        frame.Pixels = DirectCast(overlap.Clone(), Integer())
        frame.Pixels(300 * 1024 + 740) = &HFFC08B59
        frame.Pixels(301 * 1024 + 742) = &HFF855320
        sample = read()
        check(CBool(field("OtherPanelOpen")), "An unrelated panel still blocks map recovery during portal overlap")
        For Each missing In {New Rectangle(514, 324, 25, 8), New Rectangle(514, 349, 45, 8),
                             New Rectangle(548, 374, 18, 8), New Rectangle(695, 259, 17, 14)}
            frame.Pixels = DirectCast(overlap.Clone(), Integer())
            For y = missing.Top To missing.Bottom - 1
                Array.Clear(frame.Pixels, y * 1024 + missing.Left, missing.Width)
            Next
            sample = read()
            check(PortalView.Blocked.Equals(field("Portal")), $"Missing exposed evidence at {missing.Location} blocks map recovery")
        Next
        frame.Pixels = overlap
        For y = 349 To 356
            Array.Copy(original, (y + 25) * 1024 + 480, frame.Pixels, y * 1024 + 563, 86)
        Next
        sample = read()
        check(PortalView.Blocked.Equals(field("Portal")), "An exposed first-row price also blocks a partially covered menu")
        frame.Pixels = original

        plan.OtherMaps.Add("Duplicate landmark", ShambalaRoute.Create())
        sample = read()
        check(early.Equals(field("DisplayPosition")) AndAlso field("Position") Is Nothing,
              "Two matching landmarks cannot authorize the portal even with complete digits")
        plan.OtherMaps.Remove("Duplicate landmark")
        For y = 506 To 512
            Array.Clear(frame.Pixels, y * 1024 + 6, 68)
            sample = read()
            check(field("DisplayPosition") Is Nothing AndAlso field("Position") Is Nothing,
                  $"A partial left-docked coordinate with {513 - y} rows cannot supply a portal position")
        Next
        DrawCoordinates(frame, "82/511")
        For y = 18 To 37
            Array.Clear(frame.Pixels, y * 1024 + 221, 194)
        Next
        sample = read()
        check(early.Equals(field("DisplayPosition")) AndAlso field("Position") Is Nothing,
              "The menu and complete digits alone cannot identify the map")
    End Sub

    Private Sub DrawCoordinates(frame As GameTextReading, text As String)
        Dim x = 10
        For Each digit In text
            Dim glyph = If(digit = "/"c, "060001E00018",
                CharacterNameReader.Glyphs.Value.First(Function(entry) entry.Value = digit.ToString()).Key)
            For column = 0 To glyph.Length - 1 Step 4
                Dim bits = Convert.ToInt32(glyph.Substring(column, 4), 16)
                For y = 0 To 12
                    If (bits And (1 << y)) <> 0 Then frame.Pixels((503 + y) * 1024 + x) = Color.White.ToArgb()
                Next
                x += 1
            Next
            x += 1
        Next
    End Sub
End Module
