Imports System.Threading
Imports System.Threading.Tasks

Module QuizReliabilityTests
    Private _checks As Integer

    Public Async Function RunAsync() As Task
        Await VerifiedLocalSkipsAiAndKeyPrompt()
        Await RejectedLocalUsesAi()
        Await LocalFailureUsesAi()
        Await SupportedAiCategories()
        Await MissingKeySkipsWithoutAi()
        Await RejectedAiNeverBecomesAnAnswer()
        Await CancellationIsPreserved()
        Await ApiFailureIsPreserved()
        Await ExplicitDatabaseRandomMode()
        Await RandomModeBoundsAndCancellation()
        Console.WriteLine($"PASS {_checks} quiz reliability checks: database first, explicit API-free random mode, strict AI evidence, key isolation, bounds, cancellation and errors (offline delegates only).")
    End Function

    Private Sub Check(condition As Boolean, message As String)
        _checks += 1
        If Not condition Then Throw New Exception("Quiz reliability: " & message)
    End Sub

    Private Function SupportedAnswer(Optional basis As String = "local", Optional button As Integer = 2) As QuizSolveResult
        Return New QuizSolveResult With {
            .QuestionText = "Which choice is supported by the fixture?",
            .AnswerText = "Choice " & button,
            .ButtonNumber = button,
            .Confidence = 0.96R,
            .Category = "game",
            .AnswerBasis = basis,
            .CanAnswer = True,
            .Evidence = "The fixture source explicitly identifies this choice.",
            .SourceUrl = "https://kathana.gitbook.io/wiki/fixture",
            .SourceVerified = True,
            .SearchPerformed = basis = "web"
        }
    End Function

    Private Async Function VerifiedLocalSkipsAiAndKeyPrompt() As Task
        Dim local = SupportedAnswer(button:=3)
        Dim aiCalls As Integer = 0
        Dim keyChecks As Integer = 0
        Dim outcome = Await QuizSolveCoordinator.SolveAsync(4,
            Function(token) Task.FromResult(local),
            Function(token)
                aiCalls += 1
                Return Task.FromResult(SupportedAnswer("web"))
            End Function,
            Function()
                keyChecks += 1
                Return False
            End Function, CancellationToken.None)
        Check(Object.ReferenceEquals(outcome.Answer, local), "a supported local result must retain its exact choice and evidence")
        Check(outcome.Answer.ButtonNumber = 3 AndAlso outcome.Answer.AnswerText = "Choice 3", "local selection must not be replaced with the first button")
        Check(aiCalls = 0 AndAlso keyChecks = 0 AndAlso Not outcome.UsedAi, "verified local answers must avoid the API and key dialog")
        Check(outcome.SkipReason = "" AndAlso outcome.LocalFailure = "", "successful local results must not claim a failure")
    End Function

    Private Async Function RejectedLocalUsesAi() As Task
        Dim weak = SupportedAnswer()
        weak.Confidence = 0.2R
        Dim unsourced = SupportedAnswer()
        unsourced.SourceVerified = False
        Dim unresolved = SupportedAnswer()
        unresolved.CanAnswer = False
        Dim invalidButton = SupportedAnswer(button:=9)
        Dim nonlocal = SupportedAnswer("web")
        Dim localGuess = SupportedAnswer()
        localGuess.IsGuess = True
        For Each candidate In New QuizSolveResult() {Nothing, weak, unsourced, unresolved, invalidButton, nonlocal, localGuess}
            Dim localCalls As Integer = 0
            Dim aiCalls As Integer = 0
            Dim keyChecks As Integer = 0
            Dim ai = SupportedAnswer("web", 4)
            Dim outcome = Await QuizSolveCoordinator.SolveAsync(4,
                Function(token)
                    localCalls += 1
                    Return Task.FromResult(candidate)
                End Function,
                Function(token)
                    aiCalls += 1
                    Return Task.FromResult(ai)
                End Function,
                Function()
                    keyChecks += 1
                    Check(localCalls = 1 AndAlso aiCalls = 0, "key setup must be checked only after the local lookup and before the AI lookup")
                    Return True
                End Function, CancellationToken.None)
            Check(localCalls = 1 AndAlso aiCalls = 1 AndAlso keyChecks = 1, "a local miss/rejection must call the configured AI exactly once")
            Check(outcome.UsedAi AndAlso Object.ReferenceEquals(outcome.Answer, ai), "the AI result, not the rejected local answer, must be returned")
            Check(outcome.Answer.ButtonNumber = 4 AndAlso outcome.Answer.AnswerText = "Choice 4", "AI choice mapping must survive the route unchanged")
        Next
    End Function

    Private Async Function LocalFailureUsesAi() As Task
        Dim aiCalls As Integer = 0
        Dim outcome = Await QuizSolveCoordinator.SolveAsync(4,
            Function(token) Task.FromException(Of QuizSolveResult)(New InvalidOperationException("Fixture OCR unavailable")),
            Function(token)
                aiCalls += 1
                Return Task.FromResult(SupportedAnswer("web"))
            End Function,
            Function() True, CancellationToken.None)
        Check(aiCalls = 1 AndAlso outcome.UsedAi AndAlso outcome.Answer IsNot Nothing, "failed local OCR must still permit screenshot-based AI lookup")
        Check(outcome.LocalFailure = "Fixture OCR unavailable", "the local failure must remain available for diagnostics")

        outcome = Await QuizSolveCoordinator.SolveAsync(4,
            Function(token)
                Throw New InvalidOperationException("Fixture local lookup failed before returning a task")
                Return Task.FromResult(Of QuizSolveResult)(Nothing)
            End Function,
            Function(token) Task.FromResult(SupportedAnswer("web")),
            Function() True, CancellationToken.None)
        Check(outcome.Answer IsNot Nothing AndAlso outcome.UsedAi AndAlso outcome.LocalFailure.Contains("before returning a task"), "a synchronous local failure must also reach AI fallback")
    End Function

    Private Async Function SupportedAiCategories() As Task
        Dim general = SupportedAnswer("knowledge", 3)
        general.Category = "general"
        general.SearchPerformed = False
        general.SourceVerified = False
        general.SourceUrl = ""
        Dim publicGm = SupportedAnswer("web", 4)
        publicGm.Category = "gm_personal"
        For Each candidate In {general, publicGm}
            Dim outcome = Await QuizSolveCoordinator.SolveAsync(4,
                Function(token) Task.FromResult(Of QuizSolveResult)(Nothing),
                Function(token) Task.FromResult(candidate),
                Function() True, CancellationToken.None)
            Check(outcome.UsedAi AndAlso Object.ReferenceEquals(outcome.Answer, candidate), "supported general AI knowledge and sourced GM facts must remain eligible")
        Next
    End Function

    Private Async Function MissingKeySkipsWithoutAi() As Task
        For Each candidate In New QuizSolveResult() {Nothing, SupportedAnswer(button:=8)}
            Dim aiCalls As Integer = 0
            Dim keyChecks As Integer = 0
            Dim outcome = Await QuizSolveCoordinator.SolveAsync(4,
                Function(token) Task.FromResult(candidate),
                Function(token)
                    aiCalls += 1
                    Return Task.FromResult(SupportedAnswer("web"))
                End Function,
                Function()
                    keyChecks += 1
                    Return False
                End Function, CancellationToken.None)
            Check(outcome.Answer Is Nothing AndAlso Not outcome.UsedAi AndAlso aiCalls = 0, "an absent key must not choose a button or attempt HTTP")
            Check(keyChecks = 1 AndAlso outcome.SkipReason.Contains("Set the Quiz OpenAI API key") AndAlso outcome.SkipReason.Contains("no answer clicked"), "a missing key must have a concrete setup explanation")
        Next
    End Function

    Private Async Function RejectedAiNeverBecomesAnAnswer() As Task
        Dim weak = SupportedAnswer("web")
        weak.Confidence = 0.1R
        Dim unsourced = SupportedAnswer("web")
        unsourced.SourceVerified = False
        Dim invalid = SupportedAnswer("web", 7)
        Dim gmGuess = SupportedAnswer("guess")
        gmGuess.Category = "gm_personal"
        gmGuess.IsGuess = True
        gmGuess.SourceVerified = False
        Dim confidentGuess = SupportedAnswer("web")
        confidentGuess.IsGuess = True
        For Each candidate In New QuizSolveResult() {Nothing, weak, unsourced, invalid, gmGuess, confidentGuess}
            Dim aiCalls As Integer = 0
            Dim outcome = Await QuizSolveCoordinator.SolveAsync(4,
                Function(token) Task.FromResult(Of QuizSolveResult)(Nothing),
                Function(token)
                    aiCalls += 1
                    Return Task.FromResult(candidate)
                End Function,
                Function() True, CancellationToken.None)
            Check(aiCalls = 1 AndAlso outcome.UsedAi, "an uncertain AI result must not cause extra hidden AI attempts")
            Check(outcome.Answer Is Nothing AndAlso Not String.IsNullOrWhiteSpace(outcome.SkipReason), "unsupported AI output, including personal GM guesses, must end without an answer")
        Next
    End Function

    Private Async Function CancellationIsPreserved() As Task
        Using cancellation As New CancellationTokenSource()
            cancellation.Cancel()
            Dim calls As Integer = 0
            Await ExpectCancellation(Async Function()
                                         Await QuizSolveCoordinator.SolveAsync(4,
                                             Function(token)
                                                 calls += 1
                                                 Return Task.FromResult(SupportedAnswer())
                                             End Function,
                                             Function(token)
                                                 calls += 1
                                                 Return Task.FromResult(SupportedAnswer("web"))
                                             End Function,
                                             Function()
                                                 calls += 1
                                                 Return True
                                             End Function, cancellation.Token)
                                     End Function)
            Check(calls = 0, "pre-cancellation must stop before local OCR, key prompts and AI")
        End Using

        For Each stage In {"local", "key", "ai"}
            Using cancellation As New CancellationTokenSource()
                Dim aiCalls As Integer = 0
                Await ExpectCancellation(Async Function()
                                             Await QuizSolveCoordinator.SolveAsync(4,
                                                 Function(token)
                                                     If stage = "local" Then cancellation.Cancel()
                                                     Return Task.FromResult(Of QuizSolveResult)(Nothing)
                                                 End Function,
                                                 Function(token)
                                                     aiCalls += 1
                                                     Check(token = cancellation.Token, "AI must receive the original solve cancellation token")
                                                     cancellation.Cancel()
                                                     Return Task.FromResult(SupportedAnswer("web"))
                                                 End Function,
                                                 Function()
                                                     If stage = "key" Then cancellation.Cancel()
                                                     Return True
                                                 End Function, cancellation.Token)
                                         End Function)
                Check(aiCalls = If(stage = "ai", 1, 0), "cancellation after a stage must stop the next stage")
            End Using
        Next

        Dim keyCalls As Integer = 0
        Await ExpectCancellation(Async Function()
                                     Await QuizSolveCoordinator.SolveAsync(4,
                                         Function(token) Task.FromException(Of QuizSolveResult)(New OperationCanceledException("Fixture OCR canceled")),
                                         Function(token) Task.FromResult(SupportedAnswer("web")),
                                         Function()
                                             keyCalls += 1
                                             Return True
                                         End Function, CancellationToken.None)
                                 End Function)
        Check(keyCalls = 0, "a cancellation exception from local OCR must not be treated as an ordinary lookup failure")
    End Function

    Private Async Function ApiFailureIsPreserved() As Task
        Dim expected As New InvalidOperationException("Fixture API unavailable")
        Try
            Await QuizSolveCoordinator.SolveAsync(4,
                Function(token) Task.FromResult(Of QuizSolveResult)(Nothing),
                Function(token) Task.FromException(Of QuizSolveResult)(expected),
                Function() True, CancellationToken.None)
        Catch ex As InvalidOperationException When Object.ReferenceEquals(ex, expected)
            Check(True, "API failure is preserved for the UI error state")
            Return
        End Try
        Throw New Exception("Quiz reliability: API errors must propagate without an answer or a guess")
    End Function

    Private Async Function ExplicitDatabaseRandomMode() As Task
        Dim local = SupportedAnswer(button:=3)
        Dim aiCalls As Integer
        Dim keyChecks As Integer
        Dim outcome = Await QuizSolveCoordinator.SolveAsync(4,
            Function(token) Task.FromResult(local),
            Function(token)
                aiCalls += 1
                Return Task.FromResult(SupportedAnswer("web"))
            End Function,
            Function()
                keyChecks += 1
                Return True
            End Function, CancellationToken.None, True)
        Check(Object.ReferenceEquals(outcome.Answer, local) AndAlso Not outcome.UsedRandom AndAlso Not outcome.UsedAi,
              "offline random mode must still prefer an exact supported database answer")
        Check(aiCalls = 0 AndAlso keyChecks = 0, "database answers never need a key in either mode")

        For Each count In {2, 4, 12}
            For Each failedLocal In {False, True}
                outcome = Await QuizSolveCoordinator.SolveAsync(count,
                    Function(token) If(failedLocal, Task.FromException(Of QuizSolveResult)(New InvalidOperationException("Owned OCR failure")), Task.FromResult(Of QuizSolveResult)(Nothing)),
                    Function(token)
                        aiCalls += 1
                        Return Task.FromResult(SupportedAnswer("web"))
                    End Function,
                    Function()
                        keyChecks += 1
                        Return True
                    End Function, CancellationToken.None, True)
                Check(outcome.UsedRandom AndAlso Not outcome.UsedAi AndAlso aiCalls = 0 AndAlso keyChecks = 0,
                      "random mode must avoid AI and key prompts even when a saved key is available or OCR fails")
                Check(outcome.Answer.ButtonNumber >= 1 AndAlso outcome.Answer.ButtonNumber <= count, "choose only a detected quiz button")
                Check(outcome.Answer.IsGuess AndAlso outcome.Answer.Confidence = 0 AndAlso Not outcome.Answer.SourceVerified AndAlso outcome.Answer.SourceUrl = "",
                      "random selections must never claim confidence or source verification")
                Dim reason As String = ""
                Check(Not QuizAnswerPolicy.CanClick(outcome.Answer, count, reason), "normal AI policy must still reject random choices")
                Check(QuizAnswerPolicy.CanClick(outcome.Answer, count, reason, True), "explicit random mode permits its bounded choice")
                Check(QuizAnswerPolicy.MethodLabel(outcome.Answer) = "Random (no API)", "history must distinguish intentional random choices from database and AI results")
                outcome.Answer.ButtonNumber = count + 1
                Check(Not QuizAnswerPolicy.CanClick(outcome.Answer, count, reason, True), "random mode must never bypass button mapping")
                outcome.Answer.ButtonNumber = 1
                outcome.Answer.SourceVerified = True
                Check(Not QuizAnswerPolicy.CanClick(outcome.Answer, count, reason, True), "a random answer cannot claim verified evidence")
            Next
        Next
    End Function

    Private Async Function RandomModeBoundsAndCancellation() As Task
        For Each count In {0, 1, 13, Integer.MaxValue}
            Dim outcome = Await QuizSolveCoordinator.SolveAsync(count,
                Function(token) Task.FromResult(Of QuizSolveResult)(Nothing),
                Function(token) Task.FromException(Of QuizSolveResult)(New Exception("AI must not be used")),
                Function() ThrowUnexpectedKeyCheck(), CancellationToken.None, True)
            Check(outcome.Answer Is Nothing AndAlso Not outcome.UsedRandom AndAlso outcome.SkipReason.Contains("layout"),
                  "random mode must reject incomplete or oversized layouts without generating a number")
        Next
        Using cancellation As New CancellationTokenSource()
            Await ExpectCancellation(Async Function()
                                         Await QuizSolveCoordinator.SolveAsync(4,
                                             Function(token)
                                                 cancellation.Cancel()
                                                 Return Task.FromResult(Of QuizSolveResult)(Nothing)
                                             End Function,
                                             Function(token) Task.FromException(Of QuizSolveResult)(New Exception("AI must not be used")),
                                             Function() ThrowUnexpectedKeyCheck(), cancellation.Token, True)
                                     End Function)
        End Using
    End Function

    Private Function ThrowUnexpectedKeyCheck() As Boolean
        Throw New Exception("Quiz reliability: offline mode must not check or prompt for an API key")
    End Function

    Private Async Function ExpectCancellation(action As Func(Of Task)) As Task
        Try
            Await action()
        Catch ex As OperationCanceledException
            Check(True, "cancellation propagated")
            Return
        End Try
        Throw New Exception("Quiz reliability: expected cancellation")
    End Function
End Module
