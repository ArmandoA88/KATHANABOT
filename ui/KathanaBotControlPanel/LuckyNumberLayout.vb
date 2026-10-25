' Measured from the supplied Lucky Number dialog, not from the whole game client.
' The user locates the panel on a fresh snapshot before applying this preset.
Public NotInheritable Class LuckyNumberLayout
    Public Const PanelWidth As Integer = 473
    Public Const PanelHeight As Integer = 270
    Private Sub New()
    End Sub

    Public Shared Function Apply(profile As RaffleBettingProfile) As RaffleBettingProfile
        If profile Is Nothing Then Throw New ArgumentNullException(NameOf(profile))
        Dim panel = profile.PanelRegion
        Dim client As New RectRegion(0, 0, profile.ReferenceWidth, profile.ReferenceHeight)
        If Not RaffleBettingRules.ContainsRegion(client, panel, profile.ReferenceWidth, profile.ReferenceHeight) Then Throw New ArgumentException("Draw the entire Lucky Number panel inside the current game snapshot first.")
        Dim aspect = panel.W / CDbl(panel.H)
        If panel.W < 250 OrElse panel.H < 140 OrElse Math.Abs(aspect / (PanelWidth / CDbl(PanelHeight)) - 1) > 0.1 Then Throw New ArgumentException("Select the complete Lucky Number dialog, including its border. Its shape must match the supplied 1–40 layout; adjust the regions manually for a different layout.")
        Dim result = profile.Clone()
        result.Rows = 4
        result.Columns = 10
        result.SelectedNumber = Math.Clamp(result.SelectedNumber, 1, 40)
        result.GridRegion = ScaleArea(panel, 8, 105, 456, 116)
        result.CostRegion = ScaleArea(panel, 5, 28, 460, 18)
        result.SubmitRegion = ScaleArea(panel, 157, 234, 159, 29)
        result.TriggerWords = "choose a number then place bet"
        result.SubmitWords = "place bet"
        result.Enabled = False
        result.AutomaticLayoutEnabled = False
        Dim errorText = RaffleBettingRules.ValidateProfile(result)
        If errorText.Length > 0 Then Throw New ArgumentException(errorText)
        Return result
    End Function

    Private Shared Function ScaleArea(panel As RectRegion, x As Integer, y As Integer, width As Integer, height As Integer) As RectRegion
        Dim left = panel.X + CInt(Math.Floor(x * CDbl(panel.W) / PanelWidth))
        Dim top = panel.Y + CInt(Math.Floor(y * CDbl(panel.H) / PanelHeight))
        Dim right = panel.X + CInt(Math.Ceiling((x + width) * CDbl(panel.W) / PanelWidth))
        Dim bottom = panel.Y + CInt(Math.Ceiling((y + height) * CDbl(panel.H) / PanelHeight))
        Return New RectRegion(left, top, right - left, bottom - top)
    End Function
End Class
