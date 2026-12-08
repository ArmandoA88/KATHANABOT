Imports System.Globalization
Imports System.Text
Imports System.Text.RegularExpressions

Public Class GameTextReading
    ' Nothing means unavailable. An empty string is a successfully read empty region.
    Public Property CapturedArea As Rectangle
    Public Function CreateBitmap() As Bitmap
        Dim size = CapturedArea.Size
        Dim bitmap As New Bitmap(size.Width, size.Height, Imaging.PixelFormat.Format32bppRgb)
        Dim data = bitmap.LockBits(New Rectangle(Drawing.Point.Empty, size), Imaging.ImageLockMode.WriteOnly, bitmap.PixelFormat)
        Try
            Runtime.InteropServices.Marshal.Copy(Pixels, 0, data.Scan0, Pixels.Length)
        Finally
            bitmap.UnlockBits(data)
        End Try
        Return bitmap
    End Function

    Public Property Pixels As Integer()
    Public Property Text As String
    Public Property Status As String = "Waiting for a readable game frame."
    Public Property ClientSize As Size
End Class

Public Class GameTextRule
    Public Property Enabled As Boolean
    Public Property Phrase As String = ""
    Public Property Key As String = "1"
    Public Const SendKey As String = "Send key"
    Public Const Sound As String = "Play sound"
    Public Const Flag As String = "Flag dashboard"
    Public Const PauseRepeats As String = "Pause repeat keys"
    Public Const PauseBuffs As String = "Pause buffs"
    Public Const StopAccount As String = "Stop account"
    Public Shared ReadOnly Actions As String() = {SendKey, Sound, Flag, PauseRepeats, PauseBuffs, StopAccount}
    Public Property Action As String = SendKey
    Public Function Description() As String
        Return If(Action = SendKey, "Send " & Key, Action)
    End Function
End Class

Public Class TextRegion
    Public Property Area As Rectangle
    Public Property GoldText As Boolean = True
    Public Property GreenText As Boolean
    Public Property Rules As New List(Of GameTextRule)

    Public Function Fits(size As Size) As Boolean
        Return Area.Width >= 3 AndAlso Area.Height >= 3 AndAlso Area.Width <= 2048 AndAlso Area.Height <= 1024 AndAlso
            Area.X >= 0 AndAlso Area.Y >= 0 AndAlso CLng(Area.X) + Area.Width <= size.Width AndAlso CLng(Area.Y) + Area.Height <= size.Height
    End Function

    Public Sub Normalize()
        Rules = If(Rules, New List(Of GameTextRule)).Where(Function(r) r IsNot Nothing).ToList()
        For Each rule In Rules
            rule.Phrase = If(rule.Phrase, "").Trim()
            If Not GameTextRule.Actions.Contains(rule.Action) Then
                rule.Enabled = False
                rule.Action = GameTextRule.SendKey
            End If
            If Not KeyPresserSettings.SupportedKeys.Contains(rule.Key) Then
                If rule.Action = GameTextRule.SendKey Then rule.Enabled = False
                rule.Key = "1"
            End If
        Next
    End Sub
End Class

Public Class TextWatchSettings
    Inherits TextRegion
    Public Shared ReadOnly AreaNames As String() = {"Loot / messages", "System warnings", "Combat log", "Inventory count"}
    Public Property Warnings As New TextRegion With {.GoldText = False, .GreenText = True}
    Public Property Combat As New TextRegion With {.GoldText = False}
    Public Property Inventory As New TextRegion With {.GoldText = False}
    Public Property WatchInventory As Boolean
    Public Property WarnBelow As Integer = 10

    Public Function Regions() As TextRegion()
        Return {Me, Warnings, Combat, Inventory}
    End Function

    Public Function Active(index As Integer) As Boolean
        Return If(index = 3, WatchInventory, Regions()(index).Rules.Any(Function(r) r.Enabled))
    End Function

    Public Function KeyActions() As IEnumerable(Of GameTextRule)
        Return Regions().Take(3).SelectMany(Function(region) region.Rules).Where(Function(r) r.Enabled AndAlso r.Action = GameTextRule.SendKey)
    End Function

    Public Function Validate(size As Size, includeUnused As Boolean) As String
        Dim areas = Regions()
        For i = 0 To areas.Length - 1
            If (Active(i) OrElse (includeUnused AndAlso Not areas(i).Area.IsEmpty)) AndAlso Not areas(i).Fits(size) Then Return "Mark " & AreaNames(i) & " inside the game window."
            If i < 3 AndAlso areas(i).Rules.Any(Function(r) r.Enabled AndAlso Not TextMatchState.ValidPhrase(r.Phrase)) Then Return "Enter a phrase for each enabled rule in " & AreaNames(i) & "."
        Next
        Return Nothing
    End Function

    Public Shadows Sub Normalize()
        If Warnings Is Nothing Then Warnings = New TextRegion With {.GoldText = False, .GreenText = True}
        If Combat Is Nothing Then Combat = New TextRegion With {.GoldText = False}
        If Inventory Is Nothing Then Inventory = New TextRegion With {.GoldText = False}
        WarnBelow = Math.Clamp(WarnBelow, 1, 999999)
        For Each region In Regions()
            region.Normalize()
        Next
    End Sub

    Public Function Copy() As TextWatchSettings
        Dim result As New TextWatchSettings With {.WatchInventory = WatchInventory, .WarnBelow = WarnBelow}
        Dim sources = Regions(), destinations = result.Regions()
        For i = 0 To sources.Length - 1
            Dim source = sources(i), dest = destinations(i)
            dest.Area = source.Area
            dest.GoldText = source.GoldText
            dest.GreenText = source.GreenText
            For Each rule In source.Rules
                dest.Rules.Add(New GameTextRule With {.Phrase = rule.Phrase, .Action = rule.Action, .Enabled = rule.Enabled, .Key = rule.Key})
            Next
        Next
        Return result
    End Function
End Class

Public Class InventoryReading
    Private _below As Boolean
    Public Property Count As Integer?
    Public Property Low As Boolean
    Public Sub Observe(value As String, threshold As Integer)
        Dim parsed As Integer
        Count = Nothing
        Low = False
        If value IsNot Nothing AndAlso Regex.IsMatch(value.Trim(), "^[0-9]+$") AndAlso Integer.TryParse(value.Trim(), parsed) Then
            Count = parsed
            Low = _below AndAlso parsed < threshold
        End If
        _below = Count.HasValue AndAlso Count.GetValueOrDefault() < threshold
    End Sub
End Class

Public Class TextMatchState
    Private ReadOnly _pattern As Regex
    Private _previous As New HashSet(Of String)
    Private ReadOnly _seen As New HashSet(Of String)

    Private Shared Function Words(value As String, template As Boolean) As String
        Dim folded = Regex.Replace(value.Normalize(NormalizationForm.FormD), "\p{M}", "").ToLowerInvariant()
        Return String.Join(" ", Regex.Matches(folded, If(template, "[\p{L}\p{Nd}]+|#", "[\p{L}\p{Nd}]+")).Select(Function(m) m.Value))
    End Function

    Public Shared Function ValidPhrase(value As String) As Boolean
        Return Not String.IsNullOrWhiteSpace(value) AndAlso Words(value, True).Length > 0
    End Function

    Public Sub New(phrase As String)
        Dim tokens = Words(phrase, True).Split(" "c).Select(Function(token) If(token = "#", "\p{Nd}+", Regex.Escape(token)))
        _pattern = New Regex("(?:^| )" & String.Join(" ", tokens) & "(?= |$)", RegexOptions.CultureInvariant)
    End Sub

    Public Function MatchingLines(text As String) As IEnumerable(Of String)
        Return If(text, "").Split(ChrW(10)).Where(Function(line) _pattern.IsMatch(Words(line, False)))
    End Function

    Public Sub Interrupt()
        _previous = Nothing
    End Sub

    Public Function Observe(text As String) As Boolean
        If text Is Nothing Then
            Interrupt()
            Return False
        End If
        Dim current As New HashSet(Of String)
        For Each line In MatchingLines(text)
            current.Add(Words(line, False))
        Next
        If _previous IsNot Nothing Then _seen.RemoveWhere(Function(line) Not current.Contains(line) AndAlso Not _previous.Contains(line))
        Dim fire As Boolean
        For Each line In current
            If _previous IsNot Nothing AndAlso _previous.Contains(line) AndAlso _seen.Add(line) Then fire = True
        Next
        _previous = current
        Return fire
    End Function
End Class
