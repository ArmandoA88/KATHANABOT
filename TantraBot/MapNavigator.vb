Imports System.IO
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports MapPoint = System.Drawing.Point

Partial Friend NotInheritable Class MapNavigator
    Inherits TabPage

    Public Class SavedRoute
        Public Property Spot As MapPoint?
        Public Property RouteMap As String = "Mandara"
        Public Property Waypoints As New List(Of MapPoint)
        ' Retained only to read older recordings. All playback uses ground clicks.
        Public Property UseWasd As Boolean
    End Class

    ' Window 6's 1024 x 768 Mandara layout, measured in client pixels.
    Friend Shared ReadOnly GameSize As New Size(1024, 768)
    Friend Shared ReadOnly MapArea As New Rectangle(510, 230, 136, 290)
    Friend Shared ReadOnly CompactMapSize As New Size(176, 174)
    Private Const ArrivalRadius As Double = 1.5
    Friend Const MaxFarmStep As Double = 25
    Private _walkingFarm As ReturnMap
    Private _groundSteering As New MapGroundSteering()
    Private _recordedLegOrigin As MapPoint?
    Private ReadOnly _window As LauncherWindowNumbering.NumberedLauncher
    Private ReadOnly _canWalk As Func(Of Boolean)
    Private ReadOnly _modifierPressed As Func(Of Boolean)
    Private ReadOnly _file As String
    Private _saved As SavedRoute
    Private Const NormalPollMs As Integer = 400
    Private Const RoadPollMs As Integer = 125
    Private ReadOnly _timer As New System.Windows.Forms.Timer With {.Interval = NormalPollMs}
    Private _capture As BackgroundPixelCapture
    Private _busy As Boolean
    Private _position As MapPoint?
    Private _displayPosition As MapPoint?
    Private _readoutArea As Rectangle
    Private _mapPanelDetected As Boolean
    Private _compactMapVisible As Boolean
    Private _pendingMapAction As Action
    Private _pendingNeedsMapName As Boolean
    Private _pendingPathRecording As Boolean
    Private _pendingWalk As Boolean
    Private _latestReading As NavigationReading
    Private _pendingMapUntil As Long
    Private _fullReadoutAt As Long
    Private _lastMapHud As Rectangle
    Friend ReadOnly Property MapPanelVisible As Boolean
        Get
            Return _mapPanelDetected
        End Get
    End Property
    Private _currentMap As String = ""
    ' Display only. Navigation still requires a fresh full-map reading.
    Private _seenMap As String = ""
    Private _seenMapOwner As String = ""

    Friend Function LastSeenMap(character As String) As String
        Return If(character <> "" AndAlso character = _seenMapOwner, _seenMap, "")
    End Function

    Friend Function DisplayPlan() As RespawnPlan
        Return _returnPlan.Copy()
    End Function

    Friend Sub RememberMap(character As String, name As String)
        If character = "" Then Return
        If _seenMapOwner <> character Then _seenMap = ""
        _seenMapOwner = character
        If name <> "" Then _seenMap = name
    End Sub
    Private _manualMap As String = ""
    Private _manualWalkOwner As String = ""
    Private _lastManualWalkPoint As MapPoint?
    Private _waitingForWalkReading As Boolean
    Private _walkCandidate As MapPoint?
    Private _walkSampleAt As Long
    Private _gapWaypointSeenAt As Long?
    Private _readAt As Long
    Private _draft As List(Of MapPoint)
    Private ReadOnly _manualRecordingGap As New RecordingReadGap()
    Private _manualRecordingOwner As String = ""
    Private _manualRecordedPoint As MapPoint
    Private _manualRecordedAt As Long
    Private _targets As Queue(Of MapPoint)
    Private _stepFrom As MapPoint?
    Private _stepAt As Long
    Private _lastPosition As MapPoint?
    Private _stillSince As Long
    Private _generation As Integer
    Private _roadSteering As FarmRoadSteering
    Private _heldGroundClick As IntPtr?
    Private ReadOnly _x As New NumericUpDown With {.Maximum = 9999, .Width = 70, .AccessibleName = "Destination X"}
    Private ReadOnly _y As New NumericUpDown With {.Maximum = 9999, .Width = 70, .AccessibleName = "Destination Y"}
    Private ReadOnly _reading As New Label With {.AutoSize = True, .Dock = DockStyle.Fill, .UseMnemonic = False,
        .AccessibleName = "Route coordinates", .Margin = New Padding(10, 4, 10, 0)}
    Private ReadOnly _notice As Label = RouteStatusLabel("Farm route status")
    Private ReadOnly _record As New ModernButton With {.Text = "Record navigation path", .AutoSize = True}

    Private Shared Function RouteStatusLabel(description As String) As Label
        Dim status As New Label With {.AutoSize = True, .Dock = DockStyle.Fill, .Tag = "keycap", .UseMnemonic = False,
            .Margin = Padding.Empty, .Padding = New Padding(10, 5, 10, 5), .AccessibleName = description,
            .TextAlign = ContentAlignment.MiddleLeft}
        ' Keep the controls below steady as short actions alternate with longer explanations.
        Dim reserveTwoLines As Action = Sub() status.MinimumSize = New Size(0, 2 * status.Font.Height + status.Padding.Vertical + status.LogicalToDeviceUnits(5))
        AddHandler status.FontChanged, Sub() reserveTwoLines()
        reserveTwoLines()
        Return status
    End Function

    Public Sub New(window As LauncherWindowNumbering.NumberedLauncher, file As String, canWalk As Func(Of Boolean),
                   Optional modifierPressed As Func(Of Boolean) = Nothing, Optional sharedRoutes As FarmRouteStore.SharedRoutes = Nothing)
        MyBase.New("Farm route")
        _window = window
        _file = file
        _canWalk = canWalk
        _modifierPressed = If(modifierPressed, New Func(Of Boolean)(AddressOf KeyPresserInput.IsModifierPressed))
        _routeFiles = New FarmRouteStore(PlanPath())
        _sharedRoutes = sharedRoutes
        Dim layout As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoScroll = True, .FlowDirection = FlowDirection.TopDown,
            .WrapContents = False, .Padding = New Padding(10)}
        BuildFarmRecorder(layout)
        Dim coords As New FlowLayoutPanel With {.AutoSize = True}
        Dim spot = ActionButton("Save this spot", AddressOf SaveSpot)
        Dim go = ActionButton("Go to X/Y", Sub() StartWalk({Destination()}))
        coords.Controls.AddRange({New Label With {.Text = "X", .AutoSize = True}, _x, New Label With {.Text = "Y", .AutoSize = True}, _y, go, spot})
        Dim actions As New FlowLayoutPanel With {.AutoSize = True}
        AddHandler _record.Click, Sub() ToggleRecording()
        actions.Controls.AddRange({_record, ActionButton("Follow navigation path", AddressOf FollowManualRoute),
            ActionButton("Stop navigation", Sub()
                ClearReturnCheckpoint()
                If RecordingRespawnRoute Then
                    CancelRespawnRecording()
                ElseIf ReturnRecoveryActive Then
                    HaltReturn("Return stopped manually. Stop and start the account to reset.")
                Else
                    Halt("Navigation stopped manually.")
                End If
            End Sub)})
        actions.Controls.Add(ActionButton("Route report", AddressOf ShowFarmDiagnostics))
        layout.Controls.AddRange({coords, actions, New Label With {.AutoSize = True, .MaximumSize = New Size(690, 0), .Tag = "muted",
            .Text = "Movement uses background mouse clicks only. The large map confirms the route. Both map sizes show X/Y in the 1024 × 768 game window."}})
        ' Keep the current action and coordinates visible even while the editor is scrolled.
        Dim status As New TableLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .ColumnCount = 1}
        status.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        status.Controls.Add(_notice, 0, 0)
        status.Controls.Add(_farmNotice, 0, 1)
        status.Controls.Add(_reading, 0, 2)
        Controls.Add(layout)
        Controls.Add(status)
        BuildReturnControls(layout)
        If _sharedRoutes IsNot Nothing Then AddHandler _sharedRoutes.Changed, AddressOf SharedRouteChanged
        SyncFarmRecorder()
        If _notice.Text = "" Then
            _notice.Text = If(_sharedRoutes IsNot Nothing, "Use Follow saved farm route to walk from the current map’s spawn.",
                              $"Choose Record from here at spawn. {BotName} reads X/Y and drops breadcrumbs as you walk.")
        End If
        UpdateReading()
        AddHandler _x.ValueChanged, Sub() UpdateReading()
        AddHandler _y.ValueChanged, Sub() UpdateReading()
        AddHandler _timer.Tick, AddressOf Poll
        AddHandler VisibleChanged, Sub()
            If Not Visible AndAlso Not _pendingPathRecording AndAlso Not _pendingWalk Then _pendingMapAction = Nothing
            If ShouldPoll() Then
                _timer.Start()
            Else
                _timer.Stop()
                ResetMapRequest()
                If _targets IsNot Nothing OrElse _draft IsNot Nothing Then Halt("Navigation stopped.")
                _position = Nothing
                _displayPosition = Nothing
                _mapPanelDetected = False
                _compactMapVisible = False
                _currentMap = ""
                UpdateReading()
                If Not _busy Then ReleaseCapture()
            End If
        End Sub
    End Sub

    Private Function ShouldPoll() As Boolean
        Return Not IsDisposed AndAlso Not Disposing AndAlso (Visible OrElse WantsFullMap OrElse _mapCleanupPending OrElse
            (_combatRunning IsNot Nothing AndAlso _combatRunning()))
    End Function

    Private Shared Function ActionButton(label As String, action As Action) As ModernButton
        Dim button As New ModernButton With {.Text = label, .AutoSize = True}
        AddHandler button.Click, Sub() action()
        Return button
    End Function

    Private Shared Function Valid(p As MapPoint) As Boolean
        Return p.X >= 0 AndAlso p.X <= 9999 AndAlso p.Y >= 0 AndAlso p.Y <= 9999
    End Function

    Private Function Destination() As MapPoint
        Return New MapPoint(CInt(_x.Value), CInt(_y.Value))
    End Function

    Private Sub SetDestination(p As MapPoint)
        _x.Value = p.X
        _y.Value = p.Y
    End Sub

    Private Shared Function Distance(a As MapPoint, b As MapPoint) As Double
        Return RespawnPlan.Distance(a, b)
    End Function

    Private Function AtWalkDestination(position As MapPoint) As Boolean
        If _targets Is Nothing OrElse _targets.Count = 0 Then Return False
        If _walkingFarm Is Nothing Then Return position = _targets.Last()
        Return _walkingFarm.AtFarm(position)
    End Function

    ' A stride on a built-in road can enter the farm before touching the last
    ' bend. Only the farm center gets a wider radius, never the bend itself.
    Private Function LastRoadBend() As Boolean
        Return _roadSteering IsNot Nothing AndAlso _transit Is Nothing AndAlso _targets.Count = 2 AndAlso
            Not ReturnMap.IsManualGap(_targets.Peek(), _targets.Last())
    End Function

    Private Function IsFarmApproach() As Boolean
        Return _walkingFarm IsNot Nothing AndAlso (_targets.Count = 1 OrElse LastRoadBend())
    End Function

    Private Function WaypointRadius() As Double
        If _targets.Count = 1 Then Return If(_walkingFarm?.FarmRadius, 0)
        If _transit IsNot Nothing AndAlso _transit.RequiresExactPosition(_targets.Peek()) Then Return 0
        Return ArrivalRadius
    End Function

    Private Sub UpdateReading()
        Dim target = Destination(), nextWaypoint = "", routeMap = ""
        If _targets IsNot Nothing AndAlso _targets.Count > 0 Then
            target = _targets.Last()
            routeMap = If(_returnState.ActiveRoute IsNot Nothing AndAlso ReturnRecoveryActive, _returnState.ActiveMap, _manualMap)
            If _targets.Count > 1 Then
                Dim waypoint = _targets.Peek()
                nextWaypoint = $"   Next waypoint {waypoint.X} / {waypoint.Y}"
            End If
        ElseIf _returnState.ActiveRoute IsNot Nothing AndAlso _returnState.Phase <> RespawnPhase.Monitoring Then
            ' The walk queue is cleared before arrival is verified and on a pause.
            target = _returnState.ActiveRoute.Route.Last()
            routeMap = _returnState.ActiveMap
        ElseIf target.IsEmpty AndAlso _returnState.ActiveRoute IsNot Nothing AndAlso
            ReferenceEquals(_playbackRoute, _returnState.ActiveRoute.Route) AndAlso EditingMap = _returnState.ActiveMap AndAlso
            (_currentMap = "" OrElse _currentMap = _returnState.ActiveMap) Then
            ' Keep the completed farm in place of 0/0. Hiding the map after success is not a map request.
            target = _returnState.ActiveRoute.Route.Last()
        End If
        Dim current = If(_displayPosition.HasValue, $"{_displayPosition.GetValueOrDefault().X} / {_displayPosition.GetValueOrDefault().Y}", "—")
        Dim remaining = If(_position.HasValue, Distance(_position.GetValueOrDefault(), target).ToString("0.0"), "—")
        Dim mapLabel = If(_currentMap = "", If(_compactMapVisible, "Compact map", If(_displayPosition.HasValue, "Unrecognized", "—")), _currentMap)
        If _currentMap = "" AndAlso routeMap <> "" Then mapLabel = $"Waiting for {routeMap}"
        Dim reading = $"Map {mapLabel}   Current {current}{nextWaypoint}   Destination {target.X} / {target.Y}   Distance {remaining}"
        _reading.Text = reading
    End Sub

    Private Shared Function ValidMapFrame(frame As GameTextReading) As Boolean
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse frame.ClientSize <> GameSize Then Return False
        Dim area = frame.CapturedArea
        Return area.Width > 0 AndAlso area.Width <= GameSize.Width AndAlso area.Height > 0 AndAlso area.Height <= GameSize.Height AndAlso
            frame.Pixels.Length >= area.Width * area.Height
    End Function

    Friend Shared Function Coordinates(frame As GameTextReading) As MapPoint?
        If Not ValidMapFrame(frame) OrElse frame.CapturedArea.Size <> MapArea.Size Then Return Nothing
        Dim pixels = frame.Pixels, w = MapArea.Width
        ' Artwork in the Tomb of Avatara label and the coordinate frame identify Mandara.
        If (pixels(36) And &HFFFFFF) <> &HD8CDAB OrElse (pixels(2 * w + 42) And &HFFFFFF) <> &HE6E6D8 OrElse
            (pixels(6 * w + 112) And &HFFFFFF) <> &HD8DBC8 Then Return Nothing
        If Not ExpandedFooter(pixels, 289 * w) AndAlso
            ((pixels(287 * w) And &HFFFFFF) <> &H8D7E64 OrElse (pixels(289 * w) And &HFFFFFF) <> &H564D46) Then Return Nothing
        Return ReadMapPosition(frame)
    End Function

    Friend Shared Function ReadMapPosition(frame As GameTextReading) As MapPoint?
        If Not ValidMapFrame(frame) Then Return Nothing
        Return PositionInReadout(frame, frame.CapturedArea)
    End Function

    ' Decode directly in the source frame. Candidate checks need only the ink
    ' and footer rows, even when the expanded panel covers most of the client.
    Private Shared Function PositionInReadout(frame As GameTextReading, box As Rectangle) As MapPoint?
        Dim compact = box.Size = CompactMapSize
        If Not compact AndAlso box.Size <> MapArea.Size Then Return Nothing
        If Not frame.CapturedArea.Contains(box) Then Return Nothing
        Dim w = frame.CapturedArea.Width
        Dim start = (box.Y - frame.CapturedArea.Y) * w + box.X - frame.CapturedArea.X
        Dim centered = compact OrElse ExpandedFooter(frame.Pixels, start + (box.Height - 1) * w)
        Const format = "^([0-9]{1,4})/([0-9]{1,4})$"
        Dim m = Regex.Match(ReadCoordinateDigits(frame, start + If(compact, 164, 276) * w, compact, centered), format)
        If Not m.Success AndAlso Not centered Then
            m = Regex.Match(CharacterNameReader.ReadHudText(frame.Pixels, w, start + 273 * w + 10, 80), format)
        End If
        If Not m.Success Then Return Nothing
        Return New MapPoint(Integer.Parse(m.Groups(1).Value), Integer.Parse(m.Groups(2).Value))
    End Function

    Private Shared ReadOnly CoordinateGlyphs As New Lazy(Of Dictionary(Of Char, Integer()))(
        Function()
            Dim glyphs As New Dictionary(Of Char, Integer())
            For Each entry In CharacterNameReader.Glyphs.Value
                If entry.Value.Length = 1 AndAlso Char.IsDigit(entry.Value(0)) Then glyphs.Add(entry.Value(0), CoordinateColumns(entry.Key))
            Next
            glyphs.Add("/"c, CoordinateColumns("060001E00018"))
            Return glyphs
        End Function)

    Private Shared Function CoordinateColumns(encoded As String) As Integer()
        Return Enumerable.Range(0, encoded.Length \ 4).Select(Function(i) Convert.ToInt32(encoded.Substring(i * 4, 4), 16) >> 3).ToArray()
    End Function

    Private Shared Function ReadCoordinateDigits(frame As GameTextReading, start As Integer, compact As Boolean, centered As Boolean) As String
        ' Use only the eight rows of the native digit ink. The adjacent rows can contain inventory text.
        Dim cols(67) As Integer
        For x = 0 To cols.Length - 1
            For y = 0 To 7
                Dim index = start + y * frame.CapturedArea.Width + x + 6
                If (frame.Pixels(index) And &HFFFFFF) = &HFFFFFF Then cols(x) = cols(x) Or (1 << y)
            Next
        Next
        Dim word As New System.Text.StringBuilder(), column = 0, first = -1, separator = -1
        While column < cols.Length
            If cols(column) = 0 Then
                column += 1
                Continue While
            End If
            Dim found As Char = ChrW(0), advance As Integer = 0
            For Each entry In CoordinateGlyphs.Value
                Dim glyph = entry.Value
                If column + glyph.Length >= cols.Length Then Continue For
                ' Compact glyphs keep their original ink and can also light the pixel immediately to its right.
                Dim previous As Integer = 0, matches = True
                For i = 0 To glyph.Length - 1
                    Dim observed = cols(column + i), allowed = glyph(i) Or previous
                    If (observed And glyph(i)) <> glyph(i) OrElse (observed And Not allowed) <> 0 Then
                        matches = False
                        Exit For
                    End If
                    previous = If(compact, glyph(i), 0)
                Next
                If Not matches OrElse (cols(column + glyph.Length) And Not previous) <> 0 Then Continue For
                If advance > 0 Then Return ""
                found = entry.Key
                advance = glyph.Length + 1
            Next
            If advance = 0 Then Return ""
            If first < 0 Then first = column
            If centered Then
                ' Each native digit occupies six pixels, including the narrow 1.
                ' A three-pixel gap precedes the slash.
                Dim expected = first + word.Length * 6 + If(found = "/"c OrElse separator >= 0, 3, 0)
                If column <> expected Then Return ""
                If found = "/"c Then separator = column
            End If
            word.Append(found)
            column += advance
        End While
        ' An occluded leading or trailing digit must not turn 335/818 into 35/818.
        If centered AndAlso first + 6 <> 30 - 3 * (word.Length - 1) Then Return ""
        Return word.ToString()
    End Function

    ' The same metal artwork is stretched differently in the two layouts.
    ' The transition at 26/27 or 9/10 fixes the origin even with the left
    ' edge covered. A compact strip must extend outside the digit box.
    Private Shared Function ExpandedFooter(pixels As Integer(), last As Integer) As Boolean
        Return NearMapColor(pixels(last + 27), &H9B8254) AndAlso NearMapColor(pixels(last + 26), &H836E47) AndAlso
            NearMapColor(pixels(last + 33), &HA48B58) AndAlso NearMapColor(pixels(last + 42), &H977E52) AndAlso
            NearMapColor(pixels(last + 65), &H998153) AndAlso NearMapColor(pixels(last + 75), &H968053)
    End Function

    Private Shared Function CompactFooter(pixels As Integer(), last As Integer) As Boolean
        Return NearMapColor(pixels(last + 10), &H9B8254) AndAlso NearMapColor(pixels(last + 9), &H836E47) AndAlso
            NearMapColor(pixels(last + 11), &HA48B58) AndAlso NearMapColor(pixels(last + 24), &HA08757) AndAlso
            NearMapColor(pixels(last + 42), &HA08756) AndAlso NearMapColor(pixels(last + 66), &H74613E) AndAlso
            ((NearMapColor(pixels(last + 2), &H635841) AndAlso NearMapColor(pixels(last + 4), &H6C5D40)) OrElse
             (NearMapColor(pixels(last + 74), &H6A5639) AndAlso NearMapColor(pixels(last + 76), &H6A573A)))
    End Function

    Friend Shared Function FindMapReadout(frame As GameTextReading, Optional ByRef panelVisible As Boolean = False,
                                         Optional ByRef compactVisible As Boolean = False, Optional ByRef ambiguousLayout As Boolean = False) As Rectangle
        panelVisible = False
        compactVisible = False
        ambiguousLayout = False
        If Not ValidMapFrame(frame) Then Return Rectangle.Empty
        Dim area = frame.CapturedArea, pixels = frame.Pixels, w = area.Width
        Dim toolbar As Rectangle = Rectangle.Empty
        If Not FindMapToolbar(frame, toolbar) Then
            panelVisible = True
            ambiguousLayout = True
            Return Rectangle.Empty
        End If
        Dim found = Rectangle.Empty
        panelVisible = Not toolbar.IsEmpty
        If panelVisible Then
            compactVisible = toolbar.Size = CompactMapSize
            If PositionInReadout(frame, toolbar).HasValue Then found = toolbar
        End If
        ' Scan every possible bottom edge, including a panel flush with the
        ' client or captured crop. Confirm a footer with native X/Y ink.
        For bottom As Integer = CompactMapSize.Height To area.Height
            Dim lastRow = (bottom - 1) * w
            Dim nativeX = -6
            For x = 0 To w - MapArea.Width
                Dim last = lastRow + x
                Dim candidate As Rectangle
                If x + CompactMapSize.Width <= w AndAlso CompactFooter(pixels, last) Then
                    nativeX = x
                    candidate = New Rectangle(area.X + x, area.Y + bottom - CompactMapSize.Height, CompactMapSize.Width, CompactMapSize.Height)
                ElseIf bottom >= MapArea.Height AndAlso ExpandedFooter(pixels, last) Then
                    nativeX = x
                    candidate = New Rectangle(area.X + x, area.Y + bottom - MapArea.Height, MapArea.Width, MapArea.Height)
                Else
                    ' Older captures can retain only the first two metal
                    ' pixels. The first six columns share this same pair.
                    If bottom < MapArea.Height OrElse (pixels(last) And &HFFFFFF) <> &H564D46 OrElse
                        (pixels(last - 2 * w) And &HFFFFFF) <> &H8D7E64 Then Continue For
                    If x > 0 AndAlso (pixels(last - 1) And &HFFFFFF) = &H564D46 AndAlso
                        (pixels(last - 2 * w - 1) And &HFFFFFF) = &H8D7E64 Then Continue For
                    If Not toolbar.IsEmpty AndAlso toolbar.Bottom = area.Y + bottom AndAlso
                        Math.Abs(toolbar.X - area.X - x) < 6 Then Continue For
                    If x - nativeX < 6 Then Continue For
                    candidate = New Rectangle(area.X + x, area.Y + bottom - MapArea.Height, MapArea.Width, MapArea.Height)
                End If
                If candidate = toolbar Then Continue For
                Dim readable = PositionInReadout(frame, candidate).HasValue
                ' The native metal band proves the panel is open even if a
                ' digit is covered. Never toggle it closed or walk on partial X/Y.
                If Not readable AndAlso nativeX <> x Then Continue For
                If panelVisible Then
                    compactVisible = False
                    ambiguousLayout = True
                    Return Rectangle.Empty
                End If
                panelVisible = True
                compactVisible = candidate.Size = CompactMapSize
                If readable Then found = candidate
            Next
        Next
        If Not panelVisible Then
            panelVisible = HasMapCompass(frame)
            ambiguousLayout = panelVisible
        End If
        Return found
    End Function

    Private Shared Function FindMapToolbar(frame As GameTextReading, ByRef readout As Rectangle) As Boolean
        If Not ValidMapFrame(frame) Then Return False
        Dim w = frame.CapturedArea.Width, h = frame.CapturedArea.Height, pixels = frame.Pixels
        For y = 0 To frame.CapturedArea.Height - 18
            Dim row = y * w
            For x = 0 To w - 22
                Dim i = row + x
                Dim candidate As Rectangle
                If x + CompactMapSize.Width <= w AndAlso y + CompactMapSize.Height <= h AndAlso
                    HasCompactMapBorder(pixels, i, w) Then
                    candidate = New Rectangle(frame.CapturedArea.X + x, frame.CapturedArea.Y + y, CompactMapSize.Width, CompactMapSize.Height)
                ElseIf x + 145 < w AndAlso NearMapColor(pixels(i), &HFCF4E4) AndAlso HasMapDropdown(pixels, i, w) Then
                    ' With the top ornament covered, use the native Buscar NPC
                    ' letters and the arrow's distance from the dropdown corner.
                    If x + 183 < w AndAlso NearMapColor(pixels(i + 5 * w + 183), &HF6DDAE) AndAlso
                        NearMapColor(pixels(i + 6 * w + 178), &H563F22) Then
                        candidate = New Rectangle(frame.CapturedArea.X + x - 18, frame.CapturedArea.Y + y - 14 + MapArea.Y,
                                                  MapArea.Width, MapArea.Height)
                    ElseIf NearMapColor(pixels(i + 145), &HC19967) AndAlso NearMapColor(pixels(i + 5 * w + 129), &HFCE5B6) AndAlso
                        NearMapColor(pixels(i + 6 * w + 131), &H957247) Then
                        candidate = New Rectangle(frame.CapturedArea.X + x - 14, frame.CapturedArea.Y + y - 27,
                                                  CompactMapSize.Width, CompactMapSize.Height)
                    Else
                        Continue For
                    End If
                ElseIf NearMapColor(pixels(i), &HC08B59) AndAlso NearMapColor(pixels(i + w + 2), &H855320) Then
                    ' Both sizes share a toolbar ornament. Buscar NPC sits in different positions.
                    Dim origin As New MapPoint(frame.CapturedArea.X + x - 6, frame.CapturedArea.Y + y - 7)
                    If x + 61 < w AndAlso (pixels(i + 15 * w + 49) And &HFFFFFF) = &HE5DBBA AndAlso
                        (pixels(i + 17 * w + 25) And &HFFFFFF) = &HE5DBBA AndAlso
                        ((x + 190 < w AndAlso (pixels(i + 13 * w + 190) And &HFFFFFF) = &H563F22) OrElse
                         (y + 19 < h AndAlso HasMapDropdown(pixels, i + 7 * w + 12, w))) Then
                        candidate = New Rectangle(origin.X, origin.Y + MapArea.Y, MapArea.Width, MapArea.Height)
                    ElseIf IsCompactMapToolbar(frame, x, y) Then
                        candidate = New Rectangle(origin, CompactMapSize)
                    Else
                        Continue For
                    End If
                Else
                    Continue For
                End If
                If Not readout.IsEmpty AndAlso readout <> candidate Then Return False
                readout = candidate
            Next
        Next
        Return True
    End Function

    Private Shared Function HasMapDropdown(pixels As Integer(), i As Integer, w As Integer) As Boolean
        Return NearMapColor(pixels(i + 2), &HFCE8AB) AndAlso NearMapColor(pixels(i + w + 1), &HEFE1CD) AndAlso
            NearMapColor(pixels(i + 5 * w + 8), &HE5DBBA) AndAlso NearMapColor(pixels(i + 6 * w + 13), &HE5DBBA) AndAlso
            NearMapColor(pixels(i + 8 * w + 37), &HE5DBBA) AndAlso NearMapColor(pixels(i + 12 * w + 12), &HE5DBBA)
    End Function

    Private Shared Function NearMapColor(pixel As Integer, expected As Integer) As Boolean
        Const tolerance As Integer = 5
        Return Math.Abs(((pixel >> 16) And 255) - (expected >> 16)) <= tolerance AndAlso
            Math.Abs(((pixel >> 8) And 255) - ((expected >> 8) And 255)) <= tolerance AndAlso
            Math.Abs((pixel And 255) - (expected And 255)) <= tolerance
    End Function

    Private Shared Function HasCompactMapBorder(pixels As Integer(), i As Integer, w As Integer) As Boolean
        ' Opposite native corners fix both the width and height even when the toolbar or digits are covered.
        If NearMapColor(pixels(i), &H9C9793) AndAlso NearMapColor(pixels(i + 2), &H968E8B) AndAlso
            NearMapColor(pixels(i + 8 * w), &H998E88) AndAlso NearMapColor(pixels(i + 173 * w + 175), &HB0000) AndAlso
            NearMapColor(pixels(i + 168 * w + 168), &HC4A681) AndAlso NearMapColor(pixels(i + 166 * w + 170), &H9A875A) Then Return True
        Return NearMapColor(pixels(i + 175), &HA0938D) AndAlso NearMapColor(pixels(i + 173), &H8F7C75) AndAlso
            NearMapColor(pixels(i + 4 * w + 175), &H816F65) AndAlso NearMapColor(pixels(i + 171 * w), &H8D7E64) AndAlso
            NearMapColor(pixels(i + 173 * w), &H564D46) AndAlso NearMapColor(pixels(i + 172 * w + 1), &H030100)
    End Function

    Private Shared Function IsCompactMapToolbar(frame As GameTextReading, x As Integer, y As Integer) As Boolean
        Dim w = frame.CapturedArea.Width, pixels = frame.Pixels, i = y * w + x
        If y + 26 < frame.CapturedArea.Height AndAlso x + 153 < w AndAlso
            NearMapColor(pixels(i + 20 * w + 8), &HFCF4E4) AndAlso
            NearMapColor(pixels(i + 20 * w + 153), &HC19967) AndAlso
            NearMapColor(pixels(i + 25 * w + 137), &HFCE5B6) AndAlso
            NearMapColor(pixels(i + 26 * w + 139), &H957247) Then Return True
        ' Map labels can overlap the Buscar NPC text. The dropdown corners and arrow above
        ' identify its compact layout when that happens. Also accept intact text on a clipped dropdown.
        Return y + 32 < frame.CapturedArea.Height AndAlso x + 55 < w AndAlso
            (pixels(i + 25 * w + 16) And &HFFFFFF) = &HE5DBBA AndAlso
            (pixels(i + 26 * w + 21) And &HFFFFFF) = &HE5DBBA AndAlso
            (pixels(i + 26 * w + 55) And &HFFFFFF) = &HE5DBBA AndAlso
            (pixels(i + 32 * w + 20) And &HFFFFFF) = &HE5DBBA
    End Function

    ' The white compass letters at the top and bottom remain visible independently
    ' when another panel covers the map toolbar and X/Y. Each row holds 24 pixels.
    Private Shared ReadOnly CompassNorth As Integer() = {&H703800, &H783C00, &H183C00, &H083C00,
        &H043A00, &H043A00, &H043A00, &H043900, &H023900, &H023900, &H027980, &H027080, &H017080}
    Private Shared ReadOnly CompassSouth As Integer() = {&H01F800, &H038400, &H070200, &H060300,
        &H020300, &H000300, &H000700, &H000F00, &H003E00, &H007C00, &H00F000, &H01E000, &H01C000}

    Private Shared Function HasMapCompass(frame As GameTextReading) As Boolean
        Dim w = frame.CapturedArea.Width, pixels = frame.Pixels
        For y = 0 To frame.CapturedArea.Height - CompassNorth.Length
            For x = 0 To w - 24
                Dim start = y * w + x
                ' Both glyphs start with white strokes at columns 11 through 13.
                If (pixels(start + 11) And &HFFFFFF) <> &HFFFFFF OrElse (pixels(start + 13) And &HFFFFFF) <> &HFFFFFF OrElse
                    (pixels(start + 10) And &HFFFFFF) = &HFFFFFF Then Continue For
                Dim rows = If((pixels(start + 14) And &HFFFFFF) = &HFFFFFF, CompassSouth, CompassNorth)
                If CompassMatches(pixels, w, start, rows) Then Return True
            Next
        Next
        Return False
    End Function

    Private Shared Function CompassMatches(pixels As Integer(), stride As Integer, start As Integer, rows As Integer()) As Boolean
        For Each expected In rows
            Dim bits As Integer = 0
            For x = 0 To 23
                If (pixels(start + x) And &HFFFFFF) = &HFFFFFF Then bits = bits Or (1 << x)
            Next
            If bits <> expected Then Return False
            start += stride
        Next
        Return True
    End Function

    Private Function Ready(retry As Action, Optional namedMap As Boolean = True, Optional forPathRecording As Boolean = False,
                           Optional forWalking As Boolean = False) As Boolean
        Dim now = Environment.TickCount64
        If Not _sentFromLayout.HasValue AndAlso Not _compactMapVisible AndAlso If(namedMap, _position.HasValue AndAlso now - _readAt < FreshFarmSampleMs,
                _readoutArea.Size = MapArea.Size AndAlso now - _fullReadoutAt < FreshFarmSampleMs) AndAlso
                (Not (forPathRecording OrElse forWalking) OrElse (_latestReading IsNot Nothing AndAlso RecordingOwner(_latestReading) <> "" AndAlso
                now - _latestReading.CapturedAt <= FreshFarmSampleMs)) Then
            _mapCleanupPending = True
            Return True
        End If
        _pendingMapAction = retry
        _pendingPathRecording = forPathRecording
        _pendingWalk = forWalking
        _pendingNeedsMapName = namedMap
        _pendingMapUntil = now + 20000
        _mapCleanupPending = True
        _nextIdleMapCheck = 0
        _timer.Start()
        _notice.Text = If(MapPanelVisible AndAlso Not _compactMapVisible, "Waiting for the map landmark and X/Y.", "Opening the full map for this action.")
        Return False
    End Function

    Private Sub FollowManualRoute()
        If Not Ready(AddressOf FollowManualRoute, forWalking:=True) Then Return
        If _currentMap <> EditingMap Then _mapChoice.SelectedItem = _currentMap
        If _currentMap <> _saved.RouteMap OrElse _saved.Waypoints.Count < 2 Then
            _notice.Text = If(_returnPlan.ForMap(_currentMap)?.HasRoute(_currentMap),
                $"Choose Follow saved farm route for the shared {_currentMap} walk.",
                $"Record a navigation path on {_currentMap} first.")
            _mapCleanupPending = False
            Return
        End If
        BeginWalk(_saved.Waypoints, _saved.Waypoints)
    End Sub

    Private Function Persist(data As SavedRoute) As Boolean
        Try
            data.UseWasd = False
            _routeFiles.SaveManual(_returnPlan, data)
            _saved = data
            _mapChoice.SelectedItem = data.RouteMap
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException OrElse TypeOf ex Is InvalidDataException
            _notice.Text = "Could not save the map route: " & ex.Message
            Return False
        End Try
    End Function

    Private Sub SaveSpot()
        If Not Ready(AddressOf SaveSpot) Then Return
        Dim p = _position.Value
        Dim existing = _routeFiles.LoadManual(_currentMap)
        If Persist(New SavedRoute With {.Spot = p, .RouteMap = _currentMap, .Waypoints = existing.Waypoints}) Then
            SetDestination(p)
            _notice.Text = $"Saved spot {p.X} / {p.Y}."
        End If
    End Sub

    Private Sub ToggleRecording()
        If ReturnPolling() OrElse RecordingRespawnRoute Then Return
        If _draft Is Nothing Then
            If Not Ready(AddressOf ToggleRecording, forPathRecording:=True) Then Return
            Halt("")
            _manualMap = _currentMap
            _manualRecordingOwner = RecordingOwner(_latestReading)
            _lastRouteFix = _latestReading
            _manualRecordedAt = _latestReading.CapturedAt
            _manualRecordedPoint = _position.Value
            _draft = New List(Of MapPoint) From {_manualRecordedPoint}
            _record.Text = "Finish and save"
            _notice.Text = $"Recording. Walk the route in game {_window.Number}."
        Else
            If _manualRecordingGap.Pending OrElse Environment.TickCount64 - _manualRecordedAt > FreshFarmSampleMs Then
                _notice.Text = $"Recording on {_manualMap}. Waiting for the next reliable coordinates before saving."
                Return
            End If
            Dim points = New List(Of MapPoint)(_draft)
            If points.Last() <> _manualRecordedPoint Then points.Add(_manualRecordedPoint)
            If points.Count < 2 Then
                _notice.Text = "Walk to another point before saving."
            ElseIf Persist(New SavedRoute With {.Spot = _routeFiles.LoadManual(_manualMap).Spot, .RouteMap = _manualMap, .Waypoints = points}) Then
                Halt($"Saved {points.Count} waypoints on {_manualMap}. Use recorded return route to assign them to this map.")
            End If
        End If
    End Sub

    Private Sub ObserveManualRecording(sample As NavigationReading, now As Long)
        Dim fresh = sample.CapturedAt > 0 AndAlso sample.CapturedAt <= now AndAlso now - sample.CapturedAt <= FreshFarmSampleMs
        If sample.CapturedAt > 0 AndAlso sample.CapturedAt <= _manualRecordedAt Then Return
        Dim readable = fresh AndAlso sample.RouteLayoutVerified AndAlso sample.MapPanelVisible AndAlso
            sample.Position.HasValue AndAlso sample.MapName = _manualMap AndAlso RecordingOwner(sample) = _manualRecordingOwner AndAlso
            (_interrupted Is Nothing OrElse Not _interrupted())
        If Not readable Then
            _manualRecordingGap.Hold(fresh AndAlso RecordingNeedsConfirmation(sample, _manualMap, _manualRecordingOwner), If(fresh, sample.CapturedAt, 0L))
        Else
            If _manualRecordingGap.Accept(_manualRecordedPoint, _manualRecordedAt, sample.Position.Value, sample.CapturedAt) Then
                ' Keep both observed ends of a gap, including points below the usual four-unit spacing.
                If _manualRecordingGap.ConfirmedStart.HasValue Then
                    AppendManualPoint(_manualRecordedPoint)
                    AppendManualPoint(_manualRecordingGap.ConfirmedStart.Value)
                End If
                _manualRecordedPoint = sample.Position.Value
                _manualRecordedAt = sample.CapturedAt
                If Distance(_draft.Last(), _manualRecordedPoint) >= 4 Then AppendManualPoint(_manualRecordedPoint)
                _record.Enabled = True
                _notice.Text = $"Recording · {_draft.Count} waypoints"
                Return
            End If
        End If
        _record.Enabled = False
        _notice.Text = $"Recording on {_manualMap}. Skipping unreadable coordinates. Last verified point {_manualRecordedPoint.X} / {_manualRecordedPoint.Y}."
    End Sub

    Private Sub AppendManualPoint(position As MapPoint)
        If position <> _draft.Last() Then _draft.Add(position)
    End Sub

    Private Sub StartWalk(points As IEnumerable(Of MapPoint))
        If Not Ready(Sub() StartWalk(points), forWalking:=True) Then Return
        BeginWalk(points)
    End Sub

    Private Function SetRouteSteering(character As String, mapName As String, path As ReturnMap) As Boolean
        ' ResetLeg intentionally retains camera calibration between waypoints.
        ' A different route needs its own measurements and obstacle history.
        _groundSteering = New MapGroundSteering(farmRoute:=path IsNot Nothing)
        CancelCoveredGroundStep()
        ' The running walk keeps its own route even when another tab edits the map.
        ' Go to X/Y and ordinary navigation paths have no farm area.
        _walkingFarm = path
        _retryReading = Nothing
        _joinTarget = Nothing
        _extraBreadcrumb = False
        _retriedFrom = Nothing
        _roadSteering = FarmRoadSteering.ForRoute(character, mapName, path)
        _roadSteering?.UseSharedDetours(IO.Path.GetDirectoryName(_file))
        _roadSteering?.UseCameraHistory(New FarmCameraHistory(IO.Path.GetDirectoryName(_file), character, mapName, path))
        _obstacles = Nothing
        If path IsNot Nothing AndAlso _roadSteering Is Nothing Then InitializeRecordedFarm(character, mapName, path)
        _arrivalSteering = Nothing
        _arrivalObstacles = Nothing
        _arrivalCamera = Nothing
        ResetFarmProgress()
        _transit = Nothing
        If _roadSteering IsNot Nothing AndAlso mapName = ShambalaRoute.MapName Then
            _transit = New ShambalaTransit(path, _roadSteering.Owner)
        End If
        If Not String.IsNullOrEmpty(path?.RoadOwner) AndAlso _roadSteering Is Nothing Then
            Halt(If(Not KeyPresserSettings.IsCharacterName(character), $"Waiting for a verified character on {mapName}.",
                    $"Check the saved {mapName} road before returning. Its path has changed."))
            Return False
        End If
        Return True
    End Function

    Private Sub BeginWalk(points As IEnumerable(Of MapPoint), Optional chartRoute As IReadOnlyList(Of MapPoint) = Nothing,
                          Optional farmRoute As ReturnMap = Nothing)
        If ReturnPolling() OrElse RecordingRespawnRoute Then Return
        If Not Ready(Sub() BeginWalk(points, chartRoute, farmRoute), forWalking:=True) Then Return
        Halt("")
        Dim route = New Queue(Of MapPoint)(points)
        If Not _canWalk() Then
            _notice.Text = "Stop this account's bot before navigating."
        ElseIf route.Count = 0 OrElse route.Any(Function(p) Not Valid(p)) Then
            _notice.Text = "Record a route first."
        Else
            _targets = route
            _manualMap = _currentMap
            _manualWalkOwner = RecordingOwner(_latestReading)
            _lastRouteFix = _latestReading
            If Not SetRouteSteering(_manualWalkOwner, _manualMap, farmRoute) Then Return
            _lastManualWalkPoint = _position
            If farmRoute IsNot Nothing Then
                Dim entry = farmRoute.FindStart(_manualWalkOwner, _manualMap, _position.Value)
                If Not JoinFarmRoute(entry, _position.Value) Then
                    Halt("Cannot confirm a walking leg near the current position.")
                    Return
                End If
                BeginJoinedTrail(_manualMap, _manualWalkOwner, entry)
            Else
                BeginPlaybackTrail(_manualMap, chartRoute, _manualWalkOwner)
            End If
            RouteStatus("Route loaded. Waiting for stable X/Y before setting the camera.")
        End If
    End Sub

    Public Sub Halt(reason As String)
        _loginSpawn = Nothing
        ResetFarmProgress()
        If _returnState.Phase <> RespawnPhase.AwaitArrival Then
            _arrivalSteering = Nothing
            _arrivalCamera = Nothing
            _arrivalObstacles = Nothing
            If reason = "" OrElse reason = "Navigation stopped." OrElse reason.Contains("stopped manually") Then
                _farmDiagnostics = Nothing
            Else
                EndFarmDiagnostics(False, reason)
            End If
        End If
        _lastStatus = ""
        _captureStarted = 0
        _awaitingRecordingRespawn = False
        _confirmedDuringSpawnCheck = False
        _replayDeclinedSpawn = False
        If RecordingRespawnRoute Then EndFarmRecording(If(reason = "", "Recording stopped.", reason))
        If _returnState.Phase = RespawnPhase.Walking OrElse WaitingForWaypoint Then PauseReturn(reason)
        _generation += 1
        _pendingMapAction = Nothing
        _pendingPathRecording = False
        _pendingWalk = False
        _manualRecordingGap.Reset()
        _manualRecordingOwner = ""
        _manualRecordedAt = 0
        _record.Enabled = _setup.Enabled
        _manualWalkOwner = ""
        _lastRouteFix = Nothing
        ResetRouteResize()
        _lastManualWalkPoint = Nothing
        _waitingForWalkReading = False
        _walkCandidate = Nothing
        _walkSampleAt = 0
        _gapWaypointSeenAt = Nothing
        ResetInventoryClose()
        _blockedLandmarkAt = Nothing
        CancelCoveredGroundStep()
        ResetMapRequest()
        _cameraDrag?.ReleaseButtons()
        _zoomNotchesRemaining = 0
        ReleaseGroundClick()
        _walkingFarm = Nothing
        _joinTarget = Nothing
        _extraBreadcrumb = False
        _retriedFrom = Nothing
        _roadSteering = Nothing
        _transit = Nothing
        _groundSteering.ResetLeg()
        _groundSteering.Camera = Nothing
        _obstacles = Nothing
        _recordedLegOrigin = Nothing
        If _targets IsNot Nothing OrElse _draft IsNot Nothing OrElse reason <> "Navigation stopped." Then _notice.Text = reason
        _targets = Nothing
        _draft = Nothing
        _stepFrom = Nothing
        _record.Text = "Record navigation path"
    End Sub

    Private Async Sub Poll(sender As Object, e As EventArgs)
        If _loginSpawn IsNot Nothing Then ExpireLoginSpawn(Environment.TickCount64)
        If _learningPrompt OrElse Not ShouldPoll() Then Return
        If _busy Then
            If _captureStarted > 0 AndAlso FarmWalkExpired(Environment.TickCount64) Then Return
            If _captureStarted > 0 AndAlso Environment.TickCount64 - _captureStarted > FreshFarmSampleMs AndAlso
                (_targets IsNot Nothing OrElse ReturnNeedsCoordinates OrElse _pendingWalk) Then
                RouteStatus("Waiting for the game window to supply a new image. Movement is on hold.")
            End If
            Return
        End If
        Dim replayPaused = ReturnPolling() AndAlso _returnState.Phase = RespawnPhase.Paused
        If replayPaused Then _notice.Text = RecoveryNotice
        Dim returning = ReturnPolling() AndAlso Not replayPaused
        Dim checkMap = WantsFullMap OrElse (returning AndAlso _returnState.RetryingDeath) OrElse Environment.TickCount64 >= _nextIdleMapCheck
        If Not checkMap AndAlso Not returning Then Return
        _busy = True
        Dim generation = _generation
        Try
            ' A minimized client cannot supply X/Y, including the final farm/HP
            ' check. Restore it without activation and keep all steps in the background.
            If (ReturnNeedsCoordinates OrElse _pendingWalk OrElse _targets IsNot Nothing) AndAlso NativeMethods.IsIconic(_window.Handle) Then
                If FarmWalkExpired(Environment.TickCount64) Then Return
                RouteStatus(If(MovementInput.RestoreForReading(_window.Handle, _window.Pid),
                               $"Restoring minimized game {_window.Number} to read X/Y.",
                               $"Could not restore game {_window.Number}. Restore the window to continue."))
                Return
            End If
            Dim hud = If(_hudLocation Is Nothing, Rectangle.Empty, _hudLocation())
            If hud.IsEmpty Then hud = _lastMapHud
            Dim plan = _returnPlan
            Dim tolerance = If(returning, _hpTolerance(), 45)
            Dim sample As NavigationReading
            Dim checkingLogin = _loginSpawn IsNot Nothing
            Try
                If _capture Is Nothing Then _capture = New BackgroundPixelCapture(_window.Handle, _window.Pid)
                Dim capture = _capture, readPortal = _transit IsNot Nothing OrElse checkingLogin
                _captureStarted = Environment.TickCount64
                sample = Await Task.Run(Function() ReadNavigation(capture, checkMap, returning, hud, plan, tolerance, readPortal))
            Catch When checkingLogin OrElse _targets IsNot Nothing OrElse ReturnNeedsCoordinates OrElse _pendingWalk
                ' A failed window capture is a missing observation. Keep the route and its next waypoint.
                ReleaseCapture()
                BreakPlaybackTrail()
                sample = New NavigationReading()
            Finally
                _captureStarted = 0
            End Try
            If Not ShouldPoll() OrElse generation <> _generation Then Return
            TrackRoutePosition(sample, Environment.TickCount64)
            _latestReading = sample
            NoteFarmReading(sample)
            sample.GameFrame = Nothing
            If _groundSteering.Camera IsNot Nothing Then _farmPace.Frame(sample.CapturedAt)
            If Not sample.HudPanel.IsEmpty Then _lastMapHud = sample.HudPanel
            _readoutArea = sample.ReadoutArea
            _mapPanelDetected = sample.MapPanelVisible
            _compactMapVisible = sample.CompactMapVisible
            _displayPosition = sample.DisplayPosition
            _position = sample.Position
            _currentMap = sample.MapName
            If Not sample.MapLayoutAmbiguous Then RememberMap(sample.Character, sample.MapName)
            Dim now = Environment.TickCount64
            ObservePlaybackTrail(sample, now)
            If returning AndAlso IsRouteDeathFrame(sample) Then
                Await HandleReturn(sample, now)
                UpdateReading()
                Return
            End If
            If FarmWalkExpired(now, sample) Then Return
            If (returning AndAlso HoldForRespawnInventory(sample, now)) OrElse HoldForNpcChat(sample, now) Then
                UpdateReading()
                Return
            End If
            If Not returning AndAlso _transit IsNot Nothing AndAlso Await DockShambalaMap(sample, now) Then
                UpdateReading()
                Return
            End If
            Dim manualCanAdvance = Not returning AndAlso _targets IsNot Nothing AndAlso CheckManualMapContinuity(sample, now)
            If returning AndAlso _targets IsNot Nothing AndAlso
                    (Not sample.Position.HasValue OrElse sample.Character = "" OrElse sample.Hp.GetValueOrDefault() <= 0 OrElse
                     Not sample.Prompt.HasValue OrElse sample.CapturedAt <= 0 OrElse sample.CapturedAt > now OrElse now - sample.CapturedAt > 1500) Then
                LostStepReading(now)
            End If
            If checkMap AndAlso (_loginSpawn Is Nothing OrElse CanReadLoginMap(sample, now)) Then RequestMapIfNeeded(sample, now)
            If sample.HoldForResize Then
                If sample.MoveMapOffChat Then Await MoveMapOffChat(sample)
                UpdateReading()
                Return
            End If
            If sample.ReadoutArea.Size = MapArea.Size Then _fullReadoutAt = sample.CapturedAt
            If _position.HasValue Then
                _readAt = now
                If Not _lastPosition.HasValue OrElse _position.Value <> _lastPosition.Value Then _stillSince = now
                _lastPosition = _position
            Else
                _lastPosition = Nothing
            End If
            If _draft IsNot Nothing Then ObserveManualRecording(sample, now)
            If RecordingRespawnRoute Then
                ObserveFarmRecording(sample, now)
            ElseIf returning Then
                Await HandleReturn(sample, now)
                If ReturningToFarm Then _confirmedDuringSpawnCheck = False
            ElseIf manualCanAdvance Then
                Await Advance(_position.Value, now, sample)
            ElseIf _targets IsNot Nothing AndAlso sample.MapWait <> "" Then
                RouteStatus(sample.MapWait)
            End If
            If _pendingMapAction IsNot Nothing Then
                If Not _pendingWalk AndAlso Not _pendingPathRecording AndAlso now > _pendingMapUntil Then
                    _pendingMapAction = Nothing
                    _pendingPathRecording = False
                    _notice.Text = "Could not confirm the full map for this action."
                ElseIf sample.CanRequestMap AndAlso _recordingCharacter IsNot Nothing AndAlso sample.Character = _recordingCharacter() AndAlso
                    sample.CapturedAt > 0 AndAlso sample.CapturedAt <= now AndAlso now - sample.CapturedAt <= FreshFarmSampleMs AndAlso
                    sample.ReadoutArea.Size = MapArea.Size AndAlso (Not _pendingNeedsMapName OrElse _position.HasValue) Then
                    Dim action = _pendingMapAction
                    _pendingMapAction = Nothing
                    _pendingPathRecording = False
                    _pendingWalk = False
                    action()
                ElseIf _pendingWalk Then
                    RouteStatus("Starting route. " & RouteReadingWait(sample, now))
                End If
            End If
            UpdateReading()
        Catch ex As Exception
            If Not IsDisposed AndAlso generation = _generation Then
                _position = Nothing
                _displayPosition = Nothing
                _mapPanelDetected = False
                _compactMapVisible = False
                _currentMap = ""
                _latestReading = Nothing
                _lastRouteFix = Nothing
                If _farmRecording OrElse _draft IsNot Nothing OrElse _pendingPathRecording Then
                    ReleaseCapture()
                    If _farmRecording Then
                        ObserveFarmRecording(New NavigationReading(), Environment.TickCount64)
                    ElseIf _draft IsNot Nothing Then
                        ObserveManualRecording(New NavigationReading(), Environment.TickCount64)
                    Else
                        _notice.Text = "Waiting for the first reliable map coordinates. Recording is still armed."
                    End If
                Else
                    If ReturnPolling() Then PauseReturn("Recovery capture failed: " & ex.Message)
                    Halt("Map unavailable: " & ex.Message)
                End If
                UpdateReading()
            End If
        Finally
            _busy = False
            If Not ShouldPoll() Then
                If Not IsDisposed AndAlso Not Disposing Then _timer.Stop()
                ReleaseCapture()
            Else
                Dim onRoad = (_roadSteering IsNot Nothing OrElse _groundSteering.Camera IsNot Nothing) AndAlso
                    _targets IsNot Nothing AndAlso Not WaitingForWaypoint
                Dim checkingRoadSpawn = _returnState.Phase = RespawnPhase.AwaitSpawn AndAlso
                    Not String.IsNullOrEmpty(_latestReading?.Character) AndAlso
                    FarmRoadSteering.IsRoad(_latestReading.MapName, _returnPlan.ForMap(_latestReading.MapName))
                Dim resizing = _resizeCandidate IsNot Nothing OrElse _resizePhase = ResizePhase.Closing OrElse
                    (_resizePhase = ResizePhase.Reopening AndAlso _latestReading IsNot Nothing AndAlso Not _latestReading.MapPanelVisible)
                _timer.Interval = If(onRoad OrElse checkingRoadSpawn OrElse resizing, RoadPollMs, NormalPollMs)
            End If
        End Try
    End Sub

    Private Sub LostStepReading(now As Long)
        _transit?.Invalidate()
        _coveredStep = Nothing
        _groundAfterDrag = Nothing
        If _roadSteering Is Nothing Then
            _stepFrom = Nothing
        ElseIf _stepFrom.HasValue Then
            ' Keep the pending displacement, but do not count unreadable
            ' frames against the time allowed for a movement to settle.
            _stepAt = now
        End If
    End Sub

    Private Function CheckManualMapContinuity(sample As NavigationReading, now As Long) As Boolean
        Dim target = _targets.Peek()
        If _interrupted IsNot Nothing AndAlso _interrupted() OrElse RecordingOwner(sample) <> _manualWalkOwner OrElse
            _manualWalkOwner = "" OrElse sample.MapName <> _manualMap OrElse Not sample.Position.HasValue OrElse
            Not sample.RouteLayoutVerified OrElse sample.CapturedAt <= 0 OrElse
            sample.CapturedAt > now OrElse now - sample.CapturedAt > FreshFarmSampleMs Then
            _waitingForWalkReading = True
            _walkCandidate = Nothing
            LostStepReading(now)
            ' RequestMapIfNeeded can give a more specific reason on this
            ' same frame (M sent, retry countdown or covered map).
            sample.MapWait = RouteReadingWait(sample, now)
            Return False
        End If
        If sample.CapturedAt <= _walkSampleAt Then
            RouteStatus("Waiting for a new game frame to verify X/Y.")
            Return False
        End If
        Dim previousSampleAt = _walkSampleAt
        _walkSampleAt = sample.CapturedAt
        Dim p = sample.Position.Value
        If _waitingForWalkReading Then
            ' A ground click can still finish while the readout is covered. Accept its measured
            ' displacement or the pending waypoint, but do not steer from a distant teleport.
            If _lastManualWalkPoint.HasValue AndAlso Distance(_lastManualWalkPoint.Value, p) > MaxFarmStep AndAlso
                Distance(p, target) > ArrivalRadius AndAlso Not (IsFarmApproach() AndAlso AtWalkDestination(p)) AndAlso
                Not ClearShambalaLanding(sample) Then
                _walkCandidate = Nothing
                RouteStatus("Position jumped away from the route. Move to the next waypoint to continue.")
                Return False
            End If
            If Not _walkCandidate.HasValue OrElse sample.CapturedAt - previousSampleAt > FreshFarmSampleMs OrElse Distance(_walkCandidate.Value, p) > 4 Then
                _walkCandidate = p
                RouteStatus($"Rechecking X/Y at {p.X} / {p.Y} (1/2). Waiting for a second reading.")
                Return False
            End If
            _walkCandidate = Nothing
            _waitingForWalkReading = False
            RouteStatus("Coordinates restored. Resuming the walk.")
        End If
        _lastManualWalkPoint = p
        Return True
    End Function

    Private Async Function Advance(current As MapPoint, now As Long, Optional sample As NavigationReading = Nothing) As Task
        If FarmWalkExpired(now, sample) Then Return
        If sample IsNot Nothing AndAlso _inventoryRequestedAt.HasValue AndAlso HoldForInventory(sample, now, Nothing) Then Return
        If sample IsNot Nothing AndAlso _coveredStep IsNot Nothing AndAlso
            (HandleCoveredGroundStep(sample, now) OrElse _targets Is Nothing) Then Return
        If Not _canWalk() AndAlso _returnState.Phase <> RespawnPhase.Walking Then
            Halt("Navigation stopped: combat automation is running.")
            Return
        End If
        Dim target = _targets.Peek()
        Dim groundStepFrom As MapPoint?
        ' A temporary input hold must not turn a covered step into a failed
        ' detour, or let a previous portal confirmation authorize a click.
        If _modifierPressed() Then
            _transit?.Invalidate()
            RouteStatus(ReleaseModifiers)
            Return
        End If
        If _transit IsNot Nothing AndAlso Await HandleShambalaPortal(sample, current, now) Then Return
        Dim continuing As Boolean = False
        Dim guided = _groundSteering.Camera IsNot Nothing
        Dim settleMs = If(guided, _farmPace.SettleMs, If(_roadSteering Is Nothing, 500, 230))
        If _stepFrom.HasValue Then
            Dim stepDistance = Distance(current, _stepFrom.Value)
            If stepDistance > MaxFarmStep Then
                Halt($"Navigation stopped. X/Y jumped from {_stepFrom.Value.X} / {_stepFrom.Value.Y} to {current.X} / {current.Y} ({stepDistance:0.00} units, limit {MaxFarmStep}). Check the route before restarting.")
                Return
            End If
            Dim elapsed = now - _stepAt
            continuing = _roadSteering IsNot Nothing AndAlso _roadSteering.CanContinueMoving(_stepFrom.Value, current, elapsed) AndAlso
                ReadyForRoadStep(sample, current)
            If Not continuing Then
                If elapsed < If(guided, _farmPace.MinimumMs, If(_roadSteering Is Nothing, 900, 400)) OrElse (now - _stillSince < settleMs AndAlso elapsed < 6000) Then
                    ReportStepWait(current, elapsed)
                    Return
                End If
                If now - _stillSince < settleMs Then
                    If _roadSteering IsNot Nothing Then
                        RouteStatus("X/Y still changing after 6s. Waiting for the character to stop before steering again.")
                        Return
                    End If
                    HoldBlockedWaypoint("Movement did not settle after the last step.", now)
                    Return
                End If
                If current = _stepFrom.Value AndAlso elapsed < If(guided, _farmPace.NoMoveMs, If(_roadSteering IsNot Nothing, 950, 1800)) Then
                    ReportStepWait(current, elapsed)
                    Return
                End If
            End If
            If _roadSteering IsNot Nothing Then
                _roadSteering.Observe(_stepFrom.Value, current, continuing)
            Else
                groundStepFrom = _stepFrom
                _groundSteering.Observe(_stepFrom.Value, current)
                If guided Then
                    _farmPace.Landed(stepDistance, elapsed)
                    _obstacles.Observe(_stepFrom.Value, current)
                    ' A new opening can be on the opposite side of the map.
                    ' Only an actual, settled click can renew the drag here.
                    If stepDistance = 0 AndAlso _obstacles.NeedsDetour Then _adaptiveDrags.Remove(current)
                End If
            End If
            _stepFrom = Nothing
        End If
        Dim crossed = 0
        If guided AndAlso groundStepFrom.HasValue AndAlso _transit Is Nothing AndAlso
            _playbackMap <> ShambalaRoute.MapName AndAlso _targets.Count > 1 AndAlso
            sample IsNot Nothing AndAlso ReadyForRoadStep(sample, current) Then
            crossed = FarmCameraGuide.CrossedCount(groundStepFrom.Value, current, _recordedLegOrigin, _targets)
        End If
        Do
            target = _targets.Peek()
            If _transit IsNot Nothing AndAlso _transit.HandlesWaypoint(current, target) Then
                RouteStatus("Checking the Shambala portal and landing on the next frame.")
                Return
            End If
            _roadSteering?.SetLeg(_recordedLegOrigin.GetValueOrDefault(), target)
            If _recordedLegOrigin.HasValue AndAlso ReturnMap.IsManualGap(_recordedLegOrigin.Value, target) AndAlso
                WaitForRecordedGap(sample, current, target, now) Then Return
            If (_targets.Count = 1 OrElse LastRoadBend()) AndAlso AtWalkDestination(current) Then
                If _returnState.Phase = RespawnPhase.Walking Then
                    AwaitFarmArrival(now)
                Else
                    EndFarmDiagnostics(True, "Manual walk reached the farm")
                End If
                Halt($"Arrived at {current.X} / {current.Y}.")
                Return
            End If
            If _targets.Count = 1 Then Exit Do
            If crossed <= 0 AndAlso Distance(current, target) > WaypointRadius() Then
                If _roadSteering IsNot Nothing Then
                    If Not _roadSteering.Passed(current, target) Then Exit Do
                Else
                    If Not groundStepFrom.HasValue Then Exit Do
                    Dim previous = groundStepFrom.Value, following = _targets.ElementAt(1)
                    Dim beyond As MapPoint? = Nothing
                    If guided AndAlso _targets.Count > 2 Then beyond = _targets.ElementAt(2)
                    Dim joined = guided AndAlso FarmCameraGuide.Passed(previous, current, _recordedLegOrigin, target, following, beyond)
                    If Not joined AndAlso Not MapGroundSteering.PassedRoutePoint(
                        previous, current, _recordedLegOrigin, target, following, ArrivalRadius) Then Exit Do
                End If
            End If
            ' Consume only the verified straight prefix. Never reuse the
            ' crossing at a later turn, reversal, portal or manual gap.
            If crossed > 0 Then crossed -= 1
            groundStepFrom = Nothing
            If Not _extraBreadcrumb Then _retriedFrom = Nothing
            _joinTarget = Nothing
            _extraBreadcrumb = False
            _recordedLegOrigin = _targets.Dequeue()
            If Not OnTimedPortalApproach(_recordedLegOrigin.Value) Then ResetFarmProgress()
        Loop
        If Not _adaptiveTarget.Equals(target) Then
            _adaptiveTarget = target
            _adaptiveDrags.Clear()
        End If
        Dim length = Distance(current, target)
        ' The verified spawn approach is not a recorded gap. Keep the usual
        ' 30-unit leg limit and 10-unit probe allowance everywhere else.
        If guided AndAlso TrySwitchFarmAlternative(current, sample, now) Then Return
        If guided AndAlso RestartStalledFarm(current, sample, now) Then Return
        Dim limit = 30
        If _walkingFarm IsNot Nothing AndAlso _joinTarget.Equals(target) Then limit = FarmRouteJoin.Radius
        If _roadSteering Is Nothing AndAlso length > limit AndAlso (Not _groundSteering.Tracking(target) OrElse length > limit + 10) Then
            If _walkingFarm IsNot Nothing Then
                RejoinAfterStall(current, sample, now, "The next waypoint is out of range.")
                Return
            End If
            Halt($"Waypoint {target.X} / {target.Y} is too far away ({length:0.0} units). Start near the recorded route or add intermediate points.")
            Return
        End If
        If Not continuing AndAlso now - _stillSince < settleMs Then
            RouteStatus($"Waiting for X/Y to stay still for {settleMs} ms before the next step.")
            Return
        End If
        If Not continuing Then AdjustFarmRecovery(current, sample)
        If _routeCameraPending Then
            Await TiltRouteCamera(sample, current)
            Return
        End If
        If _cameraReleasedAt > 0 AndAlso (sample Is Nothing OrElse sample.CapturedAt <= _cameraReleasedAt) Then
            RouteStatus("Waiting for fresh X/Y after adjusting the camera.")
            Return
        End If
        If _zoomNotchesRemaining > 0 Then
            Await ZoomFarmCamera(sample, current)
            Return
        End If
        If _roadSteering IsNot Nothing Then
            Await AdvanceFarmRoad(sample, current, now, continuing)
            Return
        End If
        Dim mapCover = If(sample Is Nothing, Rectangle.Empty, sample.MapPanel)
        Dim hudCover = If(_hudLocation Is Nothing, Rectangle.Empty, _hudLocation())
        If sample IsNot Nothing AndAlso Not sample.HudPanel.IsEmpty Then hudCover = sample.HudPanel
        If _walkingFarm IsNot Nothing AndAlso Not _groundSteering.Tracking(target) Then
            _groundSteering.StartLeg(_recordedLegOrigin.GetValueOrDefault(current), target)
        ElseIf _returnState.Phase = RespawnPhase.Walking AndAlso _recordedLegOrigin.HasValue Then
            _groundSteering.StartLeg(_recordedLegOrigin.Value, target)
        End If
        If _groundSteering.FarmAttemptsExhausted Then
            RejoinAfterStall(current, sample, now)
            Return
        End If
        If guided Then
            Await AdvanceRecordedFarm(sample, current, target, now, hudCover)
            Return
        End If
        If _groundAfterDrag Is Nothing AndAlso sample IsNot Nothing AndAlso Not mapCover.IsEmpty Then
            If VerifyRoadCrossing(current, target, sample.CapturedAt) Then
                RouteStatus("Confirming the road crossing (1/2). Waiting for matching X/Y before the next click.")
                Return
            End If
            If Not _restoreMainDock AndAlso Not _takeoffPending AndAlso Not _adaptiveDrags.Contains(current) AndAlso
                _groundSteering.NeedsLevelWestProbe(current, target) Then
                Dim probe = _groundSteering.NextWestProbe(current, target, knownMapCamera:=sample.MapName = "Jina")
                If probe.HasValue AndAlso Not hudCover.Contains(probe.Value) AndAlso Not PanelCoversGround(sample, probe.Value) Then
                    If mapCover.Contains(probe.Value) Then
                        If Await TryMoveExpandedMap(sample, current, probe.Value, now, executeClick:=True) Then Return
                    Else
                        _takeoffProbe = probe
                        _mapDockChosen = True
                    End If
                End If
            End If
            Dim preferred = GroundToKeepExposed(current, target, hudCover)
            If preferred.HasValue Then
                If mapCover.Contains(preferred.Value) Then
                    If Await TryMoveExpandedMap(sample, current, preferred.Value, now) Then Return
                Else
                    _mapDockChosen = True
                End If
            End If
        End If
        Dim blockedByMapOrHud As Func(Of MapPoint, Boolean) = Function(p) hudCover.Contains(p) OrElse mapCover.Contains(p)
        Dim selected As MapPoint? = Nothing
        If _groundAfterDrag IsNot Nothing Then
            Dim pending = _groundAfterDrag
            _groundAfterDrag = Nothing
            If sample IsNot Nothing AndAlso pending.Target = target AndAlso pending.Origin = current AndAlso
                    pending.Character = sample.Character AndAlso pending.Map = sample.MapName AndAlso
                    Not blockedByMapOrHud(pending.Click) AndAlso Not PanelCoversGround(sample, pending.Click) Then selected = pending.Click
        End If
        Dim exactGround = selected.HasValue OrElse _takeoffPending
        If Not selected.HasValue AndAlso _groundSteering.NeedsSecondWestProbe Then _takeoffProbe = _groundSteering.NextWestProbe(current, target, knownMapCamera:=sample IsNot Nothing AndAlso sample.MapName = "Jina")
        If Not selected.HasValue AndAlso _takeoffProbe.HasValue AndAlso Not blockedByMapOrHud(_takeoffProbe.Value) Then
            selected = _takeoffProbe
            exactGround = True
        End If
        If Not selected.HasValue AndAlso _takeoffPending Then
            selected = _groundSteering.RoadTakeoff(current, target, _dockGround, Function(p) blockedByMapOrHud(p) OrElse
                (sample IsNot Nothing AndAlso PanelCoversGround(sample, p)))
        End If
        If Not selected.HasValue AndAlso sample IsNot Nothing AndAlso sample.NoticePanels.Count > 0 Then
            selected = _groundSteering.Choose(current, target, Function(p) blockedByMapOrHud(p) OrElse
                sample.NoticePanels.Any(Function(panel) panel.Contains(p)), _correctionAim)
        End If
        If Not selected.HasValue Then selected = _groundSteering.Choose(current, target, blockedByMapOrHud, _correctionAim)
        If sample IsNot Nothing AndAlso Not mapCover.IsEmpty AndAlso Not exactGround AndAlso (Not _restoreMainDock OrElse Not selected.HasValue) AndAlso
            (_correctionTarget.Equals(target) OrElse _groundSteering.NeedsMeasuredCorrection(current, selected)) AndAlso _adaptiveDrags.Count < 48 AndAlso
            Not _adaptiveDrags.Contains(current) Then
            Dim attainable As Func(Of MapPoint, Boolean) = Function(p) Not hudCover.Contains(p) AndAlso Not PanelCoversGround(sample, p) AndAlso
                (Not mapCover.Contains(p) OrElse Not FindMapDock(sample, p, hudCover).IsEmpty)
            Dim preferred = _groundSteering.MeasuredRoadStep(current, target, attainable)
            If Not preferred.HasValue AndAlso Not selected.HasValue AndAlso _correctionTarget.Equals(target) Then
                preferred = _groundSteering.CorrectionBehindMap(current, target, Function(p) mapCover.Contains(p) AndAlso attainable(p))
            End If
            If preferred.HasValue Then
                If mapCover.Contains(preferred.Value) Then
                    If Await TryMoveExpandedMap(sample, current, preferred.Value, now, executeClick:=True) Then Return
                Else
                    selected = preferred
                End If
            End If
        End If
        If Not selected.HasValue Then
            ' Once per leg, uncover a previously unavailable correction if the exposed
            ' directions are exhausted. Fresh coordinates control the move back to the main dock.
            If sample IsNot Nothing AndAlso _mapDockChosen AndAlso
                    (Not _correctionTarget.HasValue OrElse _correctionTarget.Value <> target) AndAlso Not mapCover.IsEmpty Then
                Dim correction = _groundSteering.CorrectionBehindMap(current, target, Function(p) mapCover.Contains(p) AndAlso
                    Not hudCover.Contains(p) AndAlso Not FindMapDock(sample, p, hudCover).IsEmpty)
                If correction.HasValue AndAlso Await TryMoveExpandedMap(sample, current, correction.Value, now, corrective:=True) Then Return
            End If
            If _walkingFarm IsNot Nothing Then
                RouteStatus("Waiting for exposed ground. The map or a panel is blocking the next click.")
            Else
                HoldBlockedWaypoint(_groundSteering.StepStatus(Nothing) & ".", now)
            End If
            Return
        End If
        Dim groundClick = selected.Value
        If sample IsNot Nothing AndAlso HoldForInventory(sample, now, groundClick) Then Return
        If sample IsNot Nothing AndAlso HoldForGroundPanel(sample, groundClick, current, now) Then Return
        _takeoffPending = False
        _takeoffProbe = Nothing
        Await SendGroundStep(current, groundClick, now)
    End Function

    ' A long stretch without readings has no recorded ground to follow. Start walking
    ' again once the player reaches the first observed point on the other side.
    Private Function WaitForRecordedGap(sample As NavigationReading, current As MapPoint, target As MapPoint, now As Long) As Boolean
        Dim message = $"Gap in the recorded path. Walk to {target.X} / {target.Y} to continue."
        If _returnState.Phase = RespawnPhase.Walking Then
            HoldBlockedWaypoint("Gap in the recorded path.", now)
            Return True
        End If
        RouteStatus(message)
        If sample Is Nothing OrElse sample.MapName <> _manualMap OrElse RecordingOwner(sample) = "" OrElse
            sample.CapturedAt <= 0 OrElse now - sample.CapturedAt > FreshFarmSampleMs OrElse
            Distance(current, target) > If(_walkingFarm IsNot Nothing AndAlso _targets.Count = 1, WaypointRadius(), ArrivalRadius) Then
            _gapWaypointSeenAt = Nothing
            Return True
        End If
        If Not _gapWaypointSeenAt.HasValue OrElse sample.CapturedAt - _gapWaypointSeenAt.Value > FreshFarmSampleMs Then
            _gapWaypointSeenAt = sample.CapturedAt
            RouteStatus("Gap crossed. Stand still at the waypoint for a second reading (1/2).")
            Return True
        End If
        If sample.CapturedAt <= _gapWaypointSeenAt.Value Then
            RouteStatus("Gap crossed. Waiting for a fresh reading of the waypoint (1/2).")
            Return True
        End If
        _gapWaypointSeenAt = Nothing
        Return False
    End Function

    Private Function ReadyForRouteDrag(sample As NavigationReading, current As MapPoint, owner As String) As Boolean
        If sample Is Nothing OrElse Not ReferenceEquals(sample, _latestReading) OrElse String.IsNullOrEmpty(owner) Then Return False
        Dim age = Environment.TickCount64 - sample.CapturedAt
        Return age >= 0 AndAlso age <= FreshFarmSampleMs AndAlso sample.InventoryInspected AndAlso
            sample.MapName = GroundRouteMap() AndAlso sample.Position.Equals(current) AndAlso
            sample.RouteLayoutVerified AndAlso sample.MapPanel.Size = If(sample.CompactMapVisible, CompactMapSize, New Size(514, 520)) AndAlso
            RecordingOwner(sample) = owner AndAlso sample.Hp.GetValueOrDefault() > 0 AndAlso
            If(_returnState.Phase = RespawnPhase.Walking, ReturnPolling(), _canWalk()) AndAlso CanDragMap()
    End Function

    Private Function ReadyForRoadStep(sample As NavigationReading, current As MapPoint) As Boolean
        If _groundSteering.Camera IsNot Nothing Then
            Return ReadyForRouteDrag(sample, current, _playbackOwner) AndAlso sample.Portal = PortalView.None
        End If
        Return _roadSteering IsNot Nothing AndAlso ReadyForRouteDrag(sample, current, _roadSteering.Owner) AndAlso
            sample.MapName = _roadSteering.MapName
    End Function

    Private Async Function AdvanceFarmRoad(sample As NavigationReading, current As MapPoint, now As Long, continuing As Boolean) As Task
        If Not ReadyForRoadStep(sample, current) OrElse sample.OtherPanelOpen OrElse sample.Portal <> PortalView.None Then
            RouteStatus(RouteInputWait(sample))
            Return
        End If
        Dim keepLeft = _transit IsNot Nothing AndAlso _transit.KeepLeft(_targets.Peek())
        If keepLeft AndAlso Not ShambalaPortalReader.AtLeftDock(sample.MapPanel) Then
            RouteStatus("Waiting for the map in the top left corner to keep the Shambala portal visible.")
            Return
        End If
        ' Only confirmed progress renews the per-leg recovery budget.
        _groundAfterDrag = Nothing
        Dim canExpose = Not sample.CompactMapVisible AndAlso _capture IsNot Nothing AndAlso Not _adaptiveDrags.Contains(current)
        Dim click = _roadSteering.Choose(current, sample.MapPanel, sample.HudPanel, sample.NoticePanels, canExpose)
        If sample.CompactMapVisible AndAlso (Not click.HasValue OrElse sample.MapPanel.Contains(click.Value)) Then
            ' A compact map cannot be dragged using the expanded header.
            _lastRouteFix = Nothing
            RouteStatus("No clear step with the small map. Waiting for the full map to check the ground.")
            Return
        End If
        If Not click.HasValue Then
            RouteStatus(_roadSteering.StepStatus & ".")
            Return
        End If
        If HoldForInventory(sample, now, click) Then Return
        If sample.MapPanel.Contains(click.Value) Then
            If continuing OrElse now - _stillSince < 230 Then
                RouteStatus("Map covers the next click. Waiting for X/Y to settle before moving the map.")
                Return
            End If
            ' Keep the coordinates visible when there is a clear dock. A GM
            ' notice can instead occupy the entire opposite side of the view.
            If Not keepLeft AndAlso sample.NoticePanels.Count = 0 AndAlso Await TryMoveExpandedMap(sample, current, click.Value, now, executeClick:=True) Then Return
            _adaptiveDrags.Add(current)
            If Not Await ExposeRoadGround(sample, current, click.Value) Then Return
        End If
        If Not ReadyForRoadStep(sample, current) Then
            RouteStatus(RouteInputWait(sample))
            Return
        End If
        _adaptiveDrags.Remove(current)
        Await SendGroundStep(current, click.Value, Environment.TickCount64, sample)
    End Function

    ' One short-lived, stationary map reading authorizes exactly one step.
    ' Recheck the living HUD and exposed ground after M. Normal polling then
    ' restores the map and requires new X/Y before any subsequent movement.
    Private Async Function ExposeRoadGround(sample As NavigationReading, current As MapPoint, click As MapPoint) As Task(Of Boolean)
        Dim generation = _generation, capture = _capture, plan = _returnPlan
        If capture Is Nothing OrElse Not ReadyForRoadStep(sample, current) OrElse Not SendGameMapRequest() Then
            RouteStatus("Map covers the next click. Could not hide it with M. " & RouteInputWait(sample))
            Return False
        End If
        RouteStatus("Sent M to uncover the next click. Checking for clear ground.")
        ResetMapRequest()
        Dim clearAt As Long = 0
        For attempt = 1 To 6
            Await Task.Delay(80)
            If generation <> _generation Then Return False
            If Not ReadyForRoadStep(sample, current) Then
                RouteStatus(RouteInputWait(sample))
                Return False
            End If
            Dim frame As NavigationReading
            Try
                Dim readPortal = _transit IsNot Nothing
                frame = Await Task.Run(Function() ReadNavigation(capture, True, True, sample.HudPanel, plan, 45, readPortal))
            Catch When generation <> _generation OrElse _roadSteering IsNot Nothing OrElse _groundSteering.Camera IsNot Nothing
                ' A lost image invalidates this one click. Reacquire the map
                ' and position through the normal poll loop before retrying.
                ReleaseCapture()
                If generation = _generation Then RouteStatus("Lost the game image while checking the ground. Reopening the map.")
                Return False
            End Try
            If generation <> _generation Then Return False
            If Not ReadyForRoadStep(sample, current) OrElse
                frame.CapturedAt <= sample.CapturedAt OrElse RecordingOwner(frame) <> sample.Character OrElse
                frame.Hp.GetValueOrDefault() <= 0 OrElse frame.Prompt.GetValueOrDefault(True) OrElse
                frame.MapLayoutAmbiguous OrElse Not frame.InventoryInspected OrElse frame.OtherPanelOpen OrElse frame.Portal <> PortalView.None OrElse
                frame.HudPanel.Contains(click) OrElse PanelCoversGround(frame, click) Then
                RouteStatus(If(frame.HudPanel.Contains(click) OrElse PanelCoversGround(frame, click) OrElse frame.Portal <> PortalView.None,
                               "A panel still covers the next click. Clear the ground to continue.",
                               "Could not recheck the living character after hiding the map. Reopening it for fresh X/Y."))
                Return False
            End If
            If frame.MapPanelVisible OrElse frame.CompactMapVisible OrElse frame.DisplayPosition.HasValue Then
                If clearAt <> 0 OrElse Not frame.Position.Equals(current) OrElse frame.MapName <> sample.MapName Then
                    RouteStatus("Map or X/Y changed while clearing the ground. Rechecking before clicking.")
                    Return False
                End If
                Continue For
            End If
            If clearAt > 0 AndAlso frame.CapturedAt > clearAt Then Return True
            clearAt = frame.CapturedAt
            RouteStatus("Ground visible (1/2). Checking again before clicking.")
        Next
        RouteStatus("Ground did not stay clear. Waiting for the map before retrying.")
        Return False
    End Function

    Private Async Function SendGroundStep(current As MapPoint, groundClick As MapPoint, now As Long, Optional roadSample As NavigationReading = Nothing) As Task
        If _walkingFarm IsNot Nothing AndAlso Not FarmGround.Clear(groundClick) Then
            RouteStatus("Waiting for clear ground away from the character and interface.")
            Return
        End If
        Dim rect As NativeMethods.RECT
        If Not KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) OrElse NativeMethods.IsIconic(_window.Handle) OrElse
            Not NativeMethods.GetClientRect(_window.Handle, rect) OrElse rect.Right <> GameSize.Width OrElse rect.Bottom <> GameSize.Height Then
            Halt("Game window changed. Navigation stopped.")
            Return
        End If
        Dim location As New IntPtr((groundClick.Y << 16) Or groundClick.X)
        Dim generation = _generation
        _lastMovement = If(_roadSteering?.StepStatus, _groundSteering.StepStatus(groundClick)) & "."
        RouteStatus(_lastMovement & " Sending ground click.")
        If Not NativeMethods.PostMessage(_window.Handle, &H200, IntPtr.Zero, location) Then
            Halt("Game did not accept the movement message.")
            Return
        End If
        ' The client samples world clicks across frames, unlike clicks on a dialog button.
        Await Task.Delay(90)
        If generation <> _generation Then Return
        If _modifierPressed() Then
            RouteStatus(ReleaseModifiers)
            Return
        End If
        If roadSample IsNot Nothing AndAlso Not ReadyForRoadStep(roadSample, current) Then
            RouteStatus(RouteInputWait(roadSample))
            Return
        End If
        If Not KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) OrElse NativeMethods.IsIconic(_window.Handle) OrElse
            Not NativeMethods.PostMessage(_window.Handle, &H201, New IntPtr(1), location) Then
            Halt("Game did not accept the ground click.")
            Return
        End If
        _heldGroundClick = location
        Dim released As Boolean
        Try
            Await Task.Delay(150)
        Finally
            released = ReleaseGroundClick()
        End Try
        If generation <> _generation Then Return
        If Not released Then
            Halt("The game window changed during the ground click.")
            Return
        End If
        _stepFrom = current
        If _roadSteering Is Nothing Then _groundSteering.Sent(groundClick)
        If _groundSteering.Camera IsNot Nothing Then
            Dim guide = _groundSteering.Camera, predicted = guide.Predict(current, groundClick)
            _farmPace.Sent(If(predicted.HasValue, Distance(current, predicted.Value), 5.0))
            NoteFarmClick(current, groundClick, now, predicted, guide.Angle, If(guide.Angle.HasValue, guide.Scale, CType(Nothing, Double?)))
        ElseIf _roadSteering IsNot Nothing Then
            NoteFarmClick(current, groundClick, now, _roadSteering.Predict(current, groundClick), _roadSteering.LiveAngle, _roadSteering.LiveScale)
        End If
        _stepAt = now
        RouteStatus(_lastMovement & " Click sent. Checking movement.")
    End Function

    Private Function ReleaseGroundClick() As Boolean
        If Not _heldGroundClick.HasValue Then Return True
        Dim location = _heldGroundClick.Value
        _heldGroundClick = Nothing
        Return KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid) AndAlso NativeMethods.PostMessage(_window.Handle, &H202, IntPtr.Zero, location)
    End Function

    Private Sub ReleaseCapture()
        _capture?.Dispose()
        _capture = Nothing
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            If _sharedRoutes IsNot Nothing Then RemoveHandler _sharedRoutes.Changed, AddressOf SharedRouteChanged
            _awaitingRecordingRespawn = False
            _farmDraft = Nothing
            _farmRecording = False
            _generation += 1
            CancelCoveredGroundStep()
            _cameraDrag?.ReleaseButtons()
            ReleaseGroundClick()
            _timer.Dispose()
            If Not _busy Then ReleaseCapture()
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
