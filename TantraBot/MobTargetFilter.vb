Imports System.Text.Json.Serialization
Imports System.Text.RegularExpressions

Public NotInheritable Class MobTargetFilter
    Private Shared ReadOnly SpaceRuns As New Regex("\s+", RegexOptions.Compiled)
    Private _blocked As String() = {"Avara Kara"}
    Private _allowed As String() = Array.Empty(Of String)()

    Public Property UseBlockList As Boolean = True
    Public Property LockRetarget As Boolean = True
    Public Property LootOnDeath As Boolean
    Public Property WhitelistOnly As Boolean
    Public Property BlockedNames As String()
        Get
            Return _blocked
        End Get
        Set(value As String())
            _blocked = Clean(If(value, {"Avara Kara"}))
        End Set
    End Property
    Public Property AllowedNames As String()
        Get
            Return _allowed
        End Get
        Set(value As String())
            _allowed = Clean(If(value, Array.Empty(Of String)()))
        End Set
    End Property

    <JsonIgnore>
    Public ReadOnly Property IsActive As Boolean
        Get
            Return WhitelistOnly OrElse (UseBlockList AndAlso _blocked.Length > 0)
        End Get
    End Property

    Public Shared Function NormalizeName(value As String) As String
        Return SpaceRuns.Replace(If(value, "").Trim(), " ")
    End Function

    Private Shared Function Clean(values As String()) As String()
        Return values.Select(AddressOf NormalizeName).Where(Function(item) item.Length > 0).
            Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
    End Function

    ' The HUD reader can lose the narrow gap between these two words.
    Friend Shared Function IsAvaraKara(name As String) As Boolean
        Return String.Equals(name, "Avara Kara", StringComparison.OrdinalIgnoreCase) OrElse
            String.Equals(name, "AvaraKara", StringComparison.OrdinalIgnoreCase)
    End Function

    Friend Function IsBlockedName(name As String) As Boolean
        Return UseBlockList AndAlso (_blocked.Contains(name, StringComparer.OrdinalIgnoreCase) OrElse
            (IsAvaraKara(name) AndAlso _blocked.Any(AddressOf IsAvaraKara)))
    End Function

    Public Function AllowsName(value As String) As Boolean
        If Not IsActive Then Return True
        Dim name = NormalizeName(value)
        If name.Length = 0 OrElse IsBlockedName(name) Then Return False
        Return Not WhitelistOnly OrElse _allowed.Contains(name, StringComparer.OrdinalIgnoreCase)
    End Function
End Class
