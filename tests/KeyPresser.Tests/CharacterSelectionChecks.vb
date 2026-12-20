Imports System.Drawing
Imports TantraBot

Friend Module CharacterSelectionChecks
    ' Crops contain the actual client glyphs, including the adjacent labels in slot 2.
    Private Sub Place(frame As GameTextReading, atlas As Bitmap, stripTop As Integer, width As Integer, height As Integer, x As Integer, y As Integer)
        For j = 0 To height - 1
            For i = 0 To width - 1
                frame.Pixels((y + j) * frame.ClientSize.Width + x + i) = atlas.GetPixel(i, stripTop + j).ToArgb()
            Next
        Next
    End Sub

    Private Function Frame() As GameTextReading
        Return New GameTextReading With {.CapturedArea = New Rectangle(0, 0, 1024, 768), .ClientSize = New Size(1024, 768),
            .Pixels = New Integer(1024 * 768 - 1) {}}
    End Function

    Private Sub ServerLabel(menu As GameTextReading, text As String, centerX As Integer, y As Integer, ink As Color)
        Dim columns As New List(Of Integer)
        For Each letter In text
            Dim ch = letter
            Dim glyph = CharacterNameReader.Glyphs.Value.Single(Function(entry) entry.Value.Contains(ch)).Key
            If columns.Count > 0 Then columns.Add(0)
            For i = 0 To glyph.Length - 1 Step 4
                columns.Add(Convert.ToInt32(glyph.Substring(i, 4), 16))
            Next
        Next
        Dim left = centerX - (columns.Count - 1) \ 2
        For x = 0 To columns.Count - 1
            For row = 0 To 12
                If (columns(x) And (1 << row)) <> 0 Then menu.Pixels((y - 7 + row) * menu.ClientSize.Width + left + x) = ink.ToArgb()
            Next
        Next
    End Sub

    Private Sub ServerLine(menu As GameTextReading, y As Integer, name As String, status As String, ink As Color, Optional selected As Boolean = False)
        Dim background = If(selected, Color.FromArgb(220, 168, 69), Color.FromArgb(92, 65, 38))
        For row = y - 11 To y + 12
            Array.Fill(menu.Pixels, background.ToArgb(), row * menu.ClientSize.Width + 395, 232)
        Next
        ServerLabel(menu, name, 476, y, ink)
        ServerLabel(menu, status, 597, y, ink)
    End Sub

    Private Sub CheckImperioServers(atlas As Bitmap, check As Action(Of Boolean, String))
        Dim menu = Frame()
        Place(menu, atlas, 104, 120, 20, 452, 199)
        Place(menu, atlas, 172, 62, 19, 423, 544)
        ServerLine(menu, 269, "Latinoamerica", "Online", Color.Yellow)
        ServerLine(menu, 313, "Global", "Online", Color.White, selected:=True)
        Dim result = CharacterSelectionReader.Inspect(menu, "xBLASTx")
        check(CharacterSelectionReader.Inspect(menu, "").ServerRow.Equals(New Point(476, 269)),
              "V2 profiles still learning their character also target Latinoamerica by name")
        check(result.ServerRow.Equals(New Point(476, 269)) AndAlso Not result.ServerSelected AndAlso Not result.ServerAccept.HasValue,
              "V2 selects Latinoamerica by name even when Global is already highlighted")
        ServerLine(menu, 269, "Global", "Online", Color.White)
        ServerLine(menu, 313, "Latinoamerica", "Online", Color.Yellow, selected:=True)
        result = CharacterSelectionReader.Inspect(menu, "xBLASTx")
        check(result.ServerRow.Equals(New Point(476, 313)) AndAlso result.ServerSelected AndAlso result.ServerAccept.Equals(New Point(451, 553)),
              "After server reordering only the highlighted Latinoamerica row enables Aceptar")
        ServerLine(menu, 269, "Latinoamerica", "Online", Color.Yellow)
        result = CharacterSelectionReader.Inspect(menu, "xBLASTx")
        check(Not result.ServerRow.HasValue AndAlso Not result.ServerSelected AndAlso Not result.ServerAccept.HasValue,
              "Duplicate online Latinoamerica rows cannot be resolved by highlight")
        ServerLine(menu, 269, "Global", "Online", Color.White, selected:=True)
        For Each sample In {(Name:="Latinoamerica", Status:="Offline", Reason:="offline"),
                            (Name:="LatinoamericaX", Status:="Online", Reason:="only a partial match"),
                            (Name:="", Status:="", Reason:="absent")}
            ServerLine(menu, 313, sample.Name, sample.Status, Color.Yellow)
            result = CharacterSelectionReader.Inspect(menu, "xBLASTx")
            check(Not result.ServerRow.HasValue AndAlso Not result.ServerSelected AndAlso Not result.ServerAccept.HasValue,
                  "Global cannot substitute when Latinoamerica is " & sample.Reason)
        Next
    End Sub

    Public Sub Run(check As Action(Of Boolean, String))
        Using stream = GetType(CharacterSelectionChecks).Assembly.GetManifestResourceStream("CharacterSelectionGlyphs.png"), atlas As New Bitmap(stream)
            Dim picker = Frame()
            Place(picker, atlas, 0, 98, 20, 820, 672)
            Place(picker, atlas, 20, 143, 22, 420, 352)
            Dim character = CharacterSelectionReader.Inspect(picker, "xCOSMICGAROUx")
            check(character.CharacterButton.Equals(New Point(511, 395)) AndAlso Not character.AcceptButton.HasValue,
                  "Character picker locates the complete name beside a second avatar at a different baseline")
            For Each otherName In {"xCOSMIC", "COSMICGAROUx", "xCOSMICGAROU", "Other"}
                check(Not CharacterSelectionReader.Inspect(picker, otherName).CharacterButton.HasValue, "Picker rejects partial or absent name " & otherName)
            Next
            Place(picker, atlas, 20, 143, 22, 600, 352)
            check(Not CharacterSelectionReader.Inspect(picker, "xCOSMICGAROUx").CharacterButton.HasValue,
                  "Two identical visible character names leave the picker untouched")

            For Each center In {208, 815}
                Dim wide = Frame()
                Place(wide, atlas, 0, 98, 20, 820, 672)
                ServerLabel(wide, "xSONICx", center, 279, Color.White)
                ServerLabel(wide, "seiya", 512, 317, Color.White)
                Dim model = CharacterSelectionReader.Inspect(wide, "xSONICx").CharacterButton
                check(model.HasValue AndAlso Math.Abs(model.Value.X - center) <= 1 AndAlso model.Value.Y = 369,
                      "V2 matches the entire outer name at " & center & " and aims below the head")
                ServerLabel(wide, "xSONICx", 1023 - center, 279, Color.White)
                check(Not CharacterSelectionReader.Inspect(wide, "xSONICx").CharacterButton.HasValue,
                      "Duplicate names on opposite outer platforms leave both characters untouched")
            Next

            Dim detail = Frame()
            Place(detail, atlas, 0, 98, 20, 820, 672)
            Place(detail, atlas, 42, 189, 44, 153, 135)
            Place(detail, atlas, 86, 230, 18, 135, 482)
            Dim own = CharacterSelectionReader.Inspect(detail, "xSAMURAIx")
            Dim unknown = CharacterSelectionReader.Inspect(detail, "")
            check(unknown.PickerVisible AndAlso Not unknown.CharacterButton.HasValue AndAlso
                  Not unknown.AcceptButton.HasValue AndAlso Not unknown.BackToPicker.HasValue,
                  "An unnamed slot stops at the picker without acting on any character")
            check(own.AcceptButton.Equals(New Point(163, 491)) AndAlso Not own.BackToPicker.HasValue,
                  "Selected character name and detail buttons identify the correct Aceptar")
            Dim other = CharacterSelectionReader.Inspect(detail, "seiya")
            check(Not other.AcceptButton.HasValue AndAlso other.BackToPicker.Equals(New Point(333, 491)),
                  "An identified different character can only return through Cancelar")

            Dim v2 = Frame()
            Place(v2, atlas, 0, 98, 20, 820, 672)
            ServerLabel(v2, "Nombre", 236, 145, Color.White)
            ServerLabel(v2, "xBLASTx", 234, 170, Color.White)
            ServerLabel(v2, "Aceptar", 131, 490, Color.White)
            ServerLabel(v2, "Desbuguear", 201, 490, Color.White)
            ServerLabel(v2, "Cancelar", 342, 490, Color.White)
            check(Not CharacterSelectionReader.Inspect(v2, "xBLASTx").AcceptButton.HasValue,
                  "The new four-button layout still requires all three original action labels")
            ServerLabel(v2, "Borrar", 272, 490, Color.White)
            Dim v2Accept = CharacterSelectionReader.Inspect(v2, "xBLASTx").AcceptButton
            check(v2Accept.HasValue AndAlso Math.Abs(v2Accept.Value.X - 131) <= 1 AndAlso v2Accept.Value.Y = 490,
                  "The four-button V2 details panel selects only Aceptar for the saved name")
            check(Not CharacterSelectionReader.Inspect(v2, "xBLAST").AcceptButton.HasValue,
                  "The V2 details panel rejects an incomplete name")

            Dim server = Frame()
            Place(server, atlas, 104, 120, 20, 452, 199)
            Place(server, atlas, 172, 62, 19, 423, 544)
            Place(server, atlas, 124, 232, 24, 395, 258)
            Dim before = CharacterSelectionReader.Inspect(server, "xBLASTx")
            check(before.ServerRow.Equals(New Point(476, 269)) AndAlso Not before.ServerSelected AndAlso Not before.ServerAccept.HasValue,
                  "Single online server is selectable before its row turns gold")
            Place(server, atlas, 148, 232, 24, 395, 258)
            Dim selected = CharacterSelectionReader.Inspect(server, "xBLASTx")
            check(selected.ServerSelected AndAlso selected.ServerAccept.Equals(New Point(451, 553)),
                  "A highlighted server row and a separate Aceptar label confirm entry")
            Dim progress As New CharacterEntry.ServerEntry()
            check(progress.NextAction(False, False, 0) = CharacterEntry.ServerAction.SelectRow AndAlso
                  progress.NextAction(False, False, 3400) = CharacterEntry.ServerAction.Wait AndAlso
                  progress.NextAction(False, False, 3500) = CharacterEntry.ServerAction.SelectRow,
                  "A missed server click retries only after the row remains unselected")
            check(progress.NextAction(True, True, 3900) = CharacterEntry.ServerAction.Enter AndAlso
                  progress.NextAction(True, True, 4100) = CharacterEntry.ServerAction.Wait AndAlso
                  progress.NextAction(True, True, 7400) = CharacterEntry.ServerAction.Confirm AndAlso
                  progress.NextAction(True, True, 14399) = CharacterEntry.ServerAction.Wait AndAlso
                  progress.NextAction(True, True, 14400) = CharacterEntry.ServerAction.Enter,
                  "A selected server gets bounded attempts with time for the character picker to open")
            check(progress.NextAction(True, False, 17900) = CharacterEntry.ServerAction.Enter AndAlso
                  progress.NextAction(True, False, 22000) = CharacterEntry.ServerAction.Wait,
                  "An unrecognized confirmation button is never clicked and repeated Enter attempts stop")
            Place(server, atlas, 124, 232, 24, 395, 302)
            check(Not CharacterSelectionReader.Inspect(server, "xBLASTx").ServerRow.HasValue,
                  "Multiple online server options cannot be selected by position")
            CheckImperioServers(atlas, check)
        End Using
    End Sub
End Module
