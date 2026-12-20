Imports System.Drawing
Imports System.Reflection
Imports TantraBot

Friend Module FarmProgressChecks
    Private Const Members As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic
    Private Const Jina As String = RespawnPlan.JinaMap
    Private ReadOnly Spawn As New Point(334, 819)

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim watch As New FarmProgress()
        Const start As Long = 1000000
        Dim target As New Point(311, 820)
        check(watch.Check(target, 5, start, Spawn, start) = 0, "Farm timer starts with the pending waypoint")
        Dim previous = 0
        For Each seconds In {5, 10, 20, 30, 60, 120}
            Dim at = start + 1000L * seconds
            check(watch.Check(target, 5, at - 1, New Point(343, 834), at - 1) = previous AndAlso
                  watch.Check(target, 5, at, Spawn, at) = seconds, $"Moving in circles still reaches the {seconds}s recovery stage")
            previous = seconds
        Next
        watch.Reset()
        watch.Check(target, 5, start, Spawn, start)
        Dim closer As New Point(322, 820)
        watch.Check(target, 5, start + 4800, closer, start + 4800)
        check(watch.Check(target, 5, start + 5000, closer, start + 4800) = 5 AndAlso
              watch.Check(target, 5, start + 5200, closer, start + 4700) = 5, "Duplicate and reordered images cannot confirm progress")
        check(watch.Check(target, 5, start + 5300, closer, start + 5300) = 0 AndAlso
              watch.StalledSeconds = 0, "Two fresh readings confirm an improvement")
        watch.Check(target, 5, start + 9800, Spawn, start + 9800)
        watch.Check(target, 5, start + 10000, closer, start + 10000)
        check(watch.Check(target, 5, start + 10300, closer, start + 10300) = 5, "Returning to the previous best distance does not count again")
        watch.Check(target, 5, start + 15000, target, start + 12000)
        watch.Check(target, 5, start + 15100, target, start + 15101)
        check(watch.Check(target, 5, start + 15300, target, start + 15300) = 10, "Old and future images cannot confirm a jump")
        check(watch.Check(target, 5, start + 125300) = 120, "No readable coordinates cannot extend the timeout")
        check(watch.Check(target, 4, start + 125400) = 0, "A new leg has a separate timeout even at repeated coordinates")
        CheckTimeout(check)
        CheckCameraRetry(check)
        CheckPortalRetry(check)
        CheckInterruptedDetour(check)
        CheckTightFarmRadius(check)
        CheckSkillPanel(check)
    End Sub

    Private Sub StartWalk(game As WaypointRecoveryChecks.Game)
        game.Plan.OtherMaps(Jina) = JinaRoute.Create()
        game.State.AwaitOrdinaryRespawn(game.ActiveCharacter, game.Clock)
        game.Observe(Spawn, map:=Jina)
        game.Observe(Spawn, map:=Jina)
    End Sub

    Private Sub CheckTimeout(check As Action(Of Boolean, String))
        Using game As New WaypointRecoveryChecks.Game()
            StartWalk(game)
            Dim alert As String = ""
            AddHandler game.Nav.ReturnFailed, Sub(message) alert = message
            Dim file = CStr(GetType(MapNavigator).GetMethod("CheckpointFile", Members).Invoke(game.Nav, Nothing))
            check(IO.File.Exists(file), "Starting the automatic return saves its pending leg")
            Dim watch = DirectCast(GetType(MapNavigator).GetField("_farmProgress", Members).GetValue(game.Nav), FarmProgress)
            watch.Reset()
            Dim initial = game.Clock - 120001
            watch.Check(game.Remaining.First(), game.Remaining.Length, initial, Spawn, initial)
            game.Observe(Spawn, map:=Jina)
            check(game.State.Phase = RespawnPhase.Paused AndAlso game.Remaining.Length = 0 AndAlso
                  game.Clicks = 0 AndAlso alert.Contains("120s") AndAlso alert.Contains("311 / 820"),
                  $"The stalled Jina leg stops and reports the pending waypoint ({alert})")
            check(Not IO.File.Exists(file) AndAlso game.Nav.DashboardRecoveryAlert.Contains("120s") AndAlso
                  game.Nav.BlocksCombat, "A stalled leg cannot silently restart itself through an old checkpoint")
        End Using
    End Sub

    Private Sub CheckCameraRetry(check As Action(Of Boolean, String))
        Using game As New WaypointRecoveryChecks.Game()
            StartWalk(game)
            game.Observe(Spawn, map:=Jina)
            Dim watch = DirectCast(GetType(MapNavigator).GetField("_farmProgress", Members).GetValue(game.Nav), FarmProgress)
            watch.Reset()
            Dim initial = game.Clock - 20001
            watch.Check(game.Remaining.First(), game.Remaining.Length, initial, Spawn, initial)
            game.Observe(Spawn, map:=Jina)
            check(game.CameraReleases = 2 AndAlso game.ZoomOutCount = 2 * ExpectedFarmZoomOut AndAlso game.Clicks = 0,
                  "A verified 20s stall triggers another tilt and zoom before movement")
            game.Observe(Spawn, map:=Jina)
            check(game.CameraReleases = 2 AndAlso game.Clicks = 1, "The same stall does not keep repeating the camera setup")
        End Using
    End Sub

    Private Sub CheckPortalRetry(check As Action(Of Boolean, String))
        Using game As New WaypointRecoveryChecks.Game()
            game.MapPanel.Location = Point.Empty
            game.Plan.OtherMaps(ShambalaRoute.MapName) = ShambalaRoute.Create()
            game.Restore(ShambalaRoute.Entry, map:=ShambalaRoute.MapName)
            DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), System.Windows.Forms.Timer).Stop()
            game.ObserveShambala(ShambalaRoute.Entry)
            game.ObserveShambala(ShambalaRoute.Entry)
            Dim expired = GetType(MapNavigator).GetMethod("FarmWalkExpired", Members)
            Dim now = game.Clock
            Dim waiting = Not CBool(expired.Invoke(game.Nav, {now, Nothing}))
            GetType(MapNavigator).GetMethod("RetryShambalaApproach", Members).Invoke(game.Nav, {True})
            check(waiting AndAlso game.Nav.ReturningToFarm AndAlso CBool(expired.Invoke(game.Nav, {now + 120000, Nothing})) AndAlso
                  game.Nav.BlocksCombat AndAlso game.Clicks = 0, "Backing off the portal to reopen Ciudad Anu cannot restart the timer")
        End Using
    End Sub

    Private Sub CheckInterruptedDetour(check As Action(Of Boolean, String))
        Dim point As New Point(343, 834)
        For Each drift In {0, 1}
            Using game As New WaypointRecoveryChecks.Game With {.TrackCoordinates = True}
                game.Plan.OtherMaps(Jina) = JinaRoute.Create()
                Dim file = CStr(GetType(MapNavigator).GetMethod("CheckpointFile", Members).Invoke(game.Nav, Nothing))
                Dim saved As New ReturnCheckpoint With {.Character = game.ActiveCharacter, .Slot = 3, .MapName = Jina,
                    .Revision = ReturnCheckpoint.Signature(game.Plan.ForMap(Jina), False),
                    .Position = point, .SavedUtc = DateTime.UtcNow, .NextIndex = 1}
                saved.Save(file)
                game.Nav.RestoreReturnCheckpoint(game.ActiveCharacter, game.ActiveCharacter)
                DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), System.Windows.Forms.Timer).Stop()
                ' Both simulated captures must be newer than the checkpoint handoff, as in Game.Restore.
                game.Clock = Environment.TickCount64
                Dim current = point + New Size(drift, 0)
                game.Observe(current, map:=Jina)
                game.Observe(current, map:=Jina)
                check(game.Nav.ReturningToFarm = (drift = 0) AndAlso game.Nav.WaitingForWaypoint = (drift > 0) AndAlso
                      game.Remaining.FirstOrDefault() = New Point(311, 820) AndAlso game.Clicks = 0,
                      $"Jina at 343/834 can recover an interrupted detour only at the exact verified spot (drift {drift}, {game.Nav.RecoveryNotice})")
                game.Nav.ClearReturnCheckpoint()
            End Using
        Next
    End Sub

    Private Sub CheckTightFarmRadius(check As Action(Of Boolean, String))
        For Each road In {(RespawnPlan.BuiltInMap, MandaraRoute.Create()), (Jina, JinaRoute.Create()),
                          (ShambalaRoute.MapName, ShambalaRoute.Create())}
            Using game As New WaypointRecoveryChecks.Game()
                Dim name = road.Item1, path = road.Item2
                path.FarmRadius = 2
                game.Plan.SetMap(name, path)
                Dim center = path.Route.Last()
                game.Restore(center, map:=name)
                DirectCast(GetType(MapNavigator).GetField("_timer", Members).GetValue(game.Nav), System.Windows.Forms.Timer).Stop()
                For i = 1 To 2
                    game.Observe(center + New Size(2, 1), map:=name)
                Next
                check(game.Nav.WaitingForWaypoint AndAlso game.Nav.BlocksCombat,
                      $"{name} keeps the two-unit farm radius on a restored final leg")
                Dim edge = center + New Size(2, 0)
                game.Observe(edge, map:=name)
                game.Observe(edge, map:=name)
                game.ObserveArrival(edge, 70, name)
                Dim held = game.Nav.BlocksCombat
                game.ObserveArrival(edge, 70, name)
                check(held AndAlso Not game.Nav.BlocksCombat AndAlso game.Clicks = 0,
                      $"{name} releases combat at the two-unit boundary after two living readings")
            End Using
        Next
    End Sub

    Private Sub Label(frame As GameTextReading, at As Point, word As String)
        For Each letter In word
            Dim ch = letter
            Dim glyph = CharacterNameReader.Glyphs.Value.Single(Function(entry) entry.Value.Contains(ch)).Key
            For i = 0 To glyph.Length - 1 Step 4
                Dim bits = Convert.ToInt32(glyph.Substring(i, 4), 16)
                For y = 0 To 12
                    If (bits And (1 << y)) <> 0 Then frame.Pixels((at.Y + y) * frame.ClientSize.Width + at.X) = &HFFFFFF
                Next
                at.X += 1
            Next
            at.X += 1
        Next
    End Sub

    Private Sub CheckSkillPanel(check As Action(Of Boolean, String))
        Dim size = MapNavigator.GameSize
        Dim frame As New GameTextReading With {.ClientSize = size, .CapturedArea = New Rectangle(Point.Empty, size),
            .Pixels = Enumerable.Repeat(&H333333, size.Width * size.Height).ToArray()}
        Dim origin As New Point(347, 151)
        frame.Pixels((origin.Y + 7) * size.Width + origin.X + 6) = &HC08B59
        frame.Pixels((origin.Y + 8) * size.Width + origin.X + 8) = &H855320
        Label(frame, New Point(origin.X + 14, origin.Y + 443), "Puntos")
        Label(frame, New Point(origin.X + 55, origin.Y + 443), "habilidad")
        Label(frame, New Point(origin.X + 134, origin.Y + 40), "Defensa")
        check(MapNavigator.FindRouteSkillPanel(frame, origin).IsEmpty, "A single tab cannot identify the skill book")
        Label(frame, New Point(origin.X + 205, origin.Y + 40), "Apoyo")
        check(MapNavigator.FindRouteSkillPanel(frame, origin).Location = origin, "The V2 book requires native trim, footer and two tab names")
        Using game As New WaypointRecoveryChecks.Game()
            StartWalk(game)
            game.NpcFrame = frame
            game.Observe(Spawn, map:=Jina, age:=2000)
            game.Observe(Spawn, map:=Jina)
            game.Observe(Spawn, map:=Jina, capturedAt:=game.Clock)
            check(game.EscapeKeys = 0, "A stale or duplicate skill frame cannot authorize Escape")
            For i = 1 To 4
                game.Observe(Spawn, map:=Jina)
            Next
            check(game.EscapeKeys = 1 AndAlso game.EscapeReleases = 1 AndAlso game.Clicks = 0,
                  "The book over the map permits just one Escape while unchanged")
            game.MapPanel = Rectangle.Empty
            game.Observe(Spawn, map:=Jina)
            check(game.EscapeKeys = 1, "The first uncovered book image is insufficient")
            For i = 1 To 4
                game.Observe(Spawn, map:=Jina)
            Next
            check(game.EscapeKeys = 2 AndAlso game.EscapeReleases = 2 AndAlso game.Clicks = 0 AndAlso
                  game.Remaining.FirstOrDefault() = New Point(311, 820), "Two fresh uncovered book frames allow one more Escape and preserve the waypoint")
        End Using
    End Sub
End Module
