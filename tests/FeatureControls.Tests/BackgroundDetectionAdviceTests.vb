Imports System.Reflection
Imports System.Runtime.CompilerServices

Friend Module BackgroundDetectionAdviceTests
    Public Sub Run()
        For Each failure In {"Game window not found.", "Game window was not found for 60 seconds.", "Unable to capture game client.", "Unable to read game client size.", "Capture failed.", "The game cannot be detected."}
            Check(BackgroundDetectionAdvice.IsDetectionFailure(failure), "Detection failure was not classified: " & failure)
            Dim withHint = BackgroundDetectionAdvice.AppendTo(failure, True)
            Check(withHint.StartsWith(failure) AndAlso withHint.Contains("Turn Background mode OFF"), "Background detection error lost its troubleshooting instruction")
            Check(BackgroundDetectionAdvice.AppendTo(withHint, True) = withHint, "Repeated statuses duplicated the instruction")
            Check(BackgroundDetectionAdvice.AppendTo(failure, False) = failure, "Foreground error incorrectly recommends switching off an inactive mode")
        Next
        Check(BackgroundDetectionAdvice.AppendTo("Running normally.", True) = "Running normally.", "Healthy state displayed detection advice")
        Check(BackgroundDetectionAdvice.AppendTo(Nothing, True) = "", "Empty error displayed detection advice")
        Dim localized = BackgroundDetectionAdvice.LocalizedText()
        Check(localized.Contains("EN:") AndAlso localized.Contains("ES:") AndAlso localized.Contains("TL:"), "Detection advice must include all three languages")

        Dim owner = RuntimeHelpers.GetUninitializedObject(GetType(Form1))
        Dim flags = BindingFlags.Instance Or BindingFlags.NonPublic
        Dim enabledField = GetType(Form1).GetField("_backgroundModeEnabled", flags)
        Using advice As New Label()
            GetType(Form1).GetField("lblBackgroundDetectionAdvice", flags).SetValue(owner, advice)
            Dim update = GetType(Form1).GetMethod("UpdateBackgroundDetectionAdvice", flags)
            enabledField.SetValue(owner, True)
            update.Invoke(owner, {New BotStatus With {.Running = True, .WindowFound = False}})
            Check(advice.Visible, "Background missing window must display the inline advice immediately")
            update.Invoke(owner, {New BotStatus With {.Running = True, .WindowFound = True, .ErrorMessage = "Unable to capture game client."}})
            Check(advice.Visible, "Background capture failure must display advice")
            update.Invoke(owner, {New BotStatus With {.Running = True, .WindowFound = True}})
            Check(Not advice.Visible, "Recovered capture must hide the advice")
            update.Invoke(owner, {New BotStatus With {.Running = False, .WindowFound = False}})
            Check(Not advice.Visible, "Stopped engines must not display the detection error")
            enabledField.SetValue(owner, False)
            update.Invoke(owner, {New BotStatus With {.Running = True, .WindowFound = False}})
            Check(Not advice.Visible, "Foreground mode must hide Background troubleshooting")
        End Using
        Console.WriteLine("PASS background detection advice: classified failures, mode gating, recovery, duplicate suppression and three languages (owned UI only).")
    End Sub

    Private Sub Check(condition As Boolean, message As String)
        If Not condition Then Throw New InvalidOperationException(message)
    End Sub
End Module
