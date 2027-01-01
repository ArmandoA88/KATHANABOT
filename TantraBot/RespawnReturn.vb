Imports MapPoint = System.Drawing.Point

' Calibrated text strokes retain their contrast over a translucent game dialog.
Friend Class PromptPattern
    Public Property Area As Rectangle
    Public Property Light As Integer() = {}
    Public Property Dark As Integer() = {}
    ' Omit the flag on legacy labels and death prompts, including in saved route revisions.
    <System.Text.Json.Serialization.JsonIgnore(Condition:=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)>
    Public Property Artwork As Boolean

    Public Function Valid() As Boolean
        If Area.Width < 5 OrElse Area.Height < 5 OrElse Area.Width > If(Artwork, 514, 420) OrElse Area.Height > If(Artwork, 503, 100) OrElse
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

    ' Terrain can have gradual changes in brightness with no sharp text strokes.
    ' Sample one light/dark pair per patch so a tiny icon cannot dominate a large selection.
    Friend Shared Function LearnArtwork(frame As GameTextReading, box As Rectangle) As PromptPattern
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse frame.Pixels.Length < frame.CapturedArea.Width * frame.CapturedArea.Height OrElse
            box.Width < 5 OrElse box.Height < 5 OrElse Not frame.CapturedArea.Contains(box) Then Return Nothing
        Dim high As New List(Of Integer), low As New List(Of Integer)
        Dim stride = frame.CapturedArea.Width
        Dim start = (box.Y - frame.CapturedArea.Y) * stride + box.X - frame.CapturedArea.X
        ' At most 22 × 22 pairs. Overlap neighboring patches to catch features on their edges.
        Dim dx = Math.Max(2, (box.Width + 21) \ 22), dy = Math.Max(2, (box.Height + 21) \ 22)
        For top = 0 To box.Height - 1 Step dy
            For patchX = 0 To box.Width - 1 Step dx
                Dim maxLuma = -1, minLuma = 256, brightest = 0, darkest = 0
                For y = top To Math.Min(box.Height - 1, top + dy + dy \ 2)
                    For x = patchX To Math.Min(box.Width - 1, patchX + dx + dx \ 2)
                        Dim value = Luma(frame.Pixels(start + y * stride + x))
                        If value > maxLuma Then
                            maxLuma = value
                            brightest = y * box.Width + x
                        End If
                        If value < minLuma Then
                            minLuma = value
                            darkest = y * box.Width + x
                        End If
                    Next
                Next
                If maxLuma - minLuma < 36 Then Continue For
                high.Add(brightest)
                low.Add(darkest)
            Next
        Next
        Dim pattern As New PromptPattern With {.Area = box, .Light = high.ToArray(), .Dark = low.ToArray(), .Artwork = True}
        Return If(pattern.Valid(), pattern, Nothing)
    End Function

    Public Function Matches(frame As GameTextReading) As Boolean
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse Not frame.CapturedArea.Contains(Area) Then Return False
        Dim stride = frame.CapturedArea.Width
        Dim start = (Area.Y - frame.CapturedArea.Y) * stride + Area.X - frame.CapturedArea.X
        Dim hits As Integer
        Dim contrast = If(Artwork, 22, 42)
        For i = 0 To Light.Length - 1
            Dim a = start + (Light(i) \ Area.Width) * stride + (Light(i) Mod Area.Width)
            Dim b = start + (Dark(i) \ Area.Width) * stride + (Dark(i) Mod Area.Width)
            If Luma(frame.Pixels(a)) - Luma(frame.Pixels(b)) >= contrast Then hits += 1
        Next
        Return hits >= Light.Length * 0.92
    End Function
End Class

Friend Class ReturnMap
    ' A live alternate walk is never written back as the primary map.
    Friend Property AlternativeSlot As Integer = 1
    Friend Property PrimaryRoute As ReturnMap
    Friend Const DefaultSpawnRadius As Integer = 60
    Friend Const DefaultFarmRadius As Integer = 7
    Public Property Landmark As PromptPattern
    Public Property Route As List(Of MapPoint) = New List(Of MapPoint)
    ' Preserve the saved key used by existing Jina profiles. Mandara is stored at the plan root.
    <System.Text.Json.Serialization.JsonPropertyName("JinaRoadOwner")>
    <System.Text.Json.Serialization.JsonIgnore(Condition:=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)>
    Public Property RoadOwner As String
    <System.Text.Json.Serialization.JsonIgnore(Condition:=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)>
    Public Property HasManualGaps As Boolean
    ' Combined legacy profiles can omit this field, including very short walks.
    ' New recordings and shared roads use DefaultSpawnRadius.
    Public Property SpawnRadius As Integer = 4
    ' In-memory only. A checkpoint from before the shared spawn upgrade must
    ' still match every other part of this exact route.
    Friend Property PreviousSpawnRadius As Integer?
    Public Property FarmRadius As Integer = DefaultFarmRadius
    ' Preserve the legacy field when saving old route files. Arrival only requires positive HP.
    Public Property ResumeHp As Integer?
    Public Property UseWasd As Boolean?

    ' Paths and landmark samples are replaced as units. Editing a scalar
    ' must not mutate an in-flight return or its original settings.
    Friend Function Copy() As ReturnMap
        Return DirectCast(MemberwiseClone(), ReturnMap)
    End Function

    Friend Function MaxSpawnRadius(Optional mapName As String = Nothing) As Integer
        If Route Is Nothing OrElse Route.Count < 2 Then Return DefaultSpawnRadius
        ' Both circles include their boundary, so their radii must sum to strictly
        ' less than the distance. Preserve the farm radius on shorter recordings.
        Dim separation = RespawnPlan.Distance(Route.First(), Route.Last())
        Return CInt(Math.Clamp(Math.Ceiling(separation) - FarmRadius - 1, 1.0, CDbl(DefaultSpawnRadius)))
    End Function

    Public Function HasRoute(Optional mapName As String = Nothing) As Boolean
        If Route Is Nothing OrElse Route.Count < 2 OrElse SpawnRadius < 1 OrElse SpawnRadius > DefaultSpawnRadius OrElse FarmRadius < 1 OrElse FarmRadius > 15 OrElse
            Route.Any(Function(p) p.X < 0 OrElse p.Y < 0 OrElse p.X > 9999 OrElse p.Y > 9999) Then Return False
        Return RespawnPlan.Distance(Route.First(), Route.Last()) > SpawnRadius + FarmRadius AndAlso
            (HasManualGaps OrElse Not ContainsManualGap(Route))
    End Function

    ' Both a manual start and a respawn use the same validated path and
    ' the same map-specific alternative spawns.
    Friend Function AtSpawn(character As String, mapName As String, position As MapPoint) As Boolean
        Return HasRoute(mapName) AndAlso (RespawnPlan.Distance(position, Route.First()) <= SpawnRadius OrElse
            FarmRoadSteering.AtMandaraApproach(character, mapName, Me, position))
    End Function

    Friend Function FindStart(character As String, mapName As String, position As MapPoint) As FarmRouteJoin
        If Not HasRoute(mapName) Then Return Nothing
        Dim start = FarmRouteJoin.Find(Me, position)
        ' A deliberately reduced spawn radius still applies at the first point.
        If start IsNot Nothing AndAlso start.Index = 0 AndAlso Not AtSpawn(character, mapName, position) Then Return Nothing
        Return start
    End Function

    Friend Function AtFarm(position As MapPoint) As Boolean
        Return Route.Count > 0 AndAlso RespawnPlan.Distance(position, Route.Last()) <= FarmRadius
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

    Friend Function WalkingWaypoints(Optional breadcrumbIndices As List(Of Integer) = Nothing) As List(Of MapPoint)
        If ShambalaRoute.IsRecorded(Me) Then Return ShambalaRoute.Waypoints(breadcrumbIndices)
        Dim turns As New List(Of MapPoint)
        If Route Is Nothing OrElse Route.Count = 0 Then Return turns
        turns.Add(Route(0))
        breadcrumbIndices?.Add(0)
        Dim start = 0
        While start < Route.Count - 1
            Dim finish = start + 1
            ' Keep two observed endpoints across a gap. Replay waits for the far endpoint.
            If IsManualGap(Route(start), Route(finish)) Then
                turns.Add(Route(finish))
                breadcrumbIndices?.Add(finish)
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
                breadcrumbIndices?.Add(-1)
            End If
            turns.Add(Route(finish))
            breadcrumbIndices?.Add(finish)
            start = finish
        End While
        Return turns
    End Function
End Class

Friend Class RespawnPlan
    ' The original fields hold Mandara so existing plans keep their recorded path.
    Public Const BuiltInMap As String = "Mandara"
    Public Const JinaMap As String = "Jina"
    Friend Shared ReadOnly MandaraVillage As PromptPattern = MandaraRoute.Village
    Friend Shared ReadOnly JinaLabel As PromptPattern = JinaRoute.Town

    Public Property OtherMaps As New Dictionary(Of String, ReturnMap)
    Public Property Enabled As Boolean
    Public Property RecordAfterRespawn As Boolean = True
    Public Property Message As PromptPattern
    Public Property Button As PromptPattern
    ' Expose the old JSON fields for legacy imports. In memory Mandara
    ' uses the same route object and per-map settings as every other map.
    Private _mandara As New ReturnMap()
    Public Property Route As List(Of MapPoint)
        Get
            Return _mandara.Route
        End Get
        Set(value As List(Of MapPoint))
            _mandara.Route = value
        End Set
    End Property
    <System.Text.Json.Serialization.JsonIgnore(Condition:=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)>
    Public Property MandaraRoadOwner As String
        Get
            Return _mandara.RoadOwner
        End Get
        Set(value As String)
            _mandara.RoadOwner = value
        End Set
    End Property
    <System.Text.Json.Serialization.JsonIgnore(Condition:=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)>
    Public Property HasManualGaps As Boolean
        Get
            Return _mandara.HasManualGaps
        End Get
        Set(value As Boolean)
            _mandara.HasManualGaps = value
        End Set
    End Property
    Public Property SpawnRadius As Integer
        Get
            Return _mandara.SpawnRadius
        End Get
        Set(value As Integer)
            _mandara.SpawnRadius = value
        End Set
    End Property
    Public Property FarmRadius As Integer
        Get
            Return _mandara.FarmRadius
        End Get
        Set(value As Integer)
            _mandara.FarmRadius = value
        End Set
    End Property
    ' Kept for compatibility with the original plan and per-map preference files.
    Public Property ResumeHp As Integer = 50

    Public Shared Function Distance(a As MapPoint, b As MapPoint) As Double
        Return Math.Sqrt((CDbl(a.X) - b.X) ^ 2 + (CDbl(a.Y) - b.Y) ^ 2)
    End Function

    Public Function RouteValid() As Boolean
        Return ForMap(BuiltInMap).HasRoute(BuiltInMap)
    End Function

    Public Function Copy() As RespawnPlan
        Dim plan = DirectCast(MemberwiseClone(), RespawnPlan)
        plan._mandara = _mandara.Copy()
        plan.OtherMaps = New Dictionary(Of String, ReturnMap)(OtherMaps)
        Return plan
    End Function

    Friend Sub SetMap(name As String, path As ReturnMap)
        If name = BuiltInMap Then
            _mandara = path
        Else
            OtherMaps(name) = path
        End If
    End Sub

    Public Function ForMap(name As String) As ReturnMap
        If name = BuiltInMap Then Return _mandara
        If String.IsNullOrEmpty(name) OrElse OtherMaps Is Nothing Then Return Nothing
        If name = JinaMap AndAlso Not OtherMaps.Keys.Contains(JinaMap, StringComparer.OrdinalIgnoreCase) Then
            Return New ReturnMap With {.Landmark = JinaLabel}
        End If
        Return OtherMaps.GetValueOrDefault(name)
    End Function

    Public Function Ready() As Boolean
        Return ResumeHp >= 1 AndAlso ResumeHp <= 100 AndAlso
            (RouteValid() OrElse (OtherMaps IsNot Nothing AndAlso OtherMaps.Any(
                Function(entry) entry.Value IsNot Nothing AndAlso entry.Value.Landmark IsNot Nothing AndAlso
                    entry.Value.Landmark.Valid() AndAlso entry.Value.HasRoute(entry.Key)))) AndAlso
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
    RejoinRoute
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
    Private Const MaxReturnDeaths As Integer = 2
    Private _returnDeaths As Integer
    Friend ReadOnly Property RetryingDeath As Boolean
    Private _zeroHpPosition As MapPoint?
    Private _zeroHpAt As Long
    Friend ReadOnly Property RecheckingHealth As Boolean
        Get
            Return Phase = RespawnPhase.ConfirmDeath AndAlso _zeroHpPosition.HasValue
        End Get
    End Property
    Private _holdNotice As String
    Private _heldWaypoint As MapPoint
    Private _heldWaypointRadius As Double
    Private _heldNearFarm As Boolean
    Private _heldIndex As Integer = -1
    Friend Property RouteEntry As FarmRouteJoin
    Private _restartOrigin As MapPoint?
    Public Property ActiveRoute As ReturnMap
    Public Property ActiveMap As String = ""

    Friend Function MatchesInventoryOwner(character As String, mapName As String) As Boolean
        Dim expectedMap = If(ActiveMap <> "", ActiveMap, _livingMap)
        Return _identity <> "" AndAlso character = _identity AndAlso
            (mapName = "" OrElse expectedMap = "" OrElse mapName = expectedMap)
    End Function

    Friend Function MatchesWalkingCharacter(character As String, mapName As String) As Boolean
        Return Phase = RespawnPhase.Walking AndAlso Not _waitingForTravelRead AndAlso ActiveRoute IsNot Nothing AndAlso
            _identity <> "" AndAlso character = _identity AndAlso ActiveMap <> "" AndAlso mapName = ActiveMap
    End Function

    Public Function HasRecentRoute(plan As RespawnPlan, now As Long) As Boolean
        If _livingMap = "" OrElse now - _livingMapAt > 15000 Then Return False
        Dim path = plan.ForMap(_livingMap)
        Return path IsNot Nothing AndAlso path.HasRoute(_livingMap)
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
        Enter(RespawnPhase.AwaitArrival, $"Reached the {ActiveMap} farm. Confirming arrival before combat.", Long.MaxValue)
    End Sub

    Friend Sub RestoreRouteIdentity(character As String, mapName As String, path As ReturnMap)
        _identity = character
        _ordinaryRespawn = True
        ActiveMap = mapName
        ActiveRoute = path
    End Sub

    Friend Sub WaitForWaypoint(waypoint As MapPoint, radius As Double, now As Long, Optional restartOrigin As MapPoint? = Nothing,
                               Optional reason As String = "", Optional includeFarm As Boolean = False, Optional rejoinIndex As Integer = -1)
        _heldIndex = rejoinIndex
        _heldWaypoint = waypoint
        _heldWaypointRadius = radius
        _heldNearFarm = includeFarm
        _restartOrigin = restartOrigin
        _lastVerificationAt = now
        _holdNotice = $"Walk {_identity} to the saved {ActiveMap} waypoint at {waypoint.X} / {waypoint.Y}. Stand still for two matching readings."
        If _heldIndex >= 0 Then _holdNotice = $"Next waypoint {waypoint.X} / {waypoint.Y}. Stand still within {FarmRouteJoin.Radius} units of the {ActiveMap} route to rejoin at the closest breadcrumb."
        If restartOrigin.HasValue Then _holdNotice = $"Restoring the route. Stand still at {restartOrigin.Value.X} / {restartOrigin.Value.Y} or rejoin at {waypoint.X} / {waypoint.Y} on {ActiveMap}."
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

    Private Sub StartWalking(now As Long, position As MapPoint)
        Enter(RespawnPhase.Walking, $"Returning to farming area on {ActiveMap}", now + 600000)
        _lastPosition = position
    End Sub

    Friend Sub RenewWalkAfterPanel(now As Long)
        If Phase = RespawnPhase.Walking Then _deadline = now + 600000
    End Sub

    Public Function Observe(plan As RespawnPlan, now As Long, character As String, hp As Integer?, prompt As Boolean?,
                            position As MapPoint?, Optional mapName As String = RespawnPlan.BuiltInMap,
                            Optional capturedAt As Long? = Nothing, Optional readingIssue As String = "",
                            Optional autoRespawn As Boolean = True) As RespawnAction
        If Phase = RespawnPhase.Paused Then Return RespawnAction.None
        ' A player may leave the ordinary death notice open before manually choosing Aceptar.
        If Phase = RespawnPhase.AwaitSpawn AndAlso _ordinaryRespawn AndAlso prompt.GetValueOrDefault() Then _deadline = now + 45000
        Dim inTravel = Phase = RespawnPhase.Walking OrElse Phase = RespawnPhase.AwaitArrival
        If Phase <> RespawnPhase.Monitoring AndAlso Not inTravel AndAlso now >= _deadline Then
            Pause("Return timed out. " & Notice & " Check this game window.")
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
        If FollowingOrdinaryRespawn AndAlso _identity = "" Then
            Notice = If(prompt.GetValueOrDefault(), "Waiting for Aceptar to close.", "Waiting for two matching readings of the living character's name.")
            Return RespawnAction.None
        End If
        If (inTravel OrElse Phase = RespawnPhase.AwaitWaypoint) AndAlso (dead OrElse prompt.GetValueOrDefault()) Then
            ' Keep ownership of this dialog even if confirmation subsequently fails. The
            ' ordinary dialog monitor must not bypass the retry limit or the identity checks.
            _RetryingDeath = True
            If _identity = "" OrElse ActiveRoute Is Nothing OrElse ActiveMap = "" Then
                Pause("Cannot verify the character and map for another return.")
                Return RespawnAction.None
            End If
            ' The HUD can briefly paint an empty bar during a redraw. Retain just
            ' the current leg if the zero was near our most recent living fix.
            Dim stamp = capturedAt.GetValueOrDefault(now)
            If MatchesWalkingCharacter(character, mapName) AndAlso prompt.Equals(False) AndAlso
                position.HasValue AndAlso _lastPosition.HasValue AndAlso RespawnPlan.Distance(position.Value, _lastPosition.Value) <= 3 AndAlso
                stamp > _lastVerificationAt AndAlso stamp <= now AndAlso now - _lastVerificationAt <= 1500 Then
                _zeroHpPosition = position
                _zeroHpAt = stamp
                _lastVerificationAt = stamp
            End If
            _livingMap = ActiveMap
            _ordinaryRespawn = Not autoRespawn
            Enter(RespawnPhase.ConfirmDeath, $"Confirming another death on {ActiveMap}.", now + 30000)
        End If
        If character <> "" AndAlso character <> _identity Then
            Pause($"Character changed from {_identity} to {character} during recovery.")
            Return RespawnAction.None
        End If
        If RetryingDeath AndAlso mapName <> "" AndAlso mapName <> ActiveMap Then
            Pause($"Map changed from {ActiveMap} to {mapName} during recovery.")
            Return RespawnAction.None
        End If
        If Phase = RespawnPhase.ConfirmDeath Then
            If RecheckingHealth Then
                Dim stamp = capturedAt.GetValueOrDefault(now)
                If Not prompt.GetValueOrDefault() AndAlso now - _zeroHpAt <= 4000 Then
                    If stamp = _zeroHpAt Then
                        Notice = "Zero HP without a death prompt. Rechecking the character before moving."
                        Return RespawnAction.None
                    End If
                    If alive AndAlso prompt.Equals(False) AndAlso mapName = ActiveMap AndAlso position.Equals(_zeroHpPosition) Then
                        If Not FreshVerificationSample(stamp, now) Then Return RespawnAction.None
                        _count += 1
                        Notice = "Confirming living character and unchanged position (1/2)."
                        If _count >= 2 Then
                            _zeroHpPosition = Nothing
                            _RetryingDeath = False
                            StartWalking(now, position.Value)
                        End If
                        Return RespawnAction.None
                    End If
                End If
                ' Never reuse a living observation as the first death observation.
                _zeroHpPosition = Nothing
                _count = 0
            End If
            If RetryingDeath Then
                If Not dead OrElse character <> _identity OrElse Not prompt.GetValueOrDefault() Then
                    _count = 0
                    Notice = $"Waiting for {_identity}'s zero HP and death prompt on {ActiveMap}."
                    Return RespawnAction.None
                End If
                If Not FreshVerificationSample(capturedAt.GetValueOrDefault(now), now) Then Return RespawnAction.None
            End If
            _count = If(prompt.GetValueOrDefault() AndAlso hp.GetValueOrDefault() = 0, _count + 1, 0)
            If _count >= 2 Then
                If RetryingDeath Then
                    If _returnDeaths >= MaxReturnDeaths Then
                        Pause($"Stopped after {MaxReturnDeaths} return retries on {ActiveMap}. Check the route before restarting.")
                        Return RespawnAction.None
                    End If
                    _returnDeaths += 1
                    ActiveRoute = Nothing
                End If
                Enter(RespawnPhase.AwaitSpawn, "Waiting for a confirmed respawn", now + 45000)
                If Not autoRespawn Then
                    _ordinaryRespawn = True
                    Notice = "Auto-respawn is off. Waiting for you to click Aceptar."
                    Return RespawnAction.None
                End If
                Return RespawnAction.ClickRespawn
            End If
            Notice = If(_count = 1, "Confirming the death prompt (1/2) before clicking Aceptar.",
                        If(prompt.GetValueOrDefault(), "Waiting for HP to reach zero before clicking Aceptar.", "Waiting for the death prompt and Aceptar button."))
            Return RespawnAction.None
        End If
        If Phase <> RespawnPhase.AwaitSpawn AndAlso (dead OrElse prompt.GetValueOrDefault()) Then
            Pause("Died during return")
            Return RespawnAction.None
        End If
        If Not alive OrElse Not position.HasValue OrElse mapName = "" OrElse Not prompt.HasValue OrElse prompt.Value Then
            _count = 0
            _lastPosition = Nothing
            If prompt.GetValueOrDefault() Then
                Notice = "Waiting for the respawn prompt to close."
            ElseIf dead Then
                Notice = $"Waiting for {_identity} to respawn with positive HP."
            ElseIf readingIssue <> "" Then
                Notice = readingIssue
            Else
                Notice = If(alive, $"Waiting for {_identity}'s map coordinates.", $"Waiting for {_identity}'s name and HP bar.")
            End If
            If inTravel Then
                ' Walking needs a stationary fix. Arrival already checks two fresh readings inside the radius.
                _waitingForTravelRead = Phase = RespawnPhase.Walking
                _lastVerificationAt = now
                Dim endpoint = ActiveRoute.Route.Last()
                Notice &= $" {ActiveMap} farm at {endpoint.X} / {endpoint.Y}."
            ElseIf Phase = RespawnPhase.AwaitSavedSpawn OrElse Phase = RespawnPhase.AwaitWaypoint Then
                Notice &= " " & _holdNotice
            End If
            Return RespawnAction.None
        End If
        Dim p = position.Value
        If (ActiveRoute IsNot Nothing OrElse Phase = RespawnPhase.AwaitSavedSpawn) AndAlso mapName <> ActiveMap Then
            Pause($"Map changed from {ActiveMap} to {mapName} during return.")
            Return RespawnAction.None
        End If
        If Phase = RespawnPhase.AwaitSavedSpawn OrElse Phase = RespawnPhase.AwaitWaypoint Then Notice = _holdNotice
        Dim checkingSpawn = Phase = RespawnPhase.AwaitSpawn AndAlso (RetryingDeath OrElse
            String.Equals(mapName, RespawnPlan.JinaMap, StringComparison.OrdinalIgnoreCase) OrElse FarmRoadSteering.IsRoad(mapName, plan.ForMap(mapName)))
        If checkingSpawn OrElse _waitingForTravelRead OrElse Phase = RespawnPhase.AwaitSavedSpawn OrElse Phase = RespawnPhase.AwaitWaypoint OrElse Phase = RespawnPhase.AwaitArrival Then
            If Not FreshVerificationSample(capturedAt.GetValueOrDefault(now), now) Then
                Notice = "Waiting for a new game frame to verify X/Y." & If(Phase = RespawnPhase.AwaitSavedSpawn OrElse Phase = RespawnPhase.AwaitWaypoint, " " & _holdNotice, "")
                Return RespawnAction.None
            End If
        End If
        If _waitingForTravelRead Then
            If Not StablePosition(mapName, p) Then
                Notice = $"Rechecking {mapName} at {p.X} / {p.Y} (1/2). Waiting for matching X/Y."
                Return RespawnAction.None
            End If
            StartWalking(now, p)
        End If
        If Phase = RespawnPhase.Walking AndAlso (Not _lastPosition.HasValue OrElse p <> _lastPosition.Value) Then
            _lastPosition = p
            _deadline = now + 600000
        End If
        If Phase = RespawnPhase.Walking AndAlso now >= _deadline Then
            Pause($"No progress toward the farming area on {ActiveMap}.")
            Return RespawnAction.None
        End If
        Select Case Phase
            Case RespawnPhase.AwaitSpawn, RespawnPhase.AwaitSavedSpawn
                If StablePosition(mapName, p) Then
                    Dim selected = plan.ForMap(mapName)
                    RouteEntry = selected?.FindStart(character, mapName, p)
                    If _livingMap <> "" AndAlso _livingMap <> mapName Then
                        Pause($"Respawn map {mapName} differs from the character's last map, {_livingMap}.")
                    ElseIf selected Is Nothing OrElse Not selected.HasRoute(mapName) Then
                        Pause($"No return route for {mapName} at {p.X} / {p.Y}.")
                    ElseIf RouteEntry Is Nothing Then
                        If Phase = RespawnPhase.AwaitSavedSpawn Then Return RespawnAction.None
                        Dim start = selected.Route.First()
                        ActiveMap = mapName
                        _lastVerificationAt = capturedAt.GetValueOrDefault(now)
                        _holdNotice = $"Outside the route. Move {_identity} within {selected.SpawnRadius} units of {start.X} / {start.Y} or within {FarmRouteJoin.Radius} units of a later breadcrumb on {mapName} and stand still."
                        Enter(RespawnPhase.AwaitSavedSpawn, _holdNotice, Long.MaxValue)
                        Return RespawnAction.WaitForSavedSpawn
                    Else
                        ActiveMap = mapName
                        ActiveRoute = selected
                        _RetryingDeath = False
                        _lastVerificationAt = capturedAt.GetValueOrDefault(now)
                        StartWalking(now, p)
                        Return RespawnAction.StartRoute
                    End If
                    Return RespawnAction.OfferRecording
                ElseIf Phase = RespawnPhase.AwaitSpawn Then
                    Notice = $"Checking {mapName} spawn at {p.X} / {p.Y} (1/2). Stand still for a matching reading."
                ElseIf plan.ForMap(mapName)?.FindStart(character, mapName, p) IsNot Nothing Then
                    Notice = $"Near the {mapName} route at {p.X} / {p.Y} (1/2). Stand still to start the return."
                End If
            Case RespawnPhase.AwaitWaypoint
                If _restartOrigin.HasValue AndAlso p <> _restartOrigin.Value Then
                    _restartOrigin = Nothing
                    _holdNotice = $"Moved from the saved position. Rejoin {ActiveMap} at {_heldWaypoint.X} / {_heldWaypoint.Y} and stand still."
                    Notice = _holdNotice
                End If
                If StablePosition(mapName, p) Then
                    If RespawnPlan.Distance(p, _heldWaypoint) <= _heldWaypointRadius OrElse (_heldNearFarm AndAlso ActiveRoute.AtFarm(p)) Then
                        StartWalking(now, p)
                        Return RespawnAction.ReachedWaypoint
                    End If
                    If _restartOrigin.HasValue Then
                        _restartOrigin = Nothing
                        ' Keep the pending waypoint at the front. The next living sample can request a walking step.
                        StartWalking(now, p)
                    ElseIf _heldIndex >= 0 Then
                        RouteEntry = FarmRouteJoin.Find(ActiveRoute, p, _heldIndex)
                        If RouteEntry IsNot Nothing Then
                            StartWalking(now, p)
                            Return RespawnAction.RejoinRoute
                        End If
                    End If
                ElseIf RespawnPlan.Distance(p, _heldWaypoint) <= _heldWaypointRadius OrElse (_heldNearFarm AndAlso ActiveRoute.AtFarm(p)) OrElse _restartOrigin.HasValue Then
                    Notice = $"Confirming {ActiveMap} at {p.X} / {p.Y} (1/2). Stand still to resume."
                End If
            Case RespawnPhase.Walking
                _lastVerificationAt = Math.Max(_lastVerificationAt, Math.Min(capturedAt.GetValueOrDefault(now), now))
                Return RespawnAction.AdvanceRoute
            Case RespawnPhase.AwaitArrival
                If Not ActiveRoute.AtFarm(p) Then
                    Pause($"Left the farming area at {p.X} / {p.Y}.")
                Else
                    ' Arrival needs two independent readings before releasing combat.
                    _count += 1
                    If _count >= 2 Then
                        _lastHealthy = now
                        _livingMap = mapName
                        _livingMapAt = now
                        _returnDeaths = 0
                        Enter(RespawnPhase.Monitoring, "", 0)
                    Else
                        Notice = $"Inside the {ActiveMap} farm radius at {p.X} / {p.Y}. HP {hp.Value}%. Confirming arrival (1/2) before combat."
                    End If
                End If
        End Select
        Return RespawnAction.None
    End Function
End Class
