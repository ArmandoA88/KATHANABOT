Imports System.IO
Imports System.Text.Json
Imports System.Text.Json.Serialization
Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class FarmRouteStore
    ' A workspace has one route per map. Only the landmark, path and
    ' arrival areas travel between characters. Never store a live identity.
    Partial Friend NotInheritable Class SharedRoutes
        Private ReadOnly _folder As String
        Private ReadOnly _maps As New Dictionary(Of String, ReturnMap)(StringComparer.OrdinalIgnoreCase)
        Friend Event Changed(source As FarmRouteStore, name As String)

        Private Class MapFile
            <JsonRequired> Public Property Version As Integer = 3
            <JsonRequired> Public Property Map As String
            <JsonRequired> Public Property UseRoad As Boolean
            Public Property Landmark As PromptPattern
            <JsonRequired> Public Property Route As List(Of MapPoint)
            <JsonRequired> Public Property HasManualGaps As Boolean
            <JsonRequired> Public Property SpawnRadius As Integer
            <JsonRequired> Public Property FarmRadius As Integer

            Friend Function Definition() As ReturnMap
                Return New ReturnMap With {.Landmark = Landmark, .Route = Route.ToList(),
                    .HasManualGaps = HasManualGaps, .SpawnRadius = SpawnRadius, .FarmRadius = FarmRadius,
                    .RoadOwner = If(UseRoad, FarmRoadSteering.SharedRoad, Nothing)}
            End Function
        End Class

        Friend Sub New(gamesFolder As String)
            _folder = Path.Combine(gamesFolder, "routes", "shared")
            Seed(RespawnPlan.BuiltInMap, AddressOf MandaraRoute.Create)
            Seed(RespawnPlan.JinaMap, AddressOf JinaRoute.Create)
            Seed(ShambalaRoute.MapName, AddressOf ShambalaRoute.Create)
            Dim files As String()
            Try
                files = Directory.GetFiles(_folder, "route-*.json")
            Catch ex As Exception When FileError(ex)
                ' Keep each unavailable road marked as such. The other
                ' controls can still start if the folder is inaccessible.
                Return
            End Try
            For Each fileName In files
                Dim key = Path.GetFileNameWithoutExtension(fileName).Substring("route-".Length)
                Dim name = Uri.UnescapeDataString(key)
                Try
                    Dim data = JsonSerializer.Deserialize(Of MapFile)(File.ReadAllText(fileName))
                    If data Is Nothing OrElse data.Version < 1 OrElse data.Version > 3 OrElse data.Route Is Nothing OrElse
                        Not String.Equals(FileKey(data.Map), key, StringComparison.Ordinal) Then Throw New InvalidDataException()
                    Dim item = data.Definition()
                    Validate(data.Map, item)
                    If data.UseRoad AndAlso (Not FarmRoadSteering.IsRoad(data.Map, item) OrElse Not item.HasRoute(data.Map)) Then Throw New InvalidDataException()
                    ' Upgrade the old shared road default without rewriting a user's file on load.
                    ' Later edits keep the user's explicit radius choices.
                    If data.Version = 1 AndAlso data.UseRoad AndAlso item.FarmRadius = 2 AndAlso
                        RespawnPlan.Distance(item.Route.First(), item.Route.Last()) > item.SpawnRadius + ReturnMap.DefaultFarmRadius Then
                        item.FarmRadius = ReturnMap.DefaultFarmRadius
                    End If
                    ' Adopt the wider start area for existing shared roads and custom walks.
                    ' Saving in version 3 preserves any smaller value the user sets later.
                    If data.Version < 3 Then
                        Dim upgraded = item.MaxSpawnRadius(data.Map)
                        If upgraded <> item.SpawnRadius Then
                            item.PreviousSpawnRadius = item.SpawnRadius
                            item.SpawnRadius = upgraded
                        End If
                    End If
                    _maps(data.Map) = item
                Catch ex As Exception When FileError(ex)
                    ' A damaged shared file cannot silently select an old private path.
                    If Not String.IsNullOrWhiteSpace(name) Then _maps(name) = Nothing
                End Try
            Next
        End Sub

        Private Function MapPath(name As String) As String
            Return Path.Combine(_folder, "route-" & FileKey(name) & ".json")
        End Function

        Private Sub Seed(name As String, factory As Func(Of ReturnMap))
            _maps(name) = Nothing
            If File.Exists(MapPath(name)) Then Return
            Try
                Directory.CreateDirectory(_folder)
                Save(Nothing, name, factory())
            Catch ex As Exception When FileError(ex)
                ' A failed first write must not prevent loading sibling maps.
                ' ApplySharedRoute reports any missing file on the route tab.
            End Try
        End Sub

        Friend ReadOnly Property Names As IEnumerable(Of String)
            Get
                Return _maps.Keys
            End Get
        End Property

        Friend Function Read(name As String) As ReturnMap
            Dim item = _maps.GetValueOrDefault(name)
            If item Is Nothing Then Return Nothing
            Dim result = item.Copy()
            result.Route = item.Route.ToList()
            Return result
        End Function

        Friend Sub Save(source As FarmRouteStore, name As String, item As ReturnMap)
            Validate(name, item)
            Dim data As New MapFile With {.Map = name, .UseRoad = FarmRoadSteering.IsRoad(name, item),
                .Landmark = item.Landmark, .Route = item.Route, .HasManualGaps = item.HasManualGaps,
                .SpawnRadius = item.SpawnRadius, .FarmRadius = item.FarmRadius}
            WriteFile(MapPath(name), JsonSerializer.Serialize(data, Options), replaceExisting:=source IsNot Nothing)
            _maps(name) = data.Definition()
            RaiseEvent Changed(source, name)
        End Sub
    End Class

    Private Class MapPreferences
        <JsonRequired> Public Property ResumeHp As Integer
        <JsonRequired> Public Property UseWasd As Boolean
    End Class

    Private Function PreferencesPath(name As String) As String
        Return Path.Combine(_folder, "preferences-" & FileKey(name) & ".json")
    End Function

    Friend Sub SavePreferences(plan As RespawnPlan, name As String)
        Dim item = plan.ForMap(name)
        Dim prefs As New MapPreferences With {.ResumeHp = item.ResumeHp.GetValueOrDefault(plan.ResumeHp),
                                              .UseWasd = item.UseWasd.GetValueOrDefault(_defaultWasd)}
        EnsureAccountFolder(plan, False)
        Dim fileName = PreferencesPath(name)
        WriteFile(fileName, JsonSerializer.Serialize(prefs, Options))
        Warnings.Remove(Path.GetFileName(fileName))
    End Sub

    Friend Sub ApplySharedRoute(plan As RespawnPlan, library As SharedRoutes, name As String)
        Dim previousName = plan.OtherMaps.Keys.FirstOrDefault(Function(key) String.Equals(key, name, StringComparison.OrdinalIgnoreCase))
        Dim local = plan.ForMap(If(previousName, name))
        If previousName IsNot Nothing AndAlso previousName <> name Then plan.OtherMaps.Remove(previousName)
        Dim item = library.Read(name)
        If item Is Nothing Then
            If name = RespawnPlan.BuiltInMap Then
                plan.SetMap(name, New ReturnMap())
            Else
                plan.OtherMaps.Remove(name)
            End If
            Warnings.Add("shared/route-" & name & ".json")
            Return
        End If
        ' Existing per-slot files remain intact, including their HP and
        ' input choices. Later preference edits never copy a route.
        item.ResumeHp = local?.ResumeHp
        item.UseWasd = local?.UseWasd
        Dim fileName = PreferencesPath(name)
        If File.Exists(fileName) Then
            Try
                Dim prefs = JsonSerializer.Deserialize(Of MapPreferences)(File.ReadAllText(fileName))
                If prefs Is Nothing OrElse prefs.ResumeHp < 1 OrElse prefs.ResumeHp > 100 Then Throw New InvalidDataException()
                item.ResumeHp = prefs.ResumeHp
                item.UseWasd = prefs.UseWasd
            Catch ex As Exception When FileError(ex)
                Warnings.Add(Path.GetFileName(fileName))
            End Try
        End If
        plan.SetMap(name, item)
    End Sub
End Class
