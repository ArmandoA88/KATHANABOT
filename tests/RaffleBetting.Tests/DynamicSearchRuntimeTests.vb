Imports System.Drawing
Imports System.Reflection
Imports System.Text.Json
Imports System.Threading

' Exercise the real passive observation pipeline with owned pixels and injected
' OCR regions. Never construct Form1, capture a game or send any input.
Public NotInheritable Class DynamicSearchRuntimeTests
    Public Shared Sub Run()
        Dim saved As New RaffleBettingProfile With {
            .AutomaticLayoutEnabled = True, .UseCalibratedAreas = True,
            .ReferenceWidth = 1100, .ReferenceHeight = 780,
            .PanelRegion = New RectRegion(10, 20, 1080, 740),
            .GridRegion = New RectRegion(-20, -20, 1, 1), .SubmitRegion = Nothing,
            .SelectedNumber = 17, .RandomNumberEnabled = False}
        RaffleBettingRules.ApplySimpleDefaults(saved, RaffleBettingKind.Raffle)
        Dim original = JsonSerializer.Serialize(saved)
        Dim identities As New HashSet(Of String)(StringComparer.Ordinal)
        Dim scenes As (Client As Size, Origin As Point, Columns As Integer, Width As Integer, Height As Integer)() = {
            (New Size(1100, 780), New Point(40, 60), 5, 95, 33),
            (New Size(1100, 780), New Point(420, 260), 5, 110, 45),
            (New Size(1500, 1000), New Point(350, 90), 10, 75, 31)}
        For Each scene In scenes
            Dim runtime = saved.Clone()
            Check(RaffleBettingRules.TryBindAutomaticFrame(runtime, scene.Client.Width, scene.Client.Height), "bind the saved search scope to this fresh client")
            Dim search = New Rectangle(runtime.PanelRegion.X, runtime.PanelRegion.Y, runtime.PanelRegion.W, runtime.PanelRegion.H)
            Using frame As New Bitmap(scene.Client.Width, scene.Client.Height)
                Dim expected As New Dictionary(Of Integer, Rectangle)()
                Dim lines = DrawEvent(frame, search, scene.Origin, scene.Columns, scene.Width, scene.Height, expected)
                Dim calls = 0
                Dim reader As Func(Of Bitmap, List(Of OcrReader.OcrTextRegion)) =
                    Function(crop)
                        calls += 1
                        Check(crop.Size = search.Size, "OCR is limited to the single current search crop")
                        Return lines
                    End Function
                Dim numberReader As Func(Of Bitmap, String) = Function(crop) ThrowUnexpectedNumberRead()
                Dim observationType = GetType(Form1).GetNestedType("RaffleObservation", BindingFlags.NonPublic)
                Dim observation = Activator.CreateInstance(observationType, True)
                SetField(observation, "Frame", New Bitmap(frame))
                Try
                    Dim analyze = GetType(Form1).GetMethod("AnalyzeRaffleObservation", BindingFlags.Static Or BindingFlags.NonPublic)
                    analyze.Invoke(Nothing, {observation, runtime, CancellationToken.None, True, reader, numberReader})
                    Check(calls = 1 AndAlso CBool(observationType.GetProperty("Actionable").GetValue(observation)), "moved and differently sized live dialogs remain actionable without old inner rectangles")
                    Dim layout = DirectCast(Field(observation, "Layout"), RaffleBettingDetectedLayout)
                    Check(layout.NumberCount = scene.Columns * 4 AndAlso layout.Rows = 4 AndAlso layout.Columns = scene.Columns, "number count and grid dimensions come from the current frame")
                    Check(identities.Add(layout.Identity), "changing actual button geometry replaces the old layout identity")
                    Dim cell = DirectCast(Field(observation, "Cell"), Rectangle)
                    Check(expected(17).Contains(New Point(cell.Left + cell.Width \ 2, cell.Top + cell.Height \ 2)), "the selected click center follows the current number button")
                    Dim effective = DirectCast(Field(observation, "EffectiveProfile"), RaffleBettingProfile)
                    Check(effective.ReferenceWidth = frame.Width AndAlso effective.ReferenceHeight = frame.Height AndAlso
                          effective.SubmitRegion.X = layout.SubmitRegion.X AndAlso effective.SubmitRegion.Y = layout.SubmitRegion.Y,
                          "effective input geometry uses only the current detected submit button and client dimensions")
                    Check(runtime.PanelRegion.X = search.X AndAlso runtime.PanelRegion.Y = search.Y AndAlso runtime.PanelRegion.W = search.Width AndAlso runtime.PanelRegion.H = search.Height,
                          "detecting a tight dialog never shrinks the saved search scope for later moving dialogs")
                    Check(JsonSerializer.Serialize(saved) = original, "passive scanning never changes the saved calibration or player preferences")
                Finally
                    DirectCast(observation, IDisposable).Dispose()
                End Try
            End Using
        Next
        Console.WriteLine("PASS: real passive raffle observation follows moved/resized 20/40-button dialogs inside one search area, binds resized clients, retains saved scope and reads only injected owned crops (no game/OCR/network/input).")
    End Sub

    Private Shared Function DrawEvent(frame As Bitmap, search As Rectangle, origin As Point, columns As Integer, cellWidth As Integer, cellHeight As Integer,
                                      buttons As Dictionary(Of Integer, Rectangle)) As List(Of OcrReader.OcrTextRegion)
        Dim result As New List(Of OcrReader.OcrTextRegion)()
        Dim gridWidth = columns * cellWidth + (columns - 1) * 6
        Dim gridHeight = 4 * cellHeight + 3 * 6
        Using drawing = Graphics.FromImage(frame)
            drawing.Clear(Color.FromArgb(16, 15, 12))
            result.Add(Line("Pick a number 1-" & (columns * 4).ToString() & " to enter.", New Rectangle(origin.X + 14, origin.Y + 30, 240, 13), search))
            result.Add(Line("Entry: Free.", New Rectangle(origin.X + 14, origin.Y + 50, 110, 13), search))
            For row = 0 To 3
                Dim words As New List(Of OcrReader.OcrTextRegion)()
                For column = 0 To columns - 1
                    Dim number = row * columns + column + 1
                    Dim area As New Rectangle(origin.X + 12 + column * (cellWidth + 6), origin.Y + 101 + row * (cellHeight + 6), cellWidth, cellHeight)
                    buttons.Add(number, area)
                    DrawButton(drawing, area)
                    words.Add(Line(number.ToString(), New Rectangle(area.Left + cellWidth \ 2 - 7, area.Top + 5, 14, 10), search))
                Next
                result.Add(New OcrReader.OcrTextRegion With {.Text = String.Join(" ", words.Select(Function(word) word.Text)), .Words = words,
                    .Bounds = words.Select(Function(word) word.Bounds).Aggregate(Function(a, b) Rectangle.Union(a, b))})
            Next
            Dim submit As New Rectangle(origin.X + 12 + (gridWidth - 160) \ 2, origin.Y + 101 + gridHeight + 15, 160, 30)
            DrawButton(drawing, submit)
            result.Add(Line("Enter raffle", New Rectangle(submit.Left + 30, submit.Top + 8, 90, 12), search))
        End Using
        Return result
    End Function

    Private Shared Sub DrawButton(drawing As Graphics, area As Rectangle)
        Using fill As New SolidBrush(Color.FromArgb(120, 96, 60)), bright As New Pen(Color.FromArgb(222, 205, 155), 2), shadow As New Pen(Color.FromArgb(155, 127, 77), 2)
            drawing.FillRectangle(fill, area)
            drawing.DrawRectangle(bright, area.Left, area.Top, area.Width - 1, area.Height - 1)
            drawing.DrawRectangle(shadow, area.Left + 3, area.Top + 3, area.Width - 7, area.Height - 7)
        End Using
    End Sub

    Private Shared Function Line(text As String, bounds As Rectangle, search As Rectangle) As OcrReader.OcrTextRegion
        bounds.Offset(-search.X, -search.Y)
        Return New OcrReader.OcrTextRegion With {.Text = text, .Bounds = bounds}
    End Function

    Private Shared Function ThrowUnexpectedNumberRead() As String
        Throw New InvalidOperationException("Complete owned labels must not call the live number OCR fallback.")
    End Function

    Private Shared Sub SetField(owner As Object, name As String, value As Object)
        owner.GetType().GetField(name).SetValue(owner, value)
    End Sub

    Private Shared Function Field(owner As Object, name As String) As Object
        Return owner.GetType().GetField(name).GetValue(owner)
    End Function

    Private Shared Sub Check(condition As Boolean, message As String)
        If Not condition Then Throw New InvalidOperationException("Dynamic search runtime: " & message)
    End Sub
End Class
