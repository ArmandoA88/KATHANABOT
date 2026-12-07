Imports System.Globalization
Imports System.Text
Imports System.Text.RegularExpressions

Public Class GameTextReading
    ' Nothing means unavailable. An empty string is a successfully read empty region.
    Public Property Text As String
    Public Property Status As String = "Waiting for a readable game frame."
    Public Property ClientSize As Size
End Class

Public Class GameTextRule
    Public Property Enabled As Boolean
    Public Property Phrase As String = ""
    Public Property Key As String = "1"
End Class

Public Class TextWatchSettings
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
            If Not KeyPresserSettings.SupportedKeys.Contains(rule.Key) Then
                rule.Enabled = False
                rule.Key = "1"
            End If
        Next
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

    Public Sub Interrupt()
        _previous = Nothing
    End Sub

    Public Function Observe(text As String) As Boolean
        If text Is Nothing Then
            Interrupt()
            Return False
        End If
        Dim current As New HashSet(Of String)
        For Each line In text.Split(ChrW(10))
            Dim normalized = Words(line, False)
            If _pattern.IsMatch(normalized) Then current.Add(normalized)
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
