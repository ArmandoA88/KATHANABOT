Imports TantraBot

Friend Module AccountMonitoringChecks
    Public Sub Run(check As Action(Of Boolean, String))
        Dim phrase As New TextMatchState("automatico gano # oro")
        Const line = "[Automático] Gano 37 oro"
        check(Not phrase.Observe(line) AndAlso phrase.Observe(line) AndAlso Not phrase.Observe(line), "Text rules ignore accents and case, match whole numeric tokens and fire once")
        phrase.Observe(Nothing)
        check(Not phrase.Observe(line) AndAlso Not phrase.Observe(line), "An unreadable frame does not rearm a visible message")
        phrase.Observe("")
        phrase.Observe("")
        check(Not phrase.Observe(line) AndAlso phrase.Observe(line), "A confirmed disappearance rearms an identical message")
        Dim crossLine = "Automatico Gano" & vbLf & "37 oro"
        check(Not phrase.Observe(crossLine) AndAlso Not phrase.Observe(crossLine), "A text trigger cannot span unrelated game messages")
        Dim stack As New InventoryReading()
        Dim wallet As New OroProgress()
        For i = 0 To 2
            wallet.Observe("Mage", 500 - 10 * i, i * 10000)
        Next
        check(Not wallet.Rate.HasValue, "Oro rate waits for 30 seconds of readable balances")
        wallet.Observe("Mage", 470, 30000)
        check(wallet.Rate.GetValueOrDefault() = -3600D, "Spending gold reduces the net hourly rate")
        wallet.Observe("Mage", Nothing, 35000)
        check(Not wallet.Rate.HasValue, "Hidden inventory makes the current rate unavailable")
        wallet.Observe("Mage", 9000, 40000)
        wallet.Observe("Mage", 19000, 120000)
        check(wallet.Rate.GetValueOrDefault() = -3600D, "Unreadable intervals and long capture gaps add neither gold nor time")
        wallet.Observe("Healer", 50, 125000)
        check(Not wallet.Rate.HasValue, "Switching character resets the hourly rate")
        stack.Observe("3", 10)
        check(Not stack.Low, "A single low OCR frame does not raise a supply warning")
        stack.Observe("0", 10)
        check(stack.Low AndAlso stack.Count.GetValueOrDefault(-1) = 0, "Confirmed low counts include a genuine zero")
        For Each ambiguous In {"", "12 34", "l0", "-2", "9999999999999", Nothing}
            stack.Observe(ambiguous, 10)
            check(Not stack.Low AndAlso Not stack.Count.HasValue, "Ambiguous or unreadable stack counts stay unknown")
        Next
        stack.Observe("10", 10)
        check(Not stack.Low AndAlso stack.Count.GetValueOrDefault(-1) = 10, "The inventory warning uses a strict below threshold")
        Dim profile As New KeyPresserSettings()
        profile.TextWatch.Warnings.Rules.Add(New GameTextRule With {.Enabled = True, .Phrase = "warning", .Action = GameTextRule.Flag, .Key = "1"})
        profile.TextWatch.Combat.Rules.Add(New GameTextRule With {.Enabled = True, .Phrase = "combat", .Key = "2"})
        Dim copied = profile.TextWatch.Copy()
        copied.Combat.Rules(0).Key = "3"
        check(profile.EffectiveRepeatRules().Any(Function(r) r.Key = "1") AndAlso
              Not profile.EffectiveRepeatRules().Any(Function(r) r.Key = "2") AndAlso copied.KeyActions().Single().Key = "3",
              "Only send-key actions across the message areas reserve repeat keys and copies are independent")
        Dim exp As New ExperienceProgress
        For second As Integer = 0 To 120
            Dim value = If(second < 30, 98, If(second < 60, 100, If(second < 90, 0, 2)))
            exp.Observe(value, second * 1000L, True, 1)
        Next
        check(exp.Rate.HasValue AndAlso Math.Abs(exp.Rate.Value - 120) < 0.001 AndAlso
              Math.Abs(exp.Eta.Value.TotalMinutes - 49) < 0.001, "EXP session counts 98 to 100 to 0 to 2 as four points and estimates the next level")
        For second As Integer = 121 To 152
            exp.Observe(2, second * 1000L, True, 1)
        Next
        check(exp.Stalled, "No EXP alert flags the account after its configured minute")
        exp.Observe(3, 153000, True, 1)
        exp.Observe(3, 154000, True, 1)
        check(Not exp.Stalled, "Confirmed EXP gain clears the no-progress alert")
        exp.Observe(Nothing, 155000, True, 1)
        check(Not exp.Rate.HasValue AndAlso Not exp.Stalled, "Unavailable EXP pauses measurement")
        For second As Integer = 500 To 570
            exp.Observe(60, second * 1000L, False, 1)
        Next
        check(Not exp.Stalled AndAlso exp.Rate.GetValueOrDefault() < 120, "A capture gap adds no speculative EXP and paused repeat keys cannot raise a stall")
        Dim buff As New BuffRenewal
        check(Not buff.Due(False, 0, 5D) AndAlso Not buff.Due(True, 900, 5D) AndAlso
              Not buff.Due(False, 1000, 5D) AndAlso Not buff.Due(Nothing, 1900, 5D) AndAlso
              Not buff.Due(False, 2100, 5D) AndAlso buff.Due(False, 3100, 5D), "Buff renewal requires one continuous second of readable absence")
        buff.RecordSent(3100)
        For ms = 3200 To 8000 Step 200
            If buff.Due(False, ms, 5D) Then Throw New Exception("Buff retried during cooldown")
        Next
        check(buff.Due(False, 8100, 5D), "Buff retry respects the last queued cast and its cooldown")
    End Sub
End Module
