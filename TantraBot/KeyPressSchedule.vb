Imports System.Linq

' Uses monotonic elapsed time supplied by the caller, so clock changes do not affect intervals.
Public Class KeyPressSchedule
    Private Class ScheduledKey
        Public Property Key As String
        Public Property IntervalSeconds As Decimal
        Public Property IntervalMilliseconds As Long
        Public Property NextDue As Long
    End Class

    Private _keys As New List(Of ScheduledKey)

    Public Sub New(rules As IEnumerable(Of KeyPresserRule), nowMilliseconds As Long)
        UpdateRules(rules, nowMilliseconds)
    End Sub

    Public Sub UpdateRules(rules As IEnumerable(Of KeyPresserRule), nowMilliseconds As Long)
        If rules Is Nothing Then Throw New ArgumentNullException(NameOf(rules))
        Dim previous = _keys.ToDictionary(Function(item) item.Key, StringComparer.Ordinal)
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        Dim updated As New List(Of ScheduledKey)

        For Each rule In rules
            If rule Is Nothing Then Throw New ArgumentException("A repeating key rule cannot be null.", NameOf(rules))
            If Not rule.Enabled Then Continue For
            If Not KeyPresserSettings.SupportedKeys.Contains(rule.Key) OrElse
                rule.IntervalSeconds < 0.1D OrElse rule.IntervalSeconds > 86400D Then
                Throw New ArgumentException("Choose a supported key and an interval from 0.1 to 86400 seconds.", NameOf(rules))
            End If
            If Not seen.Add(rule.Key) Then
                Throw New ArgumentException("Each enabled repeating key may appear only once.", NameOf(rules))
            End If

            Dim milliseconds = CLng(rule.IntervalSeconds * 1000D)
            Dim old As ScheduledKey = Nothing
            Dim deadline As Long
            If previous.TryGetValue(rule.Key, old) AndAlso old.IntervalSeconds = rule.IntervalSeconds Then
                deadline = old.NextDue
            Else
                ' A changed/new interval starts with a full delay, never an immediate burst.
                deadline = nowMilliseconds + milliseconds
            End If
            updated.Add(New ScheduledKey With {
                .Key = rule.Key,
                .IntervalSeconds = rule.IntervalSeconds,
                .IntervalMilliseconds = milliseconds,
                .NextDue = deadline
            })
        Next

        ' Commit only after enumeration and validation succeed for every active rule.
        _keys = updated
    End Sub

    Public Sub Reset(nowMilliseconds As Long)
        For Each item In _keys
            item.NextDue = nowMilliseconds + item.IntervalMilliseconds
        Next
    End Sub

    Friend Function IsScheduled(key As String) As Boolean
        Return _keys.Any(Function(entry) entry.Key = key)
    End Function

    Public Function NextDueKey(nowMilliseconds As Long, Optional paused As String() = Nothing) As String
        Dim item = _keys.Where(Function(key) key.NextDue <= nowMilliseconds AndAlso (paused Is Nothing OrElse Not paused.Contains(key.Key))).
            OrderBy(Function(key) key.NextDue).FirstOrDefault()
        Return If(item Is Nothing, Nothing, item.Key)
    End Function

    Public Sub RecordPress(key As String, nowMilliseconds As Long)
        Dim item = _keys.Single(Function(entry) entry.Key = key)
        ' Schedule from the actual press: missed time never creates catch-up bursts.
        item.NextDue = nowMilliseconds + item.IntervalMilliseconds
    End Sub
End Class
