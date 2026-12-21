Imports System.IO
Imports System.Security.Cryptography
Imports System.Text.Json
Imports MapPoint = System.Drawing.Point

' A checkpoint identifies a pending leg, never an instruction to click.
' The live account must independently confirm the owner, map and position.
Friend NotInheritable Class ReturnCheckpoint
    Public Property Slot As Long
    Public Property Character As String
    Public Property MapName As String
    Public Property Revision As String
    Public Property AlternativeSlot As Integer = 1
    Public Property NextIndex As Integer = -1
    Public Property Position As MapPoint?
    <System.Text.Json.Serialization.JsonRequired>
    Public Property Hold As Boolean
    Public Property SavedUtc As DateTime

    ' Older checkpoints included the selected movement mode. Always save mouse
    ' mode now, while still recognizing the same route from a keyboard build.
    Friend Shared Function Signature(route As ReturnMap, Optional useKeys As Boolean = False) As String
        Return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            New With {.Route = route, .Keyboard = useKeys})))
    End Function

    Friend Function MatchesRoute(route As ReturnMap, Optional useKeys As Boolean = False) As Boolean
        If Revision = Signature(route, useKeys) Then Return True
        ' Only a file upgraded on load has an earlier spawn radius. The exact
        ' prior settings, character preferences and points must still match.
        If Not route.PreviousSpawnRadius.HasValue Then Return False
        Dim previous = route.Copy()
        previous.SpawnRadius = route.PreviousSpawnRadius.Value
        Return Revision = Signature(previous, useKeys)
    End Function

    Friend Function Fresh(slotNumber As Long, now As DateTime) As Boolean
        Return Slot = slotNumber AndAlso Slot > 0 AndAlso KeyPresserSettings.IsCharacterName(Character) AndAlso
            Not String.IsNullOrWhiteSpace(MapName) AndAlso MapName.Length <= 256 AndAlso Not String.IsNullOrEmpty(Revision) AndAlso
            AlternativeSlot >= 1 AndAlso AlternativeSlot <= 3 AndAlso NextIndex >= 0 AndAlso Position.HasValue AndAlso New Rectangle(0, 0, 10000, 10000).Contains(Position.Value) AndAlso
            SavedUtc.Kind = DateTimeKind.Utc AndAlso
            SavedUtc <= now AndAlso now - SavedUtc <= TimeSpan.FromMinutes(15)
    End Function

    Friend Shared Function FileFor(folder As String, number As Long) As String
        Return Path.Combine(folder, $"return-checkpoint-{number}.json")
    End Function

    Friend Shared Function Load(fileName As String) As ReturnCheckpoint
        If (File.GetAttributes(fileName) And FileAttributes.ReparsePoint) <> 0 Then Return Nothing
        Using stream = File.OpenRead(fileName)
            If stream.Length > 16384 Then Return Nothing
            Return JsonSerializer.Deserialize(Of ReturnCheckpoint)(stream)
        End Using
    End Function

    Friend Sub Save(fileName As String)
        Dim temporary = fileName & "." & Guid.NewGuid().ToString("N") & ".tmp"
        Try
            Directory.CreateDirectory(Path.GetDirectoryName(fileName))
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(Me))
            File.Move(temporary, fileName, overwrite:=True)
        Finally
            If File.Exists(temporary) Then File.Delete(temporary)
        End Try
    End Sub

    ' Allow small drift while the client was disconnected. A crossing, a
    ' manual gap or a pending portal can only resume at the verified waypoint.
    Friend Function RejoinIndex(points As List(Of MapPoint), current As MapPoint) As Integer
        If Hold OrElse NextIndex < 1 OrElse NextIndex >= points.Count OrElse Not Position.HasValue OrElse
            RespawnPlan.Distance(Position.Value, current) > 8 OrElse
            Not ReturnMap.OnWalkingLeg(points(NextIndex - 1), points(NextIndex), Position.Value) Then Return -1
        Dim found As Integer = -1
        For i = 1 To points.Count - 1
            If Not ReturnMap.OnWalkingLeg(points(i - 1), points(i), current) Then Continue For
            If found >= 0 Then Return -1
            found = i
        Next
        If found = NextIndex Then Return found
        ' A step already in flight can end just beyond the pending point.
        ' Only advance one leg and only on a continuous, forward stretch.
        If found <> NextIndex + 1 Then Return -1
        Dim a = points(NextIndex - 1), b = points(NextIndex), c = points(found)
        If (b.X - a.X) * (c.X - b.X) + (b.Y - a.Y) * (c.Y - b.Y) <= 0 OrElse
            Not ReturnMap.OnWalkingLeg(Position.Value, current, b) OrElse points.IndexOf(c) <> points.LastIndexOf(c) Then Return -1
        Return found
    End Function
End Class

Partial Friend NotInheritable Class MapNavigator
    Private _pendingCheckpoint As ReturnCheckpoint
    Private _checkpointRoute As ReturnMap
    Private _checkpointPoints As List(Of MapPoint)
    Private _lastCheckpoint As ReturnCheckpoint
    Private _checkpointCandidate As MapPoint?
    Private _checkpointObservedAt As Long

    Private Function CheckpointFile() As String
        Return ReturnCheckpoint.FileFor(Path.GetDirectoryName(_file), _window.Number)
    End Function

    Friend ReadOnly Property CheckpointNeedsOwner As Boolean
        Get
            Return _pendingCheckpoint IsNot Nothing AndAlso _returnState.Phase = RespawnPhase.Monitoring
        End Get
    End Property

    Private Sub ResetReturnCheckpoint()
        _pendingCheckpoint = Nothing
        _checkpointCandidate = Nothing
        _lastCheckpoint = Nothing
        _checkpointRoute = Nothing
        _checkpointPoints = Nothing
    End Sub

    Friend Sub ClearReturnCheckpoint()
        ResetReturnCheckpoint()
        Try
            File.Delete(CheckpointFile())
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            _notice.Text = "Could not remove the saved return checkpoint. " & ex.Message
        End Try
    End Sub

    Private Sub RememberReturnCheckpoint(sample As NavigationReading, now As Long)
        If _pendingCheckpoint IsNot Nothing AndAlso Not WaitingForWaypoint Then
            _pendingCheckpoint = Nothing
            _checkpointCandidate = Nothing
        End If
        If _pendingCheckpoint IsNot Nothing OrElse Not ReturnEnabledForSession() OrElse
            (_returnState.Phase <> RespawnPhase.Walking AndAlso Not WaitingForWaypoint) OrElse
            _targets Is Nothing OrElse _targets.Count = 0 OrElse _returnState.ActiveRoute Is Nothing OrElse
            sample.CapturedAt <= 0 OrElse sample.CapturedAt > now OrElse now - sample.CapturedAt > FreshFarmSampleMs OrElse
            Not sample.MapPanelVisible OrElse Not sample.InventoryInspected OrElse sample.OtherPanelOpen OrElse
            sample.Portal = PortalView.Blocked OrElse sample.HoldForResize OrElse
            Not sample.Position.HasValue OrElse Not sample.RouteLayoutVerified OrElse sample.MapName <> _returnState.ActiveMap OrElse
            sample.Hp.GetValueOrDefault() <= 0 OrElse sample.Prompt.GetValueOrDefault(True) OrElse sample.OrdinaryDeathPrompt OrElse
            Not KeyPresserSettings.IsCharacterName(_playbackOwner) OrElse sample.Character <> _playbackOwner OrElse
            _recordingCharacter?.Invoke() <> _playbackOwner OrElse _interrupted() Then Return
        Dim route = _returnState.ActiveRoute
        If _checkpointRoute IsNot route Then
            _checkpointRoute = route
            _checkpointPoints = route.WalkingWaypoints()
            _lastCheckpoint = Nothing
        End If
        Dim index = PendingFarmIndex(_checkpointPoints)
        If index < 0 Then Return
        Dim utc = DateTime.UtcNow
        If _lastCheckpoint IsNot Nothing AndAlso _lastCheckpoint.NextIndex = index AndAlso _lastCheckpoint.Hold = WaitingForWaypoint Then
            Dim elapsed = utc - _lastCheckpoint.SavedUtc
            If elapsed < TimeSpan.FromSeconds(1) OrElse
                (elapsed < TimeSpan.FromSeconds(30) AndAlso _lastCheckpoint.Position.Equals(sample.Position)) Then Return
        End If
        Dim saved As New ReturnCheckpoint With {.Slot = _window.Number, .Character = _playbackOwner, .MapName = sample.MapName,
            .AlternativeSlot = route.AlternativeSlot,
            .Revision = If(_lastCheckpoint?.Revision, ReturnCheckpoint.Signature(route)),
            .NextIndex = index, .Position = sample.Position, .Hold = WaitingForWaypoint, .SavedUtc = utc}
        Try
            saved.Save(CheckpointFile())
            _lastCheckpoint = saved
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            _notice.Text = "Could not save the return checkpoint. " & ex.Message
        End Try
    End Sub

    Friend Sub RestoreReturnCheckpoint(character As String, expected As String)
        If Not ReturnEnabledForSession() OrElse _returnState.Phase <> RespawnPhase.Monitoring Then Return
        _pendingCheckpoint = Nothing
        Dim fileName = CheckpointFile()
        If Not File.Exists(fileName) Then Return
        Dim saved As ReturnCheckpoint
        Try
            saved = ReturnCheckpoint.Load(fileName)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException
            ClearReturnCheckpoint()
            HaltReturn("Unreadable return checkpoint. Check the saved route before restarting.")
            Return
        End Try
        If saved Is Nothing OrElse Not saved.Fresh(_window.Number, DateTime.UtcNow) OrElse
            (Not String.IsNullOrEmpty(expected) AndAlso expected <> saved.Character) Then
            ClearReturnCheckpoint()
            Return
        End If
        If String.IsNullOrEmpty(character) Then
            _pendingCheckpoint = saved
            _returnState.Notice = "Waiting for character confirmation before restoring the route."
            Return
        End If
        If saved.Character <> character OrElse _recordingCharacter?.Invoke() <> character Then
            ClearReturnCheckpoint()
            Return
        End If
        RestoreCheckpointRoute(saved)
    End Sub

    ' Legacy update arguments carry coordinates but no path number. Only a
    ' matching, recent checkpoint can disambiguate an alternative at startup.
    Private Function RestoreAlternativeHandoff(character As String, mapName As String, waypoint As MapPoint) As Boolean?
        Dim fileName = CheckpointFile()
        If Not File.Exists(fileName) Then Return Nothing
        Dim saved As ReturnCheckpoint
        Try
            saved = ReturnCheckpoint.Load(fileName)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException
            HaltReturn("Could not check which farm route was active before the update.")
            Return False
        End Try
        If saved Is Nothing OrElse saved.AlternativeSlot = 1 OrElse saved.MapName <> mapName OrElse saved.Character <> character OrElse
            Not saved.Fresh(_window.Number, DateTime.UtcNow) Then Return Nothing
        Return RestoreCheckpointRoute(saved, waypoint)
    End Function

    Private Function RestoreCheckpointRoute(saved As ReturnCheckpoint, Optional handoff As MapPoint? = Nothing) As Boolean
        Dim route = _returnPlan.ForMap(saved.MapName)
        If saved.AlternativeSlot <> 1 Then route = _sharedRoutes?.ReadAlternative(saved.MapName, route, saved.AlternativeSlot)
        If route Is Nothing OrElse Not route.HasRoute(saved.MapName) OrElse
            (Not saved.MatchesRoute(route) AndAlso Not saved.MatchesRoute(route, True)) Then
            ClearReturnCheckpoint()
            HaltReturn("The saved return route changed. Check your position and restart the account.")
            Return False
        End If
        Dim points = route.WalkingWaypoints()
        If saved.NextIndex >= points.Count OrElse (handoff.HasValue AndAlso points(saved.NextIndex) <> handoff.Value) Then
            ClearReturnCheckpoint()
            HaltReturn("The interrupted waypoint does not match the saved return. Check your position before resuming.")
            Return False
        End If
        If Not RestoreInterruptedWaypoint(saved.Character, saved.MapName, points(saved.NextIndex), savedIndex:=saved.NextIndex, checkpointRoute:=route) Then
            ClearReturnCheckpoint()
            Return False
        End If
        _checkpointRoute = route
        _checkpointPoints = points
        _checkpointCandidate = Nothing
        _checkpointObservedAt = Environment.TickCount64
        _pendingCheckpoint = saved
        RouteStatus($"Restoring {saved.MapName}. Waiting for two fresh, matching positions.")
        Return True
    End Function

    ' Reuse the existing waypoint state's two-frame stationary check. A new
    ' candidate resets the pair, including after an unreadable or covered frame.
    Private Function CheckingReturnCheckpoint(sample As NavigationReading, now As Long, prompt As Boolean?) As Boolean
        Dim saved = _pendingCheckpoint
        If saved Is Nothing OrElse Not WaitingForWaypoint Then Return False
        If prompt.GetValueOrDefault() OrElse sample.Hp.Equals(0) Then
            ClearReturnCheckpoint()
            Return False
        End If
        If Not saved.Fresh(_window.Number, DateTime.UtcNow) OrElse _recordingCharacter?.Invoke() <> saved.Character OrElse
            (sample.Character <> "" AndAlso sample.Character <> saved.Character) OrElse
            (sample.MapName <> "" AndAlso sample.MapName <> saved.MapName) OrElse
            _returnPlan.ForMap(saved.MapName) IsNot If(_checkpointRoute.PrimaryRoute, _checkpointRoute) OrElse
            (saved.AlternativeSlot <> 1 AndAlso Not CurrentAlternative(saved.MapName, _checkpointRoute)) Then
            ClearReturnCheckpoint()
            HaltReturn("Checkpoint expired or the character, map or route changed. Check the saved return.")
            Return True
        End If
        If Not ClearExpandedPanel(sample) OrElse sample.Character <> saved.Character OrElse sample.MapName <> saved.MapName OrElse
            Not sample.Position.HasValue OrElse sample.Hp.GetValueOrDefault() <= 0 OrElse Not prompt.HasValue OrElse
            sample.CapturedAt <= 0 OrElse sample.CapturedAt > now OrElse now - sample.CapturedAt > FreshFarmSampleMs Then
            _checkpointCandidate = Nothing
            RouteStatus("Restoring return. " & RouteReadingWait(sample, now))
            Return True
        End If
        If sample.CapturedAt <= _checkpointObservedAt Then Return True
        _checkpointObservedAt = sample.CapturedAt
        If Not _checkpointCandidate.Equals(sample.Position) Then
            _checkpointCandidate = sample.Position
            _joinTarget = Nothing
            _extraBreadcrumb = False
            Dim index = saved.RejoinIndex(_checkpointPoints, sample.Position.Value)
            Dim nextIndex = If(index < 0, saved.NextIndex, index)
            _targets = New Queue(Of MapPoint)(_checkpointPoints.Skip(nextIndex))
            _recordedLegOrigin = If(nextIndex > 0, CType(_checkpointPoints(nextIndex - 1), MapPoint?), Nothing)
            If nextIndex > 0 Then _roadSteering?.SetLeg(_checkpointPoints(nextIndex - 1), _checkpointPoints(nextIndex))
            ' A disconnect can also happen during a short detour. Only a
            ' stationary re-read of the exact saved spot can reclaim it.
            Dim detour = Not saved.Hold AndAlso nextIndex > 0 AndAlso saved.Position.Equals(sample.Position) AndAlso
                _roadSteering IsNot Nothing AndAlso _roadSteering.OnSavedDetour(sample.Position.Value)
            ' A stalled return or an interrupted approach can be off the line.
            ' Rebuild from the live breadcrumb only on the verified section.
            Dim heldMouseWalk = saved.Hold AndAlso saved.MatchesRoute(_checkpointRoute)
            If index < 0 AndAlso Not detour AndAlso (saved.Position.Equals(sample.Position) OrElse heldMouseWalk) AndAlso
                Not OnTimedPortalApproach(_targets.Peek()) Then
                Dim entry = FarmRouteJoin.Find(_checkpointRoute, sample.Position.Value, nextIndex)
                If entry IsNot Nothing AndAlso (entry.Index > 0 OrElse _checkpointRoute.AtSpawn(saved.Character, saved.MapName, sample.Position.Value)) AndAlso
                    JoinFarmRoute(entry, sample.Position.Value) Then
                    WatchNextWaypoint(sample.CapturedAt - 1, sample.Position)
                    Return False
                End If
            End If
            ' Legacy keyboard holds can have a last movement still in flight.
            Dim firstPoint = saved.NextIndex = 0 AndAlso _roadSteering Is Nothing
            Dim firstRoadLeg = saved.NextIndex = 1 AndAlso _roadSteering IsNot Nothing
            Dim retrySpawn = index < 0 AndAlso (firstPoint OrElse firstRoadLeg) AndAlso
                (Not saved.Hold OrElse (firstPoint AndAlso saved.MatchesRoute(_checkpointRoute, True))) AndAlso
                If(firstPoint AndAlso saved.Hold, RespawnPlan.Distance(saved.Position.Value, sample.Position.Value) <= 8,
                   saved.Position.Equals(sample.Position)) AndAlso
                _checkpointRoute.AtSpawn(saved.Character, saved.MapName, saved.Position.Value) AndAlso
                _checkpointRoute.AtSpawn(saved.Character, saved.MapName, sample.Position.Value)
            If retrySpawn Then _roadSteering?.StartAtSpawn(sample.Position.Value)
            If retrySpawn AndAlso firstPoint Then _joinTarget = _targets.Peek()
            WatchNextWaypoint(sample.CapturedAt - 1, If(index >= 0 OrElse detour OrElse retrySpawn, sample.Position, Nothing))
        End If
        Return False
    End Function
End Class
