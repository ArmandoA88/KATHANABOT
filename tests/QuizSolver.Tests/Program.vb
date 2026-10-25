Imports System.Net
Imports System.Net.Http
Imports System.Text.Json
Imports System.Text.Json.Nodes
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Diagnostics

Module Program
    Private _passed As Integer
    Private Const Source As String = "https://kathana.gitbook.io/wiki/beginner-guide/status-effects-and-chakra"

    Sub Main()
        QuizCredentialTests.Run()
        QuizNoticeTests.Run()
        QuizModelTests.Run()
        QuizLocalKnowledgeTests.Run()
        QuizReliabilityTests.RunAsync().GetAwaiter().GetResult()
        Test("game answer needs real web evidence", AddressOf GameEvidence)
        Test("game answer can use bundled local evidence", AddressOf LocalGameEvidence)
        Test("bundled index matches NPC coordinates", AddressOf LocalNpcMatch)
        Test("bundled index matches map monster levels", AddressOf LocalMonsterMatch)
        Test("bundled index matches skill descriptions", AddressOf LocalSkillMatch)
        Test("bundled index matches Chaturanga bosses", AddressOf LocalChaturangaMatch)
        Test("bundled index matches caste master points", AddressOf LocalCasteMatch)
        Test("bundled index matches refining stones", AddressOf LocalRefiningMatch)
        Test("bundled index matches Tantra mythology", AddressOf LocalMythologyMatch)
        Test("bundled index tolerates a one-character OCR error", AddressOf LocalOcrErrorMatch)
        Test("bundled index understands alternative question wording", AddressOf LocalAliasMatch)
        Test("bundled index stays fast after preload", AddressOf LocalIndexPerformance)
        Test("general knowledge can avoid search when confident", AddressOf GeneralKnowledge)
        Test("guesses are rejected for every question category", AddressOf GmGuesses)
        Test("invalid mappings cannot cause random clicks", AddressOf InvalidMapping)
        Test("unresolved and low-confidence answers are skipped", AddressOf Unresolved)
        Test("search source is matched against actual tool output", AddressOf SearchSources)
        Test("URL citations can supply source evidence", AddressOf CitationSources)
        Test("invented URLs never become clickable evidence", AddressOf InventedSources)
        Test("claimed search without a tool call is rejected", AddressOf FakeSearch)
        Test("unsafe source URL schemes are rejected", AddressOf UnsafeUrls)
        Test("incomplete responses and refusals are rejected", AddressOf IncompleteResponses)
        Test("structured output is parsed after reasoning and narration", AddressOf MixedOutput)
        Test("split structured answer text is assembled within its message", AddressOf SplitOutput)
        Test("old result schema cannot silently bypass new policy", AddressOf LegacyResult)
        Test("request enables bounded low-context web search", AddressOf Payload)
        Test("AI fallback receives numbered OCR choices and bounded database context", AddressOf SupplementalContext)
        Test("game lookup normally finishes in one request", Sub() SingleRequest().GetAwaiter().GetResult())
        Test("omitted game search gets one mandatory-search retry", Sub() ForcedSearch().GetAwaiter().GetResult())
        Test("mandatory-search retry cannot loop forever", Sub() BoundedRetry().GetAwaiter().GetResult())
        Test("general knowledge and rejected GM guesses need no search retry", Sub() NoUnneededRetry().GetAwaiter().GetResult())
        Test("search retry preserves OCR choices and database context", Sub() RetryPreservesContext().GetAwaiter().GetResult())
        Test("speed tier errors never silently downgrade the selected model", Sub() TierUnavailable().GetAwaiter().GetResult())
        Test("explicit speed tier downgrade stops before using the answer", Sub() TierDowngrade().GetAwaiter().GetResult())
        Test("Astra search retry keeps Ultrafast and low reasoning", Sub() AstraForcedSearch().GetAwaiter().GetResult())
        Test("model migration stays scoped to Quiz choices", AddressOf ModelMigration)
        Test("unsupported search does not silently fall back to guessing", Sub() UnsupportedSearch().GetAwaiter().GetResult())
        Test("missing API key reports setup without sending HTTP", Sub() MissingApiKey().GetAwaiter().GetResult())
        Test("rate-limit response does not cause a retry storm", Sub() RateLimit().GetAwaiter().GetResult())
        Test("caller cancellation stops before sending a request", Sub() CancelBeforeSend().GetAwaiter().GetResult())
        Test("in-flight cancellation propagates without guessing", Sub() CancelInFlight().GetAwaiter().GetResult())
        Console.WriteLine($"Passed {_passed} quiz tests; no live API requests or game input were sent.")
    End Sub

    Private Sub Test(name As String, action As Action)
        action()
        _passed += 1
        Console.WriteLine("PASS " & name)
    End Sub

    Private Sub Check(condition As Boolean, message As String)
        If Not condition Then Throw New Exception(message)
    End Sub

    Private Function Answer(Optional category As String = "game", Optional basis As String = "web") As QuizSolveResult
        Return New QuizSolveResult With {.QuestionText = "Fixture question?", .AnswerText = "Choice B", .ButtonNumber = 2, .GridColumn = 8, .GridRow = 8, .Confidence = 0.95,
            .Category = category, .AnswerBasis = basis, .CanAnswer = True, .SourceUrl = If(basis = "web", Source, ""), .Evidence = "Fixture evidence directly supports choice B.",
            .SearchPerformed = basis = "web", .SourceVerified = basis = "web", .IsGuess = basis = "guess"}
    End Function

    Private Function Allowed(answer As QuizSolveResult, Optional count As Integer = 4) As Boolean
        Dim reason As String = ""
        Dim result = QuizAnswerPolicy.CanClick(answer, count, reason)
        If Not result Then Check(reason.Length > 0, "Rejected answers must explain why")
        Return result
    End Function

    Private Function Wire(answer As QuizSolveResult, Optional searched As Boolean = True, Optional toolSource As String = Source, Optional citation As String = "", Optional status As String = "completed", Optional tier As String = "") As String
        Dim output As New JsonArray()
        output.Add(New JsonObject From {{"type", "reasoning"}, {"summary", New JsonArray()}})
        If searched Then
            Dim sources As New JsonArray()
            If toolSource.Length > 0 Then sources.Add(New JsonObject From {{"type", "url"}, {"url", toolSource}})
            output.Add(New JsonObject From {{"type", "web_search_call"}, {"status", "completed"}, {"action", New JsonObject From {{"type", "search"}, {"sources", sources}}}})
        End If
        Dim annotations As New JsonArray()
        If citation.Length > 0 Then annotations.Add(New JsonObject From {{"type", "url_citation"}, {"url", citation}, {"title", "Fixture source"}, {"start_index", 0}, {"end_index", 10}})
        output.Add(New JsonObject From {
            {"type", "message"}, {"role", "assistant"}, {"status", "completed"},
            {"content", New JsonArray(New JsonObject From {{"type", "output_text"}, {"text", JsonSerializer.Serialize(answer)}, {"annotations", annotations}})}
        })
        Dim response As New JsonObject From {{"status", status}, {"output", output}}
        If tier.Length > 0 Then response("service_tier") = tier
        Return response.ToJsonString()
    End Function

    Private Sub GameEvidence()
        Check(Allowed(Answer()), "Sourced game answer should be eligible")
        Check(Not Allowed(Answer("game", "knowledge")), "Game facts need search even when confident")
        Dim result = Answer()
        result.SourceVerified = False
        Check(Not Allowed(result), "Unverified source must not be sufficient")
        result = Answer()
        result.Evidence = ""
        Check(Not Allowed(result), "A URL without supporting evidence is insufficient")
    End Sub

    Private Sub LocalGameEvidence()
        Dim result = Answer("game", "local")
        result.SearchPerformed = False
        result.SourceVerified = True
        result.SourceUrl = "https://kathana.gitbook.io/wiki"
        result.Evidence = "Bundled Kathana index directly supports this choice."
        Check(Allowed(result), "Bundled local evidence should answer without a web request")
        Check(QuizAnswerPolicy.MethodLabel(result) = "Local Kathana index", "Local answers need a clear method label")
        result.SourceVerified = False
        Check(Not Allowed(result), "Unverified local data must not be accepted")
    End Sub

    Private Sub CheckLocalMatch(question As String, choices As String(), expected As Integer)
        Dim chosen = -1
        Dim evidence = ""
        Dim source = ""
        Dim confidence = 0.0R
        Check(QuizLocalKnowledge.TryMatch(question, choices, chosen, evidence, source, confidence), "Expected a confident local match")
        Check(chosen = expected, $"Expected choice {expected}, got {chosen}")
        Check(confidence >= 0.75R AndAlso evidence.Length > 0 AndAlso source.StartsWith("https://"), "Local match must retain evidence and provenance")
    End Sub

    Private Sub LocalNpcMatch()
        CheckLocalMatch("Which NPC is located at coordinates 482 274?", {"Blacksmith Vartan", "Security Soldier Abhei", "Tradesman Buvan", "Yena"}, 1)
    End Sub

    Private Sub LocalMonsterMatch()
        CheckLocalMatch("Which Mandara monster is level 19?", {"Vasabhum", "Asidra", "Mlecchas", "Yena"}, 1)
    End Sub

    Private Sub LocalSkillMatch()
        CheckLocalMatch("Which skill increases physical damage?", {"BALUKA", "DIBANDA", "PRAPAD", "SAMAYOGA"}, 0)
    End Sub

    Private Sub LocalChaturangaMatch()
        CheckLocalMatch("Which Chaturanga boss is level 84?", {"Kibyo", "Byonmu", "Sangbyo", "Bubyo"}, 2)
    End Sub

    Private Sub LocalCasteMatch()
        CheckLocalMatch("Which caste rank begins at 60001 Master Points?", {"Ksatriya 1", "Braman 3", "Avatara 3", "Mijung 3"}, 1)
    End Sub

    Private Sub LocalRefiningMatch()
        CheckLocalMatch("Which refining stone covers levels plus 1 through plus 5?", {"Dipa Illa", "Illa", "Surapa", "Prajati"}, 1)
    End Sub

    Private Sub LocalMythologyMatch()
        CheckLocalMatch("Which Hindu god carries a discus and conch and rides Garuda?", {"Brahma", "Vishnu", "Shiva", "Indra"}, 1)
    End Sub

    Private Sub LocalOcrErrorMatch()
        CheckLocalMatch("Which refining stone covers levels plus 1 through plus 5?", {"Dipa llla", "llla", "Surapa", "Prajati"}, 1)
    End Sub

    Private Sub LocalAliasMatch()
        CheckLocalMatch("Which NPC can be found at coordinate 482 274?", {"Blacksmith Vartan", "Security Soldier Abhei", "Tradesman Buvan", "Yena"}, 1)
    End Sub

    Private Sub LocalIndexPerformance()
        QuizLocalKnowledge.WarmUpAsync().GetAwaiter().GetResult()
        Dim watch = Stopwatch.StartNew()
        For iteration = 1 To 20
            CheckLocalMatch("Which Chaturanga boss is level 84?", {"Kibyo", "Byonmu", "Sangbyo", "Bubyo"}, 2)
        Next
        watch.Stop()
        Check(watch.ElapsedMilliseconds < 1000, $"Twenty indexed searches took {watch.ElapsedMilliseconds} ms")
    End Sub

    Private Sub GeneralKnowledge()
        Check(Allowed(Answer("general", "knowledge")), "Confident general knowledge may answer directly")
        Dim result = Answer("general", "knowledge")
        result.Confidence = 0.7
        Check(Not Allowed(result), "Uncertain general knowledge needs evidence")
        Check(Allowed(Answer("general", "web")), "General knowledge may use search")
    End Sub

    Private Sub GmGuesses()
        For Each category In {"game", "general", "gm_personal"}
            Dim guess = Answer(category, "guess")
            guess.Confidence = 0.99R
            Check(Not Allowed(guess), "No category may choose an unsupported guess: " & category)
            guess = Answer(category, "web")
            guess.IsGuess = True
            Check(Not Allowed(guess), "An explicit guess must remain ineligible even with a source URL: " & category)
        Next
        Dim result = QuizOpenAiClient.ParseResponse(Wire(Answer("gm_personal", "knowledge"), False))
        Check(Not Allowed(result), "Unsourced GM claims must not become clickable answers")
        Check(Allowed(Answer("gm_personal", "web")), "Public GM facts may use verified web evidence")
        result = Answer("gm_personal", "web")
        result.Confidence = 0.2R
        Check(Not Allowed(result), "Even sourced GM claims need sufficient confidence")
    End Sub

    Private Sub InvalidMapping()
        For Each index In {-1, 0, 5}
            Dim result = Answer()
            result.ButtonNumber = index
            Check(Not Allowed(result), "A supported answer still needs a valid detected button")
        Next
    End Sub

    Private Sub Unresolved()
        Dim result = Answer()
        result.CanAnswer = False
        Check(Not Allowed(result), "Unresolved answers must be skipped")
        result = Answer()
        result.Confidence = 0.74
        Check(Not Allowed(result), "Weak web evidence must be skipped")
        result = Answer()
        result.Confidence = Double.NaN
        Check(Not Allowed(result), "Non-finite confidence must be skipped")
        result = Answer()
        result.QuestionText = ""
        Check(Not Allowed(result), "Unreadable question must be skipped")
    End Sub

    Private Sub SearchSources()
        Dim result = QuizOpenAiClient.ParseResponse(Wire(Answer()))
        Check(result.SearchPerformed AndAlso result.SourceVerified AndAlso result.SourceUrl = Source AndAlso Allowed(result), "Tool-backed source should be recognized")
    End Sub

    Private Sub CitationSources()
        Dim result = QuizOpenAiClient.ParseResponse(Wire(Answer(), True, "", Source))
        Check(result.SourceVerified AndAlso Allowed(result), "Annotation URL should count when a search actually ran")
    End Sub

    Private Sub InventedSources()
        Dim result = QuizOpenAiClient.ParseResponse(Wire(Answer(), True, "https://example.com/unrelated"))
        Check(Not result.SourceVerified AndAlso result.SourceUrl = "" AndAlso Not Allowed(result), "Invented URLs must be cleared and rejected")
    End Sub

    Private Sub FakeSearch()
        Dim result = QuizOpenAiClient.ParseResponse(Wire(Answer(), False, "", Source))
        Check(Not result.SearchPerformed AndAlso Not result.SourceVerified AndAlso Not Allowed(result), "An annotation alone cannot fake an executed search")
    End Sub

    Private Sub UnsafeUrls()
        For Each url In {"javascript:alert(1)", "file:///C:/Windows/win.ini", "http://localhost/", "https://name:password@example.com/", "", "not a URL"}
            Check(QuizOpenAiClient.NormalizeSourceUrl(url) = "", "Unsafe URL was accepted: " & url)
        Next
    End Sub

    Private Sub IncompleteResponses()
        ExpectInvalid(Sub() QuizOpenAiClient.ParseResponse(Wire(Answer(), status:="incomplete")))
        Dim refusal = New JsonObject From {{"status", "completed"}, {"output", New JsonArray(New JsonObject From {{"type", "message"}, {"role", "assistant"}, {"content", New JsonArray(New JsonObject From {{"type", "refusal"}, {"refusal", "No answer"}})}})}}
        ExpectInvalid(Sub() QuizOpenAiClient.ParseResponse(refusal.ToJsonString()))
    End Sub

    Private Sub MixedOutput()
        Dim payload = JsonNode.Parse(Wire(Answer()))
        payload("output").AsArray().Insert(1, New JsonObject From {{"type", "message"}, {"role", "assistant"}, {"content", New JsonArray(New JsonObject From {{"type", "output_text"}, {"text", "Checking the wiki..."}})}})
        Check(Allowed(QuizOpenAiClient.ParseResponse(payload.ToJsonString())), "Intermediate narration must not be deserialized as the answer")
    End Sub

    Private Sub SplitOutput()
        Dim payload = JsonNode.Parse(Wire(Answer()))
        Dim message = payload("output").AsArray().Last()
        Dim content = message("content").AsArray()
        Dim json = content(0)("text").GetValue(Of String)()
        Dim split = json.Length \ 2
        content.Clear()
        content.Add(New JsonObject From {{"type", "output_text"}, {"text", json.Substring(0, split)}})
        content.Add(New JsonObject From {{"type", "output_text"}, {"text", json.Substring(split)}})
        Dim result = QuizOpenAiClient.ParseResponse(payload.ToJsonString())
        Check(Allowed(result) AndAlso result.AnswerText = "Choice B" AndAlso result.ButtonNumber = 2, "A message split across text parts must retain the exact structured answer")
    End Sub

    Private Sub LegacyResult()
        Check(Not Allowed(New QuizSolveResult With {.QuestionText = "Q", .AnswerText = "A", .ButtonNumber = 1, .Confidence = 1}), "Old schema lacks the required evidence policy")
    End Sub

    Private Sub Payload()
        For Each model In {"gpt-6-luna", "gpt-6-astra"}
            Dim payload = QuizOpenAiClient.BuildPayload(model, "clean", "annotated")
            Check(payload("model").GetValue(Of String)() = model, "Store and send the exact Quiz model API ID")
            Check(payload("service_tier").GetValue(Of String)() = If(model = "gpt-6-astra", "ultrafast", "fast"), "Keep the selected speed tier")
            Check(payload("reasoning")("effort").GetValue(Of String)() = If(model = "gpt-6-astra", "low", "none"), "Use the supported lowest Quiz reasoning effort")
            Check(payload("tools")(0)("type").GetValue(Of String)() = "web_search", "Enable the supported search tool")
            Check(payload("tools")(0)("search_context_size").GetValue(Of String)() = "low", "Use small search context for speed")
            Check(payload("max_tool_calls").GetValue(Of Integer)() = 2, "Bound search actions")
            Check(payload("include")(0).GetValue(Of String)() = "web_search_call.action.sources", "Request actual source metadata")
            Check(payload("text")("format")("strict").GetValue(Of Boolean)(), "Preserve strict structured output")
            Check(payload("text")("format")("schema")("properties")("can_answer") IsNot Nothing, "Model must be able to abstain")
            Check(payload("input")(0)("content").AsArray().Count = 3, "Keep clean and annotated image inputs")
            Check(payload("input")(0)("content")(1)("image_url").GetValue(Of String)() = "clean" AndAlso payload("input")(0)("content")(2)("image_url").GetValue(Of String)() = "annotated", "Keep both exact screenshot inputs")
            Check(payload("temperature") Is Nothing AndAlso payload("top_p") Is Nothing AndAlso payload("logprobs") Is Nothing, "Do not send unsupported GPT-6 sampling settings")
            Check(Not payload("store").GetValue(Of Boolean)(), "Do not store screenshot requests")
        Next
    End Sub

    Private Sub SupplementalContext()
        Dim question = "Which NPC is located at coordinates 482 274?"
        Dim choices As String() = {"Yena", "Security Soldier Abhei", "Blacksmith Vartan", "Tradesman Buvan"}
        Dim database = "Fixture indexed record: Security Soldier Abhei is at 482 274."
        For Each model In {"gpt-6-luna", "gpt-6-astra"}
            Dim payload = QuizOpenAiClient.BuildPayload(model, "clean", "annotated", False, question, choices, database)
            Dim content = payload("input")(0)("content").AsArray()
            Dim text = content(0)("text").GetValue(Of String)()
            Dim context = SupplementalData(text)
            Check(context("ocr_question").GetValue(Of String)() = question AndAlso context("database_candidates").GetValue(Of String)() = database, "The fallback must receive both OCR question text and relevant indexed facts")
            For index = 0 To choices.Length - 1
                Dim choice = context("ocr_choices")(index)
                Check(choice("button_number").GetValue(Of Integer)() = index + 1 AndAlso choice("text").GetValue(Of String)() = choices(index), "OCR choices must retain numbered button mappings: " & choices(index))
            Next
            Check(content.Count = 3 AndAlso content(1)("image_url").GetValue(Of String)() = "clean" AndAlso content(2)("image_url").GetValue(Of String)() = "annotated", "Supplemental context must preserve both screenshot inputs in order")

            Dim longContext = New String(ChrW(&H3A9), 7000)
            Dim bounded = QuizOpenAiClient.BuildPayload(model, "clean", "annotated", False, question, choices, longContext)("input")(0)("content")(0)("text").GetValue(Of String)()
            Dim included = SupplementalData(bounded)("database_candidates").GetValue(Of String)().Length
            Check(included > 0 AndAlso included <= 6000, "Relevant database excerpts must be present and limited to 6000 characters")
        Next
    End Sub

    Private Function SupplementalData(prompt As String) As JsonNode
        Dim contextStart = prompt.IndexOf("{"c)
        Check(contextStart >= 0, "Supplemental OCR/database evidence must be framed as JSON data")
        Return JsonNode.Parse(prompt.Substring(contextStart))
    End Function

    Private Sub ModelMigration()
        For Each legacy In {Nothing, "", "gpt-5.4-mini", "gpt-5-mini", "gpt-5-nano", "unavailable-model"}
            Check(QuizOpenAiClient.NormalizeModel(legacy) = "gpt-6-luna", "Legacy Quiz models must migrate to the cheap default")
            Check(QuizOpenAiClient.BuildPayload(legacy, "clean", "annotated")("model").GetValue(Of String)() = "gpt-6-luna", "Do not submit legacy or display labels to the API")
        Next
        Check(QuizOpenAiClient.NormalizeModel(" GPT-6-ASTRA ") = "gpt-6-astra", "Retain explicit Astra selection")
        Check(QuizOpenAiClient.NormalizeModel(" GPT-6-LUNA ") = "gpt-6-luna", "Canonicalize Luna selection")
        Check(QuizOpenAiClient.SolveBudgetSeconds = 30, "Keep the existing Quiz wall-clock budget")
    End Sub

    Private Function Reply(body As String, Optional status As HttpStatusCode = HttpStatusCode.OK) As HttpResponseMessage
        Return New HttpResponseMessage(status) With {.Content = New StringContent(body)}
    End Function

    Private Async Function Solve(handler As FakeHandler, Optional token As CancellationToken = Nothing, Optional model As String = "gpt-6-luna",
                                 Optional questionText As String = "", Optional choices As IReadOnlyList(Of String) = Nothing,
                                 Optional databaseContext As String = "") As Task(Of QuizSolveResult)
        Using client As New HttpClient(handler)
            Return Await QuizOpenAiClient.SolveRequestAsync("fixture-not-a-real-key", model, "clean", "annotated", token, client, questionText, choices, databaseContext)
        End Using
    End Function

    Private Async Function SingleRequest() As Task
        Dim handler As New FakeHandler(Reply(Wire(Answer())))
        Check(Allowed(Await Solve(handler)), "Expected a supported answer")
        Check(handler.Requests.Count = 1, "Normal game answer must not require extra extraction calls")
    End Function

    Private Async Function ForcedSearch() As Task
        Dim handler As New FakeHandler(Reply(Wire(Answer("game", "knowledge"), False)), Reply(Wire(Answer())))
        Check(Allowed(Await Solve(handler)), "Mandatory-search retry should recover a grounded result")
        Check(handler.Requests.Count = 2 AndAlso handler.Requests(1)("tool_choice").GetValue(Of String)() = "required", "Second request must force the search")
    End Function

    Private Async Function BoundedRetry() As Task
        Dim handler As New FakeHandler(Reply(Wire(Answer("game", "knowledge"), False)), Reply(Wire(Answer("game", "knowledge"), False)))
        Check(Not Allowed(Await Solve(handler)), "A second unsupported answer remains ineligible")
        Check(handler.Requests.Count = 2, "Do not endlessly retry an ignored tool")
    End Function

    Private Async Function NoUnneededRetry() As Task
        For Each result In {Answer("general", "knowledge"), Answer("gm_personal", "guess")}
            Dim handler As New FakeHandler(Reply(Wire(result, False)))
            Dim answer = Await Solve(handler)
            Check(Allowed(answer) = (result.Category = "general"), "Confident general knowledge is eligible; unsupported GM guesses are skipped")
            Check(handler.Requests.Count = 1, "Do not repeat requests for supported general knowledge or an already-rejected personal GM guess")
        Next
    End Function

    Private Async Function RetryPreservesContext() As Task
        Dim handler As New FakeHandler(Reply(Wire(Answer("game", "knowledge"), False)), Reply(Wire(Answer())))
        Dim question = "Fixture OCR question with distinctive terms?"
        Dim choices As String() = {"Choice A", "Choice B", "Choice C", "Choice D"}
        Dim database = "Fixture source record supports Choice B."
        Check(Allowed(Await Solve(handler, questionText:=question, choices:=choices, databaseContext:=database)), "The grounded retry must still produce an eligible answer")
        Check(handler.Requests.Count = 2, "The context test must exercise the mandatory-search retry")
        For Each request In handler.Requests
            Dim text = request("input")(0)("content")(0)("text").GetValue(Of String)()
            Check(text.Contains(question) AndAlso text.Contains(database) AndAlso choices.All(Function(choice) text.Contains(choice)), "Both initial lookup and mandatory-search retry must receive all supplemental evidence")
        Next
    End Function

    Private Async Function TierUnavailable() As Task
        For Each model In {"gpt-6-luna", "gpt-6-astra"}
            Dim handler As New FakeHandler(Reply("service_tier unavailable for this account", HttpStatusCode.BadRequest))
            Await ExpectInvalidAsync(Function() Solve(handler, model:=model))
            Check(handler.Requests.Count = 1, "Never retry tier errors at Standard speed or with another model")
            Check(handler.Requests(0)("model").GetValue(Of String)() = model AndAlso handler.Requests(0)("service_tier").GetValue(Of String)() = If(model = "gpt-6-astra", "ultrafast", "fast"), "Honor the exact selection on failure")
        Next
    End Function

    Private Async Function TierDowngrade() As Task
        For Each model In {"gpt-6-luna", "gpt-6-astra"}
            Dim handler As New FakeHandler(Reply(Wire(Answer(), tier:="default")))
            Await ExpectInvalidAsync(Function() Solve(handler, model:=model))
            Check(handler.Requests.Count = 1, "Explicit server downgrade must not trigger a retry")
        Next
        Dim fastAlias As New FakeHandler(Reply(Wire(Answer(), tier:="priority")))
        Check(Allowed(Await Solve(fastAlias)), "Accept the documented Fast/priority alias")
        Dim unknownMetadata As New FakeHandler(Reply(Wire(Answer(), tier:="auto")))
        Check(Allowed(Await Solve(unknownMetadata)), "Unknown tier metadata must not break normal answers")
    End Function

    Private Async Function AstraForcedSearch() As Task
        Dim handler As New FakeHandler(Reply(Wire(Answer("game", "knowledge"), False, tier:="ultrafast")), Reply(Wire(Answer(), tier:="ultrafast")))
        Check(Allowed(Await Solve(handler, model:="gpt-6-astra")), "Astra mandatory-search retry must recover supported evidence")
        Check(handler.Requests.Count = 2, "Keep the one mandatory-search retry bound")
        For Each requestPayload In handler.Requests
            Check(requestPayload("model").GetValue(Of String)() = "gpt-6-astra" AndAlso requestPayload("service_tier").GetValue(Of String)() = "ultrafast" AndAlso requestPayload("reasoning")("effort").GetValue(Of String)() = "low", "Do not downgrade Astra on its evidence retry")
        Next
        Check(handler.Requests(1)("tool_choice").GetValue(Of String)() = "required", "Second Astra request must force the search")
    End Function

    Private Async Function UnsupportedSearch() As Task
        Dim handler As New FakeHandler(Reply("web_search is unsupported for this model", HttpStatusCode.BadRequest))
        Await ExpectInvalidAsync(Function() Solve(handler))
        Check(handler.Requests.Count = 1, "Never retry unsupported search as a blind guess")
    End Function

    Private Async Function MissingApiKey() As Task
        Dim handler As New FakeHandler()
        Using client As New HttpClient(handler)
            Await ExpectInvalidAsync(Function() QuizOpenAiClient.SolveRequestAsync("", "gpt-6-luna", "clean", "annotated", CancellationToken.None, client))
        End Using
        Check(handler.Requests.Count = 0, "An absent API key must stop before transport and must never become an answer")
    End Function

    Private Async Function RateLimit() As Task
        Dim handler As New FakeHandler(Reply("rate limited", HttpStatusCode.TooManyRequests))
        Await ExpectInvalidAsync(Function() Solve(handler))
        Check(handler.Requests.Count = 1, "Rate limits must return to the UI backoff")
    End Function

    Private Async Function CancelBeforeSend() As Task
        Using cancellation As New CancellationTokenSource()
            cancellation.Cancel()
            Dim handler As New FakeHandler()
            Await ExpectCancelledAsync(Function() Solve(handler, cancellation.Token))
            Check(handler.Requests.Count = 0, "Canceled solve must send nothing")
        End Using
    End Function

    Private Async Function CancelInFlight() As Task
        Using cancellation As New CancellationTokenSource()
            Dim handler As New FakeHandler() With {.CancelOnSend = cancellation}
            Await ExpectCancelledAsync(Function() Solve(handler, cancellation.Token))
            Check(handler.Requests.Count = 1, "Cancellation must not trigger a retry")
        End Using
    End Function

    Private Sub ExpectInvalid(action As Action)
        Try
            action()
        Catch ex As InvalidOperationException
            Return
        End Try
        Throw New Exception("Expected a rejected response")
    End Sub

    Private Async Function ExpectInvalidAsync(action As Func(Of Task(Of QuizSolveResult))) As Task
        Try
            Await action()
        Catch ex As InvalidOperationException
            Return
        End Try
        Throw New Exception("Expected a failed request")
    End Function

    Private Async Function ExpectCancelledAsync(action As Func(Of Task(Of QuizSolveResult))) As Task
        Try
            Await action()
        Catch ex As OperationCanceledException
            Return
        End Try
        Throw New Exception("Expected cancellation")
    End Function

    Private Class FakeHandler
        Inherits HttpMessageHandler
        Private ReadOnly _responses As Queue(Of HttpResponseMessage)
        Public ReadOnly Requests As New List(Of JsonNode)()
        Public Property CancelOnSend As CancellationTokenSource

        Public Sub New(ParamArray responses As HttpResponseMessage())
            _responses = New Queue(Of HttpResponseMessage)(responses)
        End Sub

        Protected Overrides Async Function SendAsync(request As HttpRequestMessage, cancellationToken As CancellationToken) As Task(Of HttpResponseMessage)
            Requests.Add(JsonNode.Parse(Await request.Content.ReadAsStringAsync(cancellationToken)))
            If CancelOnSend IsNot Nothing Then
                CancelOnSend.Cancel()
                cancellationToken.ThrowIfCancellationRequested()
            End If
            If _responses.Count = 0 Then Throw New Exception("Unexpected extra request; no live HTTP transport is installed")
            Return _responses.Dequeue()
        End Function
    End Class
End Module
