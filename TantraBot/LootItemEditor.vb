Imports GameWindow = TantraBot.LauncherWindowNumbering.NumberedLauncher

Friend NotInheritable Class LootItemEditor
    Inherits Form

    Friend ReadOnly Result As LootItem
    Private ReadOnly _games As GameWindow()
    Private ReadOnly _name As New TextBox With {.MaxLength = 100, .PlaceholderText = "Exact item name from the pickup message", .AccessibleName = "Item name"}
    Private ReadOnly _enabled As New CheckBox With {.AutoSize = True, .Text = "Track this item"}
    Private ReadOnly _sound As New CheckBox With {.AutoSize = True, .Text = "Play a sound on pickup"}
    Private ReadOnly _game As New ModernComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 132, .AccessibleName = "Inventory window"}
    Private ReadOnly _digits As New CheckBox With {.AutoSize = True, .Text = "Mark stack digits too"}
    Private ReadOnly _preview As New PictureBox With {.Size = New Size(48, 48), .SizeMode = PictureBoxSizeMode.Zoom}
    Private ReadOnly _info As New Label With {.AutoSize = True, .Tag = "muted", .MaximumSize = New Size(440, 0), .Anchor = AnchorStyles.Left}
    Private ReadOnly _mark As New ModernButton With {.AutoSize = True, .Text = "Mark item…"}
    Private ReadOnly _clear As New ModernButton With {.AutoSize = True, .Text = "Clear icon"}
    Private ReadOnly _save As New ModernButton With {.AutoSize = True, .Text = "Save", .Tag = "primary"}

    Friend Sub New(item As LootItem, games As GameWindow(), pick As Boolean)
        Result = item
        _games = games
        Text = If(item.Name = "", "Add valuable item", "Edit valuable item")
        Font = New Font("Segoe UI", 10.0F)
        StartPosition = FormStartPosition.CenterParent
        FormBorderStyle = FormBorderStyle.FixedDialog
        MinimizeBox = False
        MaximizeBox = False
        ShowInTaskbar = False
        AutoScaleMode = AutoScaleMode.Dpi
        AutoSize = True
        AutoSizeMode = AutoSizeMode.GrowAndShrink
        Dim layout As New TableLayoutPanel With {.Padding = New Padding(14), .AutoSize = True,
            .AutoSizeMode = AutoSizeMode.GrowAndShrink, .ColumnCount = 1, .Dock = DockStyle.Fill}
        _name.Width = 520
        _name.Text = item.Name
        _enabled.Checked = item.Enabled
        _sound.Checked = item.Sound
        For Each game In games
            _game.Items.Add($"Game {game.Number}")
        Next
        If games.Length = 0 Then _game.Items.Add("No game")
        _game.SelectedIndex = 0
        _game.Enabled = games.Length > 0
        Dim cancel As New ModernButton With {.Text = "Cancel", .DialogResult = DialogResult.Cancel, .AutoSize = True}
        Dim footer = Row(_save, cancel)
        footer.Anchor = AnchorStyles.Right
        layout.Controls.Add(New Label With {.AutoSize = True, .Text = "Item name", .Tag = "accent"})
        layout.Controls.Add(_name)
        layout.Controls.Add(Row(_enabled, _sound))
        layout.Controls.Add(New Label With {.AutoSize = True, .Text = "Inventory verification (optional)", .Tag = "accent", .Padding = New Padding(0, 9, 0, 0)})
        layout.Controls.Add(Row(_game, _mark, _digits))
        layout.Controls.Add(Row(_preview, _info))
        layout.Controls.Add(_clear)
        layout.Controls.Add(footer)
        AcceptButton = _save
        CancelButton = cancel
        Controls.Add(layout)
        AddHandler _save.Click, AddressOf SaveItem
        AddHandler _mark.Click, AddressOf MarkItem
        AddHandler _clear.Click, Sub() SetIcon(Nothing)
        If pick AndAlso _games.Length = 1 Then AddHandler Shown, AddressOf MarkItem
        If pick AndAlso _games.Length > 1 Then ActiveControl = _game
        SetIcon(item.Icon)
        UiTheme.Apply(Me)
    End Sub

    Private Shared Function Row(ParamArray elements As Control()) As FlowLayoutPanel
        Dim panel As New FlowLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = False, .Margin = Padding.Empty}
        For Each element In elements
            element.Anchor = AnchorStyles.Left
            panel.Controls.Add(element)
        Next
        Return panel
    End Function

    Private Sub SaveItem()
        Result.Name = _name.Text.Trim()
        Result.Enabled = _enabled.Checked
        Result.Sound = _sound.Checked
        Dim config As New LootOptions With {.Items = New List(Of LootItem) From {Result}}
        Dim issue = config.Validate()
        If issue IsNot Nothing Then
            _info.Text = issue
            Return
        End If
        DialogResult = DialogResult.OK
    End Sub

    Private Sub SetIcon(icon As LootIcon)
        Result.Icon = icon
        _preview.Image?.Dispose()
        _preview.Image = Nothing
        _mark.Enabled = _games.Length > 0
        _clear.Enabled = icon IsNot Nothing
        _digits.Checked = icon IsNot Nothing AndAlso Not icon.Digits.IsEmpty
        If icon Is Nothing Then
            _info.Text = If(_games.Length > 0, "Open a bag in the game, then mark the item on a frozen copy. Only mark digits if the stack count is visible.",
                "No verified game window available. You can save the item now and mark it later.")
            Return
        End If
        Dim picture As New Bitmap(LootIcon.Side, LootIcon.Side)
        For i = 0 To LootIcon.Side * LootIcon.Side - 1
            picture.SetPixel(i Mod LootIcon.Side, i \ LootIcon.Side, Color.FromArgb(icon.Rgb(i * 3 + 2), icon.Rgb(i * 3 + 1), icon.Rgb(i * 3)))
        Next
        _preview.Image = picture
        _info.Text = If(_digits.Checked, "Icon and stack digits saved with this item.", "Each matching icon counts as one item.") & " Mark again to change the selection."
    End Sub

    Private Shared Function Snapshot(game As GameWindow) As GameTextReading
        If Not KeyPresserInput.IsValidTarget(game.Handle, game.Pid) OrElse NativeMethods.IsIconic(game.Handle) Then Return Nothing
        Using capture As New BackgroundPixelCapture(game.Handle, game.Pid)
            Dim frame = CharacterNameReader.CaptureRegion(capture, New Rectangle(Drawing.Point.Empty, MapNavigator.GameSize), MapNavigator.GameSize)
            If frame Is Nothing Then Return Nothing
            Dim hud = HudBarProposal.Find(frame)
            If hud Is Nothing OrElse CharacterNameReader.Decode(hud.Frame.Pixels, CharacterNameReader.FrameWidth, 0) = "" Then Return Nothing
            Return frame
        End Using
    End Function

    Private Async Sub MarkItem()
        If _game.SelectedIndex < 0 OrElse Not _mark.Enabled Then Return
        Dim game = _games(_game.SelectedIndex)
        _save.Enabled = False
        _mark.Enabled = False
        _game.Enabled = False
        Try
            Dim frame = Await Task.Run(Function() Snapshot(game))
            If IsDisposed OrElse Disposing OrElse Not Visible Then Return
            Dim cells = LootInventory.Cells(frame)
            If cells.Count = 0 Then
                _info.Text = $"Open Inventario in Game {game.Number} at 1024×768 and keep the grid and character panel visible."
                Return
            End If
            Dim area = Rectangle.Union(cells.First(), cells.Last())
            Dim point As Drawing.Point
            Using bitmap = LootInventory.Crop(frame, area).CreateBitmap(),
                picker As New PixelPickerForm(bitmap, $"Game {game.Number} · Mark item", instructions:="Click an occupied slot on this frozen image. Esc cancels.")
                picker.ClientSize = New Size(540, If(cells.Count = 24, 415, 610))
                If picker.ShowDialog(Me) <> DialogResult.OK Then Return
                point = New Drawing.Point(area.X + CInt(picker.SelectedPoint.X * (area.Width - 1)), area.Y + CInt(picker.SelectedPoint.Y * (area.Height - 1)))
            End Using
            Dim box = cells.FirstOrDefault(Function(cellBox) cellBox.Contains(point))
            If box.IsEmpty Then
                _info.Text = "Click inside the item slot, away from its border."
                Return
            End If
            Dim cell = LootInventory.Crop(frame, box)
            Dim digits As Rectangle
            If _digits.Checked Then
                Using bitmap = cell.CreateBitmap(), picker As New PixelPickerForm(bitmap, "Mark stack digits", markBar:=True, icon:=True,
                    instructions:="Drag around the stack number. Include room for larger counts.")
                    picker.ClientSize = New Size(520, 430)
                    If picker.ShowDialog(Me) <> DialogResult.OK Then Return
                    digits = picker.BarArea
                End Using
            End If
            Dim icon = LootIcon.Learn(cell, digits)
            If Not icon.Valid(interiorOnly:=True) Then
                _info.Text = "Choose a distinct, occupied icon and keep the digit area small."
                Return
            End If
            Dim amount = Await Task.Run(Function() icon.Units(cell))
            If IsDisposed OrElse Disposing OrElse Not Visible Then Return
            If Not amount.HasValue Then
                _info.Text = "Could not read this count. Try marking the digits again or mark just the icon."
                Return
            End If
            SetIcon(icon)
            If _digits.Checked Then _info.Text = $"Stack count read as {amount.Value}. Save if the icon and count are correct."
        Catch ex As Exception
            If Not IsDisposed Then _info.Text = "Unable to mark this slot. " & ex.Message
        Finally
            If Not IsDisposed Then
                _mark.Enabled = True
                _game.Enabled = True
                _save.Enabled = True
            End If
        End Try
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _preview.Image?.Dispose()
        MyBase.Dispose(disposing)
    End Sub
End Class
