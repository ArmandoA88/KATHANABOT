Imports System.Globalization
Imports System.IO
Imports System.IO.Compression
Imports System.Reflection
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Diagnostics
Imports System.Threading.Tasks
Imports System.Threading
Imports System.Text.Json

Friend NotInheritable Class QuizLocalKnowledge
    Private Const ResourceName As String = "KathanaBotControlPanel.QuizKnowledge.dat"
    Private Shared ReadOnly StopWords As New HashSet(Of String)(StringComparer.Ordinal) From {
        "a", "an", "and", "are", "as", "at", "be", "been", "by", "can", "covers", "do", "does", "for",
        "from", "has", "have", "in", "is", "it", "kathana", "of", "on", "online", "or", "plus", "rank",
        "tantra", "that", "the", "their", "there", "these", "this", "through", "to", "what", "when", "where",
        "which", "who", "with", "god", "how", "many"
    }
    Private Shared ReadOnly Index As New Lazy(Of KnowledgeIndex)(AddressOf LoadIndex, True)
    Private Shared ReadOnly AliasTokens As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
        {"located", "location"}, {"coordinates", "location"}, {"coordinate", "location"}, {"found", "location"},
        {"requires", "requirement"}, {"required", "requirement"}, {"requirements", "requirement"},
        {"drop", "drops"}, {"dropped", "drops"}, {"dropping", "drops"},
        {"jobs", "job"}, {"classes", "class"}, {"refines", "refining"}, {"refine", "refining"},
        {"levels", "level"}, {"increases", "increase"}, {"increased", "increase"}, {"gives", "give"},
        {"begins", "begin"}, {"starts", "begin"}, {"starting", "begin"}, {"monsters", "monster"},
        {"npcs", "npc"}, {"skills", "skill"}, {"points", "point"}, {"stones", "stone"}, {"ranks", "rank"},
        {"chakras", "chakra"}
    }

    Private NotInheritable Class KnowledgeRecord
        Public Property Text As String = ""
        Public Property Normalized As String = ""
        Public Property Source As String = "https://kathana.gitbook.io/wiki"
        Public Property Terms As HashSet(Of String)
        Public Property Subject As String = ""
        Public Property DirectEligible As Boolean
        Public Property Relations As List(Of HashSet(Of String))
        Public Property RequiredFieldTokens As String()
    End Class

    Private NotInheritable Class KnowledgeIndex
        Public Property Records As List(Of KnowledgeRecord)
        Public Property ByToken As Dictionary(Of String, List(Of Integer))
        Public Property Vocabulary As String()
    End Class

    Friend NotInheritable Class SolveTiming
        Public Property OcrMs As Long
        Public Property SearchMs As Long
    End Class

    Friend NotInheritable Class SolveAttempt
        Public Property Answer As QuizSolveResult
        Public Property Timing As New SolveTiming()
        Public Property QuestionText As String = ""
        Public Property Choices As New List(Of String)()
        Public Property Context As String = ""
        Public Property LookupStatus As String = "Local OCR has not completed."
    End Class

    Private Sub New()
    End Sub

    Public Shared Function WarmUpAsync() As Task
        OcrReader.PrewarmAsync()
        Return Task.Run(Sub() WarmUpIndex())
    End Function

    Public Shared Function SolveAsync(quizImage As Bitmap,
                                      answerAreaWithinQuiz As Rectangle,
                                      buttons As IReadOnlyList(Of Rectangle),
                                      cancellationToken As CancellationToken) As Task(Of SolveAttempt)
        If quizImage Is Nothing Then Return Task.FromResult(New SolveAttempt())
        Dim ownedImage = DirectCast(quizImage.Clone(), Bitmap)
        Dim ownedButtons = buttons.ToArray()
        Return Task.Run(
            Function()
                Using ownedImage
                    cancellationToken.ThrowIfCancellationRequested()
                    Dim attempt As New SolveAttempt()
                    Dim answer As QuizSolveResult = Nothing
                    If TrySolve(ownedImage, answerAreaWithinQuiz, ownedButtons, answer, attempt.Timing, attempt) Then attempt.Answer = answer
                    cancellationToken.ThrowIfCancellationRequested()
                    Return attempt
                End Using
            End Function,
            cancellationToken)
    End Function

    Private Shared Sub WarmUpIndex()
        Dim ignored = Index.Value.Records.Count
    End Sub

    Public Shared Function TrySolve(quizImage As Bitmap,
                                    answerAreaWithinQuiz As Rectangle,
                                    buttons As IReadOnlyList(Of Rectangle),
                                    ByRef result As QuizSolveResult,
                                    Optional timing As SolveTiming = Nothing,
                                    Optional attempt As SolveAttempt = Nothing) As Boolean
        result = Nothing
        If quizImage Is Nothing OrElse buttons Is Nothing OrElse buttons.Count < 2 Then Return False

        Dim watch = Stopwatch.StartNew()
        Dim questionHeight = Math.Max(1, Math.Min(quizImage.Height, answerAreaWithinQuiz.Top))
        Dim regions = OcrReader.ReadScreenTextRegions(quizImage)
        Dim questionText = JoinRegions(regions, New Rectangle(0, 0, quizImage.Width, questionHeight))
        If questionText.Length < 4 Then
            Using questionImage = QuizImageTools.Crop(quizImage, New Rectangle(0, 0, quizImage.Width, questionHeight))
                questionText = OcrReader.ReadScreenText(questionImage).Trim()
            End Using
        End If
        If attempt IsNot Nothing Then
            attempt.QuestionText = questionText
            attempt.LookupStatus = "Question OCR is incomplete; AI must read the screenshot."
        End If
        If questionText.Length < 4 Then Return False

        Dim choices As New List(Of String)()
        For Each button In buttons
            Dim area = New Rectangle(answerAreaWithinQuiz.X + button.X, answerAreaWithinQuiz.Y + button.Y, button.Width, button.Height)
            area.Intersect(New Rectangle(0, 0, quizImage.Width, quizImage.Height))
            If area.Width <= 0 OrElse area.Height <= 0 Then Return False
            Dim choiceText = JoinRegions(regions, area)
            If choiceText.Length < 1 Then
                Using choiceImage = QuizImageTools.Crop(quizImage, area)
                    choiceText = OcrReader.ReadScreenText(choiceImage).Trim()
                End Using
            End If
            choices.Add(choiceText)
        Next
        If attempt IsNot Nothing Then attempt.Choices = choices
        If timing IsNot Nothing Then timing.OcrMs = watch.ElapsedMilliseconds

        Dim chosen As Integer = -1
        Dim evidence As String = ""
        Dim source As String = ""
        Dim confidence As Double = 0
        watch.Restart()
        If Not TryMatch(questionText, choices, chosen, evidence, source, confidence) Then
            If attempt IsNot Nothing Then
                attempt.Context = GetRelevantContext(questionText, choices)
                attempt.LookupStatus = If(attempt.Context.Length > 0,
                    "Related database facts found, but no single answer is proven; AI must verify the relationships.",
                    "No credible database match; AI must resolve the question from its knowledge or verified sources.")
            End If
            If timing IsNot Nothing Then timing.SearchMs = watch.ElapsedMilliseconds
            Return False
        End If
        If timing IsNot Nothing Then timing.SearchMs = watch.ElapsedMilliseconds
        If attempt IsNot Nothing Then attempt.LookupStatus = "One answer is supported by a specific bundled database fact."
        result = New QuizSolveResult With {
            .QuestionText = questionText,
            .AnswerText = choices(chosen),
            .ButtonNumber = chosen + 1,
            .GridColumn = 0,
            .GridRow = 0,
            .Confidence = confidence,
            .IsGuess = False,
            .Category = "game",
            .AnswerBasis = "local",
            .CanAnswer = True,
            .Evidence = evidence,
            .SourceUrl = source,
            .SearchPerformed = False,
            .SourceVerified = True
        }
        Return True
    End Function

    Private Shared Function JoinRegions(regions As IEnumerable(Of OcrReader.OcrTextRegion), area As Rectangle) As String
        Return String.Join(" ", regions.Where(Function(region) area.Contains(region.Bounds.Left + region.Bounds.Width \ 2, region.Bounds.Top + region.Bounds.Height \ 2)).
                                      OrderBy(Function(region) region.Bounds.Top).
                                      ThenBy(Function(region) region.Bounds.Left).
                                      Select(Function(region) region.Text)).Trim()
    End Function

    Friend Shared Function TryMatch(question As String,
                                    choices As IReadOnlyList(Of String),
                                    ByRef chosenIndex As Integer,
                                    ByRef evidence As String,
                                    ByRef source As String,
                                    ByRef confidence As Double) As Boolean
        chosenIndex = -1 : evidence = "" : source = "" : confidence = 0
        If String.IsNullOrWhiteSpace(question) OrElse choices Is Nothing OrElse choices.Count < 2 Then Return False
        If choices.Any(Function(choice) String.IsNullOrWhiteSpace(choice)) Then Return False
        Dim indexValue = Index.Value
        ' A bag of overlapping words cannot prove a negative, comparison, or a compound choice.
        If Regex.IsMatch(Normalize(question), "\b(not|except|never|least|most|highest|lowest|maximum|minimum|before|after|greater|less|more|fewer|incorrect|false)\b") Then Return False
        Dim questionTokens = QueryTokens(question, indexValue)
        If questionTokens.Length < 2 Then Return False
        Dim candidateIds = Candidates(questionTokens, indexValue, requireEveryToken:=True)
        If candidateIds.Count = 0 Then Return False

        Dim bestRecords(choices.Count - 1) As KnowledgeRecord
        For choiceIndex = 0 To choices.Count - 1
            Dim choiceTokens = CorrectTokens(Tokens(Regex.Replace(If(choices(choiceIndex), ""), "^\s*(?:[A-Da-d]|[1-4])[.)]\s*", "")), indexValue).ToArray()
            If choiceTokens.Length = 0 Then Continue For
            If Regex.IsMatch(String.Join(" ", choiceTokens), "\b(all|none|both|neither)\b") Then Return False
            Dim choicePhrase = String.Join(" ", choiceTokens)
            For Each recordId In candidateIds
                Dim record = indexValue.Records(recordId)
                If Not record.DirectEligible OrElse Not record.Normalized.Contains(" " & choicePhrase & " ", StringComparison.Ordinal) Then Continue For
                If record.RequiredFieldTokens IsNot Nothing AndAlso Not record.RequiredFieldTokens.All(Function(token) questionTokens.Contains(token)) Then Continue For
                If Not SupportsRelations(questionTokens, record) Then Continue For
                ' Named subjects must match completely: Illa is not Dipa Illa, and Kibyo is not Raphu Kibyo.
                If record.Subject.Length > 0 AndAlso record.Subject <> choicePhrase Then
                    ' Numeric/descriptive choices may answer a question naming the subject.
                    Dim namedInQuestion = (" " & String.Join(" ", CorrectTokens(Tokens(question), indexValue)) & " ").Contains(" " & record.Subject & " ", StringComparison.Ordinal)
                    If Not namedInQuestion Then Continue For
                    If Not record.Normalized.Replace(" " & record.Subject & " ", " ", StringComparison.Ordinal).Contains(" " & choicePhrase & " ", StringComparison.Ordinal) Then Continue For
                End If
                If bestRecords(choiceIndex) Is Nothing OrElse record.Text.Length < bestRecords(choiceIndex).Text.Length Then bestRecords(choiceIndex) = record
            Next
        Next
        Dim supported = Enumerable.Range(0, choices.Count).Where(Function(index) bestRecords(index) IsNot Nothing).ToArray()
        ' Even a small score advantage used to turn ambiguous facts into confident guesses.
        If supported.Length <> 1 Then Return False
        chosenIndex = supported(0)
        Dim winner = bestRecords(chosenIndex)
        source = winner.Source
        confidence = 0.96R
        evidence = "Bundled Kathana index: " & winner.Text
        Return True
    End Function

    Private Shared Function QueryTokens(question As String, indexValue As KnowledgeIndex) As String()
        Return CorrectTokens(Tokens(question).Where(Function(token) Not StopWords.Contains(token)), indexValue).Distinct().ToArray()
    End Function

    Private Shared Function SupportsRelations(questionTokens As String(), record As KnowledgeRecord) As Boolean
        If record.Relations Is Nothing Then Return True
        Dim predicates As New HashSet(Of String)(StringComparer.Ordinal) From {"carries", "rides", "vehicle", "signs", "consort", "creator", "preserver", "destroyer", "associated"}
        Dim start = 0
        While start < questionTokens.Length
            If Not predicates.Contains(questionTokens(start)) Then
                start += 1
                Continue While
            End If
            Dim finish = start + 1
            While finish < questionTokens.Length AndAlso Not predicates.Contains(questionTokens(finish))
                finish += 1
            End While
            Dim required = questionTokens.Skip(start).Take(finish - start).ToArray()
            If Not record.Relations.Any(Function(relation) required.All(Function(token) relation.Contains(token))) Then Return False
            start = finish
        End While
        Return True
    End Function

    Private Shared Function Candidates(tokens As IEnumerable(Of String), indexValue As KnowledgeIndex, requireEveryToken As Boolean) As HashSet(Of Integer)
        Dim result As HashSet(Of Integer) = Nothing
        For Each token In tokens
            Dim ids As List(Of Integer) = Nothing
            If Not indexValue.ByToken.TryGetValue(token, ids) Then
                If requireEveryToken Then Return New HashSet(Of Integer)()
                Continue For
            End If
            If result Is Nothing Then
                result = New HashSet(Of Integer)(ids)
            ElseIf requireEveryToken Then
                result.IntersectWith(ids)
            Else
                result.UnionWith(ids)
            End If
        Next
        Return If(result, New HashSet(Of Integer)())
    End Function

    Friend Shared Function GetRelevantContext(question As String, choices As IReadOnlyList(Of String)) As String
        If String.IsNullOrWhiteSpace(question) Then Return ""
        Dim indexValue = Index.Value
        Dim query = QueryTokens(question, indexValue)
        If query.Length < 2 Then Return ""
        Dim candidateIds = Candidates(query, indexValue, requireEveryToken:=False)
        Dim answerTerms = If(choices, Array.Empty(Of String)()).SelectMany(Function(choice) Tokens(choice)).Where(Function(token) Not StopWords.Contains(token)).ToHashSet(StringComparer.Ordinal)
        ' Question words dominate retrieval; choices cannot turn an unrelated question into a hit.
        Dim ranked = candidateIds.Select(Function(id)
                                            Dim record = indexValue.Records(id)
                                            Dim hits = query.Count(Function(token) record.Terms.Contains(token))
                                            Dim weighted = query.Where(Function(token) record.Terms.Contains(token)).Sum(Function(token) Math.Log(1 + indexValue.Records.Count / CDbl(indexValue.ByToken(token).Count)))
                                            Return New With {.Record = record, .Hits = hits, .Score = weighted + answerTerms.Where(Function(token) record.Terms.Contains(token)).Count() * 0.1R}
                                        End Function).
            Where(Function(item) item.Hits >= 2 AndAlso item.Hits / CDbl(query.Length) >= 0.5R).
            OrderByDescending(Function(item) item.Score).ThenBy(Function(item) item.Record.Text.Length)
        Dim output As New StringBuilder()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each item In ranked
            Dim record = item.Record
            If Not seen.Add(record.Text) Then Continue For
            Dim excerpt = record.Text
            If excerpt.Length > 800 Then excerpt = excerpt.Substring(0, 797) & "..."
            Dim entry = "Source: " & record.Source & Environment.NewLine & "Fact: " & excerpt & Environment.NewLine
            If output.Length + entry.Length > 6000 Then Continue For
            output.AppendLine(entry)
            If seen.Count >= 6 Then Exit For
        Next
        Return output.ToString().Trim()
    End Function

    Private Shared Function LoadIndex() As KnowledgeIndex
        Dim records As New List(Of KnowledgeRecord)()
        Using stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            If stream Is Nothing Then Return New KnowledgeIndex With {.Records = records, .ByToken = New Dictionary(Of String, List(Of Integer))(StringComparer.Ordinal), .Vocabulary = Array.Empty(Of String)()}
            Dim encrypted As Byte()
            Using buffer As New MemoryStream()
                stream.CopyTo(buffer)
                encrypted = buffer.ToArray()
            End Using
            If encrypted.Length <= 32 Then Return New KnowledgeIndex With {.Records = records, .ByToken = New Dictionary(Of String, List(Of Integer))(StringComparer.Ordinal), .Vocabulary = Array.Empty(Of String)()}
            Dim iv(15) As Byte
            Array.Copy(encrypted, 0, iv, 0, iv.Length)
            Dim key = SHA256.HashData(Encoding.UTF8.GetBytes("KathanaQuizIndex-v1-embedded-2026"))
            Using algorithm As Aes = Aes.Create()
                algorithm.Key = key
                algorithm.IV = iv
                algorithm.Mode = CipherMode.CBC
                algorithm.Padding = PaddingMode.PKCS7
                Using encryptedContent As New MemoryStream(encrypted, iv.Length, encrypted.Length - iv.Length, False),
                      crypto As New CryptoStream(encryptedContent, algorithm.CreateDecryptor(), CryptoStreamMode.Read),
                      gzip As New GZipStream(crypto, CompressionMode.Decompress),
                      reader As New StreamReader(gzip, Encoding.UTF8, True)
                Dim currentSource = "https://kathana.gitbook.io/wiki"
                Dim currentHeading = ""
                While Not reader.EndOfStream
                    Dim line = reader.ReadLine().Trim()
                    If line.StartsWith("SOURCE ", StringComparison.OrdinalIgnoreCase) Then
                        currentSource = line.Substring(7).Trim()
                    ElseIf line.Contains(" SOURCE ", StringComparison.OrdinalIgnoreCase) Then
                        Dim marker = line.LastIndexOf(" SOURCE ", StringComparison.OrdinalIgnoreCase)
                        currentSource = line.Substring(marker + 8).Trim()
                    ElseIf line.StartsWith("#", StringComparison.Ordinal) Then
                        currentHeading = line.TrimStart("#"c, " "c)
                    ElseIf line.Length >= 4 Then
                        AddRecords(records, line, currentSource, currentHeading)
                    End If
                End While
                End Using
            End Using
        End Using
        Dim byToken As New Dictionary(Of String, List(Of Integer))(StringComparer.Ordinal)
        For recordId = 0 To records.Count - 1
            For Each token In records(recordId).Terms
                Dim ids As List(Of Integer) = Nothing
                If Not byToken.TryGetValue(token, ids) Then ids = New List(Of Integer)() : byToken(token) = ids
                ids.Add(recordId)
            Next
        Next
        Return New KnowledgeIndex With {.Records = records, .ByToken = byToken, .Vocabulary = byToken.Keys.Where(Function(token) token.Length >= 3).ToArray()}
    End Function

    Private Shared Sub AddRecord(records As List(Of KnowledgeRecord), text As String, source As String, directEligible As Boolean, Optional subject As String = "", Optional relations As List(Of HashSet(Of String)) = Nothing, Optional requiredField As String = "")
        text = Regex.Replace(text, "\s+", " ").Trim()
        If text.Length < 4 Then Return
        Dim terms = Tokens(text).ToArray()
        records.Add(New KnowledgeRecord With {
            .Text = text, .Normalized = " " & String.Join(" ", terms) & " ", .Source = source,
            .Terms = New HashSet(Of String)(terms, StringComparer.Ordinal),
            .Subject = String.Join(" ", Tokens(subject)), .DirectEligible = directEligible, .Relations = relations,
            .RequiredFieldTokens = If(requiredField.Length = 0, Nothing, Tokens(requiredField).Where(Function(token) Not StopWords.Contains(token)).ToArray())})
    End Sub

    Private Shared Sub AddRecords(records As List(Of KnowledgeRecord), line As String, source As String, heading As String)
        If line.StartsWith("Generated ", StringComparison.Ordinal) OrElse line.StartsWith("KATHANA QUIZ ", StringComparison.Ordinal) Then Return
        ' Map JSON has meaningful field relationships, not a bag of every number in the record.
        Dim map = Regex.Match(line, "^(\w+)\s+(\w+)\s+(\{.*\})$")
        If map.Success Then
            Try
                Using payload = JsonDocument.Parse(map.Groups(3).Value)
                    Dim labelElement As JsonElement
                    If payload.RootElement.TryGetProperty("label", labelElement) AndAlso labelElement.ValueKind = JsonValueKind.String Then
                        Dim label = labelElement.GetString()
                        Dim kind = map.Groups(2).Value
                        If kind.EndsWith("NPCLocation", StringComparison.OrdinalIgnoreCase) Then
                            Dim x, y As JsonElement
                            If payload.RootElement.TryGetProperty("x", x) AndAlso payload.RootElement.TryGetProperty("y", y) Then
                                AddRecord(records, map.Groups(1).Value & " NPC " & label & " location coordinates " & x.ToString() & " " & y.ToString(), source, True, label)
                                Return
                            End If
                        ElseIf kind.EndsWith("monsternames", StringComparison.OrdinalIgnoreCase) Then
                            Dim monster = Regex.Match(label, "^(.+?)\s*\((\d+)\)$")
                            If monster.Success Then
                                AddRecord(records, map.Groups(1).Value & " monster " & monster.Groups(1).Value.Trim() & " level " & monster.Groups(2).Value, source, True, monster.Groups(1).Value.Trim())
                                Return
                            End If
                        End If
                    End If
                End Using
            Catch ex As JsonException
                ' Keep malformed/unsupported map records only as advisory context.
            End Try
            AddRecord(records, line, source, False)
            Return
        End If

        Dim monsterRecord = Regex.Match(line, "^Monster name=([^;]+); zone=([^;]+); (.+)$", RegexOptions.IgnoreCase)
        Dim skillRecord = Regex.Match(line, "^Skill ([^;]+); (.+)$", RegexOptions.IgnoreCase)
        If monsterRecord.Success OrElse skillRecord.Success Then
            Dim subject = If(monsterRecord.Success, monsterRecord.Groups(1).Value, skillRecord.Groups(1).Value)
            Dim prefix = If(monsterRecord.Success, "Monster " & subject & "; zone=" & monsterRecord.Groups(2).Value, "Skill " & subject)
            Dim fields = If(monsterRecord.Success, monsterRecord.Groups(3).Value, skillRecord.Groups(2).Value)
            ' Preserve raw records for AI, and narrow direct matches to one actual field at a time.
            AddRecord(records, line, source, False)
            For Each field In fields.Split(";"c)
                Dim equals = field.IndexOf("="c)
                If equals >= 0 Then
                    Dim fieldName = field.Substring(0, equals).Trim()
                    AddRecord(records, prefix & "; " & field.Trim(), source, True, subject,
                              requiredField:=If(fieldName.Equals("English description", StringComparison.OrdinalIgnoreCase), "", fieldName))
                End If
            Next
            Return
        End If
        If Regex.IsMatch(line, "^(Item record|Quest parameter|Crafting recipe|Quest Quest Database)\b", RegexOptions.IgnoreCase) Then
            AddRecord(records, line, source, False)
            Return
        End If

        Dim caste = Regex.Match(line, "^(Kathana caste (.+?)) (requires|begins) (.+)$", RegexOptions.IgnoreCase)
        If caste.Success Then
            For Each clause In Regex.Split(caste.Groups(3).Value & " " & caste.Groups(4).Value, ",\s*(?:and\s+)?|\s+and\s+(?=gives\b)")
                AddRecord(records, caste.Groups(1).Value & " " & clause.Trim(), source, True, caste.Groups(2).Value)
            Next
            Return
        End If
        Dim stone = Regex.Match(line, "^Kathana refining stone (.+?) (refines|is) (.+)$", RegexOptions.IgnoreCase)
        If stone.Success Then
            AddRecord(records, line.Replace("equipment from", "equipment levels from", StringComparison.OrdinalIgnoreCase), source, True, stone.Groups(1).Value)
            Return
        End If

        If line.StartsWith("Hindu mythology: ", StringComparison.Ordinal) Then
            Dim body = line.Substring("Hindu mythology: ".Length)
            ' Preserve who did what when a sentence describes several gods or several properties.
            For Each sentence In Regex.Split(body, ",\s*(?:and\s+)?(?=[A-Z][a-z]+\s+is\b)")
                Dim named = Regex.Match(sentence, "^(\w+)\s+(is|carries|rides|has)\s+(.+)$")
                If Not named.Success Then
                    AddRecord(records, "Hindu mythology: " & sentence, source, False)
                    Continue For
                End If
                Dim subject = named.Groups(1).Value
                Dim clauses = Regex.Split(named.Groups(2).Value & " " & named.Groups(3).Value,
                                           ";\s*|,\s*(?:and\s+)?(?=(?:is|carries|rides|has|his)\b)")
                For Each clause In clauses
                    AddRecord(records, "Hindu mythology: " & subject & " " & clause, source, True, subject)
                Next
                AddRecord(records, "Hindu mythology: " & sentence, source, True, subject,
                          clauses.Select(Function(clause) New HashSet(Of String)(Tokens(clause), StringComparer.Ordinal)).ToList())
            Next
            Return
        End If

        Dim subjectText = ""
        Dim bullet = Regex.Match(line, "^\*\s+(?:\*\*)?(.+?)(?:\*\*)?\s+[-–]\s+(.+)$")
        If bullet.Success Then
            subjectText = bullet.Groups(1).Value
            line = heading & ": " & line
        End If
        ' Tables, URLs, stale cross-game caveats and multi-clause prose require AI interpretation.
        Dim direct = line.Length <= 400 AndAlso Not Regex.IsMatch(line, "https?://|^\||^Shared Tantra|\b(not|except|only|guaranteed|while)\b", RegexOptions.IgnoreCase)
        AddRecord(records, line, source, direct, subjectText)
    End Sub

    Private Shared Function Tokens(value As String) As IEnumerable(Of String)
        Return Normalize(value).Split(" "c, StringSplitOptions.RemoveEmptyEntries).Select(AddressOf CanonicalToken)
    End Function

    Private Shared Function CanonicalToken(token As String) As String
        Dim replacement As String = Nothing
        Return If(AliasTokens.TryGetValue(token, replacement), replacement, token)
    End Function

    Private Shared Function CorrectTokens(tokens As IEnumerable(Of String), indexValue As KnowledgeIndex) As IEnumerable(Of String)
        Dim output As New List(Of String)()
        For Each token In tokens
            If indexValue.ByToken.ContainsKey(token) OrElse token.Length < 4 OrElse token.All(AddressOf Char.IsDigit) Then
                output.Add(token)
                Continue For
            End If
            Dim matches = indexValue.Vocabulary.Where(Function(candidate) Math.Abs(candidate.Length - token.Length) <= 1 AndAlso EditDistanceAtMostOne(token, candidate)).Take(2).ToArray()
            output.Add(If(matches.Length = 1, matches(0), token))
        Next
        Return output
    End Function

    Private Shared Function EditDistanceAtMostOne(a As String, b As String) As Boolean
        If a = b Then Return True
        If Math.Abs(a.Length - b.Length) > 1 Then Return False
        If a.Length > b.Length Then Dim swap = a : a = b : b = swap
        Dim i = 0, j = 0, edits = 0
        While i < a.Length AndAlso j < b.Length
            If a(i) = b(j) Then i += 1 : j += 1 : Continue While
            edits += 1
            If edits > 1 Then Return False
            If a.Length = b.Length Then i += 1
            j += 1
        End While
        Return True
    End Function

    Private Shared Function Normalize(value As String) As String
        Dim decomposed = If(value, "").Normalize(NormalizationForm.FormD)
        Dim builder As New StringBuilder(decomposed.Length)
        For Each character In decomposed
            If CharUnicodeInfo.GetUnicodeCategory(character) = UnicodeCategory.NonSpacingMark Then Continue For
            builder.Append(If(Char.IsLetterOrDigit(character), Char.ToLowerInvariant(character), " "c))
        Next
        Return Regex.Replace(builder.ToString(), "\s+", " ").Trim()
    End Function
End Class
