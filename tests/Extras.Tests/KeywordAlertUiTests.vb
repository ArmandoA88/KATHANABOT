Imports System.Drawing
Imports System.Reflection
Imports System.Runtime.CompilerServices
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

Friend Module KeywordAlertUiTests
    Private ReadOnly InstanceFlags As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Private checks As Integer

    Public Sub Run()
        checks = 0
        Dim failure As Exception = Nothing
        Dim worker As New Thread(Sub()
                                     Try
                                         SynchronizationContext.SetSynchronizationContext(Nothing)
                                         CheckControlsAndSettings()
                                         CheckLocalVisionCrop()
                                     Catch ex As Exception
                                         failure = ex
                                     Finally
                                         SynchronizationContext.SetSynchronizationContext(Nothing)
                                     End Try
                                 End Sub)
        worker.SetApartmentState(ApartmentState.STA)
        worker.Start()
        worker.Join()
        If failure IsNot Nothing Then Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw()
        Console.WriteLine($"PASS: {checks} keyword alert UI, settings and exact calibrated-region local OCR assertions (no app construction or network).")
    End Sub

    Private Sub Check(condition As Boolean, reason As String)
        checks += 1
        If Not condition Then Throw New InvalidOperationException("Keyword alert UI test: " & reason)
    End Sub

    Private Function Invoke(owner As Object, name As String, ParamArray arguments As Object()) As Object
        Try
            Return GetType(Form1).GetMethod(name, InstanceFlags).Invoke(owner, arguments)
        Catch ex As TargetInvocationException When ex.InnerException IsNot Nothing
            Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw()
            Throw
        End Try
    End Function

    Private Function ControlNamed(Of T As Control)(card As Control, name As String) As T
        Return card.Controls.Find(name, True).OfType(Of T)().Single()
    End Function

    Private Function ReadSettings(owner As Object) As TextKeywordAlertSettings
        Return DirectCast(Invoke(owner, "BuildKeywordAlertSettings"), TextKeywordAlertSettings)
    End Function

    Private Sub CheckControlsAndSettings()
        ' Build only the owned card. No Form1 constructor, profile load, timer,
        ' window capture, notification handler or real test-button click is used.
        Dim owner = RuntimeHelpers.GetUninitializedObject(GetType(Form1))
        GetType(Form1).GetField("_applyingSettings", InstanceFlags).SetValue(owner, True)
        Using card = DirectCast(Invoke(owner, "BuildKeywordAlertControls"), Control)
            Dim enabled = ControlNamed(Of CheckBox)(card, "ExtrasKeywordAlertsEnabled")
            Dim keywords = ControlNamed(Of TextBox)(card, "ExtrasKeywordTriggers")
            Dim topic = ControlNamed(Of TextBox)(card, "ExtrasKeywordTopic")
            Dim message = ControlNamed(Of TextBox)(card, "ExtrasKeywordMessage")
            Dim test = ControlNamed(Of Button)(card, "ExtrasKeywordTest")
            Dim status = ControlNamed(Of Label)(card, "ExtrasKeywordStatus")
            Check(keywords.Multiline, "users must be able to enter several keyword or phrase triggers")
            Check(message.Multiline, "the user's notification message must support multiple lines")
            Check(test.Text.Length > 0 AndAlso status.Text.Length > 0, "test action and monitoring status must explain their purpose")
            AssertFactoryDefaults(ReadSettings(owner), "initial card settings before any saved-state load")

            Invoke(owner, "LoadKeywordAlertSettings", New TextKeywordAlertSettings())
            Dim defaults = ReadSettings(owner)
            Check(enabled.Checked, "fresh settings must enable the monitoring checkbox")
            AssertFactoryDefaults(defaults, "fresh UI settings")

            Dim previousFactory As New TextKeywordAlertSettings With {.Keywords = "rival gods in Kruma"}
            Invoke(owner, "LoadKeywordAlertSettings", previousFactory)
            AssertFactoryDefaults(ReadSettings(owner), "upgraded previous enabled factory trigger")
            previousFactory.Enabled = False
            Invoke(owner, "LoadKeywordAlertSettings", previousFactory)
            AssertEquivalent(ReadSettings(owner), previousFactory, "explicitly disabled previous factory trigger")
            previousFactory.Enabled = True
            previousFactory.Topic = "my-custom-channel"
            Invoke(owner, "LoadKeywordAlertSettings", previousFactory)
            AssertEquivalent(ReadSettings(owner), previousFactory, "custom channel using the previous trigger")

            Dim configured As New TextKeywordAlertSettings With {
                .Enabled = True,
                .Keywords = "Shiva" & Environment.NewLine & "shrine's blessing",
                .Topic = "my-kathana-channel",
                .Message = "Shrine blessing appeared!" & Environment.NewLine & "Return to Kathana."
            }
            Invoke(owner, "LoadKeywordAlertSettings", configured)
            Check(enabled.Checked, "saved enablement must be restored to the checkbox")
            Check(keywords.Text = configured.Keywords, "saved trigger phrases must be restored")
            Check(topic.Text = configured.Topic, "the separate ntfy channel must be restored")
            Check(message.Text = configured.Message, "the exact custom multiline message must be restored")
            AssertEquivalent(ReadSettings(owner), configured, "loaded settings")

            keywords.Text = "Master Points; shrine"
            topic.Text = "another-channel"
            message.Text = "A custom phone message."
            enabled.Checked = False
            Dim edited As New TextKeywordAlertSettings With {.Enabled = False, .Keywords = keywords.Text, .Topic = topic.Text, .Message = message.Text}
            AssertEquivalent(ReadSettings(owner), edited, "edited settings")

            ' Exercise the actual persisted app-state property without reading or
            ' writing the user's settings file or triggering a profile reload.
            Dim stateType = GetType(Form1).GetNestedType("PersistedAppState", BindingFlags.Public Or BindingFlags.NonPublic)
            Check(stateType IsNot Nothing, "the established persisted app-state type must remain available")
            Dim propertyInfo = stateType.GetProperty("KeywordAlerts")
            Check(propertyInfo IsNot Nothing, "keyword alerts must have their own persisted settings property")
            Dim state = Activator.CreateInstance(stateType, True)
            propertyInfo.SetValue(state, edited)
            Dim serialized = JsonSerializer.Serialize(state, stateType)
            Dim restored = JsonSerializer.Deserialize(serialized, stateType)
            AssertEquivalent(DirectCast(propertyInfo.GetValue(restored), TextKeywordAlertSettings), edited, "serialized explicitly disabled app settings")
            Invoke(owner, "LoadKeywordAlertSettings", propertyInfo.GetValue(restored))
            AssertEquivalent(ReadSettings(owner), edited, "reloaded explicitly disabled UI settings")

            For Each legacyJson In {"{}", "{""KeywordAlerts"":null}"}
                Dim legacyState = JsonSerializer.Deserialize(legacyJson, stateType)
                Invoke(owner, "LoadKeywordAlertSettings", propertyInfo.GetValue(legacyState))
                AssertFactoryDefaults(ReadSettings(owner), "missing or null legacy keyword settings")
            Next

            Dim resetJson = CStr(GetType(Form1).GetMethod("BuildEmptySettingsJson", BindingFlags.Static Or BindingFlags.NonPublic).Invoke(Nothing, Nothing))
            Dim resetState = JsonSerializer.Deserialize(resetJson, stateType)
            Dim resetSettings = DirectCast(propertyInfo.GetValue(resetState), TextKeywordAlertSettings)
            Dim disabledBlank As New TextKeywordAlertSettings With {.Enabled = False, .Keywords = "", .Topic = "", .Message = ""}
            AssertEquivalent(resetSettings, disabledBlank, "Reset All Settings JSON")
            Invoke(owner, "LoadKeywordAlertSettings", resetSettings)
            AssertEquivalent(ReadSettings(owner), disabledBlank, "reloaded reset settings")

            Using resource = GetType(Form1).Assembly.GetManifestResourceStream("KathanaBotControlPanel.DefaultUserSettings.json")
                Check(resource IsNot Nothing, "the standalone app must include its factory settings resource")
                Using factoryJson = JsonDocument.Parse(resource)
                    Dim factorySettings = factoryJson.RootElement.GetProperty("KeywordAlerts").Deserialize(Of TextKeywordAlertSettings)()
                    AssertFactoryDefaults(factorySettings, "embedded first-install settings")
                    Invoke(owner, "LoadKeywordAlertSettings", factorySettings)
                    AssertFactoryDefaults(ReadSettings(owner), "embedded first-install UI settings")
                End Using
            End Using
            Invoke(owner, "ShutdownKeywordAlertMonitoring")
        End Using
    End Sub

    Private Sub AssertFactoryDefaults(actual As TextKeywordAlertSettings, label As String)
        AssertEquivalent(actual, New TextKeywordAlertSettings With {
            .Enabled = True,
            .Keywords = "Shrine of Shiva",
            .Topic = "Shivablessing24",
            .Message = "shiva's blessing activated"
        }, label)
    End Sub

    Private Sub AssertEquivalent(actual As TextKeywordAlertSettings, expected As TextKeywordAlertSettings, label As String)
        Check(actual IsNot Nothing AndAlso actual.Enabled = expected.Enabled AndAlso actual.Keywords = expected.Keywords AndAlso actual.Topic = expected.Topic AndAlso actual.Message = expected.Message,
              label & " must preserve enablement, trigger phrases, independent channel and exact custom message")
    End Sub

    Private Sub CheckLocalVisionCrop()
        Using frame As New Bitmap(1100, 300), canvas = Graphics.FromImage(frame), font As New Font("Segoe UI", 24.0F)
            canvas.Clear(Color.White)
            canvas.DrawString("Outside notification", font, Brushes.Black, 25, 20)
            canvas.DrawString("Shiva shrine blessing", font, Brushes.Black, 25, 185)
            Dim text = Task.Run(Function() TextKeywordAlertVision.ReadText(frame, New RectRegion(10, 160, 800, 120))).GetAwaiter().GetResult()
            Check(text IsNot Nothing AndAlso text.Contains("Shiva", StringComparison.OrdinalIgnoreCase) AndAlso text.Contains("blessing", StringComparison.OrdinalIgnoreCase), "the selected Vision rectangle must be read from the background scan: " & text)
            Check(Not text.Contains("Outside", StringComparison.OrdinalIgnoreCase), "text elsewhere in the game window must not trigger an alert")
            Dim wideText = Task.Run(Function() TextKeywordAlertVision.ReadText(frame, New RectRegion(10, 160, 1000, 120))).GetAwaiter().GetResult()
            Check(wideText IsNot Nothing AndAlso wideText.Contains("Shiva", StringComparison.OrdinalIgnoreCase), "wide valid rectangles must respect the Windows OCR image-size limit")
            Check(TextKeywordAlertVision.ReadText(frame, New RectRegion(1500, 1500, 100, 100)) Is Nothing, "an out-of-bounds region must not fall back to reading the full window")
            Check(TextKeywordAlertVision.ReadText(frame, New RectRegion(1000, 200, 200, 200)) Is Nothing, "partly out-of-bounds calibration must require correction")
            Check(TextKeywordAlertVision.ReadText(frame, New RectRegion(10, 160, 1, 120)) Is Nothing, "a one-pixel placeholder must not be treated as a readable calibration")
            Check(TextKeywordAlertVision.ReadText(frame, Nothing) Is Nothing, "missing calibration must not read the full window")
            Check(TextKeywordAlertVision.ReadText(Nothing, New RectRegion(10, 160, 800, 120)) Is Nothing, "failed capture must remain distinct from a successful blank OCR sample")
            canvas.Clear(Color.White)
            Dim blankText = Task.Run(Function() TextKeywordAlertVision.ReadText(frame, New RectRegion(10, 160, 800, 120))).GetAwaiter().GetResult()
            Check(blankText IsNot Nothing AndAlso blankText.Length = 0, "successful blank OCR must allow the existing visible event to clear")
        End Using
    End Sub
End Module
