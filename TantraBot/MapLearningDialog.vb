Friend NotInheritable Class MapLearningDialog
    Inherits Form

    Private ReadOnly _frame As GameTextReading
    Private ReadOnly _readout As Rectangle
    Private ReadOnly _plan As RespawnPlan
    Private ReadOnly _name As New TextBox With {.AccessibleName = "Map name", .PlaceholderText = "Exilio", .MaxLength = 50, .Width = 410}
    Private ReadOnly _hint As New Label With {.AutoSize = True, .MaximumSize = New Size(410, 0), .Tag = "accent"}
    Private ReadOnly _mark As New ModernButton With {.Text = "Mark landmark…", .AutoSize = True, .Tag = "primary"}
    Friend MapName As String
    Friend Landmark As PromptPattern

    Friend Sub New(frame As GameTextReading, readout As Rectangle, knownMap As String, plan As RespawnPlan)
        _frame = frame
        _readout = readout
        _plan = plan
        Text = "Learn map"
        StartPosition = FormStartPosition.CenterParent
        FormBorderStyle = FormBorderStyle.FixedDialog
        MinimizeBox = False
        MaximizeBox = False
        ShowInTaskbar = False
        AutoSize = True
        AutoSizeMode = AutoSizeMode.GrowAndShrink

        Dim layout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True, .ColumnCount = 1, .Padding = New Padding(12)}
        Dim cancel As New ModernButton With {.Text = "Cancel", .AutoSize = True, .DialogResult = DialogResult.Cancel}
        Dim buttons As New FlowLayoutPanel With {.AutoSize = True, .Anchor = AnchorStyles.Right}
        buttons.Controls.AddRange({_mark, cancel})
        layout.Controls.AddRange({New Label With {.Text = "Map name", .AutoSize = True}, _name, _hint, buttons})
        Controls.Add(layout)
        AcceptButton = _mark
        CancelButton = cancel
        _name.Text = knownMap
        _name.ReadOnly = knownMap <> ""
        AddHandler _name.TextChanged, Sub() CheckName()
        AddHandler _mark.Click, Sub() MarkLandmark()
        CheckName()
        UiTheme.Apply(Me)
    End Sub

    Friend Shared Function BuiltIn(name As String) As Boolean
        Return {RespawnPlan.BuiltInMap, RespawnPlan.JinaMap, ShambalaRoute.MapName}.Contains(name, StringComparer.OrdinalIgnoreCase)
    End Function

    Private Sub CheckName()
        Dim entered = _name.Text.Trim()
        Dim existing = _plan.OtherMaps.Keys.FirstOrDefault(Function(key) String.Equals(key, entered, StringComparison.OrdinalIgnoreCase))
        MapName = If(existing, entered)
        _mark.Enabled = MapName <> "" AndAlso Not BuiltIn(MapName)
        _mark.Text = If(existing Is Nothing, "Mark landmark…", "Update landmark…")
        If BuiltIn(MapName) Then
            _hint.Text = "This name belongs to a built-in map. Choose another name."
        ElseIf existing IsNot Nothing Then
            _hint.Text = $"This will replace the landmark for {existing} on all characters and keep its saved route."
        Else
            _hint.Text = "Give the map a name, even if it has no label. Next, mark a feature unique to this map."
        End If
    End Sub

    ' The readout moves with the panel. Exclude the shared toolbar, edges and X/Y strip.
    Private Function ArtworkArea() As Rectangle
        Dim area As New Rectangle(_readout.X + 6, _readout.Y - MapNavigator.MapArea.Y + 38, 502, 460)
        Return Rectangle.Intersect(area, _frame.CapturedArea)
    End Function

    Private Sub MarkLandmark()
        Dim area = ArtworkArea()
        Using bitmap = MapNavigator.Crop(_frame, area).CreateBitmap(),
              picker As New PixelPickerForm(bitmap, "Mark a landmark for " & MapName, markBar:=True, textArea:=True,
                  instructions:="Drag around a fixed road junction, shoreline or unique label. Avoid the player arrow and moving icons.")
            If picker.ShowDialog(Me) <> DialogResult.OK Then Return
            Dim box = picker.BarArea
            If Not New Rectangle(Drawing.Point.Empty, area.Size).Contains(box) Then Return
            box.Offset(area.Location)
            ' Keep support for tightly cropped text with too few distinct terrain patches.
            Landmark = If(PromptPattern.LearnArtwork(_frame, box), PromptPattern.Learn(bitmap, picker.BarArea))
            If Landmark Is Nothing Then
                _hint.Text = "Too little detail. Try a larger area with a clear bend, crossing or shoreline."
                Return
            End If
            box.Offset(MapNavigator.MapArea.X - _readout.X, MapNavigator.MapArea.Y - _readout.Y)
            Landmark.Area = box
            DialogResult = DialogResult.OK
        End Using
    End Sub
End Class
