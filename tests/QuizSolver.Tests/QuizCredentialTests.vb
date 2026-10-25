Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Reflection
Imports System.Text.Json
Imports System.Text.Json.Nodes
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

Module QuizCredentialTests
    Private Const FixtureKey As String = "fixture-explicit-user-key-not-a-real-credential"
    Private ReadOnly InstanceFlags As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic

    Public Sub Run()
        Dim tempDirectory = Path.Combine(Path.GetTempPath(), "KathanaQuizCredentialTests_" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tempDirectory)
        Try
            ExplicitStoreOnly(tempDirectory)
            NoEnvironmentFallbackAsync(tempDirectory).GetAwaiter().GetResult()
            ErrorDoesNotEchoKeyAsync().GetAwaiter().GetResult()
            EmbeddedDefaultsArePublic()
            LegacyFileExportIsSanitized(tempDirectory)
            Dim failure As Exception = Nothing
            Dim worker As New Thread(Sub()
                                         Try
                                             ProfileIsolation(tempDirectory)
                                         Catch ex As Exception
                                             failure = ex
                                         End Try
                                     End Sub)
            worker.SetApartmentState(ApartmentState.STA)
            worker.Start()
            worker.Join()
            If failure IsNot Nothing Then Throw failure
        Finally
            ' This unique directory contains only the flat, owned fixture files.
            For Each fixturePath In Directory.EnumerateFiles(tempDirectory)
                File.Delete(fixturePath)
            Next
            Directory.Delete(tempDirectory)
        End Try
        Console.WriteLine("PASS Quiz credentials: explicit per-user protected storage only; no environment/profile fallback, clean defaults, key-free exports and redacted API errors (offline fixtures).")
    End Sub

    Private Sub Check(value As Boolean, message As String)
        If Not value Then Throw New InvalidOperationException("Quiz credential isolation: " & message)
    End Sub

    Private Sub ExplicitStoreOnly(directory As String)
        Dim path = IO.Path.Combine(directory, "explicit.json")
        Dim store As New QuizApiKeyStore(path)
        Check(store.Load() = "", "a clean install requires an entered key")
        store.SaveEnteredKey(FixtureKey)
        Check(store.Load() = FixtureKey, "an explicitly saved key survives reopening for the same Windows user")
        Dim serialized = File.ReadAllText(path)
        Check(Not serialized.Contains(FixtureKey, StringComparison.Ordinal), "the file must never contain the clear key")
        Dim record = JsonNode.Parse(serialized)
        Check(CInt(record("Version").GetValue(Of Integer)()) = 1 AndAlso record("ProtectedApiKey").GetValue(Of String)().StartsWith("dpapi:", StringComparison.Ordinal), "the dedicated file needs protected data and a version")
        record("Origin") = "legacy-import"
        File.WriteAllText(path, record.ToJsonString())
        Check(store.Load() = "", "a decryptable payload without explicit-entry provenance is never selected")
        File.WriteAllText(path, "{""Version"":1,""Origin"":""KathanaBot.Quiz.ExplicitUserEntry.v1"",""ProtectedApiKey"":""dpapi:not-valid-base64""}")
        Check(store.Load() = "", "corrupt protected data is unconfigured, never a fallback")
        File.WriteAllText(path, "{""EncryptedApiKey"":""legacy-import""}")
        Check(store.Load() = "", "legacy settings are not a credential-store format")
        store.SaveEnteredKey(FixtureKey)
        store.Clear()
        Check(Not File.Exists(path) AndAlso store.Load() = "", "explicit removal clears only this app's saved Quiz key")
    End Sub

    Private Sub LegacyFileExportIsSanitized(directory As String)
        Dim source = Path.Combine(directory, "legacy-settings.json")
        Dim exported = Path.Combine(directory, "new-profile.json")
        Dim legacy = "{""ActiveProfileName"":""fixture"",""Quiz"":{""EncryptedApiKey"":""dpapi:fixture-legacy"",""Api_Key"":""fixture-raw"",""Model"":""fixture-model"",""Answers"":[{""Question"":""keep me"",""ProtectedApiKey"":""fixture-old""}]},""Combat"":{""Enabled"":true}}"
        File.WriteAllText(source, legacy)
        ProfileExportPrivacy.WriteProfile(source, exported)
        Using document = JsonDocument.Parse(File.ReadAllText(exported))
            Dim quiz = document.RootElement.GetProperty("Quiz")
            AssertNoCredentials(quiz, "legacy file export")
            Check(quiz.GetProperty("Model").GetString() = "fixture-model" AndAlso quiz.GetProperty("Answers")(0).GetProperty("Question").GetString() = "keep me" AndAlso document.RootElement.GetProperty("Combat").GetProperty("Enabled").GetBoolean(), "sanitizing a stale settings file preserves normal profile data")
        End Using
        Check(File.ReadAllText(source) = legacy, "export sanitization must not alter the user's existing settings file")
        File.WriteAllText(source, "invalid-json")
        File.Delete(exported)
        Dim rejected As Boolean
        Try
            ProfileExportPrivacy.WriteProfile(source, exported)
        Catch ex As InvalidDataException
            rejected = True
        End Try
        Check(rejected AndAlso Not File.Exists(exported), "invalid source settings must fail closed instead of exporting raw data")
    End Sub

    Private Async Function NoEnvironmentFallbackAsync(directory As String) As Task
        Dim names = {"OPENAI_API_KEY", "OPENAI_APIKEY", "AZURE_OPENAI_API_KEY"}
        Dim previous = names.Select(Function(name) Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Process)).ToArray()
        Try
            For Each name In names
                Environment.SetEnvironmentVariable(name, FixtureKey, EnvironmentVariableTarget.Process)
            Next
            Dim store As New QuizApiKeyStore(IO.Path.Combine(directory, "missing.json"))
            Check(store.Load() = "", "environment keys must not configure a clean Quiz installation")
            Using transport As New OwnedHandler(), client As New HttpClient(transport)
                Dim rejected As Boolean
                Try
                    Await QuizOpenAiClient.SolveRequestAsync(store.Load(), QuizOpenAiClient.DefaultModel, "fixture-clean", "fixture-annotated", CancellationToken.None, client)
                Catch ex As InvalidOperationException
                    rejected = ex.Message.Contains("Set the Quiz OpenAI API key", StringComparison.Ordinal)
                End Try
                Check(rejected AndAlso transport.Calls = 0, "no explicitly saved key means no HTTP request despite populated environment variables")
            End Using
        Finally
            For index = 0 To names.Length - 1
                Environment.SetEnvironmentVariable(names(index), previous(index), EnvironmentVariableTarget.Process)
            Next
        End Try
    End Function

    Private Async Function ErrorDoesNotEchoKeyAsync() As Task
        Using transport As New OwnedHandler(), client As New HttpClient(transport)
            Dim rejected As Boolean
            Try
                Await QuizOpenAiClient.SolveRequestAsync(FixtureKey, QuizOpenAiClient.DefaultModel, "fixture-clean", "fixture-annotated", CancellationToken.None, client)
            Catch ex As InvalidOperationException
                rejected = ex.Message.Contains("[redacted]", StringComparison.Ordinal) AndAlso Not ex.Message.Contains(FixtureKey, StringComparison.Ordinal)
            End Try
            Check(rejected AndAlso transport.Calls = 1, "API errors cannot echo the supplied key into UI or logs")
        End Using
    End Function

    Private Sub ProfileIsolation(directory As String)
        ' Never construct the production app or access its real per-user key path.
        Dim owner = Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(GetType(Form1))
        Dim store As New QuizApiKeyStore(IO.Path.Combine(directory, "profile-isolation.json"))
        SetField(owner, "_quizApiKeyStore", store)
        Dim answerType = GetType(Form1).GetField("_quizAnswerDatabase", InstanceFlags).FieldType
        SetField(owner, "_quizAnswerDatabase", Activator.CreateInstance(answerType))
        SetField(owner, "_quizNoticeCancellation", New CancellationTokenSource())
        Dim stateType = GetType(Form1).GetNestedType("PersistedQuizState", BindingFlags.NonPublic)
        Dim legacyState = Activator.CreateInstance(stateType)
        stateType.GetProperty("EncryptedApiKey").SetValue(legacyState, QuizSecretStore.Protect(FixtureKey))
        Using timer As New System.Windows.Forms.Timer(), label As New Label()
            SetField(owner, "_quizScanTimer", timer)
            SetField(owner, "lblQuizApiKey", label)
            SetField(owner, "_quizApiKey", "fixture-stale-runtime-key")
            Invoke(owner, "ApplyPersistedQuizState", legacyState)
            Check(CStr(GetType(Form1).GetField("_quizApiKey", InstanceFlags).GetValue(owner)) = "", "even decryptable legacy profile credentials must not configure Quiz")
            Check(label.Text.Contains("Enter your own Quiz API key", StringComparison.Ordinal), "the UI must ask this user to enter their own key")
            Dim imported = JsonSerializer.Deserialize("{""EncryptedApiKey"":""dpapi:fixture-legacy-data""}", stateType)
            Check(CStr(stateType.GetProperty("EncryptedApiKey").GetValue(imported)) = "", "deserialization must ignore legacy payloads")
            store.SaveEnteredKey(FixtureKey)
            Invoke(owner, "ApplyPersistedQuizState", legacyState)
            Check(CStr(GetType(Form1).GetField("_quizApiKey", InstanceFlags).GetValue(owner)) = FixtureKey, "only the independently entered key may be restored")
            Dim built = Invoke(owner, "BuildPersistedQuizState")
            Dim exported = JsonSerializer.Serialize(built, stateType)
            Using document = JsonDocument.Parse(exported)
                Dim ignored As JsonElement
                Check(Not document.RootElement.TryGetProperty("EncryptedApiKey", ignored), "saved profile state must omit all API-key payloads")
                AssertNoCredentials(document.RootElement, "Quiz export")
            End Using
            Dim appStateType = GetType(Form1).GetNestedType("PersistedAppState", BindingFlags.NonPublic)
            Dim appState = Activator.CreateInstance(appStateType)
            appStateType.GetProperty("Quiz").SetValue(appState, built)
            Dim completeExport = JsonSerializer.Serialize(appState, appStateType)
            Check(Not completeExport.Contains(FixtureKey, StringComparison.Ordinal), "a complete character-profile export must contain no clear Quiz key")
            Using document = JsonDocument.Parse(completeExport)
                AssertNoCredentials(document.RootElement.GetProperty("Quiz"), "profile Quiz export")
            End Using
            Check(Not label.Text.Contains(FixtureKey, StringComparison.Ordinal), "the status label must never display a key")
            Using dialog As New QuizApiKeyDialog(FixtureKey)
                Check(dialog.Controls.OfType(Of TextBox)().Single().Text = "", "the edit dialog must require an explicit new entry rather than prefill a credential")
            End Using
            store.Clear()
            DirectCast(GetType(Form1).GetField("_quizNoticeCancellation", InstanceFlags).GetValue(owner), CancellationTokenSource).Dispose()
        End Using
    End Sub

    Private Sub EmbeddedDefaultsArePublic()
        Dim assembly = GetType(Form1).Assembly
        Dim checked As Integer
        For Each resourceName In assembly.GetManifestResourceNames().Where(Function(name) name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            Using stream = assembly.GetManifestResourceStream(resourceName), document = JsonDocument.Parse(stream)
                AssertNoCredentials(document.RootElement, resourceName)
            End Using
            checked += 1
        Next
        Check(checked > 0, "distribution audit must inspect actual embedded JSON resources")
    End Sub

    Private Sub AssertNoCredentials(element As JsonElement, path As String)
        If element.ValueKind = JsonValueKind.Object Then
            For Each member In element.EnumerateObject()
                If IsCredentialField(member.Name) AndAlso member.Value.ValueKind = JsonValueKind.String Then
                    Check(String.IsNullOrWhiteSpace(member.Value.GetString()), "nonempty credential field in distribution/export: " & path & "." & member.Name)
                End If
                AssertNoCredentials(member.Value, path & "." & member.Name)
            Next
        ElseIf element.ValueKind = JsonValueKind.Array Then
            For Each child In element.EnumerateArray()
                AssertNoCredentials(child, path & "[]")
            Next
        End If
    End Sub

    Private Function IsCredentialField(name As String) As Boolean
        Dim compact = name.Replace("_", "").Replace("-", "").ToLowerInvariant()
        Return compact.Contains("apikey", StringComparison.Ordinal) OrElse compact.EndsWith("password", StringComparison.Ordinal) OrElse compact.EndsWith("accesstoken", StringComparison.Ordinal) OrElse compact.EndsWith("refreshtoken", StringComparison.Ordinal) OrElse compact.EndsWith("credential", StringComparison.Ordinal)
    End Function

    Private Sub SetField(owner As Object, name As String, value As Object)
        GetType(Form1).GetField(name, InstanceFlags).SetValue(owner, value)
    End Sub

    Private Function Invoke(owner As Object, name As String, ParamArray arguments As Object()) As Object
        Return GetType(Form1).GetMethod(name, InstanceFlags).Invoke(owner, arguments)
    End Function

    Private Class OwnedHandler
        Inherits HttpMessageHandler
        Public Property Calls As Integer

        Protected Overrides Function SendAsync(request As HttpRequestMessage, cancellationToken As CancellationToken) As Task(Of HttpResponseMessage)
            Calls += 1
            Return Task.FromResult(New HttpResponseMessage(HttpStatusCode.Unauthorized) With {.Content = New StringContent("Fixture rejected API key " & FixtureKey)})
        End Function
    End Class
End Module
