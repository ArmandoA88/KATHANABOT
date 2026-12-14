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

            Dim detail = Frame()
            Place(detail, atlas, 0, 98, 20, 820, 672)
            Place(detail, atlas, 42, 189, 44, 153, 135)
            Place(detail, atlas, 86, 230, 18, 135, 482)
            Dim own = CharacterSelectionReader.Inspect(detail, "xSAMURAIx")
            check(own.AcceptButton.Equals(New Point(163, 491)) AndAlso Not own.BackToPicker.HasValue,
                  "Selected character name and detail buttons identify the correct Aceptar")
            Dim other = CharacterSelectionReader.Inspect(detail, "seiya")
            check(Not other.AcceptButton.HasValue AndAlso other.BackToPicker.Equals(New Point(333, 491)),
                  "An identified different character can only return through Cancelar")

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
        End Using
    End Sub
End Module
