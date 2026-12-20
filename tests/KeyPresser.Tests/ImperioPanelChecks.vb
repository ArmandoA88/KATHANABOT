Imports System.Drawing
Imports TantraBot
Imports PanelField = TantraBot.ImperioLoginPanel.Field

Friend Module ImperioPanelChecks
    Private Function LoginFrame() As GameTextReading
        Dim area = ImperioLoginPanel.Area
        Dim frame As New GameTextReading With {.CapturedArea = area, .ClientSize = New Size(1024, 768),
            .Pixels = New Integer(area.Width * area.Height - 1) {}}
        Array.Fill(frame.Pixels, Color.FromArgb(210, 200, 183).ToArgb())
        Dim dark = Color.FromArgb(38, 38, 38).ToArgb()
        For Each top In {7, 36}
            For y = top To top + 20
                Array.Fill(frame.Pixels, dark, y * area.Width + 6, 70)
                Array.Fill(frame.Pixels, dark, y * area.Width + 82, 127)
            Next
        Next
        Return frame
    End Function

    Private Sub DrawInk(frame As GameTextReading, x As Integer, y As Integer, width As Integer, height As Integer)
        For row = y To y + height - 1
            Array.Fill(frame.Pixels, Color.White.ToArgb(), row * frame.CapturedArea.Width + x, width)
        Next
    End Sub

    Friend Sub Run(check As Action(Of Boolean, String))
        check(ImperioLoginPanel.Area = New Rectangle(405, 570, 222, 60), "V2 scans the login fields at their native position")
        check(ImperioLoginPanel.Inspect(Nothing) = PanelField.NotVisible, "A missing frame cannot confirm the login panel")
        Dim frame = LoginFrame()
        check(ImperioLoginPanel.Inspect(frame) = PanelField.Waiting, "A visible login panel waits for a caret")
        DrawInk(frame, 88, 24, 8, 1)
        check(ImperioLoginPanel.Inspect(frame) = PanelField.Username, "Two empty fields with the first caret allow username entry")
        frame.Pixels(10 * frame.CapturedArea.Width + 15) = Color.FromArgb(128, 128, 128).ToArgb()
        check(ImperioLoginPanel.Inspect(frame) = PanelField.Username, "The V2 sky visible through the username label does not hide the login panel")
        frame.Pixels(10 * frame.CapturedArea.Width + 15) = Color.FromArgb(189, 181, 170).ToArgb()
        check(ImperioLoginPanel.Inspect(frame) = PanelField.NotVisible, "A missing label-to-divider contrast still blocks input")
        frame.Pixels(10 * frame.CapturedArea.Width + 15) = Color.FromArgb(38, 38, 38).ToArgb()
        frame.ClientSize = New Size(1280, 960)
        check(ImperioLoginPanel.Inspect(frame) = PanelField.NotVisible, "The native login pattern is ignored at another client size")
        frame.ClientSize = New Size(1024, 768)
        Array.Fill(frame.Pixels, Color.FromArgb(38, 38, 38).ToArgb())
        DrawInk(frame, 88, 24, 8, 1)
        check(ImperioLoginPanel.Inspect(frame) = PanelField.NotVisible, "An isolated white line on a dark screen cannot confirm the panel")

        frame = LoginFrame()
        DrawInk(frame, 89, 15, 5, 5)
        DrawInk(frame, 104, 24, 8, 1)
        check(ImperioLoginPanel.Inspect(frame) = PanelField.Waiting, "A caret after a prefilled username prevents duplicate input")
        frame = LoginFrame()
        DrawInk(frame, 88, 53, 8, 1)
        check(ImperioLoginPanel.Inspect(frame) = PanelField.Waiting, "Password focus with an empty username cannot authorize entry")
        DrawInk(frame, 89, 15, 5, 5)
        check(ImperioLoginPanel.Inspect(frame) = PanelField.Password, "A populated username and empty focused password allow password entry")
        DrawInk(frame, 89, 44, 5, 5)
        check(ImperioLoginPanel.Inspect(frame) = PanelField.Filled, "Both fields must render before submission and block additional input")
        check(ImperioLoginPanel.AcceptPoint = New Point(465, 687), "V2 submits at the login Aceptar button, away from Guardar ID and Cancelar")
        frame = LoginFrame()
        DrawInk(frame, 88, 24, 8, 1)
        DrawInk(frame, 89, 44, 5, 5)
        check(ImperioLoginPanel.Inspect(frame) = PanelField.Waiting, "A populated password also blocks fresh username entry")
    End Sub
End Module
