Imports System.Threading

Public Structure BuffWatchCastResult
    Public Property AnyKeySent As Boolean
    Public Property RecastSent As Boolean
End Structure

Public NotInheritable Class BuffWatchSequence
    Public Shared Function SendRecast(send As Func(Of String, Boolean), allowed As Func(Of Boolean), keyName As String,
        selfTarget As Boolean, token As CancellationToken, Optional beginRecast As Func(Of IDisposable) = Nothing) As BuffWatchCastResult
        Dim result As New BuffWatchCastResult
        SyncLock WindowsInput.SequenceLock
            If token.IsCancellationRequested OrElse Not allowed() Then Return result
            Using recastScope = beginRecast?.Invoke()
                If token.IsCancellationRequested OrElse Not allowed() Then Return result
                If selfTarget Then
                    If Not send("`") Then Return result
                    result.AnyKeySent = True
                    If token.WaitHandle.WaitOne(35) OrElse Not allowed() Then Return result
                End If
                If token.IsCancellationRequested OrElse Not allowed() Then Return result
                result.RecastSent = send(keyName)
                result.AnyKeySent = result.AnyKeySent OrElse result.RecastSent
            End Using
        End SyncLock
        Return result
    End Function
End Class
