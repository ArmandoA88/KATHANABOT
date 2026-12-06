Imports System.ComponentModel
Imports System.Text.Json.Serialization

Public Class AppConfig
    Public Property Window As WindowSettings = New WindowSettings()
    Public Property Detection As DetectionSettings = New DetectionSettings()
    Public Property Input As InputSettings = New InputSettings()
    Public Property Combat As CombatSettings = New CombatSettings()
    Public Property Targeting As TargetingSettings = New TargetingSettings()
    Public Property Resources As ResourceSettings = New ResourceSettings()
    Public Property Safety As SafetySettings = New SafetySettings()
    Public Property Alerts As AlertSettings = New AlertSettings()
    Public Property Logging As LoggingSettings = New LoggingSettings()
    Public Property Debugging As DebugSettings = New DebugSettings()
    Public Property Regions As RegionProfile = New RegionProfile()
    <Browsable(False)>
    Public Property Skills As List(Of SkillRule) = SkillRule.CreateDefaults()

    Public Shared Function CreateDefault() As AppConfig
        Return New AppConfig()
    End Function
End Class

Public Class WindowSettings
    Public Property ExactWindowTitle As String = "Kathana - The Coming of the Dark Ages"
    Public Property AllowPartialTitleMatch As Boolean = False
    Public Property ResolutionWidth As Integer = 1024
    Public Property ResolutionHeight As Integer = 768
    Public Property DpiPercent As Integer = 100
    Public Property AutoRecalibrateOnMoveResize As Boolean = True
    Public Property OverlayFollowGameWindow As Boolean = True
    Public Property AutoDetectHudBars As Boolean = True
End Class

Public Class DetectionSettings
    Public Property UseHpMpPixelDetection As Boolean = True
    Public Property UseHpMpOcr As Boolean = True
    Public Property UseTargetOcr As Boolean = True
    Public Property UseTargetTemplateFallback As Boolean = True
    Public Property UseChatColorPattern As Boolean = True
    Public Property UseChatOcrConfirmation As Boolean = True
    Public Property OcrEngine As OcrEngineType = OcrEngineType.WindowsOcr
    Public Property OcrConfidenceThreshold As Double = 0.75
    Public Property OcrFailureMode As OcrFailureMode = OcrFailureMode.PauseSafely
    Public Property OcrFailureLimit As Integer = 5
    Public Property HpMpSmoothingFrames As Integer = 3
    Public Property TemplateFallbackMinScore As Double = 0.75
    Public Property BlackScreenMinLuma As Integer = 8
    Public Property BlackScreenFrameLimit As Integer = 8
    Public Property OcrThrottleMs As Integer = 500
End Class

Public Class InputSettings
    Public Property PrimaryInputMode As InputMode = InputMode.PostOrSendMessage
    Public Property EnableInputFallback As Boolean = True
    Public Property SendToBackgroundWindow As Boolean = True
    Public Property LoopTickMs As Integer = 75
    Public Property KeyPressDurationMs As Integer = 55
    Public Property KeyPressJitterMs As Integer = 12
    Public Property UseGlobalCooldown As Boolean = True
    Public Property GlobalCooldownMs As Integer = 900
End Class

Public Class CombatSettings
    Public Property PullOneMobAtATime As Boolean = True
    Public Property RetargetOnlyWhenDeadOrInvalid As Boolean = True
    Public Property NoTargetWaitSeconds As Integer = 2
    Public Property NoTargetAction As NoTargetAction = NoTargetAction.PressEAgain
    Public Property MaxNoTargetRetries As Integer = 0
    Public Property SchedulerMode As SchedulerMode = SchedulerMode.ConditionCooldown
    Public Property MaxStuckTargetSeconds As Integer = 20
    Public Property TargetInvalidTimeoutMs As Integer = 1200
    Public Property TargetLostRetryMs As Integer = 500
End Class

Public Class TargetingSettings
    Public Property AttackAllByDefault As Boolean = True
    Public Property BlacklistMode As NameMatchMode = NameMatchMode.ExactOrContains
    Public Property CaseSensitive As Boolean = False
    <Browsable(False)>
    Public Property BlacklistedNames As List(Of String) = New List(Of String)()
    <Browsable(False)>
    Public Property NeverAttackNames As List(Of String) = New List(Of String)()
    <Browsable(False)>
    Public Property SafeNpcNames As List(Of String) = New List(Of String)()
End Class

Public Class ResourceSettings
    Public Property HpFloorPercent As Integer = 65
    Public Property MpFloorPercent As Integer = 30
    Public Property OverhealPolicy As OverhealMode = OverhealMode.KeepNearFull
End Class

Public Class SafetySettings
    Public Property EmergencyStopHotkey As String = "F10"
    Public Property PauseResumeHotkey As String = "F9"
    Public Property AutoPauseOnWhisperOrGm As Boolean = True
    Public Property FullStopOnDeath As Boolean = True
    Public Property FullStopOnDisconnect As Boolean = True
    Public Property FullStopOnBlackScreen As Boolean = True
    Public Property InputFailurePause As Boolean = True
    Public Property InputFailureLimit As Integer = 5
    Public Property DryRunDetectionOnly As Boolean = False
End Class

Public Class AlertSettings
    Public Property PlaySoundOnPauseEvents As Boolean = True
    Public Property SoundPath As String = ""
    Public Property TakeScreenshotOnPauseEvents As Boolean = True
    Public Property ScreenshotFolder As String = "alerts"
    Public Property LogEventOnPauseEvents As Boolean = True
    Public Property DesktopNotification As Boolean = False
    <Browsable(False)>
    Public Property GmWhisperKeywords As List(Of String) = New List(Of String) From {
        "gm",
        "game master",
        "bot",
        "reply",
        "hello"
    }
    Public Property AlertSoundFrequencyHz As Integer = 980
    Public Property AlertSoundDurationMs As Integer = 600
End Class

Public Class LoggingSettings
    Public Property Enabled As Boolean = True
    Public Property LogFolder As String = "logs"
    Public Property RetentionDays As Integer = 7
    Public Property MaxLogFileSizeMb As Integer = 10
    Public Property RedactChatText As Boolean = False
    Public Property LogKeyPresses As Boolean = True
    Public Property LogHpMpValues As Boolean = True
    Public Property LogTargetName As Boolean = True
    Public Property LogStateTransitions As Boolean = True
End Class

Public Class DebugSettings
    Public Property EnableDebugOverlay As Boolean = True
    Public Property OverlayFps As Integer = 5
    Public Property OverlayToggleHotkey As String = "F8"
End Class

Public Class SkillRule
    Public Property SlotKey As String = "1"
    Public Property Enabled As Boolean = True
    Public Property ActionName As String = "Skill"
    Public Property ActionType As SkillActionType = SkillActionType.Attack
    Public Property Priority As Integer = 100
    Public Property CooldownMs As Integer = 1000
    Public Property CastTimeMs As Integer = 0
    Public Property MinHpPercent As Integer = 0
    Public Property MinMpPercent As Integer = 0
    Public Property TriggerWhenHpBelowPercent As Integer = 100
    Public Property TriggerWhenMpBelowPercent As Integer = 100
    Public Property AllowWhenNoTarget As Boolean = False
    Public Property RequiresTarget As Boolean = True

    Public Shared Function CreateDefaults() As List(Of SkillRule)
        Dim keys As String() = {"1", "2", "3", "4", "5", "6", "7", "8", "9", "0"}
        Dim rules As New List(Of SkillRule)()

        For index As Integer = 0 To keys.Length - 1
            rules.Add(New SkillRule With {
                .SlotKey = keys(index),
                .Enabled = True,
                .ActionName = $"Key {keys(index)}",
                .ActionType = If(index < 5, SkillActionType.Attack, SkillActionType.Special),
                .Priority = 100 + index,
                .CooldownMs = 1000,
                .CastTimeMs = 0,
                .MinHpPercent = 0,
                .MinMpPercent = 0,
                .TriggerWhenHpBelowPercent = 100,
                .TriggerWhenMpBelowPercent = 100,
                .AllowWhenNoTarget = False,
                .RequiresTarget = True
            })
        Next

        Return rules
    End Function
End Class

<JsonConverter(GetType(JsonStringEnumConverter))>
Public Enum OcrEngineType
    WindowsOcr
    Tesseract
End Enum

Public Class RegionProfile
    Public Property HpBar As NormalizedRect = New NormalizedRect(0.02, 0.03, 0.23, 0.02)
    Public Property MpBar As NormalizedRect = New NormalizedRect(0.02, 0.06, 0.23, 0.02)
    Public Property TargetName As NormalizedRect = New NormalizedRect(0.62, 0.02, 0.35, 0.035)
    Public Property TargetHpBar As NormalizedRect = New NormalizedRect(0.68, 0.055, 0.29, 0.018)
    Public Property Chat As NormalizedRect = New NormalizedRect(0.01, 0.72, 0.52, 0.25)
End Class

Public Class NormalizedRect
    Public Sub New()
    End Sub

    Public Sub New(nx As Double, ny As Double, nw As Double, nh As Double)
        X = nx
        Y = ny
        Width = nw
        Height = nh
    End Sub

    Public Property X As Double
    Public Property Y As Double
    Public Property Width As Double
    Public Property Height As Double
End Class

<JsonConverter(GetType(JsonStringEnumConverter))>
Public Enum OcrFailureMode
    PauseSafely
    ContinueBlind
End Enum

<JsonConverter(GetType(JsonStringEnumConverter))>
Public Enum InputMode
    PostOrSendMessage
    DriverLevel
End Enum

<JsonConverter(GetType(JsonStringEnumConverter))>
Public Enum NoTargetAction
    PressEAgain
    Idle
    MoveThenRetry
End Enum

<JsonConverter(GetType(JsonStringEnumConverter))>
Public Enum SchedulerMode
    PriorityList
    ConditionCooldown
End Enum

<JsonConverter(GetType(JsonStringEnumConverter))>
Public Enum NameMatchMode
    Exact
    Contains
    ExactOrContains
    Regex
End Enum

<JsonConverter(GetType(JsonStringEnumConverter))>
Public Enum OverhealMode
    KeepNearFull
    ConserveMana
End Enum

<JsonConverter(GetType(JsonStringEnumConverter))>
Public Enum SkillActionType
    Attack
    Heal
    Potion
    Buff
    Special
End Enum
