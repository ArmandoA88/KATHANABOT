Imports System.IO
Imports System.Text.Json
Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class MapNavigator
    Private _returnPlan As New RespawnPlan
    Private _returnState As New RespawnState
    Private _combatRunning As Func(Of Boolean)
    Private _autoRespawn As Func(Of Boolean)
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
                          autoRespawn As Func(Of Boolean))
        _combatRunning = running
        _hudLocation = hud
        _hpTolerance = tolerance
        _interrupted = interrupted
        _autoRespawn = autoRespawn
    End Sub

    Public ReadOnly Property RecoveryNotice As String
        Get
            Return _returnState.Notice
        End Get
    End Property

    Public ReadOnly Property BlocksCombat As Boolean
        Get
            Return _returnState.Phase <> RespawnPhase.Monitoring
        End Get
    End Property

    Public Sub ObserveEmptyHealth(character As String)
        If ReturnPolling() AndAlso Not BlocksCombat AndAlso Not _interrupted() Then
            _returnState.Observe(_returnPlan, Environment.TickCount64, character, 0, Nothing, Nothing)
        End If
    End Sub

    Friend Function ReturnPolling() As Boolean
        Return _returnPlan.Enabled AndAlso _combatRunning IsNot Nothing AndAlso _combatRunning() AndAlso _autoRespawn() AndAlso Not IsDisposed
    End Function

    Friend Sub AutoRespawnChanged()
        If _returnPlan.Enabled AndAlso _combatRunning IsNot Nothing AndAlso _combatRunning() Then CombatChanged()
    End Sub

    Public Sub CombatChanged()
        _returnState = New RespawnState()
        Halt("Navigation stopped.")
        _setup.Enabled = Not _combatRunning()
        _enableReturn.Enabled = _setup.Enabled
        _useKeys.Enabled = _setup.Enabled
        _record.Enabled = _setup.Enabled
        If Visible OrElse ReturnPolling() Then
            _timer.Start()
        Else
            _timer.Stop()
            If Not _busy Then ReleaseCapture()
        End If
        ShowReturnPlan()
    End Sub

    Private Function PlanPath() As String
        Return Path.Combine(Path.GetDirectoryName(_file), "return-6.json")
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
        _mapChoice.Items.AddRange(_returnPlan.OtherMaps.Keys.OrderBy(Function(name) name).ToArray())
        _mapChoice.SelectedIndex = 0
        Dim mapRow As New FlowLayoutPanel With {.AutoSize = True}
        mapRow.Controls.AddRange({_mapChoice, ActionButton("Learn map…", Sub() LearnMap()),
            ActionButton("Use recorded return route", AddressOf UseRecordedRoute), ActionButton("Test this map's route", AddressOf TestReturnRoute)})
        Dim limits As New FlowLayoutPanel With {.AutoSize = True}
        limits.Controls.AddRange({learn,
            New Label With {.AutoSize = True, .Text = "Spawn radius"}, _spawnRadius,
            New Label With {.AutoSize = True, .Text = "Farm radius"}, _farmRadius,
            New Label With {.AutoSize = True, .Text = "Resume HP %"}, _resumeHp})
        _setup.Controls.AddRange({mapRow, limits})
        layout.Controls.AddRange({_enableReturn, _setup, _planLabel})
        AddHandler _enableReturn.CheckedChanged, Sub() EditPlan()
        AddHandler _mapChoice.SelectedIndexChanged, Sub() LoadMapFields()
        For Each field In {_spawnRadius, _farmRadius, _resumeHp}
            AddHandler field.ValueChanged, Sub() EditPlan()
        Next
        ShowReturnPlan()
    End Sub

    Private Sub TestReturnRoute()
        Dim selected = _returnPlan.ForMap(EditingMap)
        If Not selected.HasRoute() OrElse Not Ready() OrElse _currentMap <> EditingMap OrElse
            RespawnPlan.Distance(_position.Value, selected.Route.First()) > selected.SpawnRadius Then
            _notice.Text = $"Start in the saved safe zone on {EditingMap} to test this route."
            Return
        End If
        BeginWalk(selected.Route, False)
    End Sub

    Private Function EditedPlan() As RespawnPlan
        Dim plan As New RespawnPlan With {.Enabled = _enableReturn.Checked, .Route = _returnPlan.Route, .Message = _returnPlan.Message,
            .Button = _returnPlan.Button, .ResumeHp = CInt(_resumeHp.Value), .FarmRadius = _returnPlan.FarmRadius, .SpawnRadius = _returnPlan.SpawnRadius,
            .OtherMaps = New Dictionary(Of String, ReturnMap)(_returnPlan.OtherMaps)}
        If EditingMap = RespawnPlan.BuiltInMap Then
            plan.FarmRadius = CInt(_farmRadius.Value)
            plan.SpawnRadius = CInt(_spawnRadius.Value)
        Else
            Dim old = _returnPlan.ForMap(EditingMap)
            plan.OtherMaps(EditingMap) = New ReturnMap With {.Landmark = old.Landmark, .Route = old.Route,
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
        StorePlan(EditedPlan())
    End Sub

    Private Sub StorePlan(plan As RespawnPlan)
        Try
            Dim edited = plan.ForMap(EditingMap)
            If plan.Enabled AndAlso (Not plan.Ready() OrElse (edited.Route IsNot Nothing AndAlso edited.Route.Count > 0 AndAlso Not edited.HasRoute())) Then
                _notice.Text = "Learn the death message and button, then select a route with separate spawn and farm areas."
                Return
            End If
            Dim path = PlanPath()
            Directory.CreateDirectory(IO.Path.GetDirectoryName(path))
            File.WriteAllText(path & ".tmp", JsonSerializer.Serialize(plan))
            File.Move(path & ".tmp", path, True)
            _returnPlan = plan
            _generation += 1
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            _notice.Text = "Could not save return settings: " & ex.Message
        Finally
            _updatingReturn = True
            _enableReturn.Checked = _returnPlan.Enabled
            _resumeHp.Value = Math.Clamp(_returnPlan.ResumeHp, 1, 100)
            _updatingReturn = False
            LoadMapFields()
        End Try
    End Sub

    Private Sub ShowReturnPlan()
        Dim message = If(_returnPlan.Message Is Nothing, "Learn the prompt when the character dies.", "Death prompt learned.")
        Dim selected = _returnPlan.ForMap(EditingMap)
        If selected.HasRoute() Then
            Dim a = selected.Route.First(), b = selected.Route.Last()
            _planLabel.Text = $"{EditingMap} · safe zone {a.X}/{a.Y} → farm {b.X}/{b.Y} · {selected.Route.Count} waypoints. {message}"
        Else
            _planLabel.Text = $"{EditingMap} · Record a path from its safe zone to its farming area. {message}"
        End If
    End Sub

    Private Sub UseRecordedRoute()
        Dim plan = EditedPlan()
        If EditingMap <> _saved.RouteMap Then
            _notice.Text = $"The recorded route belongs to {_saved.RouteMap}. Record a route on {EditingMap} first."
            Return
        End If
        If EditingMap = RespawnPlan.BuiltInMap Then
            plan.Route = _saved.Waypoints.ToList()
        Else
            plan.OtherMaps(EditingMap).Route = _saved.Waypoints.ToList()
        End If
        If Not plan.ForMap(EditingMap).HasRoute() Then
            _notice.Text = "Record from spawn to farm. Areas must be separate and each waypoint within 30 units of the previous one."
            Return
        End If
        StorePlan(plan)
    End Sub

    Private Function CaptureSetupFrame() As Task(Of GameTextReading)
        Return Task.Run(Function()
            Using capture As New BackgroundPixelCapture(_window.Handle, _window.Pid)
                Return CharacterNameReader.CaptureRegion(capture, New Rectangle(MapPoint.Empty, GameSize), GameSize)
            End Using
        End Function)
    End Function

    Private Async Sub LearnMap()
        If _learningPrompt OrElse (_combatRunning IsNot Nothing AndAlso _combatRunning()) Then Return
        _learningPrompt = True
        Halt("Select a landmark unique to this map.")
        Dim generation = _generation
        _setup.Enabled = False
        Try
            Dim frame = Await CaptureSetupFrame()
            If IsDisposed OrElse generation <> _generation Then Return
            If frame Is Nothing OrElse Not ReadMapPosition(Crop(frame, MapArea)).HasValue Then
                _notice.Text = "Open the map on the right at 1024 × 768 with its X/Y readout visible."
                Return
            End If
            If Coordinates(Crop(frame, MapArea)).HasValue Then
                _mapChoice.SelectedItem = RespawnPlan.BuiltInMap
                _notice.Text = "Mandara is already recognized. Record from its safe zone to its farming area."
                Return
            End If
            Dim name = Microsoft.VisualBasic.Interaction.InputBox("Name this map. To update a landmark, enter its saved name.", "Learn map").Trim()
            If name = "" OrElse IsDisposed OrElse generation <> _generation Then Return
            If name.Length > 50 OrElse name.Equals(RespawnPlan.BuiltInMap, StringComparison.OrdinalIgnoreCase) Then
                _notice.Text = "Choose a map name of up to 50 characters. Mandara is built in."
                Return
            End If
            Dim priorName = _returnPlan.OtherMaps.Keys.FirstOrDefault(Function(label) String.Equals(label, name, StringComparison.OrdinalIgnoreCase))
            If priorName IsNot Nothing Then name = priorName
            Using bitmap = frame.CreateBitmap(), picker As New PixelPickerForm(bitmap, "Mark a fixed label unique to " & name, markBar:=True, textArea:=True)
                If picker.ShowDialog(FindForm()) <> DialogResult.OK OrElse IsDisposed OrElse generation <> _generation Then Return
                Dim artwork = New Rectangle(510, 0, GameSize.Width - 510, 503)
                If Not artwork.Contains(picker.BarArea) Then
                    _notice.Text = "Mark a fixed label inside the right-hand map, above the coordinate readout."
                    Return
                End If
                Dim landmark = PromptPattern.Learn(bitmap, picker.BarArea)
                If landmark Is Nothing Then
                    _notice.Text = "Mark a tightly framed, high-contrast map label, up to 420 × 100 pixels."
                    Return
                End If
                Dim plan = EditedPlan()
                Dim old = If(plan.ForMap(name), New ReturnMap())
                plan.OtherMaps(name) = New ReturnMap With {.Landmark = landmark, .Route = old.Route, .SpawnRadius = old.SpawnRadius, .FarmRadius = old.FarmRadius}
                If IdentifyMap(frame, Crop(frame, MapArea), plan) <> name Then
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
                _notice.Text = "Restore window 6 at 1024 × 768 with the death prompt visible."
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
        Public Position As MapPoint?
        Public CapturedAt As Long
    End Class

    Private Shared Function ReadNavigation(capture As BackgroundPixelCapture, readMap As Boolean, returning As Boolean,
                                           hud As Rectangle, plan As RespawnPlan, tolerance As Integer) As NavigationReading
        Dim reading As New NavigationReading()
        Dim region = MapArea
        If returning Then
            region = Rectangle.Union(plan.Message.Area, plan.Button.Area)
            If Not New Rectangle(MapPoint.Empty, GameSize).Contains(hud) Then hud = Rectangle.Empty
            If Not hud.IsEmpty Then region = Rectangle.Union(region, hud)
            If readMap Then region = Rectangle.Union(region, MapArea)
        End If
        ' One native read consumes one frame. Compare all recovery evidence from that frame.
        If readMap Then
            For Each known In plan.OtherMaps.Values
                region = Rectangle.Union(region, known.Landmark.Area)
            Next
        End If
        Dim frame = CharacterNameReader.CaptureRegion(capture, region, GameSize)
        If frame Is Nothing Then Return reading
        reading.CapturedAt = Environment.TickCount64
        If returning Then reading.Prompt = plan.Message.Matches(frame) AndAlso plan.Button.Matches(frame)
        If readMap Then
            Dim mapFrame = Crop(frame, MapArea)
            reading.MapName = IdentifyMap(frame, mapFrame, plan)
            If reading.MapName <> "" Then reading.Position = ReadMapPosition(mapFrame)
        End If
        If returning AndAlso Not hud.IsEmpty Then
            Dim panel = HudBarProposal.Find(Crop(frame, hud))
            If panel IsNot Nothing Then
                reading.Character = CharacterNameReader.Decode(panel.Frame.Pixels, CharacterNameReader.FrameWidth, 0)
                reading.Hp = panel.Percent(panel.Health, tolerance)
            End If
        End If
        Return reading
    End Function

    Friend Shared Function IdentifyMap(frame As GameTextReading, mapFrame As GameTextReading, plan As RespawnPlan) As String
        Dim name = If(Coordinates(mapFrame).HasValue, RespawnPlan.BuiltInMap, "")
        For Each entry In plan.OtherMaps
            If entry.Value.Landmark.Matches(frame) Then
                If name <> "" Then Return ""
                name = entry.Key
            End If
        Next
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
        Dim previouslyBlocked = BlocksCombat
        Dim action = _returnState.Observe(_returnPlan, now, sample.Character, sample.Hp, sample.Prompt, sample.Position, sample.MapName)
        Select Case action
            Case RespawnAction.ClickRespawn
                Dim box = _returnPlan.Button.Area
                Dim rect As NativeMethods.RECT
                If Not KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) OrElse NativeMethods.IsIconic(_window.Handle) OrElse
                    Not NativeMethods.GetClientRect(_window.Handle, rect) OrElse rect.Right <> GameSize.Width OrElse rect.Bottom <> GameSize.Height Then
                    HaltReturn("Respawn target window changed.")
                    Return
                End If
                Dim xy As New IntPtr(((box.Y + box.Height \ 2) << 16) Or (box.X + box.Width \ 2))
                If Not NativeMethods.PostMessage(_window.Handle, &H200, IntPtr.Zero, xy) OrElse
                    Not NativeMethods.PostMessage(_window.Handle, &H201, New IntPtr(1), xy) OrElse
                    Not NativeMethods.PostMessage(_window.Handle, &H202, IntPtr.Zero, xy) Then HaltReturn("Could not click respawn.")
            Case RespawnAction.StartRoute
                _steering = Nothing
                _stepFrom = Nothing
                _targets = New Queue(Of MapPoint)(_returnState.ActiveRoute.Route)
            Case RespawnAction.AdvanceRoute
                Await Advance(sample.Position.Value, now)
        End Select
        If _returnState.Phase = RespawnPhase.Paused Then _targets = Nothing
        If BlocksCombat Then _notice.Text = RecoveryNotice
        If previouslyBlocked AndAlso Not BlocksCombat Then _notice.Text = "Farming area and HP confirmed. Combat resumed."
    End Function

    Private Sub HaltReturn(reason As String)
        _returnState.Pause(reason)
        Halt(reason)
    End Sub
End Class
