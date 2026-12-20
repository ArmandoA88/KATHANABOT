Imports System.Drawing
Imports TantraBot

Friend Module DeathDialogChecks
    Public Sub Run(check As Action(Of Boolean, String))
        Using stream = GetType(DeathDialogChecks).Assembly.GetManifestResourceStream("DeathDialogSample.png"),
              sample As New Bitmap(stream)
            Dim client As New Size(1024, 768)
            Dim full = SampleFrame(sample, client, New Rectangle(Point.Empty, client), Point.Empty)
            Dim expected As New Point(595, 424)
            check(DeathDialogReader.FindButton(full).Equals(expected), "The complete Spanish death warning locates its Aceptar in client coordinates")

            Dim larger As New Size(1366, 768), offset As New Point(2, -1)
            Dim center As New Rectangle(larger.Width \ 2 - 260, larger.Height \ 2 - 125, 520, 250)
            Dim cropped = SampleFrame(sample, larger, center, offset)
            check(DeathDialogReader.FindButton(cropped).Equals(New Point(768, 423)), "The monitor's centered crop locates a slightly shifted death dialog on a wider client")
            Dim small = SampleFrame(sample, client, DeathDialogReader.CaptureArea(client), Point.Empty)
            check(DeathDialogReader.FindButton(small).Equals(expected), "The compact capture returns the same client coordinates")
            Dim uncalibrated As New RespawnPlan With {.Route = New List(Of Point) From {New Point(100, 100), New Point(115, 100)}}
            check(uncalibrated.Ready() AndAlso uncalibrated.PromptArea(client) = small.CapturedArea AndAlso
                  uncalibrated.RespawnButton(small).Equals(expected),
                  "A saved route recognizes the native Spanish death warning and Aceptar without a learned template")

            Dim missingText = SampleFrame(sample, client, New Rectangle(Point.Empty, client), Point.Empty)
            For y = 370 To 386
                Array.Clear(missingText.Pixels, y * client.Width + 588, 64)
            Next
            check(Not DeathDialogReader.FindButton(missingText).HasValue, "Aceptar and a partial death message do not confirm respawn")
            check(Not uncalibrated.RespawnButton(missingText).HasValue, "The default return plan rejects a partial death warning")
            For Each area In {full.CapturedArea, small.CapturedArea}
                Dim v2 = SampleFrame(sample, client, area, Point.Empty)
                For y = 373 To 385
                    Dim row = (y - area.Top) * area.Width - area.Left
                    Array.Copy(v2.Pixels, row + 601, v2.Pixels, row + 371 + 13 * area.Width, 49)
                    Array.Clear(v2.Pixels, row + 601, 49)
                Next
                check(DeathDialogReader.FindButton(v2).Equals(expected) AndAlso uncalibrated.RespawnButton(v2).Equals(expected),
                      $"V2 wrapped death prompt finds the original Aceptar in a {area.Width}px capture")
                Dim extra = (390 - area.Top) * area.Width + 460 - area.Left
                v2.Pixels(extra) = Color.White.ToArgb()
                check(Not DeathDialogReader.FindButton(v2).HasValue, "V2 refuses extra wording on the second line")
                v2.Pixels(extra) = 0
                For y = 386 To 398
                    Array.Clear(v2.Pixels, (y - area.Top) * area.Width + 371 - area.Left, 49)
                Next
                check(Not DeathDialogReader.FindButton(v2).HasValue, "V2 refuses a missing final word even with Aceptar present")
            Next
            For y = 417 To 431
                Array.Clear(full.Pixels, y * client.Width + 574, 45)
            Next
            check(Not DeathDialogReader.FindButton(full).HasValue, "The complete warning requires the Aceptar label beneath it")
            check(Not DeathDialogReader.FindButton(Nothing).HasValue, "A missing frame produces no respawn click")
        End Using
    End Sub

    Private Function SampleFrame(sample As Bitmap, client As Size, area As Rectangle, offset As Point) As GameTextReading
        Dim frame As New GameTextReading With {.ClientSize = client, .CapturedArea = area, .Pixels = New Integer(area.Width * area.Height - 1) {}}
        Dim left = client.Width \ 2 - 165 + offset.X, top = client.Height \ 2 - 64 + offset.Y
        Dim copy = Rectangle.Intersect(area, New Rectangle(left, top, sample.Width, sample.Height))
        For y = copy.Top To copy.Bottom - 1
            For x = copy.Left To copy.Right - 1
                frame.Pixels((y - area.Top) * area.Width + x - area.Left) = sample.GetPixel(x - left, y - top).ToArgb()
            Next
        Next
        Return frame
    End Function
End Module
