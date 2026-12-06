Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms
Imports TantraBot

Friend Module PixelCoordinateChecks
    Public Sub Run(check As Action(Of Boolean, String))
        Dim selected As New Point(-1, -1)
        Dim absolute As New PixelTriggerRule With {.UsePixelCoordinates = True, .PixelX = 3, .PixelY = 2}
        check(absolute.TryResolvePoint(New Size(10, 8), selected) AndAlso selected = New Point(3, 2),
              "Manual coordinates resolve before color calibration or enabling")
        check(absolute.TryResolvePoint(New Size(100, 80), selected) AndAlso selected = New Point(3, 2),
              "Manual coordinates remain exact after target resize")
        absolute.PixelX = 9
        absolute.PixelY = 7
        check(absolute.TryResolvePoint(New Size(10, 8), selected) AndAlso selected = New Point(9, 7),
              "Manual coordinates include the last client pixel")
        absolute.PixelX = 10
        absolute.RelativeX = 0.5
        check(Not absolute.TryResolvePoint(New Size(10, 8), selected) AndAlso selected = Point.Empty,
              "An out-of-bounds manual X is unavailable instead of clamping or using relative coordinates")
        absolute.PixelX = 3
        absolute.PixelY = 8
        check(Not absolute.TryResolvePoint(New Size(10, 8), selected), "An out-of-bounds manual Y is unavailable")
        absolute.PixelY = -1
        check(Not absolute.TryResolvePoint(New Size(10, 8), selected), "Negative manual coordinates cannot resolve")
        absolute.PixelY = 2
        check(Not absolute.TryResolvePoint(Size.Empty, selected) AndAlso Not absolute.TryResolvePoint(New Size(0, 8), selected),
              "Empty client sizes cannot resolve a manual pixel")
        absolute.PixelX = 0
        absolute.PixelY = 0
        check(absolute.TryResolvePoint(New Size(1, 1), selected) AndAlso selected = Point.Empty, "Manual origin resolves in a one-pixel client")

        Dim legacy As New PixelTriggerRule With {.HasPoint = True, .RelativeX = 0.25, .RelativeY = 0.5}
        check(legacy.TryResolvePoint(New Size(101, 51), selected) AndAlso selected = New Point(25, 25),
              "Legacy normalized coordinates still resolve to their source pixel")
        check(legacy.TryResolvePoint(New Size(201, 101), selected) AndAlso selected = New Point(50, 50),
              "Legacy normalized coordinates retain proportional resize behavior")
        legacy.RelativeX = 1
        legacy.RelativeY = 1
        check(legacy.TryResolvePoint(New Size(10, 8), selected) AndAlso selected = New Point(9, 7),
              "Legacy normalized endpoint one maps to the final client pixel")
        check(legacy.TryResolvePoint(New Size(1, 1), selected) AndAlso selected = Point.Empty,
              "Legacy coordinates resolve safely for one-pixel dimensions")
        For Each invalid In {Double.NaN, Double.PositiveInfinity, -0.01, 1.01}
            legacy.RelativeX = invalid
            check(Not legacy.TryResolvePoint(New Size(10, 8), selected), $"Invalid legacy normalized value {invalid} cannot resolve")
        Next

        For Each invalid In {New Point(-1, 0), New Point(0, -1), New Point(8192, 0), New Point(0, 8192)}
            Dim malformed As New PixelTriggerRule With {.UsePixelCoordinates = True, .HasPoint = True, .PixelX = invalid.X, .PixelY = invalid.Y}
            malformed.Normalize(PixelTriggerRule.HealthDefault())
            check(Not malformed.HasPoint AndAlso malformed.PixelX = 0 AndAlso malformed.PixelY = 0,
                  $"Invalid saved manual coordinate {invalid} clears calibration and resets coordinates")
        Next
        Dim maximum As New PixelTriggerRule With {.UsePixelCoordinates = True, .HasPoint = True, .PixelX = 8191, .PixelY = 8191}
        maximum.Normalize(PixelTriggerRule.HealthDefault())
        check(maximum.HasPoint AndAlso maximum.TryResolvePoint(New Size(8192, 8192), selected) AndAlso selected = New Point(8191, 8191),
              "Largest supported manual coordinates remain exact and calibrated")

        Using image As New Bitmap(10, 4)
            image.SetPixel(3, 1, Color.FromArgb(220, 15, 25))
            image.SetPixel(6, 2, Color.FromArgb(15, 25, 220))
            absolute.PixelX = 3
            absolute.PixelY = 1
            absolute.TryResolvePoint(image.Size, selected)
            check(image.GetPixel(selected.X, selected.Y) = Color.FromArgb(220, 15, 25), "Manual health sampling selects the exact red-bar pixel")
            absolute.PixelX = 6
            absolute.PixelY = 2
            absolute.TryResolvePoint(image.Size, selected)
            check(image.GetPixel(selected.X, selected.Y) = Color.FromArgb(15, 25, 220), "Manual mana sampling selects the exact blue-bar pixel")
        End Using
        CheckPersistence(check)
        CheckControlEdits(check)
    End Sub

    Private Sub CheckPersistence(check As Action(Of Boolean, String))
        Dim directoryPath = Path.Combine(Path.GetTempPath(), "PixelCoordinate.Tests-" & Guid.NewGuid().ToString("N"))
        Dim filePath = Path.Combine(directoryPath, "settings.json")
        Try
            Dim settings As New KeyPresserSettings With {.HealthPixel = New PixelTriggerRule With {
                .UsePixelCoordinates = True, .HasPoint = True, .Enabled = True, .PixelX = 123, .PixelY = 45, .Red = 200, .Green = 15, .Blue = 25
            }}
            settings.Save(filePath)
            Dim loaded = KeyPresserSettings.Load(filePath)
            check(loaded.HealthPixel.UsePixelCoordinates AndAlso loaded.HealthPixel.HasPoint AndAlso loaded.HealthPixel.PixelX = 123 AndAlso loaded.HealthPixel.PixelY = 45,
                  "Manual coordinate mode, calibration and exact X/Y round-trip through settings")
            settings.HealthPixel.HasPoint = False
            settings.Save(filePath)
            loaded = KeyPresserSettings.Load(filePath)
            check(Not loaded.HealthPixel.HasPoint AndAlso loaded.HealthPixel.PixelX = 123 AndAlso loaded.HealthPixel.PixelY = 45,
                  "Uncalibrated manually entered coordinates are retained when settings save")
            File.WriteAllText(filePath, "{""HealthPixel"":{""HasPoint"":true,""RelativeX"":0.25,""RelativeY"":0.5}}")
            loaded = KeyPresserSettings.Load(filePath)
            Dim selected As Point
            check(Not loaded.HealthPixel.UsePixelCoordinates AndAlso loaded.HealthPixel.HasPoint AndAlso
                  loaded.HealthPixel.TryResolvePoint(New Size(101, 51), selected) AndAlso selected = New Point(25, 25),
                  "Old pixel settings without absolute fields retain calibrated normalized behavior")
        Finally
            If File.Exists(filePath) Then File.Delete(filePath)
            If File.Exists(filePath & ".tmp") Then File.Delete(filePath & ".tmp")
            If Directory.Exists(directoryPath) Then Directory.Delete(directoryPath)
        End Try
    End Sub

    Private Sub CheckControlEdits(check As Action(Of Boolean, String))
        Using watch As New PixelWatchControl("Coordinate test", "9", Color.Red)
            watch.SetTargetSize(New Size(101, 81))
            watch.SetPickedPixel(New PointF(0.5F, 0.25F), Color.FromArgb(220, 15, 25), New Size(101, 81))
            Dim rule = watch.ReadRule()
            check(rule.UsePixelCoordinates AndAlso rule.HasPoint AndAlso rule.PixelX = 50 AndAlso rule.PixelY = 20,
                  "Picking a preview with known source size records exact manual X/Y")
            Dim xEditor = Descendants(watch).OfType(Of NumericUpDown)().Single(Function(control) control.AccessibleName = "X pixel for Coordinate test")
            Dim yEditor = Descendants(watch).OfType(Of NumericUpDown)().Single(Function(control) control.AccessibleName = "Y pixel for Coordinate test")
            xEditor.Value = 51
            rule = watch.ReadRule()
            check(rule.UsePixelCoordinates AndAlso Not rule.HasPoint AndAlso rule.PixelX = 51 AndAlso rule.PixelY = 20,
                  "Editing manual X preserves the entered location but invalidates old sampled color")
            yEditor.Value = 21
            check(Not watch.ReadRule().HasPoint AndAlso watch.ReadRule().PixelY = 21, "Editing manual Y requires a fresh color sample")
            watch.SetSampledPixel(New Point(51, 21), Color.FromArgb(15, 25, 220))
            rule = watch.ReadRule()
            check(rule.HasPoint AndAlso rule.UsePixelCoordinates AndAlso rule.PixelX = 51 AndAlso rule.PixelY = 21 AndAlso rule.ReferenceColor() = Color.FromArgb(15, 25, 220),
                  "Sample color restores calibration for the exact manually entered pixel")
            check(watch.IsCoordinateValid, "Manual coordinates inside the current client are valid")
            xEditor.Value = 101
            check(Not watch.IsCoordinateValid AndAlso Not watch.ReadRule().HasPoint AndAlso watch.ReadRule().PixelX = 101,
                  "Out-of-client manual edit is retained and reported invalid without clamping")

            watch.LoadRule(New PixelTriggerRule With {.HasPoint = True, .RelativeX = 0.5, .RelativeY = 0.25})
            watch.SetTargetSize(New Size(101, 81))
            rule = watch.ReadRule()
            check(Not rule.UsePixelCoordinates AndAlso rule.HasPoint AndAlso rule.PixelX = 50 AndAlso rule.PixelY = 20,
                  "Loaded legacy points display current pixel coordinates without changing their saved mode")
            watch.SetTargetSize(New Size(201, 161))
            rule = watch.ReadRule()
            check(Not rule.UsePixelCoordinates AndAlso rule.HasPoint AndAlso rule.PixelX = 100 AndAlso rule.PixelY = 40,
                  "Legacy point display follows target resize without invalidating calibration")
            watch.SetPickedPixel(New PointF(0.25F, 0.5F), Color.Red)
            check(Not watch.ReadRule().UsePixelCoordinates AndAlso watch.ReadRule().HasPoint,
                  "Original normalized picking API remains backward compatible")
        End Using
    End Sub

    Private Function Descendants(parent As Control) As IEnumerable(Of Control)
        Dim result As New List(Of Control)
        For Each child As Control In parent.Controls
            result.Add(child)
            result.AddRange(Descendants(child))
        Next
        Return result
    End Function
End Module
