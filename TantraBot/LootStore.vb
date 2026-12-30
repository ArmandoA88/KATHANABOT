Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Globalization

' Separated from account settings, profile exports, and the resettable session log.
Friend NotInheritable Class LootStore
    Private ReadOnly _folder As String
    Private ReadOnly _settings As String
    Private ReadOnly _outbox As New Queue(Of LootEntry)
    Private _writer As Task = Task.CompletedTask
    Private _failure As String = ""
    Private _retryAt As Long
    Private ReadOnly _clearedDays As New Dictionary(Of Date, DateTimeOffset)
    Private _clearedAll As DateTimeOffset
    Private Shared ReadOnly Options As New JsonSerializerOptions With {.IgnoreReadOnlyProperties = True}
    Private _pickupVersion, _dropVersion As Long

    Friend Function Version(dropped As Boolean) As Long
        Return If(dropped, _dropVersion, _pickupVersion)
    End Function

    Private Sub MarkChanged(dropped As Boolean)
        If dropped Then
            _dropVersion += 1
        Else
            _pickupVersion += 1
        End If
    End Sub

    Friend ReadOnly Property Failure As String
        Get
            SyncLock _outbox
                Return _failure
            End SyncLock
        End Get
    End Property

    Friend Sub New(settingsPath As String)
        _folder = Path.Combine(Path.GetDirectoryName(settingsPath), "ValuableLoot")
        _settings = Path.Combine(_folder, "watchlist.json")
    End Sub

    Friend Function Load() As LootOptions
        If Not File.Exists(_settings) Then Return New LootOptions()
        Dim config = JsonSerializer.Deserialize(Of LootOptions)(File.ReadAllText(_settings), Options)
        If config Is Nothing Then Throw New InvalidDataException("The watchlist is empty.")
        Dim issue = config.Validate()
        If issue IsNot Nothing Then Throw New InvalidDataException(issue)
        Return config
    End Function

    Friend Sub Save(config As LootOptions)
        Dim issue = config.Validate()
        If issue IsNot Nothing Then Throw New InvalidDataException(issue)
        Directory.CreateDirectory(_folder)
        Dim temp = _settings & "." & Guid.NewGuid().ToString("N") & ".tmp"
        Try
            File.WriteAllText(temp, JsonSerializer.Serialize(config, Options))
            File.Move(temp, _settings, True)
        Finally
            If File.Exists(temp) Then File.Delete(temp)
        End Try
    End Sub

    Private Function HistoryFolder(dropped As Boolean) As String
        Return If(dropped, Path.Combine(_folder, "Dropped"), _folder)
    End Function

    Private Function DailyPath(day As DateTime, dropped As Boolean) As String
        Return Path.Combine(HistoryFolder(dropped), day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) & ".jsonl")
    End Function

    Friend Sub RecordDrop(slot As Long, owner As String, item As String, result As BagDropResult)
        If result <> BagDropResult.Removed Then Return
        Record(New LootEntry With {.Slot = slot, .Character = owner, .Item = item,
            .Quantity = 1, .Verified = 1, .Dropped = True})
    End Sub

    Friend Sub Record(entry As LootEntry, Optional isNew As Boolean = True)
        SyncLock _outbox
            ' A late inventory confirmation must not recreate an entry cleared by the user.
            If Not isNew AndAlso (entry.Acquired <= _clearedAll OrElse entry.Acquired <= _clearedDays.GetValueOrDefault(entry.Acquired.Date)) Then Return
            _outbox.Enqueue(entry.Snapshot())
            MarkChanged(entry.Dropped)
        End SyncLock
        Pump()
    End Sub

    Friend Sub Pump(Optional force As Boolean = False)
        SyncLock _outbox
            If _outbox.Count = 0 OrElse Not _writer.IsCompleted OrElse (Not force AndAlso Environment.TickCount64 < _retryAt) Then Return
            _writer = Task.Run(AddressOf Drain)
        End SyncLock
    End Sub

    Private Sub Drain()
        Try
            Do
                Dim entry As LootEntry
                SyncLock _outbox
                    If _outbox.Count = 0 Then Return
                    entry = _outbox.Peek()
                End SyncLock
                ' A later verification is a revision of the same ID on the pickup's original local day.
                Dim data = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(entry, Options) & vbLf)
                Directory.CreateDirectory(HistoryFolder(entry.Dropped))
                Using stream As New FileStream(DailyPath(entry.Acquired.Date, entry.Dropped), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read)
                    If stream.Length > 0 Then
                        stream.Position = stream.Length - 1
                        If stream.ReadByte() <> 10 Then stream.WriteByte(10)
                    End If
                    stream.Write(data)
                    stream.Flush(True)
                End Using
                SyncLock _outbox
                    _outbox.Dequeue()
                    _failure = ""
                End SyncLock
            Loop
        Catch ex As Exception
            SyncLock _outbox
                _failure = "Loot history pending. Retrying save. " & ex.Message
                _retryAt = Environment.TickCount64 + 10000
            End SyncLock
        End Try
    End Sub

    Friend Sub Flush()
        _writer.GetAwaiter().GetResult()
        Pump(True)
        _writer.GetAwaiter().GetResult()
    End Sub

    ' Called on the same UI thread as Record. Finish any outstanding appends before
    ' removing the selected daily files. Never delete settings or unrelated files.
    Friend Sub ClearHistory(day As Date?, Optional dropped As Boolean = False)
        Flush()
        SyncLock _outbox
            If _outbox.Count > 0 Then Throw New IOException("Wait for pending records to finish saving and try again.")
            Dim folder = HistoryFolder(dropped)
            ' Only pickups can have late revisions. Clearing drops must not suppress those.
            Dim cutoff = DateTimeOffset.Now
            MarkChanged(dropped)
            If day.HasValue Then
                If Directory.Exists(folder) Then File.Delete(DailyPath(day.Value.Date, dropped))
                If Not dropped Then _clearedDays(day.Value.Date) = cutoff
            ElseIf Directory.Exists(folder) Then
                For Each fileName In Directory.GetFiles(folder, "*.jsonl", SearchOption.TopDirectoryOnly)
                    Dim stamp As Date
                    If Not DateTime.TryParseExact(Path.GetFileNameWithoutExtension(fileName), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                                   DateTimeStyles.None, stamp) Then Continue For
                    File.Delete(fileName)
                    If Not dropped Then _clearedDays(stamp) = cutoff
                Next
                If Not dropped Then
                    _clearedAll = cutoff
                    _clearedDays.Clear()
                End If
            End If
        End SyncLock
    End Sub

    Friend Function ReadDay(day As DateTime, ByRef damaged As Integer, Optional dropped As Boolean = False) As LootEntry()
        Dim rows As New Dictionary(Of Guid, LootEntry)
        Dim pending As LootEntry()
        SyncLock _outbox
            pending = _outbox.ToArray()
        End SyncLock
        Dim fileName = DailyPath(day, dropped)
        damaged = 0
        If File.Exists(fileName) Then
            Using stream As New FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete),
                  reader As New StreamReader(stream)
                While Not reader.EndOfStream
                    Try
                        Dim row = JsonSerializer.Deserialize(Of LootEntry)(reader.ReadLine(), Options)
                        If row Is Nothing OrElse row.Dropped <> dropped OrElse row.Id = Guid.Empty OrElse row.Quantity < 1 OrElse
                            String.IsNullOrWhiteSpace(row.Item) OrElse String.IsNullOrWhiteSpace(row.Character) Then
                            damaged += 1
                        Else
                            rows(row.Id) = row
                        End If
                    Catch ex As JsonException
                        damaged += 1
                    End Try
                End While
            End Using
        End If
        For Each row In pending
            If row.Dropped = dropped AndAlso row.Acquired.Date = day.Date Then rows(row.Id) = row
        Next
        Return rows.Values.OrderByDescending(Function(entry) entry.Acquired).ToArray()
    End Function

    Private Shared Function Quote(value As String) As String
        If value.Length > 0 AndAlso "=+-@".Contains(value.TrimStart().FirstOrDefault()) Then value = "'" & value
        Return """" & value.Replace("""", """""") & """"
    End Function

    Friend Shared Sub Export(path As String, entries As IEnumerable(Of LootEntry))
        Using writer As New StreamWriter(path, False, New UTF8Encoding(True))
            writer.WriteLine("Local time,Game,Character,Item,Quantity,Upgrade,Status,Verified units")
            For Each entry In entries
                writer.WriteLine(String.Join(",", entry.Acquired.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
                    entry.Slot.ToString(), Quote(entry.Character), Quote(entry.Item), entry.Quantity.ToString(),
                    If(entry.Upgrade > 0, entry.Upgrade.ToString(CultureInfo.InvariantCulture), ""),
                    Quote(entry.Evidence), entry.Verified.ToString()))
            Next
        End Using
    End Sub
End Class
