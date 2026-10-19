Imports System.Threading
Imports System.Threading.Tasks

Friend Class QuizLookupOutcome
    Public Property Answer As QuizSolveResult
    Public Property UsedAi As Boolean
    Public Property LocalFailure As String = ""
    Public Property SkipReason As String = ""
End Class

Friend NotInheritable Class QuizSolveCoordinator
    Private Sub New()
    End Sub

    ' Keep the local/API decision in one place so an unavailable key, weak answer,
    ' or failed local OCR can never become an unverified button selection.
    Friend Shared Async Function SolveAsync(buttonCount As Integer,
                                            localLookup As Func(Of CancellationToken, Task(Of QuizSolveResult)),
                                            aiLookup As Func(Of CancellationToken, Task(Of QuizSolveResult)),
                                            apiReady As Func(Of Boolean),
                                            cancellation As CancellationToken) As Task(Of QuizLookupOutcome)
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
