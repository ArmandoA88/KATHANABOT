Imports System.Security.Cryptography

' A random number belongs to the observed event. OCR retries, price skips and
' temporary unreadability never reroll it. Five seconds of clear absence do.
Public NotInheritable Class RaffleBettingNumberChoice
    Private ReadOnly _gate As New RaffleBettingGate()
    Private _number As Integer

    Public ReadOnly Property CurrentNumber As Integer
        Get
            Return _number
        End Get
    End Property

    Public Sub Observe(eventVisible As Boolean, readable As Boolean, now As DateTimeOffset)
        Dim wasLatched = _gate.IsLatched
        _gate.Observe(eventVisible, readable, now)
        If wasLatched AndAlso Not _gate.IsLatched Then _number = 0
    End Sub

    Public Function Choose(numbers As IEnumerable(Of Integer), randomEnabled As Boolean, fixedNumber As Integer, now As DateTimeOffset, Optional chooseIndex As Func(Of Integer, Integer) = Nothing) As Integer
        If Not randomEnabled Then Return fixedNumber
        If _number > 0 Then Return _number
        Dim available = If(numbers, Enumerable.Empty(Of Integer)()).Where(Function(number) number >= 1 AndAlso number <= 100).Distinct().OrderBy(Function(number) number).ToArray()
        If available.Length = 0 Then Return 0
        Dim index = If(chooseIndex Is Nothing, RandomNumberGenerator.GetInt32(available.Length), chooseIndex(available.Length))
        If index < 0 OrElse index >= available.Length Then Throw New ArgumentOutOfRangeException(NameOf(chooseIndex))
        _number = available(index)
        _gate.Observe(True, True, now)
        _gate.TryLatch()
        Return _number
    End Function
End Class
