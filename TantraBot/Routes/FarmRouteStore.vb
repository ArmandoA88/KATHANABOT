Imports System.IO
Imports System.Text.Json
Imports System.Text.Json.Serialization
Imports MapPoint = System.Drawing.Point

' One folder per launcher slot. Enumerate the actual files, never an index
' whose corruption could make every map disappear. Only import a combined
' profile before the folder exists. Legacy files remain untouched for rollback.
Partial Friend NotInheritable Class FarmRouteStore
    Private ReadOnly _legacy As String
    Private ReadOnly _manualLegacy As String
    Private ReadOnly _folder As String
    Private _defaultWasd As Boolean
    Private Const SettingsFile As String = "settings.json"
    Private Shared ReadOnly Options As New JsonSerializerOptions With {.IgnoreReadOnlyProperties = True}
    Friend ReadOnly Warnings As New List(Of String)
    Friend Property InitialMap As String = RespawnPlan.BuiltInMap
    Friend ReadOnly Property DefaultWasd As Boolean
        Get
            Return _defaultWasd
        End Get
    End Property

    Private Class AccountSettings
        Public Property Version As Integer = 1
        Public Property Enabled As Boolean
        Public Property RecordAfterRespawn As Boolean = True
        Public Property Message As PromptPattern
        Public Property Button As PromptPattern
        Public Property ResumeHp As Integer = 50
        Public Property DefaultWasd As Boolean
    End Class

    ' A route is self-contained, including its owner and the two settings
    ' that used to depend on the last map edited in the UI.
    Private Class RouteFile
        <JsonRequired> Public Property Version As Integer = 1
        <JsonRequired> Public Property Map As String
        <JsonRequired> Public Property RoadOwner As String
        Public Property Landmark As PromptPattern
        <JsonRequired> Public Property Route As List(Of MapPoint)
        <JsonRequired> Public Property HasManualGaps As Boolean
        <JsonRequired> Public Property SpawnRadius As Integer
        <JsonRequired> Public Property FarmRadius As Integer
        <JsonRequired> Public Property ResumeHp As Integer
        <JsonRequired> Public Property UseWasd As Boolean

        Friend Function ToMap() As ReturnMap
            Return New ReturnMap With {.Landmark = Landmark, .RoadOwner = RoadOwner, .Route = Route,
                .HasManualGaps = HasManualGaps, .SpawnRadius = SpawnRadius, .FarmRadius = FarmRadius,
                .ResumeHp = ResumeHp, .UseWasd = UseWasd}
        End Function
    End Class

    Friend Sub New(planPath As String, Optional defaultWasd As Boolean = False)
        _legacy = Path.GetFullPath(planPath)
        Dim slot As Long
        Dim name = Path.GetFileNameWithoutExtension(_legacy)
        If Not name.StartsWith("return-", StringComparison.OrdinalIgnoreCase) OrElse
            Not Long.TryParse(name.Substring(7), slot) OrElse slot < 0 Then Throw New ArgumentException("Invalid route slot.")
        Dim parent = Path.GetDirectoryName(_legacy)
        _manualLegacy = Path.Combine(parent, $"map-{slot}.json")
        _folder = Path.Combine(parent, "routes", slot.ToString(Globalization.CultureInfo.InvariantCulture))
        _defaultWasd = defaultWasd
    End Sub

    ' Keep familiar names readable, escape separators, wildcards and %
    ' without conflating labels such as A/B, A:B and A_B.
    Private Shared Function FileKey(name As String) As String
        If String.IsNullOrWhiteSpace(name) OrElse name.Length > 50 Then Throw New InvalidDataException("Invalid map name.")
        Dim key = Uri.EscapeDataString(name)
        If key.Length > 155 Then Return "~" & Convert.ToHexString(Security.Cryptography.SHA256.HashData(Text.Encoding.UTF8.GetBytes(name)))
        Return key
    End Function

    Friend Function RoutePath(mapName As String) As String
        Return Path.Combine(_folder, "route-" & FileKey(mapName) & ".json")
    End Function

    Friend Function ManualPath(mapName As String) As String
        Return Path.Combine(_folder, "manual-" & FileKey(mapName) & ".json")
    End Function

    Private Shared Function FileError(ex As Exception) As Boolean
        Return TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
            TypeOf ex Is JsonException OrElse TypeOf ex Is InvalidDataException
    End Function

    Private Shared Sub Validate(name As String, item As ReturnMap)
        If item Is Nothing OrElse item.Route Is Nothing OrElse
            (name <> RespawnPlan.BuiltInMap AndAlso (item.Landmark Is Nothing OrElse Not item.Landmark.Valid())) OrElse
            (name <> RespawnPlan.BuiltInMap AndAlso name.Equals(RespawnPlan.BuiltInMap, StringComparison.OrdinalIgnoreCase)) OrElse
            item.SpawnRadius < 1 OrElse item.SpawnRadius > ReturnMap.DefaultSpawnRadius OrElse item.FarmRadius < 1 OrElse item.FarmRadius > 15 OrElse
            item.ResumeHp.GetValueOrDefault(50) < 1 OrElse item.ResumeHp.GetValueOrDefault(50) > 100 OrElse
            (item.Route.Count > 0 AndAlso Not item.HasRoute(name)) Then Throw New InvalidDataException($"Invalid route for {name}.")
    End Sub

    Private Function SerializeRoute(plan As RespawnPlan, name As String) As String
        Dim item = plan.ForMap(name)
        Validate(name, item)
        Dim data As New RouteFile With {.Map = name, .RoadOwner = item.RoadOwner, .Landmark = item.Landmark,
            .Route = item.Route, .HasManualGaps = item.HasManualGaps, .SpawnRadius = item.SpawnRadius,
            .FarmRadius = item.FarmRadius, .UseWasd = item.UseWasd.GetValueOrDefault(_defaultWasd),
            .ResumeHp = item.ResumeHp.GetValueOrDefault(plan.ResumeHp)}
        Return JsonSerializer.Serialize(data, Options)
    End Function

    Private Function SerializeSettings(plan As RespawnPlan) As String
        Return JsonSerializer.Serialize(New AccountSettings With {.Enabled = plan.Enabled, .RecordAfterRespawn = plan.RecordAfterRespawn,
            .Message = plan.Message, .Button = plan.Button, .ResumeHp = plan.ResumeHp, .DefaultWasd = _defaultWasd}, Options)
    End Function

    Friend Function Load(Optional sharedRoutes As SharedRoutes = Nothing) As RespawnPlan
        Dim plan As RespawnPlan
        Try
            plan = LoadAccount()
        Catch ex As Exception When sharedRoutes IsNot Nothing AndAlso FileError(ex)
            ' A bad legacy profile cannot remove the shared paths from this
            ' slot. Leave its automation off until the settings are fixed.
            Warnings.Add(Path.GetFileName(_legacy) & " or its slot folder")
            plan = New RespawnPlan With {.Enabled = False, .RecordAfterRespawn = False}
        End Try
        ' Keep an existing slot's familiar road in view. Only the verified
        ' game map determines which route is used after a death.
        InitialMap = RespawnPlan.BuiltInMap
        If sharedRoutes IsNot Nothing Then
            If Not FarmRoadSteering.IsRoad(InitialMap, plan.ForMap(InitialMap)) Then
                Dim saved = plan.OtherMaps.Keys.Where(Function(name) FarmRoadSteering.IsRoad(name, plan.ForMap(name))).ToArray()
                If saved.Length = 1 Then InitialMap = saved(0)
            End If
            For Each name In sharedRoutes.Names
                ApplySharedRoute(plan, sharedRoutes, name)
            Next
        End If
        If Not plan.Ready() Then plan.Enabled = False
        Return plan
    End Function

    Private Function LoadAccount() As RespawnPlan
        Warnings.Clear()
        Dim plan As New RespawnPlan()
        If Not Directory.Exists(_folder) Then
            If Not File.Exists(_legacy) AndAlso Not File.Exists(_manualLegacy) Then Return plan
            ImportLegacy()
        End If
        Try
            Dim prefs = JsonSerializer.Deserialize(Of AccountSettings)(File.ReadAllText(Path.Combine(_folder, SettingsFile)))
            If prefs Is Nothing OrElse prefs.Version <> 1 Then Throw New InvalidDataException()
            plan.Enabled = prefs.Enabled
            plan.RecordAfterRespawn = prefs.RecordAfterRespawn
            plan.Message = prefs.Message
            plan.Button = prefs.Button
            plan.ResumeHp = Math.Clamp(prefs.ResumeHp, 1, 100)
            _defaultWasd = prefs.DefaultWasd
        Catch ex As Exception When FileError(ex)
            Warnings.Add(SettingsFile)
            plan.Enabled = False
        End Try

        For Each fileName In Directory.EnumerateFiles(_folder, "route-*.json")
            Try
                Dim entry = JsonSerializer.Deserialize(Of RouteFile)(File.ReadAllText(fileName))
                If entry Is Nothing OrElse entry.Version <> 1 OrElse
                    Not String.Equals(RoutePath(entry.Map), fileName, StringComparison.Ordinal) Then Throw New InvalidDataException()
                Dim item = entry.ToMap()
                Validate(entry.Map, item)
                plan.SetMap(entry.Map, item)
            Catch ex As Exception When FileError(ex)
                Warnings.Add(Path.GetFileName(fileName))
            End Try
        Next
        Return plan
    End Function

    ' A single write never serializes a sibling route. A previous working
    ' version remains alongside the changed file and is never auto-played.
    Private Shared Sub WriteFile(destination As String, content As String, Optional replaceExisting As Boolean = True)
        Dim temp = destination & "." & Guid.NewGuid().ToString("N") & ".tmp"
        Try
            File.WriteAllText(temp, content)
            If replaceExisting AndAlso File.Exists(destination) Then
                File.Replace(temp, destination, destination & ".bak")
            Else
                File.Move(temp, destination)
            End If
        Finally
            If File.Exists(temp) Then File.Delete(temp)
        End Try
    End Sub

    Private Sub EnsureAccountFolder(plan As RespawnPlan, writingSettings As Boolean)
        If Not Directory.Exists(_folder) Then
            If File.Exists(_legacy) OrElse File.Exists(_manualLegacy) Then
                ImportLegacy()
            Else
                Directory.CreateDirectory(_folder)
                If Not writingSettings Then WriteFile(Path.Combine(_folder, SettingsFile), SerializeSettings(plan))
            End If
        End If
    End Sub

    Friend Sub Save(plan As RespawnPlan, mapName As String)
        Dim destination = If(mapName Is Nothing, Path.Combine(_folder, SettingsFile), RoutePath(mapName))
        Dim content = If(mapName Is Nothing, SerializeSettings(plan), SerializeRoute(plan, mapName))
        EnsureAccountFolder(plan, mapName Is Nothing)
        WriteFile(destination, content)
        Warnings.Remove(Path.GetFileName(destination))
    End Sub

    Friend Function LoadManual(mapName As String) As MapNavigator.SavedRoute
        Dim fileName = ManualPath(mapName)
        If File.Exists(fileName) Then
            Try
                Dim data = JsonSerializer.Deserialize(Of MapNavigator.SavedRoute)(File.ReadAllText(fileName))
                If data Is Nothing OrElse data.RouteMap <> mapName OrElse data.Waypoints Is Nothing OrElse
                    data.Waypoints.Any(Function(p) p.X < 0 OrElse p.Y < 0 OrElse p.X > 9999 OrElse p.Y > 9999) Then Throw New InvalidDataException()
                Return data
            Catch ex As Exception When FileError(ex)
                If Not Warnings.Contains(Path.GetFileName(fileName)) Then Warnings.Add(Path.GetFileName(fileName))
            End Try
        End If
        Return New MapNavigator.SavedRoute With {.RouteMap = mapName, .UseWasd = _defaultWasd}
    End Function

    Friend Sub SaveManual(plan As RespawnPlan, data As MapNavigator.SavedRoute)
        Dim destination = ManualPath(data.RouteMap)
        If Not Directory.Exists(_folder) Then Save(plan, Nothing)
        WriteFile(destination, JsonSerializer.Serialize(data, Options))
        Warnings.Remove(Path.GetFileName(destination))
    End Sub

    ' Build beside the final folder. A crash cannot expose a partial first
    ' import, and another instance that already finished always wins.
    Private Sub ImportLegacy()
        Dim plan As New RespawnPlan()
        Dim manual As MapNavigator.SavedRoute = Nothing
        If File.Exists(_manualLegacy) Then
            Try
                manual = JsonSerializer.Deserialize(Of MapNavigator.SavedRoute)(File.ReadAllText(_manualLegacy))
                If manual Is Nothing OrElse manual.Waypoints Is Nothing Then Throw New InvalidDataException()
                FileKey(manual.RouteMap)
                _defaultWasd = manual.UseWasd
            Catch ex As Exception When FileError(ex)
                manual = Nothing
                Warnings.Add(Path.GetFileName(_manualLegacy))
            End Try
        End If
        If File.Exists(_legacy) Then
            Using doc = JsonDocument.Parse(File.ReadAllText(_legacy))
                Dim root = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Throw New InvalidDataException("Invalid legacy return file.")
                Dim prefs = root.Deserialize(Of AccountSettings)()
                plan.Enabled = prefs.Enabled
                plan.RecordAfterRespawn = prefs.RecordAfterRespawn
                plan.Message = prefs.Message
                plan.Button = prefs.Button
                plan.ResumeHp = Math.Clamp(prefs.ResumeHp, 1, 100)
                Dim field As JsonElement
                If root.TryGetProperty("Route", field) OrElse root.TryGetProperty("SpawnRadius", field) OrElse root.TryGetProperty("FarmRadius", field) Then
                    ReadLegacyMap(plan, RespawnPlan.BuiltInMap, root)
                End If
                If root.TryGetProperty("OtherMaps", field) AndAlso field.ValueKind = JsonValueKind.Object Then
                    For Each entry In field.EnumerateObject()
                        If entry.Name.Equals(RespawnPlan.BuiltInMap, StringComparison.OrdinalIgnoreCase) Then Continue For
                        ReadLegacyMap(plan, entry.Name, entry.Value)
                    Next
                End If
            End Using
        End If
        Dim stage = _folder & "." & Guid.NewGuid().ToString("N") & ".tmp"
        Directory.CreateDirectory(stage)
        File.WriteAllText(Path.Combine(stage, SettingsFile), SerializeSettings(plan))
        For Each name In plan.OtherMaps.Keys.Append(RespawnPlan.BuiltInMap)
            If name = RespawnPlan.BuiltInMap AndAlso plan.Route.Count = 0 AndAlso plan.SpawnRadius = 4 AndAlso plan.FarmRadius = ReturnMap.DefaultFarmRadius Then Continue For
            File.WriteAllText(Path.Combine(stage, Path.GetFileName(RoutePath(name))), SerializeRoute(plan, name))
        Next
        If manual IsNot Nothing Then File.WriteAllText(Path.Combine(stage, Path.GetFileName(ManualPath(manual.RouteMap))), JsonSerializer.Serialize(manual, Options))
        Try
            Directory.Move(stage, _folder)
        Catch ex As IOException When Directory.Exists(_folder)
            ' A second launcher finished the import.
        End Try
    End Sub

    Private Sub ReadLegacyMap(plan As RespawnPlan, name As String, element As JsonElement)
        Try
            FileKey(name)
            Dim item = element.Deserialize(Of ReturnMap)()
            If item Is Nothing OrElse plan.OtherMaps.Keys.Contains(name, StringComparer.OrdinalIgnoreCase) Then Throw New InvalidDataException()
            ' Old combined profiles omitted the radius. Keep short recordings valid
            ' when the wider default would merge the spawn and farm areas.
            Dim radius As JsonElement
            If Not element.TryGetProperty("FarmRadius", radius) AndAlso item.Route IsNot Nothing AndAlso item.Route.Count >= 2 AndAlso
                RespawnPlan.Distance(item.Route.First(), item.Route.Last()) <= item.SpawnRadius + item.FarmRadius Then item.FarmRadius = 2
            If name = RespawnPlan.BuiltInMap Then
                Dim owner As JsonElement
                If element.TryGetProperty("MandaraRoadOwner", owner) Then
                    If owner.ValueKind <> JsonValueKind.String AndAlso owner.ValueKind <> JsonValueKind.Null Then Throw New InvalidDataException()
                    item.RoadOwner = owner.GetString()
                End If
            End If
            Validate(name, item)
            plan.SetMap(name, item)
        Catch ex As Exception When FileError(ex)
            Warnings.Add(name)
        End Try
    End Sub
End Class
