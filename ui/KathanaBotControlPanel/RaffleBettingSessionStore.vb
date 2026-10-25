Imports System.IO
Imports System.Text.Json
Imports System.Text.Json.Serialization

' Spending and consumed opportunities deliberately live outside character profiles.
Public Class RaffleBettingSessionRecord
    <JsonRequired> Public Property Ledger As New RaffleBettingLedger()
    <JsonRequired> Public Property Latched As Boolean
End Class

Public Class RaffleBettingSession
    <JsonRequired> Public Property Version As Integer = 1
    <JsonRequired> Public Property Raffle As New RaffleBettingSessionRecord()
    <JsonRequired> Public Property RegularBet As New RaffleBettingSessionRecord()
End Class

Public NotInheritable Class RaffleBettingSessionStore
    Private Sub New()
    End Sub

    Public Shared Function Load(path As String) As RaffleBettingSession
        If Not File.Exists(path) Then Return New RaffleBettingSession()
        Dim state = JsonSerializer.Deserialize(Of RaffleBettingSession)(File.ReadAllText(path))
        If state Is Nothing OrElse state.Version <> 1 OrElse state.Raffle Is Nothing OrElse state.RegularBet Is Nothing Then Throw New InvalidDataException("Invalid spending ledger. Inspect it or explicitly reset spending while both workflows are OFF.")
        For Each record In {state.Raffle, state.RegularBet}
            If record.Ledger Is Nothing OrElse record.Ledger.Spent < 0 OrElse record.Ledger.Entries < 0 Then Throw New InvalidDataException("Invalid spending ledger totals.")
            If record.Ledger.ItemSpent Is Nothing OrElse record.Ledger.ItemSpent.Any(Function(item) item.Value < 0 OrElse Not RaffleBettingRules.IsItemName(item.Key) OrElse RaffleBettingRules.NormalizeWords(item.Key) <> item.Key) Then Throw New InvalidDataException("Invalid item spending ledger totals.")
        Next
        Return state
    End Function

    Public Shared Sub Save(path As String, state As RaffleBettingSession)
        If state Is Nothing Then Throw New ArgumentNullException(NameOf(state))
        Dim parent = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))
        Directory.CreateDirectory(parent)
        Dim temporary = path & ".pending"
        Dim data = JsonSerializer.SerializeToUtf8Bytes(state)
        Try
            Using output As New FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)
                output.Write(data)
                output.Flush(True)
            End Using
            File.Move(temporary, path, True)
        Finally
            If File.Exists(temporary) Then File.Delete(temporary)
        End Try
    End Sub
End Class
