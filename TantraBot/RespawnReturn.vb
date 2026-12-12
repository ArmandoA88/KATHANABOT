Imports MapPoint = System.Drawing.Point

' Calibrated text strokes retain their contrast over a translucent game dialog.
Friend Class PromptPattern
    Public Property Area As Rectangle
    Public Property Light As Integer() = {}
    Public Property Dark As Integer() = {}

    Public Function Valid() As Boolean
        If Area.Width < 5 OrElse Area.Height < 5 OrElse Area.Width > 420 OrElse Area.Height > 100 OrElse
            Not New Rectangle(MapPoint.Empty, MapNavigator.GameSize).Contains(Area) OrElse Light Is Nothing OrElse Dark Is Nothing OrElse
            Light.Length < 24 OrElse Light.Length > 512 OrElse Light.Length <> Dark.Length Then Return False
        Dim limit = Area.Width * Area.Height
        Return Light.Concat(Dark).All(Function(i) i >= 0 AndAlso i < limit)
    End Function

    Private Shared Function Luma(argb As Integer) As Integer
        Return (77 * ((argb >> 16) And 255) + 150 * ((argb >> 8) And 255) + 29 * (argb And 255)) >> 8
    End Function

    Public Shared Function Learn(bitmap As Bitmap, box As Rectangle) As PromptPattern
        If box.Width < 5 OrElse box.Height < 5 OrElse box.Width > 420 OrElse box.Height > 100 OrElse
            Not New Rectangle(MapPoint.Empty, bitmap.Size).Contains(box) Then Return Nothing
        Dim high As New List(Of Integer), low As New List(Of Integer)
        For y = 1 To box.Height - 2
            For x = 1 To box.Width - 2
                Dim i = y * box.Width + x
                Dim pixel = Luma(bitmap.GetPixel(box.X + x, box.Y + y).ToArgb())
                For Each offset In {1, box.Width}
                    Dim other = Luma(bitmap.GetPixel(box.X + (i + offset) Mod box.Width, box.Y + (i + offset) \ box.Width).ToArgb())
                    If Math.Abs(pixel - other) < 70 Then Continue For
                    high.Add(If(pixel > other, i, i + offset))
                    low.Add(If(pixel > other, i + offset, i))
                Next
            Next
        Next
        Dim stride = Math.Max(1, CInt(Math.Ceiling(high.Count / 512.0)))
        Dim indices = Enumerable.Range(0, high.Count).Where(Function(i) i Mod stride = 0).ToArray()
        Dim pattern As New PromptPattern With {.Area = box, .Light = indices.Select(Function(i) high(i)).ToArray(),
            .Dark = indices.Select(Function(i) low(i)).ToArray()}
        Return If(pattern.Valid(), pattern, Nothing)
    End Function

    Public Function Matches(frame As GameTextReading) As Boolean
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse Not frame.CapturedArea.Contains(Area) Then Return False
        Dim stride = frame.CapturedArea.Width
        Dim start = (Area.Y - frame.CapturedArea.Y) * stride + Area.X - frame.CapturedArea.X
        Dim hits As Integer
        For i = 0 To Light.Length - 1
            Dim a = start + (Light(i) \ Area.Width) * stride + (Light(i) Mod Area.Width)
            Dim b = start + (Dark(i) \ Area.Width) * stride + (Dark(i) Mod Area.Width)
            If Luma(frame.Pixels(a)) - Luma(frame.Pixels(b)) >= 42 Then hits += 1
        Next
        Return hits >= Light.Length * 0.92
    End Function
End Class

Friend Class ReturnMap
    Public Property Landmark As PromptPattern
    Public Property Route As List(Of MapPoint) = New List(Of MapPoint)
    ' Preserve the saved key used by existing Jina profiles. Mandara is stored at the plan root.
    <System.Text.Json.Serialization.JsonPropertyName("JinaRoadOwner")>
    <System.Text.Json.Serialization.JsonIgnore(Condition:=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)>
    Public Property RoadOwner As String
    <System.Text.Json.Serialization.JsonIgnore(Condition:=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)>
    Public Property HasManualGaps As Boolean
    Public Property SpawnRadius As Integer = 4
    Public Property FarmRadius As Integer = 2

    Public Function HasRoute() As Boolean
        If Route Is Nothing OrElse Route.Count < 2 OrElse SpawnRadius < 1 OrElse SpawnRadius > 15 OrElse FarmRadius < 1 OrElse FarmRadius > 15 OrElse
            Route.Any(Function(p) p.X < 0 OrElse p.Y < 0 OrElse p.X > 9999 OrElse p.Y > 9999) Then Return False
        Return RespawnPlan.Distance(Route.First(), Route.Last()) > SpawnRadius + FarmRadius AndAlso
            (HasManualGaps OrElse Not ContainsManualGap(Route))
    End Function

    Friend Shared Function IsManualGap(first As MapPoint, last As MapPoint) As Boolean
        Return RespawnPlan.Distance(first, last) > 30
    End Function

    Friend Shared Function ContainsManualGap(points As IList(Of MapPoint)) As Boolean
        If points Is Nothing Then Return False
        For i = 1 To points.Count - 1
            If IsManualGap(points(i - 1), points(i)) Then Return True
        Next
        Return False
    End Function

    Friend Shared Function OnWalkingLeg(start As MapPoint, finish As MapPoint, position As MapPoint) As Boolean
        If IsManualGap(start, finish) Then Return False
        Dim dx = finish.X - start.X, dy = finish.Y - start.Y
        Dim lengthSquared = CDbl(dx) * dx + CDbl(dy) * dy
        If lengthSquared = 0 Then Return False
        Dim projection = ((position.X - start.X) * dx + (position.Y - start.Y) * dy) / lengthSquared
        Dim t = Math.Clamp(projection, 0, 1)
        Return (position.X - start.X - t * dx) ^ 2 + (position.Y - start.Y - t * dy) ^ 2 <= 3 * 3
    End Function

    Friend Function WalkingWaypoints() As List(Of MapPoint)
        Dim turns As New List(Of MapPoint)
        If Route Is Nothing OrElse Route.Count = 0 Then Return turns
        turns.Add(Route(0))
        Dim start = 0
        While start < Route.Count - 1
            Dim finish = start + 1
            ' Keep two observed endpoints across a gap. Replay waits for the far endpoint.
            If IsManualGap(Route(start), Route(finish)) Then
                turns.Add(Route(finish))
                start = finish
                Continue While
            End If
            While finish < Route.Count - 1
                Dim previous = Route(finish - 1), corner = Route(finish), candidate = Route(finish + 1)
                If IsManualGap(corner, candidate) Then Exit While
                Dim inX = corner.X - previous.X, inY = corner.Y - previous.Y
                Dim outX = candidate.X - corner.X, outY = candidate.Y - corner.Y
                Dim inSq = CDbl(inX) * inX + CDbl(inY) * inY, outSq = CDbl(outX) * outX + CDbl(outY) * outY
                Dim dot = CDbl(inX) * outX + CDbl(inY) * outY
                ' Keep stops, reversals and sharp deliberate corners at their recorded coordinates.
                If dot <= 0 OrElse (inSq >= 4 AndAlso outSq >= 4 AndAlso 2 * dot * dot <= inSq * outSq) Then Exit While
                Dim first = Route(start), dx = candidate.X - first.X, dy = candidate.Y - first.Y
                Dim lengthSq = CDbl(dx) * dx + CDbl(dy) * dy
                If lengthSq = 0 OrElse lengthSq > 25 * 25 Then Exit While
                Dim fits = True, lastProjection As Double = 0
                For i = start + 1 To finish
                    Dim x = Route(i).X - first.X, y = Route(i).Y - first.Y
                    Dim projection = CDbl(x) * dx + CDbl(y) * dy, cross = CDbl(x) * dy - CDbl(y) * dx
                    ' Every sample must advance along the segment and lie within one world unit of it.
                    If projection < lastProjection OrElse projection > lengthSq OrElse cross * cross > lengthSq Then
                        fits = False
                        Exit For
                    End If
                    lastProjection = projection
                Next
                If Not fits Then Exit While
                finish += 1
            End While
            If RespawnPlan.Distance(Route(start), Route(finish)) > 25 Then
                ' Valid legacy routes allow adjacent samples up to 30 units apart.
                turns.Add(New MapPoint(CInt((Route(start).X + Route(finish).X) / 2.0), CInt((Route(start).Y + Route(finish).Y) / 2.0)))
            End If
            turns.Add(Route(finish))
            start = finish
        End While
        Return turns
    End Function
End Class

Friend Class RespawnPlan
    ' The original fields hold Mandara so existing plans keep their recorded path.
    Public Const BuiltInMap As String = "Mandara"
    Public Const JinaMap As String = "Jina"
    ' The upper Mandara Village label remains visible when inventory overlaps the Tomb of Avatara label.
    Friend Shared ReadOnly MandaraVillage As New PromptPattern With {
        .Area = New Rectangle(689, 76, 128, 18),
        .Light = {898, 1668, 520, 779, 1421, 1807, 274, 1812, 1943, 1306, 285, 1951, 1826, 805,
                  1320, 811, 430, 1840, 1716, 1207, 1848, 958, 1600, 839, 1227, 846, 1490, 598,
                  1111, 1500, 1887, 613, 999, 1643, 1006, 368, 1650, 758, 2039, 762},
        .Dark = {897, 1667, 519, 778, 1422, 1935, 275, 1684, 2071, 1307, 157, 2079, 1698, 677,
                 1319, 939, 431, 1712, 1715, 1206, 1720, 957, 1601, 840, 1355, 718, 1489, 597,
                 1112, 1501, 1759, 612, 1000, 1642, 1005, 240, 1651, 759, 2167, 634}}
    ' Paired light and dark strokes across the native JINA TOWN label, relative to the default map layout.
    Friend Shared ReadOnly JinaLabel As New PromptPattern With {
        .Area = New Rectangle(670, 363, 70, 17),
        .Light = {911, 843, 774, 566, 916, 637, 219, 709, 500, 222, 364, 644, 646, 296,
                  928, 511, 441, 513, 793, 654, 656, 797, 240, 593, 733, 525, 1014, 1015,
                  878, 878, 949, 1020, 882, 604, 325, 814, 466, 677, 397, 608, 610, 680,
                  1031, 334, 966, 478, 899, 689, 621, 342, 622, 763, 415, 345, 276, 837},
        .Dark = {912, 913, 775, 565, 986, 638, 218, 708, 501, 292, 363, 645, 645, 297,
                 927, 510, 442, 512, 863, 724, 655, 796, 170, 592, 734, 524, 1084, 1085,
                 877, 879, 879, 950, 812, 603, 324, 884, 465, 676, 398, 609, 609, 681,
                 1101, 335, 965, 477, 898, 690, 620, 341, 623, 693, 414, 346, 346, 836}}
    ' Independent native FARMING AREA and FERRY OF JINA text can remain visible when inventory covers JINA TOWN.
    Private Shared ReadOnly JinaFarmingArea As New PromptPattern With {
        .Area = New Rectangle(562, 228, 96, 20),
        .Light = {482, 1346, 388, 1252, 870, 490, 1260, 1167, 688, 882, 1554, 1172,
                  1559, 410, 892, 702, 1090, 1475, 997, 1286, 424, 1098, 620, 1294,
                  1007, 913, 435, 1588, 1589, 1499, 1501, 448, 1026, 548, 1316, 1318,
                  647, 456, 650, 461, 750, 463, 1615, 1617, 756, 1333, 1432, 1338},
        .Dark = {481, 1347, 484, 1253, 774, 489, 1356, 1166, 689, 881, 1555, 1173,
                  1655, 314, 891, 701, 1089, 1476, 996, 1287, 328, 1002, 621, 1293,
                  1008, 912, 339, 1492, 1685, 1498, 1500, 352, 1025, 547, 1317, 1319,
                  551, 552, 746, 557, 749, 559, 1711, 1713, 755, 1332, 1433, 1339}}
    Private Shared ReadOnly JinaFerry As New PromptPattern With {
        .Area = New Rectangle(838, 310, 89, 19),
        .Light = {269, 271, 894, 1161, 896, 456, 990, 725, 815, 1172, 908, 287,
                  377, 734, 290, 292, 648, 1004, 472, 741, 653, 477, 568, 570,
                  1109, 1111, 490, 1026, 494, 319, 321, 596, 1397, 599, 955, 1402,
                  870, 337, 783, 873, 1231, 522, 878, 791, 348, 883, 1330, 1243},
        .Dark = {180, 182, 805, 1162, 985, 367, 991, 814, 814, 1173, 819, 198,
                  466, 733, 201, 203, 649, 1003, 473, 742, 742, 476, 569, 481,
                  1108, 1110, 401, 1027, 493, 408, 410, 597, 1486, 600, 956, 1491,
                  871, 426, 784, 874, 1230, 521, 877, 790, 259, 972, 1329, 1244}}

    Friend Shared Function ShowsJina(frame As GameTextReading) As Boolean
        Return JinaLabel.Matches(frame) OrElse (JinaFarmingArea.Matches(frame) AndAlso JinaFerry.Matches(frame))
    End Function

    Public Property OtherMaps As New Dictionary(Of String, ReturnMap)
    Public Property Enabled As Boolean
    Public Property RecordAfterRespawn As Boolean = True
    Public Property Message As PromptPattern
    Public Property Button As PromptPattern
    Public Property Route As List(Of MapPoint) = New List(Of MapPoint)
    <System.Text.Json.Serialization.JsonIgnore(Condition:=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)>
    Public Property MandaraRoadOwner As String
    <System.Text.Json.Serialization.JsonIgnore(Condition:=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)>
    Public Property HasManualGaps As Boolean
    Public Property SpawnRadius As Integer = 4
    Public Property FarmRadius As Integer = 2
    Public Property ResumeHp As Integer = 50

    Public Shared Function Distance(a As MapPoint, b As MapPoint) As Double
        Return Math.Sqrt((CDbl(a.X) - b.X) ^ 2 + (CDbl(a.Y) - b.Y) ^ 2)
    End Function

    Public Function RouteValid() As Boolean
        Return ForMap(BuiltInMap).HasRoute()
    End Function

    Public Function Copy() As RespawnPlan
        Dim plan = DirectCast(MemberwiseClone(), RespawnPlan)
        plan.OtherMaps = New Dictionary(Of String, ReturnMap)(OtherMaps)
        Return plan
    End Function

    Public Function ForMap(name As String) As ReturnMap
        If name = BuiltInMap Then Return New ReturnMap With {.Route = Route, .RoadOwner = MandaraRoadOwner,
            .HasManualGaps = HasManualGaps, .SpawnRadius = SpawnRadius, .FarmRadius = FarmRadius}
        If String.IsNullOrEmpty(name) OrElse OtherMaps Is Nothing Then Return Nothing
        If name = JinaMap AndAlso Not OtherMaps.Keys.Contains(JinaMap, StringComparer.OrdinalIgnoreCase) Then
            Return New ReturnMap With {.Landmark = JinaLabel}
        End If
        Return OtherMaps.GetValueOrDefault(name)
    End Function

    Public Function Ready() As Boolean
        Return ResumeHp >= 1 AndAlso ResumeHp <= 100 AndAlso
            (RouteValid() OrElse (OtherMaps IsNot Nothing AndAlso OtherMaps.Values.Any(Function(m) m IsNot Nothing AndAlso m.Landmark IsNot Nothing AndAlso m.Landmark.Valid() AndAlso m.HasRoute()))) AndAlso
            ((Message Is Nothing AndAlso Button Is Nothing) OrElse
             (Message IsNot Nothing AndAlso Message.Valid() AndAlso Button IsNot Nothing AndAlso Button.Valid() AndAlso
              Not Message.Area.IntersectsWith(Button.Area)))
    End Function

    Public Function PromptArea(clientSize As Size) As Rectangle
        If Message Is Nothing OrElse Button Is Nothing Then Return DeathDialogReader.CaptureArea(clientSize)
        Return Rectangle.Union(Message.Area, Button.Area)
    End Function

    Public Function RespawnButton(frame As GameTextReading) As MapPoint?
        If Message Is Nothing AndAlso Button Is Nothing Then Return DeathDialogReader.FindButton(frame)
        If Message Is Nothing OrElse Button Is Nothing OrElse Not Message.Matches(frame) OrElse Not Button.Matches(frame) Then Return Nothing
        Return New MapPoint(Button.Area.X + Button.Area.Width \ 2, Button.Area.Y + Button.Area.Height \ 2)
    End Function
End Class

Friend Enum RespawnPhase
    Monitoring
    ConfirmDeath
    AwaitSpawn
    AwaitSavedSpawn
    Walking
    AwaitWaypoint
    AwaitArrival
    Paused
End Enum

Friend Enum RespawnAction
    None
    ClickRespawn
    StartRoute
    AdvanceRoute
    OfferRecording
    WaitForSavedSpawn
    ReachedWaypoint
End Enum

Friend Class RespawnState
    Public Phase As RespawnPhase
    Public Notice As String = ""
    Friend DashboardNoticeAcknowledged As Boolean
    Private _identity As String = ""
    Private _deadline As Long
    Private _lastHealthy As Long
    Private _lastPosition As MapPoint?
    Private _count As Integer
    Private _waitingForTravelRead As Boolean
    Private _lastMap As String = ""
    Private _livingMap As String = ""
    Private _livingMapAt As Long
    Private _ordinaryRespawn As Boolean
    Private _lastVerificationAt As Long
    Private _holdNotice As String
    Private _heldWaypoint As MapPoint
    Private _heldWaypointRadius As Double
    Private _restartOrigin As MapPoint?
    Public Property ActiveRoute As ReturnMap
    Public Property ActiveMap As String = ""

    Public Function HasRecentRoute(plan As RespawnPlan, now As Long) As Boolean
        If _livingMap = "" OrElse now - _livingMapAt > 15000 Then Return False
        Dim path = plan.ForMap(_livingMap)
        Return path IsNot Nothing AndAlso path.HasRoute()
    End Function

    Friend ReadOnly Property FollowingOrdinaryRespawn As Boolean
        Get
            Return _ordinaryRespawn AndAlso Phase <> RespawnPhase.Monitoring
        End Get
    End Property

    ' The ordinary dialog monitor owns Aceptar (or the player clicks it). Recovery owns the subsequent walk.
    Friend Sub AwaitOrdinaryRespawn(character As String, now As Long)
        If Not String.Equals(character, _identity, StringComparison.Ordinal) OrElse now - _livingMapAt > 15000 Then _livingMap = ""
        _identity = If(KeyPresserSettings.IsCharacterName(character), character, "")
        _ordinaryRespawn = True
        ActiveRoute = Nothing
        ActiveMap = ""
        Enter(RespawnPhase.AwaitSpawn, "Waiting for the character's saved respawn location", now + 45000)
    End Sub

    Friend Sub ConfirmOrdinaryIdentity(character As String)
        If _ordinaryRespawn AndAlso Phase = RespawnPhase.AwaitSpawn AndAlso _identity = "" AndAlso KeyPresserSettings.IsCharacterName(character) Then
            _identity = character
        End If
    End Sub

    Public Sub Pause(reason As String)
        If Phase <> RespawnPhase.Paused OrElse Notice <> reason Then DashboardNoticeAcknowledged = False
        Phase = RespawnPhase.Paused
        Notice = reason
    End Sub

    Private Sub Enter(nextPhase As RespawnPhase, message As String, deadline As Long)
        If nextPhase <> Phase OrElse message <> Notice Then DashboardNoticeAcknowledged = False
        Phase = nextPhase
        Notice = message
        _deadline = deadline
        _count = 0
        _lastPosition = Nothing
        _waitingForTravelRead = False
    End Sub

    Public Sub Arrived(now As Long)
        _lastVerificationAt = now
        Enter(RespawnPhase.AwaitArrival, "Checking farming area and HP", now + 60000)
    End Sub

    Friend Sub RestoreRouteIdentity(character As String, mapName As String, path As ReturnMap)
        _identity = character
        _ordinaryRespawn = True
        ActiveMap = mapName
        ActiveRoute = path
    End Sub

    Friend Sub WaitForWaypoint(waypoint As MapPoint, radius As Double, now As Long, Optional restartOrigin As MapPoint? = Nothing,
                               Optional reason As String = "")
        _heldWaypoint = waypoint
        _heldWaypointRadius = radius
        _restartOrigin = restartOrigin
        _lastVerificationAt = now
        _holdNotice = $"Walk {_identity} to the saved {ActiveMap} waypoint at {waypoint.X} / {waypoint.Y}. The return continues there automatically."
        If Not String.IsNullOrWhiteSpace(reason) Then _holdNotice = reason.Trim() & " " & _holdNotice
        Enter(RespawnPhase.AwaitWaypoint, _holdNotice, Long.MaxValue)
    End Sub

    Private Function FreshVerificationSample(sampleAt As Long, now As Long) As Boolean
        If sampleAt <= _lastVerificationAt Then Return False
        If sampleAt - _lastVerificationAt > 1500 Then _count = 0
        If sampleAt > now OrElse now - sampleAt > 1500 Then
            _count = 0
            Return False
        End If
        _lastVerificationAt = sampleAt
        Return True
    End Function

    Private Function StablePosition(mapName As String, position As MapPoint) As Boolean
        _count = If(_lastMap = mapName AndAlso _lastPosition.HasValue AndAlso _lastPosition.Value = position, Math.Min(_count + 1, 2), 1)
        _lastMap = mapName
        _lastPosition = position
        Return _count >= 2
    End Function

    Private Sub StartWalking(now As Long)
        Enter(RespawnPhase.Walking, $"Returning to farming area on {ActiveMap}", now + 600000)
    End Sub

    Friend Sub RenewWalkAfterPanel(now As Long)
        If Phase = RespawnPhase.Walking Then _deadline = now + 600000
    End Sub

    Public Function Observe(plan As RespawnPlan, now As Long, character As String, hp As Integer?, prompt As Boolean?,
                            position As MapPoint?, Optional mapName As String = RespawnPlan.BuiltInMap,
                            Optional capturedAt As Long? = Nothing) As RespawnAction
        If Phase = RespawnPhase.Paused Then Return RespawnAction.None
        ' A player may leave the ordinary death notice open before manually choosing Aceptar.
        If Phase = RespawnPhase.AwaitSpawn AndAlso _ordinaryRespawn AndAlso prompt.GetValueOrDefault() Then _deadline = now + 45000
        Dim inTravel = Phase = RespawnPhase.Walking OrElse Phase = RespawnPhase.AwaitArrival
        If Phase <> RespawnPhase.Monitoring AndAlso Not inTravel AndAlso now >= _deadline Then
            Pause(Notice & " timed out. Check this game window.")
            Return RespawnAction.None
        End If
        Dim dead = hp.HasValue AndAlso hp.Value = 0
        Dim alive = hp.GetValueOrDefault() > 0 AndAlso Not String.IsNullOrEmpty(character)
        If Phase = RespawnPhase.Monitoring Then
            If Not dead AndAlso Not prompt.GetValueOrDefault() Then
                If alive Then
                    If character <> _identity Then _livingMap = ""
                    _identity = character
                    _lastHealthy = now
                    If position.HasValue AndAlso mapName <> "" Then
                        _livingMap = mapName
                        _livingMapAt = now
                    Else
                        _livingMap = ""
                    End If
                End If
                Return RespawnAction.None
            End If
            ' Leave the ordinary death monitor in charge when this map has no verified return path.
            If Not HasRecentRoute(plan, now) Then Return RespawnAction.None
            If _identity = "" OrElse now - _lastHealthy > 15000 OrElse (character <> "" AndAlso character <> _identity) Then
                Pause("Death detected without a recent matching character. Check this game window.")
                Return RespawnAction.None
            End If
            Enter(RespawnPhase.ConfirmDeath, "Confirming death prompt", now + 30000)
            _ordinaryRespawn = False
            ActiveRoute = Nothing
            ActiveMap = ""
        End If
        ' Without an identity at death, the account monitor confirms the living name on two fresh HUD reads.
        If FollowingOrdinaryRespawn AndAlso _identity = "" Then Return RespawnAction.None
        If character <> "" AndAlso character <> _identity Then
            Pause("Character changed during recovery.")
            Return RespawnAction.None
        End If
        If Phase = RespawnPhase.ConfirmDeath Then
            _count = If(prompt.GetValueOrDefault() AndAlso hp.GetValueOrDefault() = 0, _count + 1, 0)
            If _count >= 2 Then
                Enter(RespawnPhase.AwaitSpawn, "Waiting for a confirmed respawn", now + 45000)
                Return RespawnAction.ClickRespawn
            End If
            Return RespawnAction.None
        End If
        If Phase <> RespawnPhase.AwaitSpawn AndAlso (dead OrElse prompt.GetValueOrDefault()) Then
            Pause("Died during return")
            Return RespawnAction.None
        End If
        If Not alive OrElse Not position.HasValue OrElse mapName = "" OrElse Not prompt.HasValue OrElse prompt.Value Then
            _count = 0
            _lastPosition = Nothing
            If inTravel Then
                _waitingForTravelRead = True
                _lastVerificationAt = now
                Dim endpoint = ActiveRoute.Route.Last()
                Notice = $"Waiting for {_identity}'s map coordinates on {ActiveMap}. Farm destination {endpoint.X} / {endpoint.Y}."
            End If
            Return RespawnAction.None
        End If
        Dim p = position.Value
        If (ActiveRoute IsNot Nothing OrElse Phase = RespawnPhase.AwaitSavedSpawn) AndAlso mapName <> ActiveMap Then
            Pause($"Map changed from {ActiveMap} to {mapName} during return.")
            Return RespawnAction.None
        End If
        If Phase = RespawnPhase.AwaitSavedSpawn OrElse Phase = RespawnPhase.AwaitWaypoint Then Notice = _holdNotice
        Dim checkingMandara = Phase = RespawnPhase.AwaitSpawn AndAlso mapName = RespawnPlan.BuiltInMap AndAlso plan.MandaraRoadOwner = character
        If checkingMandara OrElse _waitingForTravelRead OrElse Phase = RespawnPhase.AwaitSavedSpawn OrElse Phase = RespawnPhase.AwaitWaypoint OrElse Phase = RespawnPhase.AwaitArrival Then
            If Not FreshVerificationSample(capturedAt.GetValueOrDefault(now), now) Then Return RespawnAction.None
        End If
        If _waitingForTravelRead Then
            If Not StablePosition(mapName, p) Then Return RespawnAction.None
            _waitingForTravelRead = False
            _count = 0
            If Phase = RespawnPhase.Walking Then
                StartWalking(now)
            Else
                Arrived(now)
            End If
        End If
        If Phase = RespawnPhase.Walking AndAlso (Not _lastPosition.HasValue OrElse p <> _lastPosition.Value) Then
            _lastPosition = p
            _deadline = now + 600000
        End If
        If inTravel AndAlso now >= _deadline Then
            Pause(If(Phase = RespawnPhase.Walking, $"No progress toward the farming area on {ActiveMap}.",
                     $"Still waiting for {plan.ResumeHp}% HP at the farming area on {ActiveMap}."))
            Return RespawnAction.None
        End If
        Select Case Phase
            Case RespawnPhase.AwaitSpawn, RespawnPhase.AwaitSavedSpawn
                If StablePosition(mapName, p) Then
                    Dim selected = plan.ForMap(mapName)
                    If _livingMap <> "" AndAlso _livingMap <> mapName Then
                        Pause($"Respawn map {mapName} differs from the character's last map, {_livingMap}.")
                    ElseIf selected Is Nothing OrElse Not selected.HasRoute() Then
                        Pause($"No return route for {mapName} at {p.X} / {p.Y}.")
                    ElseIf RespawnPlan.Distance(p, selected.Route.First()) > selected.SpawnRadius AndAlso
                        Not FarmRoadSteering.AtMandaraApproach(character, mapName, selected, p) Then
                        If Phase = RespawnPhase.AwaitSavedSpawn Then Return RespawnAction.None
                        Dim start = selected.Route.First()
                        ActiveMap = mapName
                        _lastVerificationAt = capturedAt.GetValueOrDefault(now)
                        _holdNotice = $"Move {_identity} to the saved {mapName} spawn at {start.X} / {start.Y}. The return route starts there automatically."
                        Enter(RespawnPhase.AwaitSavedSpawn, _holdNotice, Long.MaxValue)
                        Return RespawnAction.WaitForSavedSpawn
                    Else
                        ActiveMap = mapName
                        ActiveRoute = selected
                        StartWalking(now)
                        Return RespawnAction.StartRoute
                    End If
                    Return RespawnAction.OfferRecording
                End If
            Case RespawnPhase.AwaitWaypoint
                If _restartOrigin.HasValue AndAlso p <> _restartOrigin.Value Then _restartOrigin = Nothing
                If StablePosition(mapName, p) Then
                    If RespawnPlan.Distance(p, _heldWaypoint) <= _heldWaypointRadius Then
                        StartWalking(now)
                        Return RespawnAction.ReachedWaypoint
                    End If
                    If _restartOrigin.HasValue Then
                        _restartOrigin = Nothing
                        ' Keep the pending waypoint at the front. The next living sample can request a walking step.
                        StartWalking(now)
                    End If
                End If
            Case RespawnPhase.Walking
                Return RespawnAction.AdvanceRoute
            Case RespawnPhase.AwaitArrival
                If RespawnPlan.Distance(p, ActiveRoute.Route.Last()) > ActiveRoute.FarmRadius Then
                    Pause($"Left the farming area at {p.X} / {p.Y}.")
                Else
                    _count = If(hp.Value >= plan.ResumeHp, _count + 1, 0)
                    If _count >= 2 Then
                        _lastHealthy = now
                        Enter(RespawnPhase.Monitoring, "", 0)
                    End If
                End If
        End Select
        Return RespawnAction.None
    End Function
End Class
