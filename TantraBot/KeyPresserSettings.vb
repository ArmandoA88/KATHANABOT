Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports System.Text.RegularExpressions

Public Class KeyPresserRule
    Public Property Key As String
    Public Property Enabled As Boolean
    Public Property IntervalSeconds As Decimal = 3D
End Class

Public Class KeyPresserSettings
    Friend Const MinRefillSeconds As Integer = 5
    Friend Const MaxRefillSeconds As Integer = 3600
    Friend Const MaxRefillAttempts As Integer = 10
    Friend Const MinGameFps As Integer = 30
    Friend Const MaxGameFps As Integer = 60
    Friend Shared ReadOnly NumberKeys As IReadOnlyList(Of String) =
        Array.AsReadOnly({"1", "2", "3", "4", "5", "6", "7", "8", "9", "0"})
    Friend Shared ReadOnly LetterKeys As IReadOnlyList(Of String) = Array.AsReadOnly({"E", "R", "F"})
    Friend Shared ReadOnly FunctionKeys As IReadOnlyList(Of String) =
        Array.AsReadOnly({"F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10"})
    Public Shared ReadOnly SupportedKeys As IReadOnlyList(Of String) =
        Array.AsReadOnly(NumberKeys.Concat(LetterKeys).Concat(FunctionKeys).ToArray())

    Public Property TargetProcessName As String = ""
    Public Property TargetWindowTitle As String = ""
    Public Property BackgroundMode As Boolean = True
    Public Property FollowCharacterHud As Boolean = True
    Public Property AutoRespawn As Boolean = True
    Public Property OpenInventoryForMissingOro As Boolean
    Public Property NumberLauncherWindows As Boolean = True
    Public Property DashboardColumnOrder As String() = Array.Empty(Of String)()
    Public Property DashboardColumnWidths As New Dictionary(Of String, Integer)
    Public Property PreviewGrid As Integer = 4
    Public Property PreviewRefreshMs As Integer = 1000
    Public Property GameFpsLimit As Integer = MaxGameFps
    Public Property ShowMiniPanel As Boolean
    Public Property MiniPanelBounds As Rectangle
    Public Property LauncherAccounts As New Dictionary(Of Long, String)
    Public Property LauncherProcessNames As New Dictionary(Of Long, String)
    Public Property LoginLauncherPath As String = ""
    Public Property LauncherPathConfirmed As Boolean
    Public Property ImperioOnlineUpgradeHandled As Boolean
    Public Property ReopenDisconnectedAccounts As Boolean = True
    Public Property ReopenFrozenAccounts As Boolean = True
    Public Property ReopenMissingAccounts As Boolean = True
    Public Property AcceptPartyInvitations As Boolean = True
    Public Property DismissGameNotices As Boolean = True
    Public Property AccentColorHex As String = UiTheme.DefaultAccentHex
    Public Property FloatingButtonVisible As Boolean = True
    Public Property FloatingButtonOffText As String = FloatingToggleForm.DefaultOffLabel
    Public Property FloatingButtonOnText As String = FloatingToggleForm.DefaultOnLabel
    Public Property FloatingButtonX As Integer?
    Public Property FloatingButtonY As Integer?
    Public Property FloatingButtonOffsetX As Integer?
    Public Property FloatingButtonOffsetY As Integer?
    Public Property FloatingButtonWidth As Integer?
    Public Property FloatingButtonHeight As Integer?
    Public Property Nickname As String = ""
    Public Property ExpectedCharacterName As String = ""
    Public Property CriticalPixel As PixelTriggerRule = PixelTriggerRule.CriticalDefault()
    Public Property DisconnectPixel As PixelTriggerRule = New PixelTriggerRule()
    Public Property HealthPixel As PixelTriggerRule = PixelTriggerRule.HealthDefault()
    Public Property ManaPixel As PixelTriggerRule = PixelTriggerRule.ManaDefault()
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
    Public Property ExpPixel As New PixelTriggerRule()
    Public Property BuffPixel As New PixelTriggerRule With {.Key = "F", .CooldownSeconds = 5D}
    Public Property AdditionalBuffs As PixelTriggerRule() = Enumerable.Range(1, BuffIcon.MaxBuffs - 1).Select(AddressOf DefaultBuff).ToArray()

    Public Shared Function DefaultBuff(index As Integer) As PixelTriggerRule
        Return New PixelTriggerRule With {.Key = If(index = 0, "F", index.ToString()), .CooldownSeconds = 5D}
    End Function

    Friend Sub CopyManaRefillFrom(source As KeyPresserSettings)
        AutoRefillManaSlot = source.AutoRefillManaSlot
        ManaRefillIntervalSeconds = source.ManaRefillIntervalSeconds
        ManaRefillMaxAttempts = source.ManaRefillMaxAttempts
        ManaRefillOpenInventory = source.ManaRefillOpenInventory
        ManaRefillRestoreInventory = source.ManaRefillRestoreInventory
    End Sub

    Friend Function ManaRefillSnapshot() As KeyPresserSettings
        Dim snapshot As New KeyPresserSettings
        snapshot.CopyManaRefillFrom(Me)
        Return snapshot
    End Function

    ' Number-row 0 is reserved for mana. Never interpret a function key as a slot.
    Friend Shared Function HpRefillSlot(rule As PixelTriggerRule) As Integer
        If rule Is Nothing OrElse Not rule.Enabled OrElse String.IsNullOrEmpty(rule.Key) OrElse rule.Key.Length <> 1 Then Return -1
        Dim slot = AscW(rule.Key(0)) - AscW("0"c)
        Return If(slot >= 1 AndAlso slot <= 9, slot, -1)
    End Function

    Friend Sub CopyHpRefillFrom(source As KeyPresserSettings)
        AutoRefillHpSlot = source.AutoRefillHpSlot
        HpRefillUseHealth = source.HpRefillUseHealth
        HpRefillIntervalSeconds = source.HpRefillIntervalSeconds
        HpRefillMaxAttempts = source.HpRefillMaxAttempts
        HpRefillOpenInventory = source.HpRefillOpenInventory
        HpRefillRestoreInventory = source.HpRefillRestoreInventory
    End Sub

    Friend Function HpRefillSnapshot() As KeyPresserSettings
        Dim snapshot As New KeyPresserSettings
        snapshot.CopyHpRefillFrom(Me)
        Return snapshot
    End Function

    Public Function BuffRules() As PixelTriggerRule()
        Return {BuffPixel}.Concat(AdditionalBuffs).ToArray()
    End Function
    Public Property NoProgressMinutes As Integer
    Public Property TextWatch As New TextWatchSettings
    ' Matching incoming rules or importing a profile must not enable outgoing chat.
    Public Property AutoText As New AutoTextSettings
    Public Property MobFilter As New MobTargetFilter
    Public Property Rules As List(Of KeyPresserRule) = CreateDefaultRules()

    Public Shared Function CreateDefaultRules() As List(Of KeyPresserRule)
        Return SupportedKeys.Select(Function(key) New KeyPresserRule With {.Key = key}).ToList()
    End Function

    Friend Shared Function IsCharacterName(value As String) As Boolean
        Return value IsNot Nothing AndAlso Regex.IsMatch(value, "\A[\p{L}\p{N}_-]{1,32}\z")
    End Function

    Public Function EffectiveRepeatRules() As IEnumerable(Of KeyPresserRule)
        Dim automaticKeys As New HashSet(Of String)(StringComparer.Ordinal)
        If MobFilter IsNot Nothing AndAlso MobFilter.LootOnDeath Then automaticKeys.Add("F")
        If CriticalPixel.Enabled Then automaticKeys.Add(CriticalPixel.Key)
        If HealthPixel.Enabled Then automaticKeys.Add(HealthPixel.Key)
        If ManaPixel.Enabled Then automaticKeys.Add(ManaPixel.Key)
        For Each buff In BuffRules()
            If buff.Enabled Then automaticKeys.Add(buff.Key)
        Next
        automaticKeys.UnionWith(TextWatch.KeyActions().Select(Function(r) r.Key))
        Return Rules.Where(Function(rule) Not automaticKeys.Contains(rule.Key))
    End Function

    Public Sub Normalize()
        If GameFpsLimit <> 0 AndAlso (GameFpsLimit < MinGameFps OrElse GameFpsLimit > MaxGameFps) Then GameFpsLimit = MaxGameFps
        If DashboardColumnOrder Is Nothing Then DashboardColumnOrder = Array.Empty(Of String)()
        If DashboardColumnWidths Is Nothing Then DashboardColumnWidths = New Dictionary(Of String, Integer)
        If TextWatch Is Nothing Then TextWatch = New TextWatchSettings()
        If AutoText Is Nothing Then AutoText = New AutoTextSettings()
        AutoText.Normalize()
        If MobFilter Is Nothing Then MobFilter = New MobTargetFilter()
        TextWatch.Normalize()
        If LauncherAccounts Is Nothing Then LauncherAccounts = New Dictionary(Of Long, String)
        If LauncherProcessNames Is Nothing Then LauncherProcessNames = New Dictionary(Of Long, String)
        Nickname = If(Nickname, "").Trim()
        If Nickname.Length > 32 Then Nickname = Nickname.Substring(0, 32)
        ExpectedCharacterName = If(ExpectedCharacterName, "").Trim()
        If Not IsCharacterName(ExpectedCharacterName) Then ExpectedCharacterName = ""
        If CriticalPixel Is Nothing Then CriticalPixel = PixelTriggerRule.CriticalDefault()
        If DisconnectPixel Is Nothing Then DisconnectPixel = New PixelTriggerRule()
        DisconnectPixel.Bar = Nothing
        CriticalPixel.Normalize(PixelTriggerRule.CriticalDefault())
        DisconnectPixel.Normalize(New PixelTriggerRule())
        Dim accent As Color
        If UiTheme.TryParseHex(AccentColorHex, accent) Then
            AccentColorHex = UiTheme.ToHex(accent)
        Else
            AccentColorHex = UiTheme.DefaultAccentHex
        End If
        FloatingButtonOffText = FloatingToggleForm.NormalizeLabel(FloatingButtonOffText, FloatingToggleForm.DefaultOffLabel)
        FloatingButtonOnText = FloatingToggleForm.NormalizeLabel(FloatingButtonOnText, FloatingToggleForm.DefaultOnLabel)
        If HealthPixel Is Nothing Then HealthPixel = PixelTriggerRule.HealthDefault()
        If ManaPixel Is Nothing Then ManaPixel = PixelTriggerRule.ManaDefault()
        HealthPixel.Normalize(PixelTriggerRule.HealthDefault())
        ManaPixel.Normalize(PixelTriggerRule.ManaDefault())
        ManaRefillIntervalSeconds = Math.Clamp(ManaRefillIntervalSeconds, MinRefillSeconds, MaxRefillSeconds)
        ManaRefillMaxAttempts = Math.Clamp(ManaRefillMaxAttempts, 1, MaxRefillAttempts)
        HpRefillIntervalSeconds = Math.Clamp(HpRefillIntervalSeconds, MinRefillSeconds, MaxRefillSeconds)
        HpRefillMaxAttempts = Math.Clamp(HpRefillMaxAttempts, 1, MaxRefillAttempts)
        If ExpPixel Is Nothing Then ExpPixel = New PixelTriggerRule()
        ExpPixel.Normalize(New PixelTriggerRule())
        ExpPixel.Enabled = False
        If BuffPixel Is Nothing Then BuffPixel = DefaultBuff(0)
        Array.Resize(AdditionalBuffs, BuffIcon.MaxBuffs - 1)
        For index = 0 To AdditionalBuffs.Length - 1
            If AdditionalBuffs(index) Is Nothing Then AdditionalBuffs(index) = DefaultBuff(index + 1)
        Next
        Dim buffs = BuffRules()
        For index = 0 To buffs.Length - 1
            Dim buff = buffs(index)
            buff.Bar = Nothing
            buff.Normalize(DefaultBuff(index))
            If buff.Icon Is Nothing OrElse Not buff.Icon.Fits(New Size(8192, 8192)) Then
                buff.Icon = Nothing
                buff.HasPoint = False
            End If
        Next
        NoProgressMinutes = Math.Clamp(NoProgressMinutes, 0, 1440)
        Dim existing = If(Rules, New List(Of KeyPresserRule))
        Rules = SupportedKeys.Select(
            Function(key)
                Dim rule = existing.FirstOrDefault(Function(item) item IsNot Nothing AndAlso item.Key = key)
                If rule Is Nothing Then Return New KeyPresserRule With {.Key = key}
                Return New KeyPresserRule With {
                    .Key = key,
                    .Enabled = rule.Enabled,
                    .IntervalSeconds = If(rule.IntervalSeconds >= 0.1D AndAlso rule.IntervalSeconds <= 86400D,
                                          rule.IntervalSeconds, 3D)
                }
            End Function).ToList()
    End Sub

    Public Shared Function Load(filePath As String) As KeyPresserSettings
        If Not File.Exists(filePath) Then Return New KeyPresserSettings
        Dim settings = JsonSerializer.Deserialize(Of KeyPresserSettings)(File.ReadAllText(filePath))
        If settings Is Nothing Then settings = New KeyPresserSettings
        settings.Normalize()
        Return settings
    End Function

    Public Sub Save(filePath As String)
        Normalize()
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath)))
        Dim temporaryPath = filePath & ".tmp"
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(Me, New JsonSerializerOptions With {.WriteIndented = True}))
        File.Move(temporaryPath, filePath, overwrite:=True)
    End Sub
End Class
