Imports System.Drawing
Imports System.Text.Json

Module CalibratedAreaTests
    Public Sub Run()
        MovingVariableControlsUseOneSearchArea()
        CompleteBoundsAreRequired()
        InvalidSearchNeverWidens()
        BindScaledClientsWithoutChangingSavedSettings()
        LegacyAndManualGeometryStayIndependent()
        OwnedOverlayPreview()
        Console.WriteLine("PASS: one raffle search area follows moving variable controls, scales safely on runtime clones, ignores legacy inner limits, rejects clipped detections, and preserves strict manual geometry.")
    End Sub

    Private Function Profile() As RaffleBettingProfile
        Return New RaffleBettingProfile With {
            .UseCalibratedAreas = True, .AutomaticLayoutEnabled = True,
            .TriggerWords = "raffle", .SubmitWords = "enter" & vbLf & "enter raffle", .SelectedNumber = 7,
            .ReferenceWidth = 1000, .ReferenceHeight = 800,
            .PanelRegion = New RectRegion(20, 30, 740, 520),
            .GridRegion = New RectRegion(40, 130, 680, 320),
            .SubmitRegion = New RectRegion(200, 480, 350, 60),
            .CostRegion = Nothing, .Rows = 0, .Columns = 0}
    End Function

    Private Function Layout(rows As Integer, columns As Integer, width As Integer, height As Integer, gap As Integer) As RaffleBettingDetectedLayout
        Dim result As New RaffleBettingDetectedLayout With {
            .PanelRegion = New Rectangle(35, 50, 690, 495),
            .SubmitRegion = New Rectangle(250, 490, 200, 35),
            .CostRegion = New Rectangle(50, 70, 200, 20),
            .EntryText = "Entry: Free.", .SubmitText = "Enter raffle", .Rows = rows, .Columns = columns}
        For number = 1 To rows * columns
            Dim row = (number - 1) \ columns
            Dim column = (number - 1) Mod columns
            result.Buttons.Add(number, New Rectangle(50 + column * (width + gap), 145 + row * (height + gap), width - If(number Mod 3 = 0, 2, 0), height))
        Next
        result.GridRegion = result.Buttons.Values.Aggregate(Function(first, second) Rectangle.Union(first, second))
        Return result
    End Function

    Private Sub MovingVariableControlsUseOneSearchArea()
        Dim profile = CalibratedAreaTests.Profile()
        Check(RaffleBettingRules.ValidateProfile(profile) = "", "automatic search needs no fixed rows, columns or legacy cost rectangle")
        For Each shape In New (Rows As Integer, Columns As Integer, Width As Integer, Height As Integer, Gap As Integer)() {
            (2, 3, 70, 24, 7), (4, 5, 110, 42, 8), (4, 10, 50, 32, 5)}
            Dim actual = Layout(shape.Rows, shape.Columns, shape.Width, shape.Height, shape.Gap)
            Dim before = actual.Buttons.ToDictionary(Function(pair) pair.Key, Function(pair) pair.Value)
            Check(RaffleBettingRules.MatchesCalibratedAreas(profile, actual), "different number counts, button sizes and gaps remain live detector coordinates")
            Check(actual.Buttons.All(Function(pair) before(pair.Key) = pair.Value), "search checks never replace detections with fixed cells")
        Next

        ' The whole dialog can move and change shape inside the broad search ROI.
        Dim moved = Layout(2, 3, 70, 24, 7)
        moved.PanelRegion = New Rectangle(300, 35, 445, 270)
        moved.CostRegion = New Rectangle(320, 55, 200, 20)
        moved.SubmitRegion = New Rectangle(490, 95, 200, 35)
        For number = 1 To 6
            moved.Buttons(number) = New Rectangle(320 + ((number - 1) Mod 3) * 130, 150 + ((number - 1) \ 3) * 70, 120, 55)
        Next
        moved.GridRegion = moved.Buttons.Values.Aggregate(Function(first, second) Rectangle.Union(first, second))
        Check(RaffleBettingRules.MatchesCalibratedAreas(profile, moved), "new dialog position and size can place Enter above its buttons and outside legacy submit bounds")

        Dim edge = Layout(1, 1, 70, 24, 7)
        edge.PanelRegion = New Rectangle(20, 30, 740, 520)
        edge.CostRegion = New Rectangle(20, 30, 100, 20)
        edge.GridRegion = New Rectangle(20, 100, 740, 350)
        edge.Buttons(1) = New Rectangle(20, 100, 740, 350)
        edge.SubmitRegion = New Rectangle(500, 500, 260, 50)
        Check(RaffleBettingRules.MatchesCalibratedAreas(profile, edge), "complete controls exactly on search boundaries remain usable")
    End Sub

    Private Sub CompleteBoundsAreRequired()
        Dim profile = CalibratedAreaTests.Profile()
        Check(Not RaffleBettingRules.MatchesCalibratedAreas(profile, Nothing), "a missing detection cannot authorize input")
        Check(Not RaffleBettingRules.MatchesCalibratedAreas(Nothing, Layout(2, 3, 70, 24, 7)), "a missing profile cannot authorize input")
        For Each mutate In New Action(Of RaffleBettingDetectedLayout)() {
            Sub(value) value.PanelRegion = New Rectangle(19, 50, 690, 495),
            Sub(value) value.PanelRegion = New Rectangle(35, 50, 730, 495),
            Sub(value) value.CostRegion = New Rectangle(19, 70, 200, 20),
            Sub(value) value.CostRegion = New Rectangle(50, 540, 200, 20),
            Sub(value) value.GridRegion = New Rectangle(19, 145, 600, 100),
            Sub(value) value.SubmitRegion = New Rectangle(19, 490, 200, 35),
            Sub(value) value.SubmitRegion = New Rectangle(600, 490, 200, 35),
            Sub(value) value.Buttons(1) = New Rectangle(19, 145, 70, 24),
            Sub(value) value.Buttons(1) = New Rectangle(700, 145, 70, 24),
            Sub(value) value.Buttons(1) = New Rectangle(50, 540, 70, 24),
            Sub(value) value.Buttons(1) = Rectangle.Empty,
            Sub(value) value.Buttons(1) = New Rectangle(Integer.MaxValue - 1, 145, Integer.MaxValue, 24),
            Sub(value) value.CostRegion = Rectangle.Empty,
            Sub(value) value.GridRegion = Rectangle.Empty,
            Sub(value) value.SubmitRegion = Rectangle.Empty,
            Sub(value) value.PanelRegion = Rectangle.Empty,
            Sub(value) value.Buttons.Clear(),
            Sub(value) value.Buttons = Nothing}
            Dim actual = Layout(2, 3, 70, 24, 7)
            mutate(actual)
            Check(Not RaffleBettingRules.MatchesCalibratedAreas(profile, actual), "every complete current cost, panel, grid, button and submit must fit the search, including overflow checks")
        Next
        Dim full = profile.Clone()
        full.UseCalibratedAreas = False
        Check(RaffleBettingRules.MatchesCalibratedAreas(full, Layout(2, 3, 70, 24, 7)), "full-game automatic mode accepts complete live detections inside the client")
        For Each mutate In New Action(Of RaffleBettingDetectedLayout)() {
            Sub(value) value.PanelRegion = New Rectangle(-1, 50, 690, 495),
            Sub(value) value.CostRegion = New Rectangle(900, 70, 200, 20),
            Sub(value) value.GridRegion = New Rectangle(50, 750, 600, 100),
            Sub(value) value.SubmitRegion = New Rectangle(900, 490, 200, 35),
            Sub(value) value.Buttons(1) = New Rectangle(-1, 145, 70, 24),
            Sub(value) value.Buttons.Clear()}
            Dim actual = Layout(2, 3, 70, 24, 7)
            mutate(actual)
            Check(Not RaffleBettingRules.MatchesCalibratedAreas(full, actual), "full-game mode also rejects incomplete or clipped current controls")
        Next
    End Sub

    Private Sub InvalidSearchNeverWidens()
        For Each mutate In New Action(Of RaffleBettingProfile)() {
            Sub(value) value.ReferenceWidth = 0,
            Sub(value) value.ReferenceHeight = -1,
            Sub(value) value.PanelRegion = Nothing,
            Sub(value) value.PanelRegion = New RectRegion(20, 30, 0, 520),
            Sub(value) value.PanelRegion = New RectRegion(-1, 30, 740, 520),
            Sub(value) value.PanelRegion = New RectRegion(300, 30, 740, 520),
            Sub(value) value.PanelRegion = New RectRegion(20, 30, 740, Integer.MaxValue),
            Sub(value) value.MaximumEntryCost = -1,
            Sub(value) value.TriggerWords = ""}
            Dim invalid = Profile()
            mutate(invalid)
            Dim before = JsonSerializer.Serialize(invalid)
            Check(RaffleBettingRules.ValidateProfile(invalid).Length > 0, "invalid original search or settings require a correction")
            Check(Not RaffleBettingRules.TryBindAutomaticFrame(invalid, 1280, 720), "invalid original geometry cannot be scaled, clipped or widened to the client")
            Check(JsonSerializer.Serialize(invalid) = before, "failed binding leaves every setting and rectangle unchanged")
            Check(Not RaffleBettingRules.MatchesCalibratedAreas(invalid, Layout(2, 3, 70, 24, 7)), "invalid search does not fall back to the whole game")
        Next
        For Each dimensions In New Size() {New Size(0, 800), New Size(1000, 0), New Size(-1, 800), New Size(1000, -1)}
            Dim valid = Profile()
            Dim before = JsonSerializer.Serialize(valid)
            Check(Not RaffleBettingRules.TryBindAutomaticFrame(valid, dimensions.Width, dimensions.Height) AndAlso JsonSerializer.Serialize(valid) = before,
                  "invalid current client dimensions do not mutate a valid saved search")
        Next
        Check(Not RaffleBettingRules.TryBindAutomaticFrame(Nothing, 1000, 800), "no missing-profile binding")
    End Sub

    Private Sub BindScaledClientsWithoutChangingSavedSettings()
        Dim saved = Profile()
        Dim original = JsonSerializer.Serialize(saved)
        Dim restored = JsonSerializer.Deserialize(Of RaffleBettingProfile)(original)
        For Each dimensions In New Size() {New Size(1000, 800), New Size(500, 400), New Size(1280, 720), New Size(333, 267)}
            Dim runtime = restored.Clone()
            Check(RaffleBettingRules.TryBindAutomaticFrame(runtime, dimensions.Width, dimensions.Height), "automatic runtime search binds each current client size")
            Check(RaffleBettingRules.IsSameLayout(runtime, dimensions.Width, dimensions.Height), "bound reference size becomes the current frame size")
            Check(Not RaffleBettingRules.IsSameLayout(runtime, dimensions.Width + 1, dimensions.Height), "a resize after number selection still fails the strict transaction guard")
            Check(RaffleBettingRules.ValidateProfile(runtime) = "", "a proportional search remains valid while legacy inner boxes stay unchanged")
            Check(JsonSerializer.Serialize(saved) = original AndAlso JsonSerializer.Serialize(restored) = original, "binding runtime clones does not rewrite saved or JSON-restored calibration")
        Next
        Dim half = saved.Clone()
        Check(RaffleBettingRules.TryBindAutomaticFrame(half, 500, 400) AndAlso half.PanelRegion.X = 10 AndAlso half.PanelRegion.Y = 15 AndAlso half.PanelRegion.W = 370 AndAlso half.PanelRegion.H = 260,
              "half-size clients proportionally scale one search ROI")
        Dim rounded = saved.Clone()
        Check(RaffleBettingRules.TryBindAutomaticFrame(rounded, 333, 267) AndAlso rounded.PanelRegion.X = 6 AndAlso rounded.PanelRegion.Y = 10 AndAlso rounded.PanelRegion.W = 248 AndAlso rounded.PanelRegion.H = 174,
              "left and top floor while right and bottom ceil, preserving selected edge pixels")
        Dim tiny = saved.Clone()
        Check(RaffleBettingRules.TryBindAutomaticFrame(tiny, 1, 1) AndAlso tiny.PanelRegion.X = 0 AndAlso tiny.PanelRegion.Y = 0 AndAlso tiny.PanelRegion.W = 1 AndAlso tiny.PanelRegion.H = 1,
              "small valid clients retain a nonempty bounded search; the detector still decides whether controls exist")

        Dim large = saved.Clone()
        large.ReferenceWidth = Integer.MaxValue
        large.ReferenceHeight = Integer.MaxValue
        large.PanelRegion = New RectRegion(Integer.MaxValue - 10, Integer.MaxValue - 10, 10, 10)
        Check(RaffleBettingRules.TryBindAutomaticFrame(large, Integer.MaxValue, Integer.MaxValue) AndAlso large.PanelRegion.X = Integer.MaxValue - 10 AndAlso large.PanelRegion.W = 10,
              "integer edge mapping handles maximum dimensions without multiplication or ceiling overflow")
        Dim full = saved.Clone()
        full.UseCalibratedAreas = False
        Check(RaffleBettingRules.TryBindAutomaticFrame(full, 1280, 720) AndAlso full.ReferenceWidth = 1280 AndAlso full.ReferenceHeight = 720 AndAlso full.PanelRegion.X = 0 AndAlso full.PanelRegion.Y = 0 AndAlso full.PanelRegion.W = 1280 AndAlso full.PanelRegion.H = 720,
              "full-game automatic mode binds the entire current client")
    End Sub

    Private Sub LegacyAndManualGeometryStayIndependent()
        Dim automatic = Profile()
        automatic.GridRegion = Nothing
        automatic.SubmitRegion = New RectRegion(-200, 0, Integer.MaxValue, 0)
        automatic.CostRegion = Nothing
        Check(RaffleBettingRules.ValidateProfile(automatic) = "" AndAlso RaffleBettingRules.MatchesCalibratedAreas(automatic, Layout(2, 3, 70, 24, 7)),
              "automatic detection ignores missing and invalid legacy number, cost and submit rectangles")
        Check(RaffleBettingRules.TryBindAutomaticFrame(automatic, 1280, 720) AndAlso automatic.GridRegion Is Nothing AndAlso automatic.SubmitRegion.X = -200,
              "binding changes only the runtime reference and search ROI, not unrelated legacy metadata")
        Dim saved = Profile()
        Dim clone = saved.Clone()
        clone.PanelRegion.X += 1
        clone.GridRegion.W -= 1
        clone.SubmitRegion.Y += 1
        Check(saved.PanelRegion.X = 20 AndAlso saved.GridRegion.W = 680 AndAlso saved.SubmitRegion.Y = 480, "clone owns all saved and legacy rectangles")
        For Each kind In {RaffleBettingKind.Raffle, RaffleBettingKind.RegularBet}
            Dim normalized = saved.Clone()
            RaffleBettingRules.ApplySimpleDefaults(normalized, kind, 1280, 720)
            Check(normalized.ReferenceWidth = 1000 AndAlso normalized.ReferenceHeight = 800 AndAlso normalized.PanelRegion.X = 20 AndAlso normalized.PanelRegion.W = 740,
                  "default normalization retains original calibration dimensions for later runtime proportional binding")
        Next
        Dim manual = saved.Clone()
        manual.AutomaticLayoutEnabled = False
        manual.Rows = 4
        manual.Columns = 5
        manual.CostRegion = New RectRegion(40, 60, 200, 30)
        Check(RaffleBettingRules.ValidateProfile(manual) = "", "legacy manual fixed-grid mode remains valid")
        Dim original = JsonSerializer.Serialize(manual)
        Check(RaffleBettingRules.TryBindAutomaticFrame(manual, 1000, 800) AndAlso JsonSerializer.Serialize(manual) = original, "manual current-size check never mutates settings")
        Check(Not RaffleBettingRules.TryBindAutomaticFrame(manual, 500, 400) AndAlso JsonSerializer.Serialize(manual) = original, "manual grid coordinates are never scaled automatically")
        manual.GridRegion = Nothing
        Check(RaffleBettingRules.ValidateProfile(manual).Length > 0, "manual mode still requires its original inner rectangles")
    End Sub

    Private Sub OwnedOverlayPreview()
        Dim profile = CalibratedAreaTests.Profile()
        Dim original = JsonSerializer.Serialize(profile)
        Dim background = Color.FromArgb(11, 17, 23)
        Using source As New Bitmap(profile.ReferenceWidth, profile.ReferenceHeight)
            Using graphics = System.Drawing.Graphics.FromImage(source)
                graphics.Clear(background)
            End Using
            source.SetPixel(100, 110, Color.Magenta)
            Using preview = RaffleBettingImages.BuildOverlayPreview(source, profile)
                Check(preview IsNot source AndAlso preview.Size = New Size(740, 520), "custom preview is an owned search crop")
                Check(preview.GetPixel(80, 80).ToArgb() = Color.Magenta.ToArgb(), "search crop preserves translated source pixels")
                Check(HasMarkerNear(preview, 0, 250, Function(color) color.R > 180 AndAlso color.G > 130 AndAlso color.B < 120), "saved search boundary is gold")
                Check(Not HasMarkerNear(preview, 20, 250, Function(color) color.G > 150 AndAlso color.R < 120 AndAlso color.B < 150), "no stale saved grid is drawn when no dialog exists")
                Check(Not HasMarkerNear(preview, 180, 470, Function(color) color.G > 150 AndAlso color.B > 150 AndAlso color.R < 120), "no stale saved submit is drawn when no dialog exists")
            End Using
            Dim actual = Layout(2, 3, 70, 24, 7)
            Using preview = RaffleBettingImages.BuildOverlayPreview(source, profile, actual)
                Dim first = actual.Buttons(1)
                Check(HasMarkerNear(preview, first.Left - 20, first.Top + first.Height \ 2 - 30, Function(color) color.G > 150 AndAlso color.R < 120 AndAlso color.B < 150), "current detected number buttons are outlined")
                Check(HasMarkerNear(preview, actual.SubmitRegion.Left - 20, actual.SubmitRegion.Top + actual.SubmitRegion.Height \ 2 - 30,
                                    Function(color) color.G > 150 AndAlso color.B > 150 AndAlso color.R < 120), "current detected submit bounds are cyan")
            End Using
            Dim full = profile.Clone()
            full.UseCalibratedAreas = False
            Using preview = RaffleBettingImages.BuildOverlayPreview(source, full, actual)
                Check(preview.Size = actual.PanelRegion.Size, "full-game automatic detection retains the readable tight detected crop")
            End Using
            Using preview = RaffleBettingImages.BuildOverlayPreview(source, full)
                Check(preview.Size = source.Size AndAlso preview IsNot source, "full-game mode shows its full search when no dialog exists")
            End Using
            Check(source.GetPixel(40, 280).ToArgb() = background.ToArgb() AndAlso source.GetPixel(200, 500).ToArgb() = background.ToArgb() AndAlso source.GetPixel(100, 110).ToArgb() = Color.Magenta.ToArgb(),
                  "drawing and disposing owned previews never alters or disposes source frames")
        End Using
        Using resized As New Bitmap(500, 400)
            Using graphics = System.Drawing.Graphics.FromImage(resized)
                graphics.Clear(background)
            End Using
            Dim fresh As New RaffleBettingDetectedLayout With {
                .PanelRegion = New Rectangle(15, 20, 360, 250), .CostRegion = New Rectangle(20, 30, 120, 15),
                .GridRegion = New Rectangle(20, 60, 300, 130), .SubmitRegion = New Rectangle(100, 210, 160, 30)}
            fresh.Buttons.Add(1, New Rectangle(20, 60, 90, 50))
            Using preview = RaffleBettingImages.BuildOverlayPreview(resized, profile, fresh)
                Check(preview.Size = New Size(370, 260), "preview binds a clone to the resized proportional search")
                Check(HasMarkerNear(preview, 10, 70, Function(color) color.G > 150 AndAlso color.R < 120 AndAlso color.B < 150), "resized preview uses fresh detected coordinates")
            End Using
            Using preview = RaffleBettingImages.BuildOverlayPreview(resized, profile, Layout(2, 3, 70, 24, 7))
                Check(preview.Size = New Size(370, 260) AndAlso preview.GetPixel(240, 160).ToArgb() = background.ToArgb(), "out-of-search stale detections are omitted instead of drawing legacy controls")
            End Using
            Dim invalid = profile.Clone()
            invalid.PanelRegion.X = -1
            Using preview = RaffleBettingImages.BuildOverlayPreview(resized, invalid, fresh)
                Check(preview.Size = resized.Size AndAlso preview.GetPixel(20, 80).ToArgb() = background.ToArgb(), "invalid original search returns an owned raw copy without fallback overlays")
            End Using
            Check(resized.GetPixel(20, 80).ToArgb() = background.ToArgb(), "resized preview retains its source")
        End Using
        Check(JsonSerializer.Serialize(profile) = original, "preview rendering does not save runtime scaling back into profile settings")
    End Sub

    Private Function HasMarkerNear(bitmap As Bitmap, x As Integer, y As Integer, matches As Func(Of Color, Boolean)) As Boolean
        For sampleY = Math.Max(0, y - 3) To Math.Min(bitmap.Height - 1, y + 3)
            For sampleX = Math.Max(0, x - 3) To Math.Min(bitmap.Width - 1, x + 3)
                If matches(bitmap.GetPixel(sampleX, sampleY)) Then Return True
            Next
        Next
        Return False
    End Function

    Private Sub Check(condition As Boolean, description As String)
        If Not condition Then Throw New InvalidOperationException("Raffle search area: " & description)
    End Sub
End Module
