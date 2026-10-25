Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Nodes

Friend NotInheritable Class ProfileExportPrivacy
    Private Sub New()
    End Sub

    Public Shared Sub WriteProfile(sourcePath As String, destinationPath As String)
        Dim cleaned = RemoveQuizApiKeys(File.ReadAllText(sourcePath))
        File.WriteAllText(destinationPath, cleaned, New UTF8Encoding(False))
    End Sub

    Friend Shared Function RemoveQuizApiKeys(json As String) As String
        Dim root As JsonObject
        Try
            root = TryCast(JsonNode.Parse(json), JsonObject)
        Catch ex As JsonException
            Throw New InvalidDataException("Current settings are invalid. Save them again before exporting a profile.")
        End Try
        If root Is Nothing Then Throw New InvalidDataException("Current settings are empty. Save them again before exporting a profile.")
        For Each member In root.ToArray()
            If member.Key.Equals("Quiz", StringComparison.OrdinalIgnoreCase) Then
                RemoveKeyFields(member.Value)
            ElseIf CompactName(member.Key).StartsWith("quiz", StringComparison.Ordinal) AndAlso CompactName(member.Key).Contains("apikey", StringComparison.Ordinal) Then
                root.Remove(member.Key)
            End If
        Next
        Return root.ToJsonString(New JsonSerializerOptions With {.WriteIndented = True})
    End Function

    Private Shared Sub RemoveKeyFields(node As JsonNode)
        If TypeOf node Is JsonObject Then
            Dim obj = DirectCast(node, JsonObject)
            For Each member In obj.ToArray()
                If CompactName(member.Key).Contains("apikey", StringComparison.Ordinal) Then
                    obj.Remove(member.Key)
                Else
                    RemoveKeyFields(member.Value)
                End If
            Next
        ElseIf TypeOf node Is JsonArray Then
            For Each child In DirectCast(node, JsonArray)
                RemoveKeyFields(child)
            Next
        End If
    End Sub

    Private Shared Function CompactName(name As String) As String
        Return name.Replace("_", "").Replace("-", "").ToLowerInvariant()
    End Function
End Class
