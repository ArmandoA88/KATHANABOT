Imports System.Threading
Imports System.Threading.Tasks

Friend Class QuizLookupOutcome
    Public Property Answer As QuizSolveResult
    Public Property UsedAi As Boolean
    Public Property UsedRandom As Boolean
    Public Property LocalFailure As String = ""
    Public Property SkipReason As String = ""
End Class

Friend NotInheritable Class QuizSolveCoordinator
    Private Sub New()
    End Sub

    ' Database evidence always wins. Only the explicitly selected offline mode
    ' permits a random choice; AI results still require the normal evidence policy.
    Friend Shared Async Function SolveAsync(buttonCount As Integer,
                                            localLookup As Func(Of CancellationToken, Task(Of QuizSolveResult)),
                                            aiLookup As Func(Of CancellationToken, Task(Of QuizSolveResult)),
                                            apiReady As Func(Of Boolean),
                                            cancellation As CancellationToken,
                                            Optional databaseRandomMode As Boolean = False) As Task(Of QuizLookupOutcome)
        If localLookup Is Nothing Then Throw New ArgumentNullException(NameOf(localLookup))
        If aiLookup Is Nothing Then Throw New ArgumentNullException(NameOf(aiLookup))
        If apiReady Is Nothing Then Throw New ArgumentNullException(NameOf(apiReady))

        cancellation.ThrowIfCancellationRequested()
        Dim outcome As New QuizLookupOutcome()
        Dim localAnswer As QuizSolveResult = Nothing
        Try
            localAnswer = Await localLookup(cancellation)
        Catch ex As OperationCanceledException
            Throw
        Catch ex As Exception
            outcome.LocalFailure = ex.Message
        End Try
        cancellation.ThrowIfCancellationRequested()

        Dim localReason As String = ""
        If QuizAnswerPolicy.HasLocalEvidence(localAnswer) Then
            If QuizAnswerPolicy.CanClick(localAnswer, buttonCount, localReason) Then
                outcome.Answer = localAnswer
                Return outcome
            End If
        Else
            localReason = "The local database did not provide a verified answer."
        End If

        If databaseRandomMode Then
            If buttonCount < 2 OrElse buttonCount > 12 Then
                outcome.SkipReason = "Random choice needs a complete detected quiz layout with 2 to 12 buttons."
                Return outcome
            End If
            cancellation.ThrowIfCancellationRequested()
            Dim number = Random.Shared.Next(1, buttonCount + 1)
            outcome.UsedRandom = True
            outcome.Answer = New QuizSolveResult With {
                .QuestionText = "Question not resolved by the database",
                .AnswerText = "Random choice " & number,
                .ButtonNumber = number,
                .Confidence = 0,
                .IsGuess = True,
                .Category = "random",
                .AnswerBasis = "random",
                .CanAnswer = True,
                .Evidence = "Database + random (no API) is ON. The database did not establish an answer; this random choice is unverified and may be wrong."
            }
            Return outcome
        End If

        Dim ready = apiReady()
        cancellation.ThrowIfCancellationRequested()
        If Not ready Then
            outcome.SkipReason = "Set the Quiz OpenAI API key to enable AI/web lookup; no answer clicked. " & localReason
            Return outcome
        End If

        outcome.UsedAi = True
        Dim aiAnswer = Await aiLookup(cancellation)
        cancellation.ThrowIfCancellationRequested()
        Dim aiReason As String = ""
        If QuizAnswerPolicy.CanClick(aiAnswer, buttonCount, aiReason) Then
            outcome.Answer = aiAnswer
        Else
            outcome.SkipReason = aiReason
        End If
        Return outcome
    End Function
End Class
