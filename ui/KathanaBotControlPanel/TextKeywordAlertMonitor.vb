Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks

' Independent of the global notification provider and its fallback topic.
Public NotInheritable Class TextKeywordAlertSettings
    Public Property Enabled As Boolean = True
    Public Property Keywords As String = "rival gods in Kruma"
    Public Property Topic As String = "Shivablessing24"
    Public Property Message As String = "shiva's blessing activated"

    Public Function GetValidationError() As String
        If Not Enabled Then Return ""
        If TextKeywordAlertMonitor.GetKeywords(Keywords).Length = 0 Then
            Return "Enter at least one word or phrase to trigger the notification."
        End If
        If NormalizeTopic(Topic).Length = 0 Then
            Return "Enter an ntfy channel name (1-64 letters, numbers, underscores or dashes), or https://ntfy.sh/channel."
        End If
        If String.IsNullOrWhiteSpace(Message) Then Return "Enter the message to send when a keyword is detected."
        Return ""
    End Function

    Public Shared Function NormalizeTopic(value As String) As String
        Dim candidate = If(value, "").Trim()
        If Regex.IsMatch(candidate, "\A[A-Za-z0-9_-]{1,64}\z", RegexOptions.CultureInvariant) Then Return candidate
        Dim match = Regex.Match(candidate, "\Ahttps://ntfy\.sh/([A-Za-z0-9_-]{1,64})\z",
                                RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)
        Return If(match.Success, match.Groups(1).Value, "")
    End Function
End Class

' Local OCR matching only. The caller supplies successfully captured text and a
' sender; failed captures must not be passed in as an empty OCR sample.
Public NotInheritable Class TextKeywordAlertMonitor
    Private NotInheritable Class SeenAlert
        Public Sent As Boolean
        Public LastSent As DateTime = DateTime.MinValue
        Public NextAttempt As DateTime = DateTime.MinValue
        Public ClearSamples As Integer
        Public FirstClear As DateTime = DateTime.MinValue
        Public LastClear As DateTime = DateTime.MinValue
    End Class

    Private Shared ReadOnly Separators As New Regex("[^\p{L}\p{Nd}\p{M}]+", RegexOptions.CultureInvariant)
    Private ReadOnly seen As New Dictionary(Of String, SeenAlert)(StringComparer.Ordinal)
    Private ReadOnly processGate As New SemaphoreSlim(1, 1)

    Private Shared Function NormalizeText(value As String) As String
        Return Separators.Replace(If(value, "").Normalize(NormalizationForm.FormKC), " ").Trim().ToUpperInvariant()
    End Function

    ' One trigger per line; semicolons are also accepted as trigger separators.
    Public Shared Function GetKeywords(value As String) As String()
        Return Regex.Split(If(value, ""), "[\r\n;]+") _
            .Select(Function(item) NormalizeText(item)).Where(Function(item) item.Length > 0) _
            .Distinct(StringComparer.Ordinal).OrderBy(Function(item) item, StringComparer.Ordinal).ToArray()
    End Function

    Public Shared Function FindMatch(rawText As String, keywords As String) As String
        Return FindNormalizedMatch(NormalizeText(rawText), GetKeywords(keywords))
    End Function

    Public Shared Function IsMatch(rawText As String, keywords As String) As Boolean
        Return FindMatch(rawText, keywords).Length > 0
    End Function

    Private Shared Function FindNormalizedMatch(text As String, keywords As String()) As String
        Dim boundedText = " " & text & " "
        For Each keyword In keywords
            If boundedText.Contains(" " & keyword & " ", StringComparison.Ordinal) Then Return keyword
        Next
        Return ""
    End Function

    Private Shared Function KeyPart(value As String) As String
        Return value.Length.ToString(Globalization.CultureInfo.InvariantCulture) & ":" & value
    End Function

    Private Shared Function CanRearm(state As SeenAlert, now As DateTime) As Boolean
        Return state.Sent AndAlso state.ClearSamples >= 2 AndAlso
            state.LastClear - state.FirstClear >= TimeSpan.FromSeconds(5) AndAlso
            now - state.LastSent >= TimeSpan.FromSeconds(30)
    End Function

    Public Async Function ProcessAsync(windowKey As String, rawText As String, settings As TextKeywordAlertSettings, now As DateTime,
        send As Func(Of String, String, CancellationToken, Task(Of Boolean)), cancellation As CancellationToken) As Task(Of Integer)
        cancellation.ThrowIfCancellationRequested()
        If settings Is Nothing OrElse Not settings.Enabled OrElse rawText Is Nothing Then Return 0
        ' Snapshot mutable UI settings before the first await.
        Dim snapshot As New TextKeywordAlertSettings With {.Enabled = settings.Enabled, .Keywords = settings.Keywords,
            .Topic = settings.Topic, .Message = settings.Message}
        If snapshot.GetValidationError().Length > 0 Then Return 0
        If send Is Nothing Then Throw New ArgumentNullException(NameOf(send))
        Dim topic = TextKeywordAlertSettings.NormalizeTopic(snapshot.Topic)
        Dim keywords = GetKeywords(snapshot.Keywords)
        Dim key = KeyPart(If(windowKey, "")) & KeyPart(topic) & KeyPart(snapshot.Message) &
            String.Join("", keywords.Select(Function(keyword) KeyPart(keyword)))
        Dim matched = FindNormalizedMatch(NormalizeText(rawText), keywords).Length > 0

        Await processGate.WaitAsync(cancellation)
        Try
            cancellation.ThrowIfCancellationRequested()
            Dim state As SeenAlert = Nothing
            If Not seen.TryGetValue(key, state) Then
                state = New SeenAlert()
                seen.Add(key, state)
            End If
            If Not matched Then
                If state.Sent Then
                    If state.ClearSamples = 0 OrElse now < state.LastClear Then
                        state.FirstClear = now
                        state.ClearSamples = 1
                    Else
                        state.ClearSamples = Math.Min(2, state.ClearSamples + 1)
                    End If
                    state.LastClear = now
                    If CanRearm(state, now) Then state.Sent = False
                End If
                Return 0
            End If

            ' Absence can be established before the minimum repeat interval ends.
            ' A match during that interval consumes the evidence, preventing a
            ' long-lived popup from being sent again when the interval expires.
            If CanRearm(state, now) Then state.Sent = False
            state.ClearSamples = 0
            state.FirstClear = DateTime.MinValue
            state.LastClear = DateTime.MinValue
            If state.Sent OrElse now < state.NextAttempt Then Return 0

            Dim delivered As Boolean
            Try
                delivered = Await send(topic, snapshot.Message, cancellation)
                cancellation.ThrowIfCancellationRequested()
            Catch ex As OperationCanceledException
                Throw
            Catch ex As Exception
                cancellation.ThrowIfCancellationRequested()
                delivered = False
            End Try
            ' Neither delivery state nor retry state is consumed by cancellation.
            If Not delivered Then
                state.NextAttempt = now.AddMinutes(1)
                Return 0
            End If
            state.NextAttempt = DateTime.MinValue
            state.Sent = True
            state.LastSent = now
            Return 1
        Finally
            processGate.Release()
        End Try
    End Function
End Class
