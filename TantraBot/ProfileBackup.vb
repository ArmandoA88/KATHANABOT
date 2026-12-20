Imports System.IO
Imports System.Text.Json
Imports System.Text.Json.Serialization

' The expected character belongs to its launcher slot and stays there when a profile is copied.
Public NotInheritable Class ProfileBackup
    ' Keep the file identifier stable so earlier versions can exchange profiles.
    Private Const ProfileFormat As String = "NeoBot.Profile.1"
    <JsonRequired> Public Property Format As String = ProfileFormat
    Public Property Nickname As String
    Public Property AutoRespawn As Boolean?
    <JsonRequired> Public Property Rules As List(Of KeyPresserRule)
    <JsonRequired> Public Property Health As PixelTriggerRule
    <JsonRequired> Public Property Critical As PixelTriggerRule
    <JsonRequired> Public Property Mana As PixelTriggerRule
    Public Property AutoRefillManaSlot As Boolean
    Public Property ManaRefillIntervalSeconds As Integer = 10
    Public Property ManaRefillMaxAttempts As Integer = 3
    Public Property ManaRefillOpenInventory As Boolean = True
    Public Property ManaRefillRestoreInventory As Boolean = True
    Public Property AutoRefillHpSlot As Boolean
    Public Property HpRefillUseHealth As Boolean
    Public Property HpRefillIntervalSeconds As Integer = 10
    Public Property HpRefillMaxAttempts As Integer = 3
    Public Property HpRefillOpenInventory As Boolean = True
    Public Property HpRefillRestoreInventory As Boolean = True
    Public Property Exp As PixelTriggerRule
    Public Property Buff As PixelTriggerRule
    Public Property AdditionalBuffs As PixelTriggerRule()
    Public Property NoProgressMinutes As Integer
    Public Property TextWatch As TextWatchSettings
    Public Property MobFilter As MobTargetFilter
    <JsonRequired> Public Property Disconnect As PixelTriggerRule

    Public Shared Sub Export(path As String, settings As KeyPresserSettings)
        Dim backup As New ProfileBackup With {
            .AutoRespawn = settings.AutoRespawn, .MobFilter = settings.MobFilter,
            .AutoRefillManaSlot = settings.AutoRefillManaSlot,
            .ManaRefillIntervalSeconds = settings.ManaRefillIntervalSeconds,
            .ManaRefillMaxAttempts = settings.ManaRefillMaxAttempts,
            .ManaRefillOpenInventory = settings.ManaRefillOpenInventory,
            .ManaRefillRestoreInventory = settings.ManaRefillRestoreInventory,
            .AutoRefillHpSlot = settings.AutoRefillHpSlot,
            .HpRefillUseHealth = settings.HpRefillUseHealth,
            .HpRefillIntervalSeconds = settings.HpRefillIntervalSeconds,
            .HpRefillMaxAttempts = settings.HpRefillMaxAttempts,
            .HpRefillOpenInventory = settings.HpRefillOpenInventory,
            .HpRefillRestoreInventory = settings.HpRefillRestoreInventory,
            .Nickname = settings.Nickname, .Rules = settings.Rules, .Health = settings.HealthPixel, .Buff = settings.BuffPixel, .NoProgressMinutes = settings.NoProgressMinutes, .TextWatch = settings.TextWatch,
            .Critical = settings.CriticalPixel, .Mana = settings.ManaPixel, .Exp = settings.ExpPixel, .Disconnect = settings.DisconnectPixel, .AdditionalBuffs = settings.AdditionalBuffs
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
        If backup Is Nothing OrElse backup.Format <> ProfileFormat OrElse backup.Rules Is Nothing OrElse
            {backup.Health, backup.Critical, backup.Mana, backup.Disconnect}.Any(Function(rule) rule Is Nothing) Then
            Throw New InvalidDataException($"Choose a {BotName} profile backup.")
        End If
        Dim profile As New KeyPresserSettings With {
            .AutoRefillManaSlot = backup.AutoRefillManaSlot,
            .ManaRefillIntervalSeconds = backup.ManaRefillIntervalSeconds,
            .ManaRefillMaxAttempts = backup.ManaRefillMaxAttempts,
            .ManaRefillOpenInventory = backup.ManaRefillOpenInventory,
            .ManaRefillRestoreInventory = backup.ManaRefillRestoreInventory,
            .AutoRefillHpSlot = backup.AutoRefillHpSlot,
            .HpRefillUseHealth = backup.HpRefillUseHealth,
            .HpRefillIntervalSeconds = backup.HpRefillIntervalSeconds,
            .HpRefillMaxAttempts = backup.HpRefillMaxAttempts,
            .HpRefillOpenInventory = backup.HpRefillOpenInventory,
            .HpRefillRestoreInventory = backup.HpRefillRestoreInventory,
            .Nickname = backup.Nickname, .Rules = backup.Rules, .HealthPixel = backup.Health, .BuffPixel = backup.Buff, .NoProgressMinutes = backup.NoProgressMinutes, .TextWatch = backup.TextWatch,
            .CriticalPixel = backup.Critical, .ManaPixel = backup.Mana, .ExpPixel = backup.Exp, .DisconnectPixel = backup.Disconnect, .AdditionalBuffs = backup.AdditionalBuffs
        }
        profile.Normalize()
        settings.Nickname = profile.Nickname
        If backup.AutoRespawn.HasValue Then settings.AutoRespawn = backup.AutoRespawn.Value
        If backup.MobFilter IsNot Nothing Then settings.MobFilter = backup.MobFilter
        settings.Rules = profile.Rules
        settings.HealthPixel = profile.HealthPixel
        settings.CriticalPixel = profile.CriticalPixel
        settings.ManaPixel = profile.ManaPixel
        settings.CopyManaRefillFrom(profile)
        settings.CopyHpRefillFrom(profile)
        settings.ExpPixel = profile.ExpPixel
        settings.BuffPixel = profile.BuffPixel
        settings.AdditionalBuffs = profile.AdditionalBuffs
        settings.NoProgressMinutes = profile.NoProgressMinutes
        settings.TextWatch = profile.TextWatch
        settings.DisconnectPixel = profile.DisconnectPixel
    End Sub
End Class
