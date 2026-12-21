Imports System.IO
Imports System.Text.Json
Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class MapNavigator
    Friend Event CharacterDeathConfirmed()
    Friend Event RespawnRequested()
    Friend Event LivingRespawnConfirmed(character As String)
    Friend Event FarmingAreaReached()
    Friend Event ReturnStarted(mapName As String)
    Friend Event ReturnSucceeded(mapName As String)
    Friend Event ReturnFailed(reason As String)

    Private _returnPlan As New RespawnPlan
    Private ReadOnly _routeFiles As FarmRouteStore
    Private ReadOnly _sharedRoutes As FarmRouteStore.SharedRoutes
    Private _returnState As New RespawnState
    Private _combatRunning As Func(Of Boolean)
    Private _autoRespawn As Func(Of Boolean)
    Private _recordingCharacter As Func(Of String)
    Private _hudLocation As Func(Of Rectangle)
    Private _hpTolerance As Func(Of Integer)
    Private _interrupted As Func(Of Boolean)
    Private _updatingReturn As Boolean
    Private _learningPrompt As Boolean
    Private ReadOnly _enableReturn As New CheckBox With {.Text = "Return after death", .AutoSize = True}
    Private ReadOnly _planLabel As New Label With {.AutoSize = True, .MaximumSize = New Size(700, 0)}
    Private ReadOnly _spawnRadius As New NumericUpDown With {.Minimum = 1, .Maximum = ReturnMap.DefaultSpawnRadius, .Width = 48}
    Private ReadOnly _farmRadius As New NumericUpDown With {.Minimum = 1, .Maximum = 15, .Width = 48}
    Private ReadOnly _setup As New FlowLayoutPanel With {.AutoSize = True, .FlowDirection = FlowDirection.TopDown, .WrapContents = False}
    Private ReadOnly _mapChoice As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 135, .AccessibleName = "Return route map"}

    Private ReadOnly Property EditingMap As String
        Get
            Return If(TryCast(_mapChoice.SelectedItem, String), RespawnPlan.BuiltInMap)
        End Get
    End Property

    Public Sub BindReturn(running As Func(Of Boolean), hud As Func(Of Rectangle), tolerance As Func(Of Integer), interrupted As Func(Of Boolean),
                          autoRespawn As Func(Of Boolean), Optional recordingCharacter As Func(Of String) = Nothing)
        _combatRunning = running
        _hudLocation = hud
        _hpTolerance = tolerance
        _interrupted = interrupted
        _autoRespawn = autoRespawn
        _recordingCharacter = recordingCharacter
    End Sub

    Public ReadOnly Property RecoveryNotice As String
        Get
            If RecordingRespawnRoute Then Return RespawnRecordingNotice
            If _loginSpawn IsNot Nothing Then Return _notice.Text
            Return _returnState.Notice
        End Get
    End Property

    Friend ReadOnly Property DashboardRecoveryAlert As String
        Get
            Return If((_returnState.Phase = RespawnPhase.Paused OrElse WaitingForSavedSpawn OrElse WaitingForWaypoint) AndAlso
                Not _returnState.DashboardNoticeAcknowledged, RecoveryNotice, "")
        End Get
    End Property

    Friend Sub AcknowledgeDashboardNotice()
        If _returnState.Phase = RespawnPhase.Paused OrElse WaitingForSavedSpawn OrElse WaitingForWaypoint Then _returnState.DashboardNoticeAcknowledged = True
    End Sub

    Public ReadOnly Property BlocksCombat As Boolean
        Get
            Return _loginSpawn IsNot Nothing OrElse RecordingRespawnRoute OrElse CheckpointNeedsOwner OrElse _returnState.Phase <> RespawnPhase.Monitoring
        End Get
    End Property

    Friend ReadOnly Property ReturningToFarm As Boolean
        Get
            Return _returnState.Phase = RespawnPhase.Walking OrElse _returnState.Phase = RespawnPhase.AwaitArrival
        End Get
    End Property

    Friend ReadOnly Property CheckingSpawn As Boolean
        Get
            Return _returnState.Phase = RespawnPhase.AwaitSpawn OrElse WaitingForSavedSpawn
        End Get
    End Property

    Friend ReadOnly Property WaitingForSavedSpawn As Boolean
        Get
            Return Not RecordingRespawnRoute AndAlso _returnState.Phase = RespawnPhase.AwaitSavedSpawn
        End Get
    End Property

    Friend ReadOnly Property WaitingForWaypoint As Boolean
        Get
            Return _returnState.Phase = RespawnPhase.AwaitWaypoint
        End Get
    End Property

    Private ReadOnly Property ReturnNeedsCoordinates As Boolean
        Get
            Return (_loginSpawn IsNot Nothing OrElse CheckingSpawn OrElse ReturningToFarm OrElse WaitingForWaypoint) AndAlso ReturnPolling()
        End Get
    End Property

    Public Sub ObserveEmptyHealth(character As String)
        If ReturnPolling() AndAlso Not BlocksCombat AndAlso Not _interrupted() Then
            _returnState.Observe(_returnPlan, Environment.TickCount64, character, 0, Nothing, Nothing)
        End If
    End Sub

    Friend Function ReturnEnabledForSession() As Boolean
        Return _returnPlan.Enabled AndAlso Not RecordingRespawnRoute AndAlso _combatRunning IsNot Nothing AndAlso _combatRunning() AndAlso Not IsDisposed
    End Function

    Friend Function ReturnPolling() As Boolean
        Return ReturnEnabledForSession() AndAlso Not CheckpointNeedsOwner AndAlso (_autoRespawn() OrElse _returnState.FollowingOrdinaryRespawn)
    End Function

    Friend ReadOnly Property ReturnRecoveryActive As Boolean
        Get
            Return _returnState.Phase <> RespawnPhase.Monitoring AndAlso _returnState.Phase <> RespawnPhase.Paused
        End Get
    End Property

    Friend ReadOnly Property OwnsRespawnClick As Boolean
        Get
            If HandlingRouteDeath Then Return ReturnPolling() AndAlso _autoRespawn()
            Return ReturnPolling() AndAlso _autoRespawn() AndAlso Not WaitingForSavedSpawn AndAlso Not (CheckingSpawn AndAlso _returnState.FollowingOrdinaryRespawn) AndAlso (ReturnRecoveryActive OrElse
                (_returnState.Phase = RespawnPhase.Monitoring AndAlso _returnState.HasRecentRoute(_returnPlan, Environment.TickCount64)))
        End Get
    End Property

    Friend ReadOnly Property HandlingRouteDeath As Boolean
        Get
            Return ReturningToFarm OrElse WaitingForWaypoint OrElse _returnState.RetryingDeath
        End Get
    End Property

    Private Function IsRouteDeathFrame(sample As NavigationReading) As Boolean
        Return HandlingRouteDeath AndAlso (_returnState.Phase = RespawnPhase.ConfirmDeath OrElse
            sample.Hp.Equals(0) OrElse sample.Prompt.GetValueOrDefault() OrElse sample.OrdinaryDeathPrompt)
    End Function

    Friend ReadOnly Property RecordAfterRespawn As Boolean
        Get
            Return _returnPlan.RecordAfterRespawn
        End Get
    End Property

    Friend Function SetRecordAfterRespawn(enabled As Boolean) As Boolean
        If _returnPlan.RecordAfterRespawn = enabled Then Return True
        Dim plan = _returnPlan.Copy()
        plan.RecordAfterRespawn = enabled
        Return StorePlan(plan)
    End Function

    Friend Sub AutoRespawnChanged()
        If _returnPlan.Enabled AndAlso Not RecordingRespawnRoute AndAlso _combatRunning IsNot Nothing AndAlso _combatRunning() Then CombatChanged()
    End Sub

    Public Sub CombatChanged()
        ResetReturnCheckpoint()
        Dim wasNavigating = ReturnRecoveryActive OrElse _targets IsNot Nothing OrElse _pendingWalk
        _returnState = New RespawnState()
        Halt(If(wasNavigating, If(_combatRunning(), "Navigation stopped because the account or respawn settings changed.",
                                  "Navigation stopped because this account was stopped."), "Navigation stopped."))
        _setup.Enabled = Not _combatRunning()
        _record.Enabled = _setup.Enabled
        If ShouldPoll() Then
            _timer.Start()
        Else
            _timer.Stop()
            If Not _busy Then ReleaseCapture()
        End If
        ShowReturnPlan()
    End Sub

    Private Function PlanPath() As String
        Dim name = Path.GetFileNameWithoutExtension(_file)
        Dim slot As Long
        If Not name.StartsWith("map-", StringComparison.OrdinalIgnoreCase) OrElse
            Not Long.TryParse(name.Substring(4), Globalization.NumberStyles.None, Globalization.CultureInfo.InvariantCulture, slot) OrElse slot < 1 Then
            slot = _window.Number
        End If
        Return Path.Combine(Path.GetDirectoryName(_file), $"return-{slot}.json")
    End Function

    Private Sub BuildReturnControls(layout As FlowLayoutPanel)
        Try
            _returnPlan = _routeFiles.Load(_sharedRoutes)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException OrElse TypeOf ex Is InvalidDataException
            _returnPlan = New RespawnPlan()
            _notice.Text = "Could not load the route folder. " & ex.Message
        End Try
        _enableReturn.Checked = _returnPlan.Enabled
        Dim learn = ActionButton("Learn death prompt…", Sub() LearnPrompt())
        _mapChoice.Items.Add(RespawnPlan.BuiltInMap)
        If Not _returnPlan.OtherMaps.Keys.Contains(RespawnPlan.JinaMap, StringComparer.OrdinalIgnoreCase) Then _mapChoice.Items.Add(RespawnPlan.JinaMap)
        _mapChoice.Items.AddRange(_returnPlan.OtherMaps.Keys.OrderBy(Function(name) name).ToArray())
        _mapChoice.SelectedIndex = Math.Max(0, _mapChoice.Items.IndexOf(_routeFiles.InitialMap))
        LoadMapFields()
        Dim mapRow As New FlowLayoutPanel With {.AutoSize = True}
        mapRow.Controls.AddRange({_mapChoice, ActionButton("Learn map…", Sub() LearnMap()),
            ActionButton("Use recorded return route", AddressOf UseRecordedRoute), ActionButton("Follow saved farm route", AddressOf TestReturnRoute)})
        Dim limits As New FlowLayoutPanel With {.AutoSize = True}
        limits.Controls.AddRange({learn,
            New Label With {.AutoSize = True, .Text = "Spawn radius"}, _spawnRadius,
            New Label With {.AutoSize = True, .Text = "Farm radius"}, _farmRadius,
            New Label With {.AutoSize = True, .Text = "Combat resumes on arrival."}})
        _setup.Controls.AddRange({mapRow, limits})
        If _sharedRoutes IsNot Nothing Then
            _setup.Controls.Add(New Label With {.AutoSize = True, .MaximumSize = New Size(660, 0), .Tag = "accent",
                .Text = "All characters share routes and radii. Save farming route replaces the primary. Alternatives use the same spawn and farm."})
        End If
        layout.Controls.AddRange({_setup, _planLabel})
        AddHandler _enableReturn.CheckedChanged, Sub()
            If _updatingReturn Then Return
            Dim enabled = _returnPlan.Enabled
            Dim plan = _returnPlan.Copy()
            plan.Enabled = _enableReturn.Checked
            StorePlan(plan)
            If Not _returnPlan.Enabled Then ClearReturnCheckpoint()
            If enabled <> _returnPlan.Enabled AndAlso Not RecordingRespawnRoute AndAlso _combatRunning IsNot Nothing AndAlso _combatRunning() Then CombatChanged()
        End Sub
        AddHandler _mapChoice.SelectedIndexChanged, Sub() LoadMapFields()
        For Each field In {_spawnRadius, _farmRadius}
            AddHandler field.ValueChanged, Sub() EditPlan()
        Next
        ShowReturnPlan()
    End Sub

    Private Sub TestReturnRoute()
        If Not Ready(AddressOf TestReturnRoute, forWalking:=True) Then Return
        ' The editor can still be showing the last map this slot used.
        ' Only a fresh map and living character can select a walk.
        Dim name = _currentMap
        Dim selected = _returnPlan.ForMap(name)
        ' If the walk cannot start, leave X/Y visible in the editor.
        ' BeginWalk reclaims the map through Ready when it starts.
        _mapCleanupPending = False
        If selected Is Nothing OrElse Not selected.HasRoute(name) Then
            _notice.Text = $"No saved farm route for {name}. Check the route file or save a walk on this map."
            Return
        End If
        If name <> EditingMap Then _mapChoice.SelectedItem = name
        If selected.FindStart(RecordingOwner(_latestReading), name, _position.Value) Is Nothing Then
            Dim spawn = selected.Route.First()
            _notice.Text = $"Move within {selected.SpawnRadius} units of {spawn.X} / {spawn.Y} or within {FarmRouteJoin.Radius} units of a later {name} breadcrumb, then follow the route again."
            Return
        End If
        BeginWalk(selected.WalkingWaypoints(), selected.Route, selected)
    End Sub

    Private Sub LoadMapFields()
        Dim selected = _returnPlan.ForMap(EditingMap)
        _updatingReturn = True
        If _saved Is Nothing OrElse _saved.RouteMap <> EditingMap Then
            _saved = _routeFiles.LoadManual(EditingMap)
            SetDestination(If(_saved.Spot.HasValue AndAlso Valid(_saved.Spot.Value), _saved.Spot.Value, MapPoint.Empty))
        End If
        _spawnRadius.Maximum = selected.MaxSpawnRadius(EditingMap)
        _spawnRadius.Value = Math.Clamp(selected.SpawnRadius, 1, CInt(_spawnRadius.Maximum))
        _farmRadius.Value = Math.Clamp(selected.FarmRadius, 1, 15)
        _updatingReturn = False
        ShowReturnPlan()
    End Sub

    Private Sub EditPlan()
        If _updatingReturn Then Return
        Dim plan = _returnPlan.Copy()
        Dim previous = plan.ForMap(EditingMap)
        Dim updated = previous.Copy()
        updated.FarmRadius = CInt(_farmRadius.Value)
        updated.SpawnRadius = Math.Min(CInt(_spawnRadius.Value), updated.MaxSpawnRadius(EditingMap))
        plan.SetMap(EditingMap, updated)
        StorePlan(plan, EditingMap, preferencesOnly:=previous.SpawnRadius = updated.SpawnRadius AndAlso previous.FarmRadius = updated.FarmRadius)
    End Sub

    Private Sub SharedRouteChanged(source As FarmRouteStore, name As String)
        If ReferenceEquals(source, _routeFiles) OrElse IsDisposed OrElse Disposing Then Return
        ' Replace the plan as a unit. The active walk keeps its original
        ' route, steering state and queue until the next return.
        Dim plan = _returnPlan.Copy()
        _routeFiles.ApplySharedRoute(plan, _sharedRoutes, name)
        _returnPlan = plan
        Dim index = _mapChoice.FindStringExact(name)
        If index < 0 Then
            _mapChoice.Items.Add(name)
        ElseIf CStr(_mapChoice.Items(index)) <> name Then
            _mapChoice.Items(index) = name
        End If
        If EditingMap = name Then
            If _playbackMap = name AndAlso _targets Is Nothing AndAlso Not ReturnRecoveryActive Then _playbackRoute = Nothing
            LoadMapFields()
        End If
    End Sub

    Private Function StorePlan(plan As RespawnPlan, Optional validateMap As String = Nothing,
                               Optional preferencesOnly As Boolean = False) As Boolean
        Try
            Dim edited = plan.ForMap(validateMap)
            If plan.Enabled AndAlso (Not plan.Ready() OrElse (edited IsNot Nothing AndAlso edited.Route IsNot Nothing AndAlso edited.Route.Count > 0 AndAlso Not edited.HasRoute(validateMap))) Then
                _notice.Text = "Save a route with separate spawn and farm areas before enabling return after death."
                Return False
            End If
            If _sharedRoutes Is Nothing OrElse validateMap Is Nothing Then
                _routeFiles.Save(plan, validateMap)
            ElseIf preferencesOnly Then
                _routeFiles.SavePreferences(plan, validateMap)
            Else
                _sharedRoutes.Save(_routeFiles, validateMap, plan.ForMap(validateMap))
                edited.PreviousSpawnRadius = Nothing
            End If
            _returnPlan = plan
            If validateMap Is Nothing OrElse _targets Is Nothing OrElse validateMap = GroundRouteMap() Then
                _generation += 1
                _cameraDrag?.ReleaseButtons()
            End If
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException OrElse TypeOf ex Is InvalidDataException
            _notice.Text = "Could not save return settings: " & ex.Message
            Return False
        Finally
            _updatingReturn = True
            _enableReturn.Checked = _returnPlan.Enabled
            _updatingReturn = False
            LoadMapFields()
        End Try
    End Function

    Private Sub ShowReturnPlan()
        UpdateFarmTrail()
        Dim message = If(_returnPlan.Message Is Nothing, "Uses the built-in Aceptar death prompt.", "Uses the learned death prompt.")
        Dim selected = _returnPlan.ForMap(EditingMap)
        If selected.HasRoute(EditingMap) Then
            Dim a = selected.Route.First(), b = selected.Route.Last()
            _planLabel.Text = $"{EditingMap} · safe zone {a.X}/{a.Y} → farm {b.X}/{b.Y} · {selected.Route.Count} waypoints. {message}"
            If EditingMap = ShambalaRoute.MapName AndAlso ShambalaRoute.IsRecorded(selected) Then
                _planLabel.Text &= $" Background clicks. Portal 78/513 → Entrada a Shambala (0 oro) → within {ShambalaRoute.LandingRadius} of 171/369."
            Else
                _planLabel.Text &= " Movement uses background mouse clicks."
            End If
        Else
            _planLabel.Text = $"{EditingMap} · Record a path from its safe zone to its farming area. {message}"
        End If
        If _routeFiles.Warnings.Count > 0 Then _planLabel.Text &= " Could not load " & String.Join(", ", _routeFiles.Warnings) & "."
    End Sub

    Private Sub UseRecordedRoute()
        If EditingMap <> _saved.RouteMap Then
            _notice.Text = $"The recorded route belongs to {_saved.RouteMap}. Record a route on {EditingMap} first."
            Return
        End If
        SaveRecordedFarmRoute(EditingMap, _saved.Waypoints)
    End Sub

    Friend Function SaveRecordedFarmRoute(map As String, points As List(Of MapPoint)) As Boolean
        Dim previous = _returnPlan.ForMap(map)
        If previous Is Nothing Then
            _notice.Text = "Learn this map before saving a return route."
            Return False
        End If
        Dim candidate = previous.Copy()
        candidate.Route = points?.ToList()
        candidate.HasManualGaps = ReturnMap.ContainsManualGap(points)
        ' A changed recording uses normal navigation. Saving the identical
        ' shared walk again must keep its steering and any verified portal.
        If _sharedRoutes Is Nothing OrElse points Is Nothing OrElse Not previous.Route.SequenceEqual(points) Then
            candidate.RoadOwner = Nothing
        End If
        Dim maxSpawn = candidate.MaxSpawnRadius(map)
        candidate.SpawnRadius = If(previous.Route.Count = 0, maxSpawn, Math.Min(candidate.SpawnRadius, maxSpawn))
        candidate.UseWasd = False
        candidate.ResumeHp = previous.ResumeHp.GetValueOrDefault(_returnPlan.ResumeHp)
        If Not candidate.HasRoute(map) Then
            _notice.Text = "Record at least two valid coordinates, from the spawn area to a separate farming area."
            Return False
        End If
        Dim plan = _returnPlan.Copy()
        plan.SetMap(map, candidate)
        If Not StorePlan(plan, map) Then Return False
        If map = _playbackMap AndAlso _targets Is Nothing AndAlso Not ReturningToFarm AndAlso Not WaitingForWaypoint Then _playbackRoute = Nothing
        _mapChoice.SelectedItem = map
        UpdateFarmTrail()
        Return True
    End Function

    Private Function CaptureSetupFrame() As Task(Of GameTextReading)
        Return Task.Run(Function()
            Using capture As New BackgroundPixelCapture(_window.Handle, _window.Pid)
                Return CharacterNameReader.CaptureRegion(capture, New Rectangle(MapPoint.Empty, GameSize), GameSize)
            End Using
        End Function)
    End Function

    Private Async Sub LearnMap()
        If _learningPrompt OrElse (_combatRunning IsNot Nothing AndAlso _combatRunning()) Then Return
        If Not Ready(AddressOf LearnMap, namedMap:=False) Then Return
        _learningPrompt = True
        Halt("Select a landmark unique to this map.")
        Dim generation = _generation
        _setup.Enabled = False
        Try
            Dim frame = Await CaptureSetupFrame()
            If IsDisposed OrElse generation <> _generation Then Return
            Dim readout = FindMapReadout(frame)
            If readout.IsEmpty Then
                _notice.Text = "Open the map at 1024 × 768 with its X/Y readout visible."
                Return
            End If
            If readout.Size = CompactMapSize Then
                _notice.Text = "Press M to expand the map before marking its landmark."
                Return
            End If
            Dim mapFrame = Crop(frame, readout)
            Dim knownMap = IdentifyMap(frame, mapFrame, _returnPlan)
            If knownMap = RespawnPlan.BuiltInMap OrElse (knownMap = RespawnPlan.JinaMap AndAlso Not _returnPlan.OtherMaps.ContainsKey(knownMap)) Then
                _mapChoice.SelectedItem = knownMap
                _notice.Text = $"{knownMap} is already recognized. Record from its safe zone to its farming area."
                Return
            End If
            Dim name = Microsoft.VisualBasic.Interaction.InputBox("Name this map. To update a landmark, enter its saved name.", "Learn map").Trim()
            If name = "" OrElse IsDisposed OrElse generation <> _generation Then Return
            If name.Length > 50 OrElse name.Equals(RespawnPlan.BuiltInMap, StringComparison.OrdinalIgnoreCase) OrElse
                (name.Equals(RespawnPlan.JinaMap, StringComparison.OrdinalIgnoreCase) AndAlso Not _returnPlan.OtherMaps.Keys.Contains(name, StringComparer.OrdinalIgnoreCase)) Then
                _notice.Text = "Choose a map name of up to 50 characters. Mandara and Jina are built in."
                Return
            End If
            Dim priorName = _returnPlan.OtherMaps.Keys.FirstOrDefault(Function(label) String.Equals(label, name, StringComparison.OrdinalIgnoreCase))
            If priorName IsNot Nothing Then name = priorName
            Using bitmap = frame.CreateBitmap(), picker As New PixelPickerForm(bitmap, "Mark a fixed label unique to " & name, markBar:=True, textArea:=True)
                If picker.ShowDialog(FindForm()) <> DialogResult.OK OrElse IsDisposed OrElse generation <> _generation Then Return
                Dim artwork = New Rectangle(510, 0, GameSize.Width - 510, 503)
                artwork.Offset(readout.X - MapArea.X, readout.Y - MapArea.Y)
                If Not artwork.Contains(picker.BarArea) Then
                    _notice.Text = "Mark a fixed label inside the map, above the coordinate readout."
                    Return
                End If
                Dim landmark = PromptPattern.Learn(bitmap, picker.BarArea)
                If landmark Is Nothing Then
                    _notice.Text = "Mark a tightly framed, high-contrast map label, up to 420 × 100 pixels."
                    Return
                End If
                Dim canonical = landmark.Area
                canonical.Offset(MapArea.X - readout.X, MapArea.Y - readout.Y)
                landmark.Area = canonical
                Dim plan = _returnPlan.Copy()
                Dim learned = If(plan.ForMap(name), New ReturnMap With {.SpawnRadius = ReturnMap.DefaultSpawnRadius}).Copy()
                learned.Landmark = landmark
                plan.SetMap(name, learned)
                If IdentifyMap(frame, mapFrame, plan) <> name Then
                    _notice.Text = "This view also matches another saved map. Relearn its landmark using text unique to that map."
                    Return
                End If
                If StorePlan(plan, name) Then
                    If priorName Is Nothing Then _mapChoice.Items.Add(name)
                    _mapChoice.SelectedItem = name
                    _notice.Text = $"Learned {name}. Record a path from its safe zone to the farming zone."
                End If
            End Using
        Catch ex As Exception
            If Not IsDisposed Then _notice.Text = "Could not learn map: " & ex.Message
        Finally
            _learningPrompt = False
            If Not IsDisposed Then _setup.Enabled = _combatRunning Is Nothing OrElse Not _combatRunning()
        End Try
    End Sub

    Private Async Sub LearnPrompt()
        If _learningPrompt OrElse (_combatRunning IsNot Nothing AndAlso _combatRunning()) Then Return
        _learningPrompt = True
        Halt("Select the death text, then the respawn button.")
        _setup.Enabled = False
        Dim generation = _generation
        Try
            Dim frame = Await CaptureSetupFrame()
            If IsDisposed OrElse generation <> _generation Then Return
            If frame Is Nothing Then
                _notice.Text = "Restore this game window at 1024 × 768 with the death prompt visible."
                Return
            End If
            Using bitmap = frame.CreateBitmap()
                Dim plan = _returnPlan.Copy()
                For i = 0 To 1
                    Dim title = If(i = 0, "Mark the distinctive death message text", "Mark the respawn button around its label")
                    Using picker As New PixelPickerForm(bitmap, title, markBar:=True, textArea:=True)
                        If picker.ShowDialog(FindForm()) <> DialogResult.OK OrElse IsDisposed OrElse generation <> _generation Then Return
                        Dim pattern = PromptPattern.Learn(bitmap, picker.BarArea)
                        If pattern Is Nothing Then
                            _notice.Text = "Select a tight rectangle around readable text (up to 420 × 100)."
                            Return
                        End If
                        If i = 0 Then
                            plan.Message = pattern
                        Else
                            plan.Button = pattern
                        End If
                    End Using
                Next
                If plan.Message.Area.IntersectsWith(plan.Button.Area) Then
                    _notice.Text = "Select separate rectangles for the death text and respawn button."
                    Return
                End If
                StorePlan(plan)
            End Using
        Catch ex As Exception
            If Not IsDisposed Then _notice.Text = "Could not learn the death prompt: " & ex.Message
        Finally
            _learningPrompt = False
            If Not IsDisposed Then _setup.Enabled = _combatRunning Is Nothing OrElse Not _combatRunning()
        End Try
    End Sub

    Private Class NavigationReading
        Public Character As String = ""
        Public MapName As String = ""
        Public Hp As Integer?
        Public Mana As Integer?
        Public Prompt As Boolean?
        Public OrdinaryDeathPrompt As Boolean
        Public RespawnButton As MapPoint?
        Public Position As MapPoint?
        Public DisplayPosition As MapPoint?
        Public ReadoutArea As Rectangle
        Public MapPanelVisible As Boolean
        Public CompactMapVisible As Boolean
        Public CompactRouteConfirmed As Boolean
        Public HoldForResize As Boolean
        Public MoveMapOffChat As Boolean
        Public MapWait As String = ""
        Public MapLayoutAmbiguous As Boolean
        Public ReadOnly Property RouteLayoutVerified As Boolean
            Get
                Return Not MapLayoutAmbiguous AndAlso (Not CompactMapVisible OrElse CompactRouteConfirmed)
            End Get
        End Property
        Public CanRequestMap As Boolean
        Public HudPanel As Rectangle
        Public InventoryInspected As Boolean
        Public OtherPanelOpen As Boolean
        Public NpcChatOpen As Boolean
        Public SkillPanel As Rectangle
        Public Portal As PortalView
        Public NoticePanels As New List(Of Rectangle)
        Public Inventory As Rectangle
        Public ExtraInventory As Rectangle
        Public MapPanel As Rectangle
        Public CoordinateStrip As Rectangle
        Public CapturedAt As Long
        Public GameFrame As GameTextReading
    End Class

    Private Shared Function ReadNavigation(capture As BackgroundPixelCapture, readMap As Boolean, returning As Boolean,
                                           hud As Rectangle, plan As RespawnPlan, tolerance As Integer, readPortal As Boolean) As NavigationReading
        Dim reading As New NavigationReading()
        Dim fullClient As New Rectangle(MapPoint.Empty, GameSize)
        Dim region = fullClient
        If Not fullClient.Contains(hud) Then hud = Rectangle.Empty
        If Not readMap Then
            region = Rectangle.Union(plan.PromptArea(GameSize), DeathDialogReader.CaptureArea(GameSize))
            If Not hud.IsEmpty Then region = Rectangle.Union(region, hud)
        End If
        ' Map transitions, the movable panel, and the living character must come from the same frame.
        Dim frame = CharacterNameReader.CaptureRegion(capture, region, GameSize)
        If frame Is Nothing Then Return reading
        Return InspectNavigationFrame(frame, readMap, returning, hud, plan, tolerance, readPortal)
    End Function

    Private Shared Function InspectNavigationFrame(frame As GameTextReading, readMap As Boolean, returning As Boolean,
                                                   hud As Rectangle, plan As RespawnPlan, tolerance As Integer, readPortal As Boolean) As NavigationReading
        Dim reading As New NavigationReading()
        reading.CapturedAt = Environment.TickCount64
        If readMap Then
            reading.GameFrame = frame
            reading.ReadoutArea = FindMapReadout(frame, reading.MapPanelVisible, reading.CompactMapVisible, reading.MapLayoutAmbiguous)
            InspectReturnPanels(frame, reading)
            If readPortal Then InspectShambalaPortal(frame, reading, plan)
            InspectGroundPanels(frame, reading)
        End If
        If returning Then
            reading.RespawnButton = plan.RespawnButton(frame)
            reading.Prompt = reading.RespawnButton.HasValue
            If plan.Message IsNot Nothing AndAlso Not reading.Prompt.Value Then
                reading.RespawnButton = DeathDialogReader.FindButton(frame)
                reading.OrdinaryDeathPrompt = reading.RespawnButton.HasValue
            End If
        End If
        If readMap AndAlso Not reading.ReadoutArea.IsEmpty Then
            Dim mapFrame = Crop(frame, reading.ReadoutArea)
            If Not reading.DisplayPosition.HasValue Then reading.DisplayPosition = ReadMapPosition(mapFrame)
            If Not reading.CompactMapVisible Then reading.MapName = IdentifyMap(frame, mapFrame, plan)
            If reading.MapName <> "" Then reading.Position = reading.DisplayPosition
        End If
        Dim ownerHud As HudBarProposal = Nothing
        If Not hud.IsEmpty Then ownerHud = HudBarProposal.Find(Crop(frame, hud))
        If ownerHud Is Nothing AndAlso readMap AndAlso returning Then ownerHud = HudBarProposal.Find(frame)
        If ownerHud IsNot Nothing Then
            reading.Character = CharacterNameReader.Decode(ownerHud.Frame.Pixels, CharacterNameReader.FrameWidth, 0)
            reading.Hp = ownerHud.Percent(ownerHud.Health, tolerance)
            If returning AndAlso readMap Then reading.Mana = ownerHud.Percent(ownerHud.Mana, 0)
            reading.HudPanel = ownerHud.Frame.CapturedArea
        End If
        If readMap Then
            ' Both opening and closing require the same living character and an unobstructed input receiver.
            Dim liveHp As Integer
            Dim liveName = MapRequestCharacter(frame, plan, False, liveHp, reading.HudPanel, ownerHud)
            If liveName <> "" Then
                reading.Character = liveName
                If Not reading.Hp.HasValue Then reading.Hp = liveHp
                If Not reading.Prompt.HasValue Then reading.Prompt = False
                reading.CanRequestMap = True
            End If
        End If
        Return reading
    End Function

    Friend Shared Function MapRequestCharacter(frame As GameTextReading, plan As RespawnPlan, Optional mapPanelVisible As Boolean? = Nothing,
                                              Optional ByRef liveHp As Integer = 0, Optional ByRef hudPanel As Rectangle = Nothing,
                                              Optional ownerHud As HudBarProposal = Nothing) As String
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse frame.ClientSize <> GameSize OrElse
            frame.CapturedArea <> New Rectangle(MapPoint.Empty, GameSize) Then Return ""
        Dim visible = mapPanelVisible.GetValueOrDefault()
        If Not mapPanelVisible.HasValue Then FindMapReadout(frame, visible)
        If visible Then Return ""
        ' The movable nameplate and HP bar identify live play even with inventory or skills open.
        Dim panel = If(ownerHud, HudBarProposal.Find(frame))
        If panel Is Nothing Then Return ""
        liveHp = panel.Percent(panel.Health, 0)
        If liveHp <= 0 Then Return ""
        hudPanel = panel.Frame.CapturedArea
        Dim name = CharacterNameReader.Decode(panel.Frame.Pixels, CharacterNameReader.FrameWidth, 0)
        If Not KeyPresserSettings.IsCharacterName(name) Then Return ""
        If DeathDialogReader.FindButton(frame).HasValue Then Return ""
        If plan.Message IsNot Nothing AndAlso plan.Button IsNot Nothing AndAlso plan.Message.Valid() AndAlso plan.Button.Valid() AndAlso
            plan.RespawnButton(frame).HasValue Then Return ""
        Return name
    End Function

    Friend Shared Function RouteLandmarkArea(mapName As String, plan As RespawnPlan, panel As Rectangle) As Rectangle
        If String.IsNullOrEmpty(mapName) OrElse plan Is Nothing OrElse panel.IsEmpty Then Return Rectangle.Empty
        Dim pattern = If(mapName = RespawnPlan.BuiltInMap, RespawnPlan.MandaraVillage, plan.ForMap(mapName)?.Landmark)
        If pattern Is Nothing Then Return Rectangle.Empty
        ' Learned and built-in landmarks are saved relative to the game's original right-hand panel.
        Dim area = pattern.Area
        area.Offset(panel.X - MapArea.X, panel.Y)
        Return area
    End Function

    Friend Shared Function IdentifyMap(frame As GameTextReading, mapFrame As GameTextReading, plan As RespawnPlan) As String
        If mapFrame IsNot Nothing AndAlso mapFrame.CapturedArea.Size = CompactMapSize Then Return ""
        Dim name = If(Coordinates(mapFrame).HasValue, RespawnPlan.BuiltInMap, "")
        ' Learned rectangles are stored in the original panel layout, including older plans.
        If mapFrame IsNot Nothing AndAlso mapFrame.CapturedArea.Location <> MapArea.Location Then
            Dim canonical = frame.CapturedArea
            canonical.Offset(MapArea.X - mapFrame.CapturedArea.X, MapArea.Y - mapFrame.CapturedArea.Y)
            frame = New GameTextReading With {.ClientSize = frame.ClientSize, .CapturedArea = canonical, .Pixels = frame.Pixels}
        End If
        If name = "" AndAlso mapFrame IsNot Nothing AndAlso RespawnPlan.MandaraVillage.Matches(frame) AndAlso ReadMapPosition(mapFrame).HasValue Then
            name = RespawnPlan.BuiltInMap
        End If
        Dim jina = mapFrame IsNot Nothing AndAlso JinaRoute.IsVisible(frame)
        For Each entry In plan.OtherMaps
            Dim marker = entry.Value.Landmark
            ' Saved built-in Jina routes contain a serialized copy of the original JINA TOWN template.
            Dim nativeJinaRoute = jina AndAlso entry.Key.Equals(RespawnPlan.JinaMap, StringComparison.OrdinalIgnoreCase) AndAlso
                marker.Area = RespawnPlan.JinaLabel.Area AndAlso marker.Light.SequenceEqual(RespawnPlan.JinaLabel.Light) AndAlso
                marker.Dark.SequenceEqual(RespawnPlan.JinaLabel.Dark)
            If marker.Matches(frame) OrElse nativeJinaRoute Then
                If name <> "" Then Return ""
                name = entry.Key
            End If
        Next
        If jina Then
            If name = RespawnPlan.BuiltInMap Then Return ""
            ' A learned name may already own this map's route in an older profile.
            If name = "" AndAlso Not plan.OtherMaps.Keys.Contains(RespawnPlan.JinaMap, StringComparer.OrdinalIgnoreCase) Then Return RespawnPlan.JinaMap
        End If
        Return name
    End Function

    Friend Shared Function Crop(frame As GameTextReading, box As Rectangle) As GameTextReading
        If frame.CapturedArea = box Then Return frame
        Dim pixels(box.Width * box.Height - 1) As Integer
        Dim start = (box.Y - frame.CapturedArea.Y) * frame.CapturedArea.Width + box.X - frame.CapturedArea.X
        For row = 0 To box.Height - 1
            Array.Copy(frame.Pixels, start + row * frame.CapturedArea.Width, pixels, row * box.Width, box.Width)
        Next
        Return New GameTextReading With {.CapturedArea = box, .ClientSize = frame.ClientSize, .Pixels = pixels}
    End Function

    Private Async Function HandleReturn(sample As NavigationReading, now As Long) As Task
        Dim loginReturn = _loginSpawn IsNot Nothing
        If loginReturn AndAlso CheckingLoginSpawn(sample, now) Then Return
        If _interrupted() Then
            If BlocksCombat Then HaltReturn("Return interrupted by login or disconnect.")
            Return
        End If
        Dim stale = sample.CapturedAt > 0 AndAlso now - sample.CapturedAt > 1500
        If now - sample.CapturedAt > 1500 Then sample = New NavigationReading()
        If Not sample.Position.HasValue OrElse sample.Portal = PortalView.Blocked OrElse sample.OtherPanelOpen Then _transit?.Invalidate()
        If Not IsRouteDeathFrame(sample) Then
            If ReturnNeedsCoordinates AndAlso HoldForInventory(sample, now, Nothing) Then Return
            If _transit IsNot Nothing AndAlso Await DockShambalaMap(sample, now) Then Return
            If _coveredStep IsNot Nothing AndAlso HandleCoveredGroundStep(sample, now) Then Return
        End If
        Dim previousPhase = _returnState.Phase
        Dim prompt = If((_returnState.FollowingOrdinaryRespawn OrElse HandlingRouteDeath) AndAlso sample.OrdinaryDeathPrompt, CType(True, Boolean?), sample.Prompt)
        If CheckingReturnCheckpoint(sample, now, prompt) Then Return
        Dim position = sample.Position
        Dim checkingHealth = _returnState.RecheckingHealth
        If checkingHealth OrElse (previousPhase = RespawnPhase.Walking AndAlso sample.Hp.Equals(0)) Then
            If Not ClearRouteHealthFrame(sample) OrElse sample.CompactMapVisible OrElse _targets Is Nothing OrElse
                _targets.Count = 0 OrElse sample.Character <> _recordingCharacter?.Invoke() OrElse
                (checkingHealth AndAlso Not sample.CanRequestMap) Then position = Nothing
        End If
        If WaitingForWaypoint AndAlso AwaitingShambalaLanding() AndAlso sample.MapName = ShambalaRoute.MapName AndAlso
            Not ClearShambalaLanding(sample) Then position = Nothing
        Dim issue = ""
        If ReturnNeedsCoordinates AndAlso (Not position.HasValue OrElse sample.Character = "" OrElse Not sample.Hp.HasValue OrElse Not prompt.HasValue) Then
            issue = If(stale,
                       "The game image is stale. Waiting for a new frame.", RouteReadingWait(sample, now))
            If WaitingForWaypoint AndAlso AwaitingShambalaLanding() AndAlso sample.Position.HasValue AndAlso Not position.HasValue Then
                issue = $"Waiting for an unobstructed Shambala landing within {ShambalaRoute.LandingRadius} units of {ShambalaRoute.Landing.X} / {ShambalaRoute.Landing.Y}."
            End If
        End If
        Dim wasTraveling = ReturningToFarm OrElse WaitingForWaypoint
        Dim action = _returnState.Observe(_returnPlan, now, sample.Character, sample.Hp, prompt, position, sample.MapName, sample.CapturedAt, issue, _autoRespawn())
        If (wasTraveling OrElse checkingHealth) AndAlso _returnState.RetryingDeath Then
            If _returnState.RecheckingHealth Then
                If wasTraveling Then HoldForHealthRecheck()
            Else
                Halt(_returnState.Notice)
            End If
            If wasTraveling Then ClearReturnCheckpoint()
        ElseIf previousPhase <> RespawnPhase.ConfirmDeath AndAlso _returnState.Phase = RespawnPhase.ConfirmDeath Then
            ClearReturnCheckpoint()
        End If
        If previousPhase <> RespawnPhase.Paused AndAlso _returnState.Phase = RespawnPhase.Paused Then
            EndFarmDiagnostics(False, _returnState.Notice)
            If wasTraveling AndAlso ((sample.Character <> "" AndAlso sample.Character <> _playbackOwner) OrElse
                (sample.MapName <> "" AndAlso sample.MapName <> _returnState.ActiveMap)) Then ClearReturnCheckpoint()
            RaiseEvent ReturnFailed(_returnState.Notice)
        End If
        Select Case action
            Case RespawnAction.ClickRespawn
                If _returnState.RetryingDeath AndAlso _recordingCharacter?.Invoke() <> sample.Character Then
                    HaltReturn("Cannot confirm the account character for another respawn.")
                    Return
                End If
                RaiseEvent CharacterDeathConfirmed()
                Dim rect As NativeMethods.RECT
                If Not _autoRespawn() OrElse Not sample.RespawnButton.HasValue OrElse Not KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) OrElse NativeMethods.IsIconic(_window.Handle) OrElse
                    KeyPresserInput.BackgroundReceiver(_window.Handle, _window.Pid) <> _window.Handle OrElse
                    Not NativeMethods.GetClientRect(_window.Handle, rect) OrElse rect.Right <> GameSize.Width OrElse rect.Bottom <> GameSize.Height Then
                    HaltReturn("Respawn target window changed.")
                    Return
                End If
                Dim button = sample.RespawnButton.Value
                Dim xy As New IntPtr((button.Y << 16) Or button.X)
                If Not NativeMethods.PostMessage(_window.Handle, &H200, IntPtr.Zero, xy) OrElse
                    Not NativeMethods.PostMessage(_window.Handle, &H201, New IntPtr(1), xy) OrElse
                    Not NativeMethods.PostMessage(_window.Handle, &H202, IntPtr.Zero, xy) Then
                    HaltReturn("Could not click respawn.")
                Else
                    RouteStatus("Clicked Aceptar. Waiting for the character to respawn.")
                    RaiseEvent RespawnRequested()
                End If
            Case RespawnAction.StartRoute
                RaiseEvent ReturnStarted(_returnState.ActiveMap)
                If Not SetRouteSteering(sample.Character, _returnState.ActiveMap, _returnState.ActiveRoute) Then Return
                _stepFrom = Nothing
                Dim entry = _returnState.RouteEntry
                If Not JoinFarmRoute(entry, sample.Position.Value) Then
                    HaltReturn("Cannot confirm a walking leg near the current position.")
                    Return
                End If
                BeginJoinedTrail(_returnState.ActiveMap, sample.Character, entry)
                If _recordedLegOrigin.HasValue AndAlso ReturnMap.IsManualGap(_recordedLegOrigin.Value, _targets.Peek()) Then
                    WatchNextWaypoint(now, reason:="Gap in the recorded path.")
                Else
                    RouteStatus($"Joining at {entry.Anchor.X} / {entry.Anchor.Y}. Preparing the camera for the return.")
                End If
                If Not loginReturn Then RaiseEvent LivingRespawnConfirmed(sample.Character)
            Case RespawnAction.WaitForSavedSpawn
                RaiseEvent LivingRespawnConfirmed(sample.Character)
            Case RespawnAction.RejoinRoute
                Dim entry = _returnState.RouteEntry
                If Not JoinFarmRoute(entry, sample.Position.Value) Then
                    HaltReturn("Cannot confirm the route near the held waypoint.")
                    Return
                End If
                RouteStatus($"Rejoining the closest breadcrumb at {entry.Anchor.X} / {entry.Anchor.Y}.")
            Case RespawnAction.ReachedWaypoint
                If AwaitingShambalaLanding() Then
                    FinishShambalaLanding()
                    Return
                End If
                If LastRoadBend() AndAlso AtWalkDestination(sample.Position.Value) Then _targets.Dequeue()
                _recordedLegOrigin = _targets.Dequeue()
                _joinTarget = Nothing
                _extraBreadcrumb = False
                If _targets.Count = 0 Then
                    _targets = Nothing
                    AwaitFarmArrival(now)
                Else
                    RouteStatus("Waypoint confirmed. Resuming the saved route.")
                End If
            Case RespawnAction.OfferRecording
                OfferRecordingAfterSpawnCheck()
                RaiseEvent LivingRespawnConfirmed(sample.Character)
            Case RespawnAction.AdvanceRoute
                Await Advance(sample.Position.Value, now, sample)
            Case RespawnAction.None
                If ReturnRecoveryActive Then RouteStatus(_returnState.Notice)
        End Select
        RememberReturnCheckpoint(sample, now)
        If _returnState.Phase = RespawnPhase.Paused Then _targets = Nothing
        If BlocksCombat Then _notice.Text = RecoveryNotice
        If previousPhase = RespawnPhase.AwaitArrival AndAlso _returnState.Phase = RespawnPhase.Monitoring Then
            EndFarmDiagnostics(True, "Confirmed living arrival")
            _arrivalCamera?.ConfirmArrival()
            _arrivalCamera = Nothing
            _arrivalObstacles?.ConfirmArrival()
            _arrivalObstacles = Nothing
            _arrivalSteering?.ConfirmArrival()
            _arrivalSteering = Nothing
            ClearReturnCheckpoint()
            _notice.Text = $"Inside the {_returnState.ActiveMap} farm radius at {position.Value.X} / {position.Value.Y}. Combat resumed."
            RaiseEvent ReturnSucceeded(_returnState.ActiveMap)
            RaiseEvent FarmingAreaReached()
        End If
    End Function

    Private Sub WatchNextWaypoint(now As Long, Optional restartOrigin As MapPoint? = Nothing, Optional reason As String = "",
                                  Optional rejoinIndex As Integer = -1)
        Dim radius = WaypointRadius()
        If AwaitingShambalaLanding() Then radius = ShambalaRoute.LandingRadius
        _returnState.WaitForWaypoint(_targets.Peek(), radius, now, restartOrigin, reason, includeFarm:=LastRoadBend(), rejoinIndex:=rejoinIndex)
        _notice.Text = RecoveryNotice
        _timer.Start()
    End Sub

    Friend Sub HoldBlockedWaypoint(reason As String, now As Long)
        If _returnState.Phase <> RespawnPhase.Walking OrElse _returnState.ActiveRoute Is Nothing OrElse
            _targets Is Nothing OrElse _targets.Count = 0 Then
            If _targets IsNot Nothing AndAlso _targets.Count > 0 Then
                Dim nextPoint = _targets.Peek()
                reason &= $" Walk stopped before {nextPoint.X} / {nextPoint.Y} on {_manualMap}. Clear the path and restart the walk."
            End If
            Halt(reason)
            Return
        End If
        Dim remaining = _targets
        Dim pending = PendingFarmIndex(_returnState.ActiveRoute.WalkingWaypoints())
        If OnTimedPortalApproach(_targets.Peek()) OrElse
            (_recordedLegOrigin.HasValue AndAlso ReturnMap.IsManualGap(_recordedLegOrigin.Value, _targets.Peek())) Then pending = -1
        Dim extra = _extraBreadcrumb
        Halt(reason)
        _targets = remaining
        If Not SetRouteSteering(_playbackOwner, _returnState.ActiveMap, _returnState.ActiveRoute) Then Return
        _extraBreadcrumb = extra
        WatchNextWaypoint(now, reason:=reason, rejoinIndex:=pending)
    End Sub

    ' The account owner has already matched the same live process, start time, slot and verified character.
    Friend Function RestoreInterruptedWaypoint(character As String, mapName As String, waypoint As MapPoint,
                                               Optional origin As MapPoint? = Nothing, Optional savedIndex As Integer = -1,
                                               Optional checkpointRoute As ReturnMap = Nothing) As Boolean
        If Not ReturnEnabledForSession() OrElse _returnState.Phase <> RespawnPhase.Monitoring OrElse
            Not KeyPresserSettings.IsCharacterName(character) OrElse _recordingCharacter Is Nothing OrElse
            Not String.Equals(character, _recordingCharacter(), StringComparison.Ordinal) Then Return False
        If savedIndex < 0 AndAlso checkpointRoute Is Nothing AndAlso _sharedRoutes IsNot Nothing Then
            Dim restored = RestoreAlternativeHandoff(character, mapName, waypoint)
            If restored.HasValue Then Return restored.Value
        End If
        Dim path = _returnPlan.ForMap(mapName)
        If checkpointRoute IsNot Nothing Then
            If If(checkpointRoute.PrimaryRoute, checkpointRoute) IsNot path Then Return False
            path = checkpointRoute
        End If
        If _interrupted() OrElse path Is Nothing OrElse Not path.HasRoute(mapName) Then
            HaltReturn($"Could not restore the saved return on {mapName}. Check this character's game and saved route.")
            Return False
        End If
        Dim points = path.WalkingWaypoints()
        Dim index = If(savedIndex >= 0, savedIndex, points.IndexOf(waypoint))
        If index < 0 OrElse index >= points.Count OrElse points(index) <> waypoint OrElse
            (savedIndex < 0 AndAlso index <> points.LastIndexOf(waypoint)) Then
            HaltReturn($"Could not identify a unique saved {mapName} waypoint at {waypoint.X} / {waypoint.Y}. Check this character's saved route.")
            Return False
        End If
        Halt("")
        _returnState.RestoreRouteIdentity(character, mapName, path)
        If Not SetRouteSteering(character, mapName, path) Then
            HaltReturn(_notice.Text)
            Return False
        End If
        _targets = New Queue(Of MapPoint)(points.Skip(index))
        Dim afterPortal = _transit IsNot Nothing AndAlso index > points.IndexOf(ShambalaRoute.Landing)
        If afterPortal Then _transit = Nothing
        Dim allowJoin = savedIndex < 0 AndAlso Not origin.HasValue AndAlso index < points.Count - 1 AndAlso
            Not OnTimedPortalApproach(waypoint) AndAlso (index = 0 OrElse Not ReturnMap.IsManualGap(points(index - 1), waypoint))
        BeginPlaybackTrail(mapName, path.Route, character)
        _waypointTotal = points.Count - If(index > 0, 1, 0)
        If origin.HasValue Then
            If index > 0 Then _roadSteering?.SetLeg(points(index - 1), waypoint)
            If index > 0 AndAlso (ReturnMap.OnWalkingLeg(points(index - 1), waypoint, origin.Value) OrElse
                (afterPortal AndAlso points(index - 1) = ShambalaRoute.Landing AndAlso ShambalaRoute.AtLanding(origin.Value)) OrElse
                (TypeOf _roadSteering Is WestboundSteering AndAlso _roadSteering.CanResumeDetour(origin.Value)) OrElse
                (index = 1 AndAlso _roadSteering IsNot Nothing AndAlso _roadSteering.InTownApproach(origin.Value))) Then
                _recordedLegOrigin = points(index - 1)
            Else
                origin = Nothing
            End If
        End If
        WatchNextWaypoint(Environment.TickCount64, origin, rejoinIndex:=If(allowJoin, index, -1))
        Return True
    End Function

    Private Sub PauseReturn(reason As String)
        Dim failed = ReturnRecoveryActive AndAlso reason <> "Navigation stopped."
        _returnState.Pause(reason)
        If failed Then RaiseEvent ReturnFailed(reason)
    End Sub

    Private Sub HaltReturn(reason As String)
        PauseReturn(reason)
        Halt(reason)
    End Sub
End Class
