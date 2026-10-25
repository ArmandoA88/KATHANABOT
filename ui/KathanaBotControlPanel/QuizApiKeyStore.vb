Imports System.IO
Imports System.Text.Json

' Only keys explicitly saved in Quiz enter this store. It never reads environment
' variables, Credential Manager, another app, character profiles or bundled defaults.
Friend NotInheritable Class QuizApiKeyStore
    Private Const CurrentVersion As Integer = 1
    Private Const ExplicitEntryOrigin As String = "KathanaBot.Quiz.ExplicitUserEntry.v1"
    Private ReadOnly _path As String

    Private Class CredentialRecord
        Public Property Version As Integer
        Public Property Origin As String = ""
        Public Property ProtectedApiKey As String = ""
    End Class

    Public Sub New(Optional credentialPath As String = Nothing)
        _path = If(credentialPath, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                              "KathanaBotControlPanel", "quiz-user-api-key.v1.json"))
    End Sub

    Public Function Load() As String
        Try
            If Not File.Exists(_path) Then Return ""
            Dim info As New FileInfo(_path)
            If info.Length <= 0 OrElse info.Length > 32768 Then Return ""
            Dim saved = JsonSerializer.Deserialize(Of CredentialRecord)(File.ReadAllText(_path))
            If saved Is Nothing OrElse saved.Version <> CurrentVersion OrElse saved.Origin <> ExplicitEntryOrigin Then Return ""
            Dim clear = QuizSecretStore.Unprotect(saved.ProtectedApiKey)
            Return If(IsUsableKey(clear), clear.Trim(), "")
        Catch
            ' Corrupt, legacy or another Windows user's protected data is not a key.
            Return ""
        End Try
    End Function

    Public Sub SaveEnteredKey(apiKey As String)
        If Not IsUsableKey(apiKey) Then Throw New ArgumentException("Enter your own Quiz API key without spaces or line breaks.", NameOf(apiKey))
        Dim record As New CredentialRecord With {
            .Version = CurrentVersion, .Origin = ExplicitEntryOrigin,
            .ProtectedApiKey = QuizSecretStore.Protect(apiKey.Trim())}
        If String.IsNullOrWhiteSpace(record.ProtectedApiKey) Then Throw New InvalidDataException("The Quiz API key could not be protected.")
        Dim parent = Path.GetDirectoryName(Path.GetFullPath(_path))
        Directory.CreateDirectory(parent)
        Dim temporary = _path & ".pending"
        Try
            Dim bytes = JsonSerializer.SerializeToUtf8Bytes(record)
            Using output As New FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)
                output.Write(bytes)
                output.Flush(True)
            End Using
            File.Move(temporary, _path, True)
        Finally
            If File.Exists(temporary) Then File.Delete(temporary)
        End Try
    End Sub

    Public Sub Clear()
        If File.Exists(_path) Then File.Delete(_path)
    End Sub

    Private Shared Function IsUsableKey(value As String) As Boolean
        If String.IsNullOrWhiteSpace(value) OrElse value.Length > 4096 Then Return False
        Return Not value.Trim().Any(Function(ch) Char.IsWhiteSpace(ch) OrElse Char.IsControl(ch))
    End Function
End Class
