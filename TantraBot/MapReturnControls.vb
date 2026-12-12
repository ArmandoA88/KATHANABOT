Imports System.IO
Imports System.Text.Json
Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class MapNavigator
    Friend Event CharacterDeathConfirmed()
    Friend Event RespawnRequested()
    Friend Event LivingRespawnConfirmed(character As String)
    Friend Event FarmingAreaReached()

    Private _returnPlan As New RespawnPlan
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
    Private ReadOnly _resumeHp As New NumericUpDown With {.Minimum = 1, .Maximum = 100, .Width = 55}
    Private ReadOnly _spawnRadius As New NumericUpDown With {.Minimum = 1, .Maximum = 15, .Width = 48}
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
            Return RecordingRespawnRoute OrElse _returnState.Phase <> RespawnPhase.Monitoring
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
            Return (CheckingSpawn OrElse ReturningToFarm OrElse WaitingForWaypoint) AndAlso ReturnPolling()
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
        Return ReturnEnabledForSession() AndAlso (_autoRespawn() OrElse _returnState.FollowingOrdinaryRespawn)
    End Function

    Friend ReadOnly Property ReturnRecoveryActive As Boolean
        Get
            Return _returnState.Phase <> RespawnPhase.Monitoring AndAlso _returnState.Phase <> RespawnPhase.Paused
        End Get
    End Property

    Friend ReadOnly Property OwnsRespawnClick As Boolean
        Get
            Return ReturnPolling() AndAlso _autoRespawn() AndAlso Not WaitingForSavedSpawn AndAlso Not WaitingForWaypoint AndAlso Not (CheckingSpawn AndAlso _returnState.FollowingOrdinaryRespawn) AndAlso (ReturnRecoveryActive OrElse
                (_returnState.Phase = RespawnPhase.Monitoring AndAlso _returnState.HasRecentRoute(_returnPlan, Environment.TickCount64)))
        End Get
    End Property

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
        _returnState = New RespawnState()
        Halt("Navigation stopped.")
        _setup.Enabled = Not _combatRunning()
        _useKeys.Enabled = _setup.Enabled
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
            If File.Exists(PlanPath()) Then _returnPlan = If(JsonSerializer.Deserialize(Of RespawnPlan)(File.ReadAllText(PlanPath())), New RespawnPlan())
            ' Ignore incomplete landmark entries when loading older or hand-edited files.
            _returnPlan.OtherMaps = If(_returnPlan.OtherMaps, New Dictionary(Of String, ReturnMap)).Where(
                Function(entry) Not String.IsNullOrWhiteSpace(entry.Key) AndAlso Not entry.Key.Equals(RespawnPlan.BuiltInMap, StringComparison.OrdinalIgnoreCase) AndAlso
                    entry.Value IsNot Nothing AndAlso entry.Value.Landmark IsNot Nothing AndAlso entry.Value.Landmark.Valid()).
                ToDictionary(Function(entry) entry.Key, Function(entry) entry.Value)
            If Not _returnPlan.Ready() Then _returnPlan.Enabled = False
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException
            _returnPlan = New RespawnPlan()
        End Try
        _resumeHp.Value = Math.Clamp(_returnPlan.ResumeHp, 1, 100)
        _spawnRadius.Value = Math.Clamp(_returnPlan.SpawnRadius, 1, 15)
        _farmRadius.Value = Math.Clamp(_returnPlan.FarmRadius, 1, 15)
        _enableReturn.Checked = _returnPlan.Enabled
        Dim learn = ActionButton("Learn death prompt…", Sub() LearnPrompt())
        _mapChoice.Items.Add(RespawnPlan.BuiltInMap)
        If Not _returnPlan.OtherMaps.Keys.Contains(RespawnPlan.JinaMap, StringComparer.OrdinalIgnoreCase) Then _mapChoice.Items.Add(RespawnPlan.JinaMap)
        _mapChoice.Items.AddRange(_returnPlan.OtherMaps.Keys.OrderBy(Function(name) name).ToArray())
        _mapChoice.SelectedIndex = 0
        Dim mapRow As New FlowLayoutPanel With {.AutoSize = True}
        mapRow.Controls.AddRange({_mapChoice, ActionButton("Learn map…", Sub() LearnMap()),
            ActionButton("Use recorded return route", AddressOf UseRecordedRoute), ActionButton("Follow saved farm route", AddressOf TestReturnRoute)})
        Dim limits As New FlowLayoutPanel With {.AutoSize = True}
        limits.Controls.AddRange({learn,
            New Label With {.AutoSize = True, .Text = "Spawn radius"}, _spawnRadius,
            New Label With {.AutoSize = True, .Text = "Farm radius"}, _farmRadius,
            New Label With {.AutoSize = True, .Text = "Resume HP %"}, _resumeHp})
        _setup.Controls.AddRange({mapRow, limits})
        layout.Controls.AddRange({_enableReturn, _setup, _planLabel})
        AddHandler _enableReturn.CheckedChanged, Sub()
            Dim enabled = _returnPlan.Enabled
            EditPlan()
            If enabled <> _returnPlan.Enabled AndAlso Not RecordingRespawnRoute AndAlso _combatRunning IsNot Nothing AndAlso _combatRunning() Then CombatChanged()
        End Sub
        AddHandler _mapChoice.SelectedIndexChanged, Sub() LoadMapFields()
        For Each field In {_spawnRadius, _farmRadius, _resumeHp}
            AddHandler field.ValueChanged, Sub() EditPlan()
        Next
        ShowReturnPlan()
    End Sub

    Private Sub TestReturnRoute()
        Dim selected = _returnPlan.ForMap(EditingMap)
        If selected.HasRoute() AndAlso Not Ready(AddressOf TestReturnRoute, forWalking:=True) Then Return
        If Not selected.HasRoute() OrElse _currentMap <> EditingMap OrElse
            RespawnPlan.Distance(_position.Value, selected.Route.First()) > selected.SpawnRadius Then
            _notice.Text = $"Start in the saved safe zone on {EditingMap} to follow this farming route."
            Return
        End If
        BeginWalk(selected.WalkingWaypoints(), _useKeys.Checked, selected.Route, selected)
    End Sub

    Private Function EditedPlan() As RespawnPlan
        Dim plan = _returnPlan.Copy()
        plan.Enabled = _enableReturn.Checked
        plan.ResumeHp = CInt(_resumeHp.Value)
        If EditingMap = RespawnPlan.BuiltInMap Then
            plan.FarmRadius = CInt(_farmRadius.Value)
            plan.SpawnRadius = CInt(_spawnRadius.Value)
        Else
            Dim old = _returnPlan.ForMap(EditingMap)
            plan.OtherMaps(EditingMap) = New ReturnMap With {.Landmark = old.Landmark, .Route = old.Route, .HasManualGaps = old.HasManualGaps, .RoadOwner = old.RoadOwner,
                .FarmRadius = CInt(_farmRadius.Value), .SpawnRadius = CInt(_spawnRadius.Value)}
        End If
        Return plan
    End Function

    Private Sub LoadMapFields()
        Dim selected = _returnPlan.ForMap(EditingMap)
        _updatingReturn = True
        _spawnRadius.Value = Math.Clamp(selected.SpawnRadius, 1, 15)
        _farmRadius.Value = Math.Clamp(selected.FarmRadius, 1, 15)
        _updatingReturn = False
        ShowReturnPlan()
    End Sub

    Private Sub EditPlan()
        If _updatingReturn Then Return
        StorePlan(EditedPlan(), EditingMap)
    End Sub

    Private Function StorePlan(plan As RespawnPlan, Optional validateMap As String = Nothing) As Boolean
        Try
            Dim edited = plan.ForMap(validateMap)
            If plan.Enabled AndAlso (Not plan.Ready() OrElse (edited IsNot Nothing AndAlso edited.Route IsNot Nothing AndAlso edited.Route.Count > 0 AndAlso Not edited.HasRoute())) Then
                _notice.Text = "Save a route with separate spawn and farm areas before enabling return after death."
                Return False
            End If
            Dim path = PlanPath()
            Directory.CreateDirectory(IO.Path.GetDirectoryName(path))
            File.WriteAllText(path & ".tmp", JsonSerializer.Serialize(plan))
            File.Move(path & ".tmp", path, True)
            _returnPlan = plan
            _generation += 1
            _movementPulse?.Cancel()
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            _notice.Text = "Could not save return settings: " & ex.Message
            Return False
        Finally
            _updatingReturn = True
            _enableReturn.Checked = _returnPlan.Enabled
            _resumeHp.Value = Math.Clamp(_returnPlan.ResumeHp, 1, 100)
            _updatingReturn = False
            LoadMapFields()
        End Try
    End Function

    Private Sub ShowReturnPlan()
        UpdateFarmTrail()
        Dim message = If(_returnPlan.Message Is Nothing, "Uses the built-in Aceptar death prompt.", "Uses the learned death prompt.")
        Dim selected = _returnPlan.ForMap(EditingMap)
        If selected.HasRoute() Then
            Dim a = selected.Route.First(), b = selected.Route.Last()
            _planLabel.Text = $"{EditingMap} · safe zone {a.X}/{a.Y} → farm {b.X}/{b.Y} · {selected.Route.Count} waypoints. {message}"
            If Not String.IsNullOrEmpty(selected.RoadOwner) Then
                _planLabel.Text &= $" This road uses background clicks for {selected.RoadOwner} even with WASD enabled."
            End If
        Else
            _planLabel.Text = $"{EditingMap} · Record a path from its safe zone to its farming area. {message}"
        End If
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
        Dim candidate As New ReturnMap With {.Landmark = previous.Landmark, .Route = points?.ToList(), .HasManualGaps = ReturnMap.ContainsManualGap(points),
            .SpawnRadius = previous.SpawnRadius, .FarmRadius = previous.FarmRadius}
        If Not candidate.HasRoute() Then
            _notice.Text = "Record at least two valid coordinates, from the spawn area to a separate farming area."
            Return False
        End If
        Dim plan = _returnPlan.Copy()
        If map = RespawnPlan.BuiltInMap Then
            plan.Route = candidate.Route
            plan.MandaraRoadOwner = Nothing
            plan.HasManualGaps = candidate.HasManualGaps
        Else
            plan.OtherMaps(map) = candidate
        End If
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
                Dim plan = EditedPlan()
                Dim old = If(plan.ForMap(name), New ReturnMap())
                plan.OtherMaps(name) = New ReturnMap With {.Landmark = landmark, .Route = old.Route, .HasManualGaps = old.HasManualGaps, .RoadOwner = old.RoadOwner,
                    .SpawnRadius = old.SpawnRadius, .FarmRadius = old.FarmRadius}
                If IdentifyMap(frame, mapFrame, plan) <> name Then
                    _notice.Text = "This view also matches another saved map. Relearn its landmark using text unique to that map."
                    Return
                End If
                StorePlan(plan)
                If _returnPlan Is plan Then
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
                Dim plan = EditedPlan()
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
        Public Prompt As Boolean?
        Public OrdinaryDeathPrompt As Boolean
        Public RespawnButton As MapPoint?
        Public Position As MapPoint?
        Public DisplayPosition As MapPoint?
        Public ReadoutArea As Rectangle
        Public MapPanelVisible As Boolean
        Public CompactMapVisible As Boolean
        Public MapLayoutAmbiguous As Boolean
        Public CanRequestMap As Boolean
        Public HudPanel As Rectangle
        Public InventoryInspected As Boolean
        Public OtherPanelOpen As Boolean
        Public NoticePanels As New List(Of Rectangle)
        Public Inventory As Rectangle
        Public MapPanel As Rectangle
        Public CoordinateStrip As Rectangle
        Public CapturedAt As Long
    End Class

    Private Shared Function ReadNavigation(capture As BackgroundPixelCapture, readMap As Boolean, returning As Boolean,
                                           hud As Rectangle, plan As RespawnPlan, tolerance As Integer) As NavigationReading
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
        reading.CapturedAt = Environment.TickCount64
        If readMap Then
            reading.ReadoutArea = FindMapReadout(frame, reading.MapPanelVisible, reading.CompactMapVisible, reading.MapLayoutAmbiguous)
            InspectReturnPanels(frame, reading)
            InspectGroundPanels(frame, reading)
        End If
        If returning Then
            reading.RespawnButton = plan.RespawnButton(frame)
            reading.Prompt = reading.RespawnButton.HasValue
            If plan.Message IsNot Nothing AndAlso Not reading.Prompt.Value Then reading.OrdinaryDeathPrompt = DeathDialogReader.FindButton(frame).HasValue
        End If
        If readMap AndAlso Not reading.ReadoutArea.IsEmpty Then
            Dim mapFrame = Crop(frame, reading.ReadoutArea)
            reading.DisplayPosition = ReadMapPosition(mapFrame)
            If Not reading.CompactMapVisible Then reading.MapName = IdentifyMap(frame, mapFrame, plan)
            If reading.MapName <> "" Then reading.Position = reading.DisplayPosition
        End If
        Dim ownerHud As HudBarProposal = Nothing
        If Not hud.IsEmpty Then
            ownerHud = HudBarProposal.Find(Crop(frame, hud))
            If ownerHud IsNot Nothing Then
                reading.Character = CharacterNameReader.Decode(ownerHud.Frame.Pixels, CharacterNameReader.FrameWidth, 0)
                reading.Hp = ownerHud.Percent(ownerHud.Health, tolerance)
                reading.HudPanel = ownerHud.Frame.CapturedArea
            End If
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
        Dim jina = mapFrame IsNot Nothing AndAlso RespawnPlan.ShowsJina(frame)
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

    Private Shared Function Crop(frame As GameTextReading, box As Rectangle) As GameTextReading
        If frame.CapturedArea = box Then Return frame
        Dim pixels(box.Width * box.Height - 1) As Integer
        Dim start = (box.Y - frame.CapturedArea.Y) * frame.CapturedArea.Width + box.X - frame.CapturedArea.X
        For row = 0 To box.Height - 1
            Array.Copy(frame.Pixels, start + row * frame.CapturedArea.Width, pixels, row * box.Width, box.Width)
        Next
        Return New GameTextReading With {.CapturedArea = box, .ClientSize = frame.ClientSize, .Pixels = pixels}
    End Function

    Private Async Function HandleReturn(sample As NavigationReading, now As Long) As Task
        If _interrupted() Then
            If BlocksCombat Then HaltReturn("Return interrupted by login or disconnect.")
            Return
        End If
        If now - sample.CapturedAt > 1500 Then sample = New NavigationReading()
        If ReturnNeedsCoordinates AndAlso HoldForInventory(sample, now, Nothing) Then Return
        If _coveredStep IsNot Nothing AndAlso HandleCoveredGroundStep(sample, now) Then Return
        Dim previousPhase = _returnState.Phase
        Dim prompt = If((_returnState.FollowingOrdinaryRespawn OrElse WaitingForWaypoint) AndAlso sample.OrdinaryDeathPrompt, CType(True, Boolean?), sample.Prompt)
        Dim action = _returnState.Observe(_returnPlan, now, sample.Character, sample.Hp, prompt, sample.Position, sample.MapName, sample.CapturedAt)
        Select Case action
            Case RespawnAction.ClickRespawn
                RaiseEvent CharacterDeathConfirmed()
                Dim rect As NativeMethods.RECT
                If Not sample.RespawnButton.HasValue OrElse Not KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) OrElse NativeMethods.IsIconic(_window.Handle) OrElse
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
                    RaiseEvent RespawnRequested()
                End If
            Case RespawnAction.StartRoute
                If Not SetRouteSteering(sample.Character, _returnState.ActiveMap, _returnState.ActiveRoute, _useKeys.Checked) Then Return
                _stepFrom = Nothing
                Dim leg = _returnState.ActiveRoute.WalkingWaypoints()
                _recordedLegOrigin = leg.First()
                ' The spawn check has already confirmed the first breadcrumb within its configured radius.
                Dim startsWithGap = leg.Count > 1 AndAlso ReturnMap.IsManualGap(leg(0), leg(1))
                If leg.Count > 1 AndAlso (_roadSteering IsNot Nothing OrElse startsWithGap OrElse Not ReturnMap.IsManualGap(sample.Position.Value, leg(1))) Then leg.RemoveAt(0)
                _targets = New Queue(Of MapPoint)(leg)
                BeginPlaybackTrail(_returnState.ActiveMap, _returnState.ActiveRoute.Route, sample.Character)
                If startsWithGap Then WatchNextWaypoint(now, reason:="Gap in the recorded path.")
                RaiseEvent LivingRespawnConfirmed(sample.Character)
            Case RespawnAction.WaitForSavedSpawn
                RaiseEvent LivingRespawnConfirmed(sample.Character)
            Case RespawnAction.ReachedWaypoint
                _recordedLegOrigin = _targets.Dequeue()
                If _targets.Count = 0 Then
                    _targets = Nothing
                    _returnState.Arrived(now)
                End If
            Case RespawnAction.OfferRecording
                OfferRecordingAfterSpawnCheck()
                RaiseEvent LivingRespawnConfirmed(sample.Character)
            Case RespawnAction.AdvanceRoute
                Await Advance(sample.Position.Value, now, sample)
        End Select
        If _returnState.Phase = RespawnPhase.Paused Then _targets = Nothing
        If BlocksCombat Then _notice.Text = RecoveryNotice
        If previousPhase = RespawnPhase.AwaitArrival AndAlso _returnState.Phase = RespawnPhase.Monitoring Then
            _notice.Text = "Farming area and HP confirmed. Combat resumed."
            RaiseEvent FarmingAreaReached()
        End If
    End Function

    Private Sub WatchNextWaypoint(now As Long, Optional restartOrigin As MapPoint? = Nothing, Optional reason As String = "")
        Dim radius = If(_targets.Count = 1, 0.0, ArrivalRadius)
        _returnState.WaitForWaypoint(_targets.Peek(), radius, now, restartOrigin, reason)
        _notice.Text = RecoveryNotice
        _timer.Start()
    End Sub

    Friend Sub HoldBlockedWaypoint(reason As String, now As Long)
        If _returnState.Phase <> RespawnPhase.Walking OrElse _returnState.ActiveRoute Is Nothing OrElse
            _targets Is Nothing OrElse _targets.Count = 0 Then
            Halt(reason)
            Return
        End If
        Dim remaining = _targets
        Halt(reason)
        _targets = remaining
        If Not SetRouteSteering(_playbackOwner, _returnState.ActiveMap, _returnState.ActiveRoute, _useKeys.Checked) Then Return
        WatchNextWaypoint(now, reason:=reason)
    End Sub

    ' The account owner has already matched the same live process, start time, slot and verified character.
    Friend Function RestoreInterruptedWaypoint(character As String, mapName As String, waypoint As MapPoint, Optional origin As MapPoint? = Nothing) As Boolean
        If Not ReturnEnabledForSession() OrElse _returnState.Phase <> RespawnPhase.Monitoring OrElse
            Not KeyPresserSettings.IsCharacterName(character) OrElse _recordingCharacter Is Nothing OrElse
            Not String.Equals(character, _recordingCharacter(), StringComparison.Ordinal) Then Return False
        Dim path = _returnPlan.ForMap(mapName)
        If _interrupted() OrElse path Is Nothing OrElse Not path.HasRoute() Then
            HaltReturn($"Could not restore the saved return on {mapName}. Check this character's game and saved route.")
            Return False
        End If
        Dim points = path.WalkingWaypoints()
        Dim index = points.IndexOf(waypoint)
        If index < 0 OrElse index <> points.LastIndexOf(waypoint) Then
            HaltReturn($"Could not identify a unique saved {mapName} waypoint at {waypoint.X} / {waypoint.Y}. Check this character's saved route.")
            Return False
        End If
        Halt("")
        _returnState.RestoreRouteIdentity(character, mapName, path)
        If Not SetRouteSteering(character, mapName, path, _useKeys.Checked) Then
            HaltReturn(_notice.Text)
            Return False
        End If
        _targets = New Queue(Of MapPoint)(points.Skip(index))
        BeginPlaybackTrail(mapName, path.Route, character)
        If origin.HasValue Then
            If index > 0 AndAlso (ReturnMap.OnWalkingLeg(points(index - 1), waypoint, origin.Value) OrElse
                (index = 1 AndAlso _roadSteering IsNot Nothing AndAlso _roadSteering.InTownApproach(origin.Value))) Then
                _recordedLegOrigin = points(index - 1)
            Else
                origin = Nothing
            End If
        End If
        WatchNextWaypoint(Environment.TickCount64, origin)
        Return True
    End Function

    Private Sub HaltReturn(reason As String)
        _returnState.Pause(reason)
        Halt(reason)
    End Sub
End Class
