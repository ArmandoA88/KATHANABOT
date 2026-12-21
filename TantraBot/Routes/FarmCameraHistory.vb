Imports System.IO
Imports System.Security.Cryptography
Imports System.Text.Json

' A completed walk can refine the scale of a fresh observation, never
' supply the starting direction. Limit each camera sector to five walks.
Friend NotInheritable Class FarmCameraHistory
    Private Const Tolerance As Double = Math.PI / 12
    Private Shared ReadOnly Gate As New Object()
    Private ReadOnly _file, _key As String
    Private _recent As New List(Of Reading)

    Private Class Reading
        Public Property Angle As Double = Double.NaN
        Public Property Scale As Double
        Public Property Samples As Integer
    End Class

    Private Class History
        Public Property RouteKey As String
        Public Property Walks As List(Of Reading)
    End Class

    Friend Sub New(folder As String, character As String, mapName As String, path As ReturnMap)
        If String.IsNullOrWhiteSpace(folder) OrElse Not KeyPresserSettings.IsCharacterName(character) OrElse
            String.IsNullOrWhiteSpace(mapName) OrElse path?.Route Is Nothing OrElse path.Route.Count < 2 Then Return
        Try
            Dim owner = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes({character, mapName})))
            Dim route = New With {.Owner = owner, .Points = path.Route, .Road = FarmRoadSteering.IsRoad(mapName, path)}
            _key = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(route)))
            _file = IO.Path.Combine(folder, "routes", "camera", owner & ".json")
            _recent = ReadCurrent()
        Catch ex As Exception When CacheError(ex)
            Diagnostics.Debug.WriteLine(ex.Message)
        End Try
    End Sub

    Private Shared Function CacheError(ex As Exception) As Boolean
        Return TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
            TypeOf ex Is JsonException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is ArgumentException
    End Function

    Private Function ReadCurrent() As List(Of Reading)
        Dim empty As New List(Of Reading)
        If Not File.Exists(_file) Then Return empty
        Try
            Using stream = File.OpenRead(_file)
                If stream.Length > 16384 Then Return empty
                Dim data = JsonSerializer.Deserialize(Of History)(stream)
                If data Is Nothing OrElse data.RouteKey <> _key OrElse data.Walks Is Nothing OrElse data.Walks.Count > 120 Then Return empty
                For Each r In data.Walks
                    If r Is Nothing OrElse Not Double.IsFinite(r.Angle) OrElse r.Angle < 0 OrElse r.Angle >= Math.Tau OrElse
                        r.Samples < 2 OrElse r.Scale < FarmCameraGuide.MinimumScale OrElse r.Scale > 1.65 Then Return empty
                Next
                Return data.Walks
            End Using
        Catch ex As Exception When CacheError(ex)
            Return empty
        End Try
    End Function

    Friend Function VerifiedScale(angle As Double, scale As Double) As Double?
        If Not Double.IsFinite(angle) OrElse Not Double.IsFinite(scale) OrElse scale < FarmCameraGuide.MinimumScale OrElse scale > 1.65 Then Return Nothing
        Dim matches = _recent.Where(Function(r) Math.Abs(Math.IEEERemainder(angle - r.Angle, Math.Tau)) <= Tolerance AndAlso
            Math.Max(scale, r.Scale) <= 1.2 * Math.Min(scale, r.Scale)).Take(5).Select(Function(r) r.Scale).Order().ToArray()
        If matches.Length = 0 Then Return Nothing
        Return (matches((matches.Length - 1) \ 2) + matches(matches.Length \ 2)) / 2
    End Function

    Friend Sub RecordSuccess(angle As Double, scale As Double, samples As Integer)
        If _file Is Nothing OrElse samples < 2 OrElse Not Double.IsFinite(angle) OrElse
            Not Double.IsFinite(scale) OrElse scale < FarmCameraGuide.MinimumScale OrElse scale > 1.65 Then Return
        angle = ((angle Mod Math.Tau) + Math.Tau) Mod Math.Tau
        SyncLock Gate
            Dim temp = _file & "." & Guid.NewGuid().ToString("N") & ".tmp"
            Try
                Dim recent = ReadCurrent()
                recent.Insert(0, New Reading With {.Angle = angle, .Scale = scale, .Samples = samples})
                Dim bins(23) As Integer
                Dim kept As New List(Of Reading)
                For Each r In recent
                    Dim bin = CInt(r.Angle / Tolerance) Mod 24
                    If bins(bin) >= 5 Then Continue For
                    kept.Add(r)
                    bins(bin) += 1
                Next
                Directory.CreateDirectory(Path.GetDirectoryName(_file))
                Try
                    File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(New History With {.RouteKey = _key, .Walks = kept}))
                    File.Move(temp, _file, overwrite:=True)
                    _recent = kept
                Finally
                    If File.Exists(temp) Then File.Delete(temp)
                End Try
            Catch ex As Exception When CacheError(ex)
                Diagnostics.Debug.WriteLine(ex.Message)
            End Try
        End SyncLock
    End Sub
End Class
