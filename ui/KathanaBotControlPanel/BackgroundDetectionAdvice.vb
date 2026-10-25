Public NotInheritable Class BackgroundDetectionAdvice
    Public Const EnglishHint As String = "Background mode is ON. Turn Background mode OFF in Combat Full, restore and select the game window, then try again. If the game is closed or crashed, reopen it first."
    Public Const SpanishHint As String = "El modo Background está ACTIVADO. Desactívalo en Combat Full, restaura y selecciona la ventana del juego y vuelve a intentarlo. Si el juego se cerró o falló, ábrelo primero."
    Public Const TagalogHint As String = "Naka-ON ang Background mode. I-OFF ito sa Combat Full, ibalik at piliin ang window ng laro, at subukan muli. Kung nagsara o nag-crash ang laro, buksan muna ito."

    Private Sub New()
    End Sub

    Public Shared Function IsDetectionFailure(message As String) As Boolean
        Dim value = If(message, "")
        Return {"window not found", "window was not found", "cannot detect", "could not detect", "cannot be detected", "unable to capture",
            "capture failed", "unable to read game client size", "capture is unavailable"}.
            Any(Function(phrase) value.IndexOf(phrase, StringComparison.OrdinalIgnoreCase) >= 0)
    End Function

    Public Shared Function AppendTo(message As String, backgroundEnabled As Boolean) As String
        Dim value = If(message, "")
        If Not backgroundEnabled OrElse Not IsDetectionFailure(value) OrElse value.Contains(EnglishHint, StringComparison.Ordinal) Then Return value
        Return value & " " & EnglishHint
    End Function

    Public Shared Function LocalizedText() As String
        Return "EN: " & EnglishHint & Environment.NewLine & "ES: " & SpanishHint & Environment.NewLine & "TL: " & TagalogHint
    End Function
End Class
