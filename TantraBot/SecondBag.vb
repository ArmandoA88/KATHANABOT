Imports System.Text.RegularExpressions

' Positive evidence only. White title, blue socket line and grey type must
' belong to one card. The generic loot OCR and an icon alone cannot arm a drag.
Friend NotInheritable Class SecondBagGear
    Friend ReadOnly Name As String
    Friend ReadOnly Kind As String
    Private ReadOnly _valuable As Boolean
    Private Shared ReadOnly ValuableStem As String = Key("valios")
    Private Shared ReadOnly Sockets As New Regex("^\[\d{1,2}/(?:[1-9]|1[0-5])\]$")
    Private Shared ReadOnly NamePattern As New Regex("^(?<base>[\p{L}][\p{L}\p{N} _'-]{0,80}?)(?:\s*\+(?<upgrade>[1-9]|1[0-5]))?$")
    Private Shared ReadOnly Clothing As New Regex("^(armadura|casco|botas|guantes|pantalones|tunica|ropa|sandalias|grebas|sombrero|zapatos)(?: exclusiv[oa]s? para [a-z]+ ?/ ?[a-z]+)?$")
    Private Shared ReadOnly Weapon As New Regex("^(espada|hacha|lanza|daga|arco|baston|cuchillo|maza|martillo|arma de pelea|arma arrojadiza|katana|garra|ballesta|cetro|vara)(?: de (?:una mano|dos manos))?$")

    Friend Sub New(title As String, description As String, Optional valuable As Boolean = False)
        Name = title
        Kind = description
        _valuable = valuable OrElse Key(title).Contains(ValuableStem) OrElse Key(description).Contains(ValuableStem)
    End Sub

    ' The game shows "Shishak Helm+2" on the card but asks
    ' "Desea tirar Shishak Helm?". Only the question omits the upgrade.
    Friend Function PromptName() As String
        Return NamePattern.Match(If(Name, "")).Groups("base").Value.TrimEnd()
    End Function

    Friend Shared Function IsSecond(slot As LootSlot) As Boolean
        Return slot IsNot Nothing AndAlso slot.Index >= 24 AndAlso slot.Index < 48 AndAlso
            slot.Box.Size = New Size(LootIcon.Side, LootIcon.Side) AndAlso slot.Icon IsNot Nothing AndAlso
            slot.Icon.Digits.IsEmpty AndAlso slot.Icon.Valid(interiorOnly:=True)
    End Function

    Friend Shared Function Read(frame As GameTextReading, slot As LootSlot) As SecondBagGear
        If Not IsSecond(slot) OrElse frame Is Nothing OrElse frame.ClientSize <> MapNavigator.GameSize OrElse
            frame.CapturedArea <> New Rectangle(Drawing.Point.Empty, frame.ClientSize) OrElse Not frame.CapturedArea.Contains(slot.Box) OrElse
            frame.Pixels Is Nothing OrElse frame.Pixels.Length <> frame.ClientSize.Width * frame.ClientSize.Height Then Return Nothing
        Dim cx = slot.Box.X + 16, cy = slot.Box.Y + 16, width = frame.ClientSize.Width
        ' Bottom and right edges can shift the whole card left or up.
        Dim found As SecondBagGear = Nothing
        For top = Math.Min(cy + 8, frame.ClientSize.Height - 43) To Math.Max(0, cy - 180) Step -1
            Dim offset = (top + 18) * width
            Dim cyan = 0
            For x = Math.Max(0, cx - 225) To Math.Min(width - 1, cx + 225)
                If (frame.Pixels(offset + x) And &HFFFFFF) = &H8ACFD9 Then cyan += 1
            Next
            If cyan < 4 Then Continue For
            Dim middle As Integer
            Dim socketsLine = LootTooltip.ReadLine(frame, cx, top + 15, ink:=&H8ACFD9, radius:=205, middle:=middle)
            If Not Sockets.IsMatch(socketsLine.Replace(" ", "")) Then Continue For
            Dim title = LootTooltip.ReadLine(frame, middle, top, radius:=5)
            Dim description = LootTooltip.ReadLine(frame, middle, top + 30, ink:=&HCCCCCC, radius:=5)
            If found IsNot Nothing OrElse title = "" OrElse description = "" Then Return Nothing
            ' The tag can be a colored line separate from the name or type.
            ' Check the whole card, including text above the shifted title.
            Dim area = Rectangle.FromLTRB(Math.Max(0, middle - 260), Math.Max(0, top - 45),
                                          Math.Min(width, middle + 260), frame.ClientSize.Height)
            found = New SecondBagGear(title, description, LootTooltip.HasValueMarker(frame, area))
        Next
        Return found
    End Function

    ' I and lower-case L have the same pixels, and word boundaries can differ by a pixel.
    Private Shared Function Key(value As String) As String
        Return Regex.Replace(LootMessages.Canonical(value), "[^\p{L}\p{N}+]", "").Replace("l"c, "i"c)
    End Function

    Friend Function CanDrop(options As LootOptions, slot As LootSlot) As Boolean
        If _valuable OrElse options Is Nothing OrElse Not options.DropEnabled OrElse Not IsSecond(slot) OrElse slot.MatchedName IsNot Nothing OrElse
            slot.Cell Is Nothing OrElse slot.Cell.Pixels Is Nothing OrElse slot.Cell.Pixels.Length <> 1024 OrElse
            options.Items Is Nothing OrElse options.MinimumUpgrade < 0 OrElse options.MinimumUpgrade > 15 Then Return False
        Dim category = LootMessages.Canonical(Kind)
        Select Case category
            Case "arete", "collar", "anillo", "brazalete"
            Case Else
                If Not Clothing.IsMatch(category) AndAlso Not Weapon.IsMatch(category) Then Return False
        End Select
        Dim tag = NamePattern.Match(If(Name, ""))
        If Not tag.Success Then Return False
        If tag.Groups("upgrade").Success AndAlso (options.MinimumUpgrade = 0 OrElse
            Integer.Parse(tag.Groups("upgrade").Value) >= options.MinimumUpgrade) Then Return False
        Dim plain = Key(tag.Groups("base").Value), exact = Key(Name)
        If plain.Length < 2 OrElse Regex.IsMatch(plain, "pocion|potion|material|panaka|amrita") Then Return False
        For Each item In options.Items
            If item Is Nothing OrElse String.IsNullOrWhiteSpace(item.Name) Then Return False
            Dim protectedName = Key(item.Name)
            If protectedName = plain OrElse protectedName = exact OrElse
                (item.Icon IsNot Nothing AndAlso item.Icon.Matches(slot.Cell)) Then Return False
        Next
        Return True
    End Function
End Class
