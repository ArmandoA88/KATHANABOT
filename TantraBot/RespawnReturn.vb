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
    Public Property SpawnRadius As Integer = 4
    Public Property FarmRadius As Integer = 2

    Public Function HasRoute() As Boolean
        If Route Is Nothing OrElse Route.Count < 2 OrElse SpawnRadius < 1 OrElse SpawnRadius > 15 OrElse FarmRadius < 1 OrElse FarmRadius > 15 OrElse
            Route.Any(Function(p) p.X < 0 OrElse p.Y < 0 OrElse p.X > 9999 OrElse p.Y > 9999) Then Return False
        Return RespawnPlan.Distance(Route.First(), Route.Last()) > SpawnRadius + FarmRadius AndAlso
            Enumerable.Range(1, Route.Count - 1).All(Function(i) RespawnPlan.Distance(Route(i - 1), Route(i)) <= 30)
    End Function
End Class

Friend Class RespawnPlan
    ' The original fields hold Mandara so existing plans keep their recorded path.
    Public Const BuiltInMap As String = "Mandara"
    Public Property OtherMaps As New Dictionary(Of String, ReturnMap)
    Public Property Enabled As Boolean
    Public Property Message As PromptPattern
    Public Property Button As PromptPattern
    Public Property Route As List(Of MapPoint) = New List(Of MapPoint)
    Public Property SpawnRadius As Integer = 4
    Public Property FarmRadius As Integer = 2
    Public Property ResumeHp As Integer = 50

    Public Shared Function Distance(a As MapPoint, b As MapPoint) As Double
        Return Math.Sqrt((CDbl(a.X) - b.X) ^ 2 + (CDbl(a.Y) - b.Y) ^ 2)
    End Function

    Public Function RouteValid() As Boolean
        Return ForMap(BuiltInMap).HasRoute()
    End Function

    Public Function ForMap(name As String) As ReturnMap
        If name = BuiltInMap Then Return New ReturnMap With {.Route = Route, .SpawnRadius = SpawnRadius, .FarmRadius = FarmRadius}
        If String.IsNullOrEmpty(name) OrElse OtherMaps Is Nothing Then Return Nothing
        Return OtherMaps.GetValueOrDefault(name)
    End Function

    Public Function Ready() As Boolean
        Return ResumeHp >= 1 AndAlso ResumeHp <= 100 AndAlso
            (RouteValid() OrElse (OtherMaps IsNot Nothing AndAlso OtherMaps.Values.Any(Function(m) m IsNot Nothing AndAlso m.Landmark IsNot Nothing AndAlso m.Landmark.Valid() AndAlso m.HasRoute()))) AndAlso
            Message IsNot Nothing AndAlso Message.Valid() AndAlso Button IsNot Nothing AndAlso Button.Valid() AndAlso
            Not Message.Area.IntersectsWith(Button.Area)
    End Function
End Class

Friend Enum RespawnPhase
    Monitoring
    ConfirmDeath
    AwaitSpawn
    Walking
    AwaitArrival
    Paused
End Enum

Friend Enum RespawnAction
    None
    ClickRespawn
    StartRoute
    AdvanceRoute
End Enum

Friend Class RespawnState
    Public Phase As RespawnPhase
    Public Notice As String = ""
    Private _identity As String = ""
    Private _deadline As Long
    Private _lastHealthy As Long
    Private _lastPosition As MapPoint?
    Private _count As Integer
    Private _missingSince As Long?
    Private _lastMap As String = ""
    Private _livingMap As String = ""
    Private _livingMapAt As Long
    Public Property ActiveRoute As ReturnMap
    Public Property ActiveMap As String = ""

    Public Sub Pause(reason As String)
        Phase = RespawnPhase.Paused
        Notice = reason
    End Sub

    Private Sub Enter(nextPhase As RespawnPhase, message As String, deadline As Long)
        Phase = nextPhase
        Notice = message
        _deadline = deadline
        _count = 0
        _lastPosition = Nothing
        _missingSince = Nothing
    End Sub

    Public Sub Arrived(now As Long)
        Enter(RespawnPhase.AwaitArrival, "Checking farming area and HP", now + 60000)
    End Sub

    Public Function Observe(plan As RespawnPlan, now As Long, character As String, hp As Integer?, prompt As Boolean?,
                            position As MapPoint?, Optional mapName As String = RespawnPlan.BuiltInMap) As RespawnAction
        If Phase = RespawnPhase.Paused Then Return RespawnAction.None
        If Phase <> RespawnPhase.Monitoring AndAlso now >= _deadline Then
            Pause(Notice & " timed out. Check window 6.")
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
                    End If
                End If
                Return RespawnAction.None
            End If
            If _identity = "" OrElse now - _lastHealthy > 15000 OrElse (character <> "" AndAlso character <> _identity) Then
                Pause("Death detected without a recent matching character. Check window 6.")
                Return RespawnAction.None
            End If
            Enter(RespawnPhase.ConfirmDeath, "Confirming death prompt", now + 30000)
            If now - _livingMapAt > 15000 Then _livingMap = ""
            ActiveRoute = Nothing
            ActiveMap = ""
        End If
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
            If Phase = RespawnPhase.Walking Then
                If Not _missingSince.HasValue Then _missingSince = now
                If now - _missingSince.Value >= 5000 Then Pause("Lost the character or map during return.")
            End If
            Return RespawnAction.None
        End If
        _missingSince = Nothing
        Dim p = position.Value
        If ActiveRoute IsNot Nothing AndAlso mapName <> ActiveMap Then
            Pause($"Map changed from {ActiveMap} to {mapName} during return.")
            Return RespawnAction.None
        End If
        Select Case Phase
            Case RespawnPhase.AwaitSpawn
                _count = If(_lastMap = mapName AndAlso _lastPosition.HasValue AndAlso _lastPosition.Value = p, _count + 1, 1)
                _lastMap = mapName
                _lastPosition = p
                If _count >= 2 Then
                    Dim selected = plan.ForMap(mapName)
                    If _livingMap <> "" AndAlso _livingMap <> mapName Then
                        Pause($"Respawn map {mapName} differs from the character's last map, {_livingMap}.")
                    ElseIf selected Is Nothing OrElse Not selected.HasRoute() Then
                        Pause($"No return route for {mapName} at {p.X} / {p.Y}.")
                    ElseIf RespawnPlan.Distance(p, selected.Route.First()) > selected.SpawnRadius Then
                        Pause($"Unknown {mapName} spawn at {p.X} / {p.Y}.")
                    Else
                        ActiveMap = mapName
                        ActiveRoute = selected
                        Enter(RespawnPhase.Walking, $"Returning to farming area on {mapName}", now + 600000)
                        Return RespawnAction.StartRoute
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
