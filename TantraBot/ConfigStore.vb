Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports System.Text.Json.Serialization

Public Module ConfigStore
    Private ReadOnly SerializerOptions As JsonSerializerOptions = CreateSerializerOptions()

    Public Function Load(filePath As String) As AppConfig
        If Not File.Exists(filePath) Then
            Dim defaults As AppConfig = AppConfig.CreateDefault()
            Save(filePath, defaults)
            Return defaults
        End If

        Try
            Dim json As String = File.ReadAllText(filePath)
            Dim loaded As AppConfig = JsonSerializer.Deserialize(Of AppConfig)(json, SerializerOptions)
            If loaded Is Nothing Then
                Return AppConfig.CreateDefault()
            End If

            EnsureValidCollections(loaded)
            Return loaded
        Catch
            Return AppConfig.CreateDefault()
        End Try
    End Function

    Public Sub Save(filePath As String, config As AppConfig)
        EnsureValidCollections(config)
        Dim json As String = JsonSerializer.Serialize(config, SerializerOptions)
        Dim dirPath As String = IO.Path.GetDirectoryName(filePath)

        If Not String.IsNullOrWhiteSpace(dirPath) Then
            IO.Directory.CreateDirectory(dirPath)
        End If

        File.WriteAllText(filePath, json)
    End Sub

    Private Sub EnsureValidCollections(config As AppConfig)
        If config.Window Is Nothing Then
            config.Window = New WindowSettings()
        End If
        If config.Detection Is Nothing Then
            config.Detection = New DetectionSettings()
        End If
        If config.Input Is Nothing Then
            config.Input = New InputSettings()
        End If
        If config.Combat Is Nothing Then
            config.Combat = New CombatSettings()
        End If
        If config.Targeting Is Nothing Then
            config.Targeting = New TargetingSettings()
        End If
        If config.Resources Is Nothing Then
            config.Resources = New ResourceSettings()
        End If
        If config.Safety Is Nothing Then
            config.Safety = New SafetySettings()
        End If
        If config.Alerts Is Nothing Then
            config.Alerts = New AlertSettings()
        End If
        If config.Logging Is Nothing Then
            config.Logging = New LoggingSettings()
        End If
        If config.Debugging Is Nothing Then
            config.Debugging = New DebugSettings()
        End If
        If config.Regions Is Nothing Then
            config.Regions = New RegionProfile()
        End If
        If config.Skills Is Nothing Then
            config.Skills = SkillRule.CreateDefaults()
        End If

        If config.Targeting.BlacklistedNames Is Nothing Then
            config.Targeting.BlacklistedNames = New List(Of String)()
        End If
        If config.Targeting.NeverAttackNames Is Nothing Then
            config.Targeting.NeverAttackNames = New List(Of String)()
        End If
        If config.Targeting.SafeNpcNames Is Nothing Then
            config.Targeting.SafeNpcNames = New List(Of String)()
        End If
        If config.Alerts.GmWhisperKeywords Is Nothing Then
            config.Alerts.GmWhisperKeywords = New List(Of String)()
        End If

        NormalizeSkills(config)
    End Sub

    Private Sub NormalizeSkills(config As AppConfig)
        Dim keys As String() = {"1", "2", "3", "4", "5", "6", "7", "8", "9", "0"}
        Dim normalized As New List(Of SkillRule)()

        For Each key As String In keys
            Dim existing As SkillRule = config.Skills.FirstOrDefault(Function(rule) String.Equals(rule.SlotKey, key, StringComparison.Ordinal))
            If existing Is Nothing Then
                existing = New SkillRule With {
                    .SlotKey = key,
                    .ActionName = $"Key {key}",
                    .ActionType = SkillActionType.Attack,
                    .Priority = 100,
                    .CooldownMs = 1000,
                    .CastTimeMs = 0,
                    .MinHpPercent = 0,
                    .MinMpPercent = 0,
                    .TriggerWhenHpBelowPercent = 100,
                    .TriggerWhenMpBelowPercent = 100,
                    .AllowWhenNoTarget = False,
                    .RequiresTarget = True,
                    .Enabled = True
                }
            End If

            normalized.Add(existing)
        Next

        config.Skills = normalized
    End Sub

    Private Function CreateSerializerOptions() As JsonSerializerOptions
        Dim options As New JsonSerializerOptions With {
            .WriteIndented = True,
            .ReadCommentHandling = JsonCommentHandling.Skip,
            .AllowTrailingCommas = True
        }
        options.Converters.Add(New JsonStringEnumConverter())
        Return options
    End Function
End Module
