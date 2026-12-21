Imports System.IO
Imports System.Text.Json
Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class FarmRouteStore
    Partial Friend NotInheritable Class SharedRoutes
        ' A secondary path has no owner, steering settings or independent farm
        ' radius. Resolve these against the current character's primary route.
        Private Class AlternativeFile
            Public Property Map As String
            Public Property Slot As Integer
            Public Property PrimaryRevision As String
            Public Property Route As List(Of MapPoint)
        End Class

        Private Function AlternativePath(name As String, slot As Integer) As String
            If slot <> 2 AndAlso slot <> 3 Then Throw New InvalidDataException("Choose alternative 2 or 3.")
            Return Path.Combine(_folder, $"alternative-{slot}-{FileKey(name)}.json")
        End Function

        Private Shared Function Revision(primary As ReturnMap) As String
            Return Convert.ToHexString(Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                New With {primary.Route, primary.Landmark}, Options)))
        End Function

        Private Shared Function Alternative(name As String, primary As ReturnMap, slot As Integer, points As List(Of MapPoint)) As ReturnMap
            If primary Is Nothing OrElse primary.AlternativeSlot <> 1 OrElse Not primary.HasRoute(name) OrElse
                Not String.IsNullOrEmpty(primary.RoadOwner) OrElse primary.HasManualGaps OrElse ReturnMap.ContainsManualGap(primary.Route) Then
                Throw New InvalidDataException("First save a continuous custom primary route without a portal or manual crossing.")
            End If
            If points Is Nothing OrElse points.Count < 2 OrElse ReturnMap.ContainsManualGap(points) OrElse
                RespawnPlan.Distance(primary.Route.First(), points.First()) > primary.SpawnRadius OrElse Not primary.AtFarm(points.Last()) Then
                Throw New InvalidDataException($"Record a continuous walk from the {name} spawn to within {primary.FarmRadius} units of the saved farm.")
            End If
            Dim result = primary.Copy()
            result.AlternativeSlot = slot
            result.PrimaryRoute = primary
            result.PreviousSpawnRadius = Nothing
            result.Route = points.ToList()
            ' A recording may end anywhere in the farm circle. Keep the exact
            ' original center so arrival at its far edge never drifts.
            If result.Route.Last() <> primary.Route.Last() Then result.Route.Add(primary.Route.Last())
            If result.Route.SequenceEqual(primary.Route) Then Throw New InvalidDataException("This is already the primary route.")
            result.SpawnRadius = Math.Min(primary.SpawnRadius, result.MaxSpawnRadius(name))
            Validate(name, result)
            Return result
        End Function

        Friend Sub SaveAlternative(name As String, slot As Integer, points As List(Of MapPoint))
            Dim fileName = AlternativePath(name, slot)
            Dim primary = Read(name)
            Dim route = Alternative(name, primary, slot, points)
            Dim other = ReadAlternative(name, primary, 5 - slot)
            If other IsNot Nothing AndAlso other.Route.SequenceEqual(route.Route) Then Throw New InvalidDataException("This alternative is already saved.")
            Dim data As New AlternativeFile With {.Map = name, .Slot = slot, .PrimaryRevision = Revision(primary), .Route = points}
            WriteFile(fileName, JsonSerializer.Serialize(data, Options))
        End Sub

        Friend Function ReadAlternative(name As String, primary As ReturnMap, slot As Integer) As ReturnMap
            If primary Is Nothing Then Return Nothing
            Try
                Dim fileName = AlternativePath(name, slot)
                If Not File.Exists(fileName) Then Return Nothing
                Using stream = File.OpenRead(fileName)
                    If stream.Length > 4194304 Then Return Nothing
                    Dim data = JsonSerializer.Deserialize(Of AlternativeFile)(stream)
                    If data Is Nothing OrElse data.Map <> name OrElse data.Slot <> slot OrElse
                        data.PrimaryRevision <> Revision(primary) Then Return Nothing
                    Return Alternative(name, primary, slot, data.Route)
                End Using
            Catch ex As Exception When FileError(ex)
                Return Nothing
            End Try
        End Function

        Friend Sub RemoveAlternative(name As String, slot As Integer)
            File.Delete(AlternativePath(name, slot))
        End Sub
    End Class
End Class

Partial Friend NotInheritable Class MapNavigator
    Private ReadOnly _alternativeChoice As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 174}
    Private _saveAlternative, _followAlternative, _removeAlternative As ModernButton
    Private _alternativeCheckAt As Long
    Private _alternativePosition As MapPoint?
    Private _switchedAt As Long

    Private Sub AddAlternativeActions(layout As FlowLayoutPanel)
        _alternativeChoice.Items.AddRange({"Alternative 2", "Alternative 3"})
        _alternativeChoice.SelectedIndex = 0
        AddHandler _alternativeChoice.DropDown, Sub()
            Dim name = If(_farmRecording AndAlso _farmMap <> "", _farmMap, EditingMap)
            For slot = 2 To 3
                Dim saved = _sharedRoutes.ReadAlternative(name, _returnPlan.ForMap(name), slot)
                _alternativeChoice.Items(slot - 2) = $"Alternative {slot} ({If(saved Is Nothing, "empty", "saved")})"
            Next
        End Sub
        AddHandler _alternativeChoice.DropDownClosed, Sub()
            For slot = 2 To 3
                _alternativeChoice.Items(slot - 2) = $"Alternative {slot}"
            Next
        End Sub
        _saveAlternative = ActionButton("Save alternative", AddressOf SaveAlternativeWalk)
        _followAlternative = ActionButton("Follow alternative", Sub() FollowAlternative(_alternativeChoice.SelectedIndex + 2))
        _removeAlternative = ActionButton("Remove alternative", AddressOf RemoveAlternativeWalk)
        Dim actions As New FlowLayoutPanel With {.AutoSize = True}
        actions.Controls.AddRange({_alternativeChoice, _saveAlternative, _followAlternative, _removeAlternative,
            ActionButton("Report", Sub() ViewFarmDiagnostics(_alternativeChoice.SelectedIndex + 2))})
        layout.Controls.Add(actions)
    End Sub

    Private Sub SaveAlternativeWalk()
        If Not CanFinishRespawnRoute Then Return
        Dim slot = _alternativeChoice.SelectedIndex + 2
        Try
            _sharedRoutes.SaveAlternative(_farmMap, slot, _farmDraft)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is InvalidDataException
            _farmNotice.Text = ex.Message
            Return
        End Try
        If _returnState.Phase = RespawnPhase.Paused OrElse _returnState.Phase = RespawnPhase.AwaitSavedSpawn Then _returnState = New RespawnState()
        EndFarmRecording($"Saved {_farmMap} alternative {slot} for all characters. The primary route is unchanged.")
        RaiseEvent FarmingAreaReached()
    End Sub

    Private Sub RemoveAlternativeWalk()
        Dim name = EditingMap, slot = _alternativeChoice.SelectedIndex + 2
        If _farmRecording OrElse MessageBox.Show(Me, $"Remove {name} alternative {slot} for all characters?", "Remove alternative",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
        Try
            _sharedRoutes.RemoveAlternative(name, slot)
            _notice.Text = $"Removed {name} alternative {slot}. The primary route is unchanged."
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is InvalidDataException
            _notice.Text = ex.Message
        End Try
    End Sub

    Private Sub FollowAlternative(slot As Integer)
        If _farmRecording OrElse Not Ready(Sub() FollowAlternative(slot), forWalking:=True) Then Return
        Dim name = _currentMap
        Dim path = _sharedRoutes.ReadAlternative(name, _returnPlan.ForMap(name), slot)
        _mapCleanupPending = False
        If path Is Nothing Then
            _notice.Text = $"No valid alternative {slot} for the current {name} route."
        ElseIf path.FindStart(RecordingOwner(_latestReading), name, _position.Value) Is Nothing Then
            _notice.Text = $"Move closer to {name} alternative {slot} and try again."
        Else
            BeginWalk(path.WalkingWaypoints(), path.Route, path)
        End If
    End Sub

    Private Function CurrentAlternative(name As String, route As ReturnMap) As Boolean
        Dim selected = _sharedRoutes?.ReadAlternative(name, route.PrimaryRoute, route.AlternativeSlot)
        Return selected IsNot Nothing AndAlso selected.Route.SequenceEqual(route.Route)
    End Function

    ' Switch only forward, at most twice per walk. Two distinct verified frames
    ' must agree before replacing pending waypoints. No input on the switch frame.
    Private Function TrySwitchFarmAlternative(current As MapPoint, sample As NavigationReading, now As Long) As Boolean
        If _walkingFarm Is Nothing OrElse _sharedRoutes Is Nothing OrElse _walkingFarm.AlternativeSlot >= 3 OrElse
            _farmProgress.StalledSeconds < 40 OrElse _roadSteering IsNot Nothing OrElse _transit IsNot Nothing OrElse
            _walkingFarm.HasManualGaps OrElse now - _stillSince < 500 OrElse (_switchedAt > 0 AndAlso now - _switchedAt < 40000) OrElse
            sample Is Nothing OrElse sample.OtherPanelOpen OrElse Not sample.Inventory.IsEmpty OrElse sample.HoldForResize OrElse sample.Portal <> PortalView.None OrElse
            Not sample.MapPanelVisible OrElse sample.MapName <> _playbackMap OrElse sample.Character <> _playbackOwner OrElse
            Not sample.Prompt.Equals(False) OrElse sample.OrdinaryDeathPrompt OrElse Not ReadyForRouteDrag(sample, current, _playbackOwner) Then
            _alternativePosition = Nothing
            Return False
        End If
        Dim primary = If(_walkingFarm.PrimaryRoute, _walkingFarm)
        If primary IsNot _returnPlan.ForMap(_playbackMap) OrElse primary.AtFarm(current) Then Return False
        If Not _alternativePosition.HasValue AndAlso now - _alternativeCheckAt < 2000 Then Return False
        For slot = _walkingFarm.AlternativeSlot + 1 To 3
            Dim path = _sharedRoutes.ReadAlternative(_playbackMap, primary, slot)
            Dim entry = path?.FindStart(_playbackOwner, _playbackMap, current)
            If entry Is Nothing Then Continue For
            If Not _alternativePosition.Equals(current) OrElse sample.CapturedAt - _alternativeCheckAt > FreshFarmSampleMs Then
                _alternativeCheckAt = sample.CapturedAt
                _alternativePosition = current
                RouteStatus($"Checking X/Y before switching to {_playbackMap} alternative {slot} (1/2).")
                Return True
            End If
            If sample.CapturedAt <= _alternativeCheckAt Then Return True
            _alternativePosition = Nothing
            EndFarmDiagnostics(False, "Switching to another saved approach.")
            CancelCoveredGroundStep()
            _stepFrom = Nothing
            _retryReading = Nothing
            _retriedFrom = Nothing
            _walkingFarm = path
            InitializeRecordedFarm(_playbackOwner, _playbackMap, path)
            JoinFarmRoute(entry, current)
            If _returnState.Phase = RespawnPhase.Walking Then
                ClearReturnCheckpoint()
                _returnState.ActiveRoute = path
            End If
            _farmProgress.Retarget(_targets.Peek(), _targets.Count)
            BeginJoinedTrail(_playbackMap, _playbackOwner, entry)
            _switchedAt = now
            RouteStatus($"Switching to {_playbackMap} alternative {slot} near {entry.Anchor.X} / {entry.Anchor.Y}.")
            Return True
        Next
        _alternativePosition = Nothing
        _alternativeCheckAt = now
        Return False
    End Function
End Class
