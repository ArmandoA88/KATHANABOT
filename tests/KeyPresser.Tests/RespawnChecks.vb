Imports System.Drawing
Imports TantraBot

Friend Module RespawnChecks
    Public Sub Run(check As Action(Of Boolean, String))
        Dim spawn As New Drawing.Point(100, 200), farm As New Drawing.Point(112, 206)
        Dim plan As New RespawnPlan With {.Route = New List(Of Drawing.Point) From {spawn, New Drawing.Point(106, 202), farm}}
        Dim state As New RespawnState
        Dim dead As Action = Sub()
            state.Observe(plan, 1000, "Test", 82, False, farm)
            state.Observe(plan, 1400, "Test", 0, False, Nothing)
            check(state.Phase = RespawnPhase.ConfirmDeath, "Zero HP suspends combat before a respawn click")
            check(state.Observe(plan, 1800, "", Nothing, True, Nothing) = RespawnAction.None, "One death message cannot click")
            state.Observe(plan, 2200, "", Nothing, Nothing, Nothing)
            check(state.Observe(plan, 2600, "", Nothing, True, Nothing) = RespawnAction.None, "Unreadable frame breaks confirmation")
            check(state.Observe(plan, 3000, "", Nothing, True, Nothing) = RespawnAction.ClickRespawn, "Second matching death message clicks once")
            check(state.Observe(plan, 3400, "", Nothing, True, Nothing) = RespawnAction.None, "Persistent prompt cannot click again")
        End Sub
        Dim walk As Action = Sub()
            dead()
            check(state.Observe(plan, 4000, "Test", 25, False, spawn) = RespawnAction.None, "Wait for stable respawn coordinates")
            check(state.Observe(plan, 4400, "Test", 25, False, spawn) = RespawnAction.StartRoute, "Start only at the registered spawn")
        End Sub
        walk()
        check(state.Observe(plan, 4800, "Test", 40, False, spawn) = RespawnAction.AdvanceRoute, "Healthy matching character may take one return step")
        state.Arrived(5000)
        state.Observe(plan, 5400, "Test", 49, False, farm)
        state.Observe(plan, 5800, "Test", 60, False, farm)
        check(state.Phase = RespawnPhase.AwaitArrival, "Low HP cannot count as the first healthy arrival")
        state.Observe(plan, 6200, "Test", 60, False, farm)
        check(state.Phase = RespawnPhase.Monitoring, "Two healthy readings inside the farming area restore combat")
        state = New RespawnState()
        walk()
        state.Observe(plan, 5000, "Test", 0, False, spawn)
        check(state.Phase = RespawnPhase.Paused AndAlso state.Notice = "Died during return", "Second death leaves return paused")
        state = New RespawnState()
        dead()
        state.Observe(plan, 4000, "Test", 80, False, farm)
        state.Observe(plan, 4400, "Test", 80, False, farm)
        check(state.Phase = RespawnPhase.Paused AndAlso state.Notice.Contains("112 / 206"), "Unknown spawn reports coordinates without moving")
        state = New RespawnState()
        dead()
        state.Observe(plan, 4000, "Other", 65, False, spawn)
        check(state.Phase = RespawnPhase.Paused, "Character switch cancels recovery")
        state = New RespawnState()
        state.Observe(plan, 1000, "Test", 60, False, farm)
        state.Observe(plan, 1400, "", Nothing, False, Nothing)
        check(state.Phase = RespawnPhase.Monitoring, "A hidden HUD alone does not trigger death")
        state.Observe(plan, 1800, "Test", 60, True, Nothing)
        check(state.Observe(plan, 2200, "Test", 60, True, Nothing) = RespawnAction.None, "Positive HP prevents a respawn click")
        state.Observe(plan, 40000, "", Nothing, Nothing, Nothing)
        check(state.Phase = RespawnPhase.Paused, "Missing confirmation times out with combat paused")

        Using image As New Bitmap(160, 90)
            Using g = Graphics.FromImage(image)
                g.Clear(Color.Black)
                g.DrawString("Character defeated", SystemFonts.MessageBoxFont, Brushes.White, 2, 4)
                g.DrawString("Revive", SystemFonts.MessageBoxFont, Brushes.White, 63, 55)
            End Using
            plan.Message = PromptPattern.Learn(image, New Rectangle(0, 0, 145, 30))
            plan.Button = PromptPattern.Learn(image, New Rectangle(60, 50, 70, 28))
            check(plan.Ready(), "Distinct message and respawn-button patterns can arm the saved route")
            Dim frame As New GameTextReading With {.CapturedArea = New Rectangle(0, 0, 160, 90), .Pixels = New Integer(160 * 90 - 1) {}}
            For y = 0 To image.Height - 1
                For x = 0 To image.Width - 1
                    frame.Pixels(y * image.Width + x) = image.GetPixel(x, y).ToArgb()
                Next
            Next
            check(plan.Message.Matches(frame) AndAlso plan.Button.Matches(frame), "Calibrated prompt matches its captured labels")
            Array.Clear(frame.Pixels, 0, 160 * 30)
            check(Not plan.Message.Matches(frame) AndAlso plan.Button.Matches(frame), "A shared button alone cannot match a different dialog")
            Dim stored = System.Text.Json.JsonSerializer.Serialize(plan)
            Dim restored = System.Text.Json.JsonSerializer.Deserialize(Of RespawnPlan)(stored)
            check(restored.Ready() AndAlso restored.Route.SequenceEqual(plan.Route) AndAlso restored.Button.Matches(frame),
                  "Return route and learned button survive persistence")
        End Using
    End Sub
End Module
