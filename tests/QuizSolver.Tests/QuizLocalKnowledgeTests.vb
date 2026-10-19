Imports System.Text.RegularExpressions

Module QuizLocalKnowledgeTests
    Public Sub Run()
        ' These use the real encrypted, embedded corpus, including its map and game-parameter records.
        Match("Which NPC is located at coordinates 482 274?", {"Blacksmith Vartan", "Security Soldier Abhei", "Tradesman Buvan", "Yena"}, 1, "482")
        Match("Which Chaturanga boss is level 80?", {"Kibyo", "Byonmu", "Sangbyo", "Bubyo"}, 0, "level=80")
        Match("Which Chaturanga boss is level 84?", {"Kibyo", "Byonmu", "Sangbyo", "Bubyo"}, 2, "level=84")
        Match("What level is Asidra?", {"19", "2036", "80", "500"}, 0, "19")
        Match("What HP does Sangbyo have?", {"336250", "5", "84", "2108"}, 0, "HP=336250")
        Match("Which skill increases physical damage?", {"BALUKA", "DIBANDA", "PRAPAD", "SAMAYOGA"}, 0, "Physical Damage")
        Match("Which chakra gives physical damage?", {"Muscle", "Nerve", "Mental", "Heart"}, 0, "Muscle")
        Match("Which caste rank begins at 60001 Master Points?", {"Ksatriya 1", "Braman 3", "Avatara 3", "Mijung 3"}, 1, "60001")
        Match("Which refining stone covers levels plus 1 through plus 5?", {"Dipa llla", "llla", "Surapa", "Prajati"}, 1, "+5")
        Match("Which Hindu god carries a discus and conch and rides Garuda?", {"Brahma", "Vishnu", "Shiva", "Indra"}, 1, "discus")
        Match("Which Hindu god is the preserver?", {"Brahma", "Vishnu", "Shiva", "Indra"}, 1, "preserver")

        NoMatch("Which NPC is located at coordinates 482 9999?", {"Blacksmith Vartan", "Security Soldier Abhei", "Tradesman Buvan", "Yena"})
        NoMatch("Which skill increases banana damage?", {"BALUKA", "DIBANDA", "PRAPAD", "SAMAYOGA"})
        ' Sangbyo attack is 224; it is not level 224. The old matcher treated every field as equivalent.
        NoMatch("Which Chaturanga boss is level 224?", {"Kibyo", "Byonmu", "Sangbyo", "Bubyo"})
        NoMatch("Which Chaturanga boss has HP 5?", {"Yena", "Naga", "Sangbyo", "Shiva"})
        NoMatch("Which skill has level 57?", {"BALUKA MANTRA", "PRAPAD", "DIBANDA", "SAMAYOGA"})
        NoMatch("Which caste rank begins at 4 Master Points?", {"Braman 3", "Avatara 3", "Mijung 3", "Ksatriya 1"})
        NoMatch("Which skill does not increase physical damage?", {"BALUKA", "DIBANDA", "PRAPAD", "SAMAYOGA"})
        NoMatch("Which Chaturanga boss has the highest level?", {"Kibyo", "Byonmu", "Sangbyo", "Bubyo"})
        NoMatch("Which skill increases physical damage?", {"BALUKA", "BALUKA", "PRAPAD", "SAMAYOGA"})
        NoMatch("Which skill increases physical damage?", {"BALUKA", "", "PRAPAD", "SAMAYOGA"})
        NoMatch("Which skill increases physical damage?", {"BALUKA", "All of the above", "PRAPAD", "SAMAYOGA"})
        NoMatch("Which refining stone covers levels plus 1 through plus 3?", {"Illa", "Surapa", "Prajati", "Gavi"})
        NoMatch("Which monster is level 105?", {"Kibyo", "Byonmu", "Sangbyo", "Bubyo"})
        NoMatch("What is the capital of France?", {"BALUKA", "Illa", "Shiva", "Asidra"})
        NoMatch("Which skill increases physical damage?", {"BALUKA invented suffix", "DIBANDA", "PRAPAD", "SAMAYOGA"})
        NoMatch("Which Hindu god carries Garuda and rides a discus?", {"Brahma", "Vishnu", "Shiva", "Indra"})
        NoMatch("Which Hindu god has a vehicle third eye?", {"Brahma", "Vishnu", "Shiva", "Indra"})

        Dim context = QuizLocalKnowledge.GetRelevantContext("Which skill increases banana damage?", {"BALUKA", "DIBANDA", "PRAPAD", "SAMAYOGA"})
        Check(context.Contains("BALUKA", StringComparison.Ordinal) AndAlso context.Contains("Physical Damage", StringComparison.OrdinalIgnoreCase), "Unresolved OCR should still retrieve the related real skill facts for AI")
        Check(context.Contains("Source: https://", StringComparison.Ordinal), "AI context lost its database provenance")
        Check(context.Length <= 6000 AndAlso Regex.Matches(context, "(?m)^Fact: ").Count <= 6, "AI context must stay bounded")
        Check(Not context.Contains("Bundled Kathana index:", StringComparison.Ordinal), "Advisory retrieval must not claim a proven local answer")
        Check(QuizLocalKnowledge.GetRelevantContext("zyxwvuts qqqqqq", {"BALUKA", "Illa", "Shiva", "Asidra"}) = "", "Choices alone must not produce unrelated database context")
        Console.WriteLine("PASS grounded corpus lookup, field relationships, ambiguity, OCR options, negative/comparative abstention and bounded AI context.")
    End Sub

    Private Sub Match(question As String, choices As String(), expected As Integer, expectedEvidence As String)
        Dim selected = -1, evidence = "", source = "", confidence = 0.0R
        Check(QuizLocalKnowledge.TryMatch(question, choices, selected, evidence, source, confidence), "No grounded answer for: " & question)
        Check(selected = expected, $"Expected {expected}, got {selected}: {question}")
        Check(confidence >= 0.75R AndAlso evidence.Contains(expectedEvidence, StringComparison.OrdinalIgnoreCase) AndAlso source.StartsWith("https://", StringComparison.Ordinal), "Answer lacks its specific fact/source: " & question)
    End Sub

    Private Sub NoMatch(question As String, choices As String())
        Dim selected = -1, evidence = "", source = "", confidence = 0.0R
        Check(Not QuizLocalKnowledge.TryMatch(question, choices, selected, evidence, source, confidence), "Unproven local answer bypassed AI: " & question)
        Check(selected = -1 AndAlso evidence = "" AndAlso source = "" AndAlso confidence = 0, "Abstention retained stale answer data: " & question)
    End Sub

    Private Sub Check(condition As Boolean, message As String)
        If Not condition Then Throw New Exception(message)
    End Sub
End Module
