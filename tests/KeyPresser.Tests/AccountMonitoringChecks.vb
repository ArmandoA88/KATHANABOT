Imports TantraBot

Friend Module AccountMonitoringChecks
    Public Sub Run(check As Action(Of Boolean, String))
        CheckDashboardActivity(check)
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
        check(exp.StallAlertVisible, "No EXP alert flags the account after its configured minute")
        exp.AcknowledgeStall()
        check(exp.Stalled AndAlso Not exp.StallAlertVisible, "Acknowledging a no-EXP warning preserves the measured stall")
        exp.Observe(3, 153000, True, 1)
        exp.Observe(3, 154000, True, 1)
        check(Not exp.Stalled, "Confirmed EXP gain clears the no-progress alert")
        For second As Integer = 155 To 215
            exp.Observe(3, second * 1000L, True, 1)
        Next
        check(exp.StallAlertVisible, "A later stall after an EXP gain raises a new warning")
        exp.Observe(Nothing, 216000, True, 1)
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

    Private Sub CheckDashboardActivity(check As Action(Of Boolean, String))
        Dim bars As New DashboardBarActivity()
        bars.Observe(0, 100, 75, 20, 7)
        bars.Observe(200, Nothing, 0, 20, 7)
        check(bars.Display(0, 200, 4000).GetValueOrDefault(-1) = 100 AndAlso bars.Display(1, 200, 4000).GetValueOrDefault(-1) = 0,
              "A missing HP sample holds HP while a real zero MP updates immediately")
        check(Not bars.Display(0, 4001, 4000).HasValue AndAlso bars.Display(1, 4001, 4000).HasValue, "HP and MP expire independently")
        bars.Reset()
        For t As Long = 0 To 299000 Step 1000
            bars.Observe(t, 100, 55, If(t = 200000, CType(Nothing, Integer?), 20), 7)
        Next
        check(bars.AlertText(299999) = "", "No inactivity warning before five minutes")
        bars.AcknowledgeAlert(299999)
        bars.Observe(300000, 100, 55, 20, 7)
        check(bars.AlertText(300000) = "HP/MP/EXP unchanged for 5 min", "All stationary tracked bars trigger one five-minute alert")
        bars.AcknowledgeAlert(300000)
        For t As Long = 301000 To 360000 Step 1000
            bars.Observe(t, 100, 55, 20, 7)
        Next
        check(bars.AlertText(360000) = "" AndAlso bars.Display(1, 360000, 4000).GetValueOrDefault(-1) = 55,
              "Acknowledging inactivity hides its growing minute count and preserves the current bars")
        bars.Observe(360200, 100, 55, 21, 7)
        check(bars.AlertText(360200) = "", "EXP movement alone clears the alert with full HP")
        For t As Long = 361000 To 661000 Step 1000
            bars.Observe(t, 100, 55, 21, 7)
        Next
        check(bars.AlertText(661000) = "HP/MP/EXP unchanged for 5 min", "A fresh inactivity episode alerts again after a tracked bar changes")
        bars.Observe(670000, Nothing, 55, 21, 7)
        Dim missingAlert = bars.AlertText(670000)
        bars.Observe(671000, 100, 55, 21, 7)
        check(missingAlert = "" AndAlso bars.AlertText(671000) = "", "A long read gap cannot count as observed inactivity")
        bars.Reset()
        For t As Long = 0 To 300000 Step 1000
            bars.Observe(t, 100, 55, Nothing, 3)
        Next
        check(bars.AlertText(300000) = "HP/MP unchanged for 5 min", "An uncalibrated EXP bar is excluded")
        bars.Observe(300200, 100, 54, Nothing, 3)
        check(bars.AlertText(300200) = "", "Mana movement alone resets the timer")
        bars.Reset()
        check(bars.AlertText(900000) = "" AndAlso Not bars.Display(0, 900000, 12000).HasValue, "Restart clears alert and display history")
    End Sub
End Module
