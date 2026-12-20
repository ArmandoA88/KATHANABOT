Imports System.IO
Imports System.Text.Json
Imports MapPoint = System.Drawing.Point

' A hint is a short displacement on one walking leg. Never persist a client's
' screen coordinates, camera angle, identity, or a modification to the route.
Friend NotInheritable Class RoadDetour
    Public Property LegStart As Integer
    Public Property LegEnd As Integer
    Public Property Origin As MapPoint
    Public Property Via As MapPoint
    Public Property Expires As DateTime

    Friend Function SameArea(other As RoadDetour) As Boolean
        Return LegStart = other.LegStart AndAlso LegEnd = other.LegEnd AndAlso
            RespawnPlan.Distance(Origin, other.Origin) <= 2
    End Function
End Class

Partial Friend NotInheritable Class FarmRouteStore
    Friend NotInheritable Class RoadDetourStore
        Private Const Limit As Integer = 32
        Private Shared ReadOnly Gate As New Object()
        Private ReadOnly _file As String
        Friend ReadOnly Known As List(Of RoadDetour)

        Friend Sub New(gamesFolder As String, map As String, road As MapPoint())
            Dim data = JsonSerializer.SerializeToUtf8Bytes(road, Options)
            Dim key = Convert.ToHexString(Security.Cryptography.SHA256.HashData(data))
            _file = Path.Combine(gamesFolder, "routes", "shared", "detours-" & FileKey(map) & "-" & key & ".json")
            Known = ReadCurrent()
        End Sub

        Private Function ReadCurrent() As List(Of RoadDetour)
            Try
                If File.Exists(_file) AndAlso New FileInfo(_file).Length <= 65536 Then
                    Dim entries = JsonSerializer.Deserialize(Of List(Of RoadDetour))(File.ReadAllText(_file), Options)
                    If entries IsNot Nothing Then
                        Dim now = Date.UtcNow
                        Return entries.Where(Function(e) e IsNot Nothing AndAlso e.Expires > now AndAlso e.Expires <= now.AddDays(7) AndAlso
                            ValidPoint(e.Origin) AndAlso ValidPoint(e.Via)).Take(Limit).ToList()
                    End If
                End If
            Catch ex As Exception When FileError(ex)
                Diagnostics.Debug.WriteLine(ex.Message)
            End Try
            Return New List(Of RoadDetour)
        End Function

        Private Shared Function ValidPoint(p As MapPoint) As Boolean
            Return p.X >= 0 AndAlso p.Y >= 0 AndAlso p.X <= 8191 AndAlso p.Y <= 8191
        End Function

        Friend Sub Update(verified As IEnumerable(Of RoadDetour), Optional rejected As RoadDetour = Nothing)
            ' Several characters may finish while another one is still walking.
            ' Merge on disk under the same lock instead of replacing newer hints.
            SyncLock Gate
                Try
                    Dim entries = ReadCurrent()
                    If rejected IsNot Nothing Then
                        Known.Remove(rejected)
                        If entries.RemoveAll(Function(e) e.SameArea(rejected) AndAlso e.Via = rejected.Via AndAlso
                            e.Expires = rejected.Expires) = 0 Then Return
                    End If
                    For Each item In verified
                        entries.RemoveAll(Function(e) e.SameArea(item))
                        item.Expires = Date.UtcNow.AddDays(7)
                        entries.Insert(0, item)
                    Next
                    Directory.CreateDirectory(Path.GetDirectoryName(_file))
                    WriteFile(_file, JsonSerializer.Serialize(entries.Take(Limit), Options))
                Catch ex As Exception When FileError(ex)
                    ' A locked cache must not interrupt movement or hold combat.
                    Diagnostics.Debug.WriteLine(ex.Message)
                End Try
            End SyncLock
        End Sub
    End Class
End Class
