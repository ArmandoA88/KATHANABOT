Imports System.IO
Imports System.Text.Json
Imports System.Text.Json.Serialization

' Only portable profile fields belong in this file format.
Public NotInheritable Class ProfileBackup
    <JsonRequired> Public Property Format As String = "NeoBot.Profile.1"
    Public Property Nickname As String
    <JsonRequired> Public Property Rules As List(Of KeyPresserRule)
    <JsonRequired> Public Property Health As PixelTriggerRule
    <JsonRequired> Public Property Critical As PixelTriggerRule
    <JsonRequired> Public Property Mana As PixelTriggerRule
    Public Property Exp As PixelTriggerRule
    <JsonRequired> Public Property Disconnect As PixelTriggerRule

    Public Shared Sub Export(path As String, settings As KeyPresserSettings)
        Dim backup As New ProfileBackup With {
            .Nickname = settings.Nickname, .Rules = settings.Rules, .Health = settings.HealthPixel,
            .Critical = settings.CriticalPixel, .Mana = settings.ManaPixel, .Exp = settings.ExpPixel, .Disconnect = settings.DisconnectPixel
        }
        Dim temp = path & "." & Guid.NewGuid().ToString("N") & ".tmp"
        Try
            File.WriteAllText(temp, JsonSerializer.Serialize(backup, New JsonSerializerOptions With {.WriteIndented = True}))
            File.Move(temp, path, overwrite:=True)
        Finally
            File.Delete(temp)
        End Try
    End Sub

    Public Shared Sub Restore(path As String, settings As KeyPresserSettings)
        Dim backup = JsonSerializer.Deserialize(Of ProfileBackup)(File.ReadAllText(path))
        If backup Is Nothing OrElse backup.Format <> "NeoBot.Profile.1" OrElse backup.Rules Is Nothing OrElse
            {backup.Health, backup.Critical, backup.Mana, backup.Disconnect}.Any(Function(rule) rule Is Nothing) Then
            Throw New InvalidDataException("Choose a NeoBot profile backup.")
        End If
        Dim profile As New KeyPresserSettings With {
            .Nickname = backup.Nickname, .Rules = backup.Rules, .HealthPixel = backup.Health,
            .CriticalPixel = backup.Critical, .ManaPixel = backup.Mana, .ExpPixel = backup.Exp, .DisconnectPixel = backup.Disconnect
        }
        profile.Normalize()
        settings.Nickname = profile.Nickname
        settings.Rules = profile.Rules
        settings.HealthPixel = profile.HealthPixel
        settings.CriticalPixel = profile.CriticalPixel
        settings.ManaPixel = profile.ManaPixel
        settings.ExpPixel = profile.ExpPixel
        settings.DisconnectPixel = profile.DisconnectPixel
    End Sub
End Class
