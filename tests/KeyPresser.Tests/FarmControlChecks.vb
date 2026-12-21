Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports TantraBot

Friend Module FarmControlChecks
    Private Const Members As BindingFlags = BindingFlags.NonPublic Or BindingFlags.Instance
    Private Const Town As String = RespawnPlan.BuiltInMap
    Private ReadOnly Spawn As New Point(100, 100)
    Private ReadOnly Midpoint As New Point(120, 100)
    Private ReadOnly Finish As New Point(140, 100)

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim fast As New FarmPace(), slow As New FarmPace()
        check(fast.MinimumMs = 900 AndAlso fast.SettleMs = 500, "Unmeasured movement starts at the conservative timing")
        For i = 1 To 10
            fast.Frame(i * 100)
            slow.Frame(i * 450)
        Next
        fast.Landed(10, 1100)
        slow.Landed(10, 2600)
        fast.Sent(12)
        slow.Sent(12)
        check(fast.MinimumMs < slow.MinimumMs AndAlso fast.SettleMs < slow.SettleMs AndAlso
              fast.MinimumMs >= 650 AndAlso slow.MinimumMs <= 1650 AndAlso slow.NoMoveMs > slow.MinimumMs,
              "Recorded walks adapt to observed travel and capture cadence within bounds")
        Dim previous = fast.MinimumMs
        fast.Frame(1000)
        fast.Frame(700)
        fast.Landed(2, 1700)
        fast.Landed(10, 6000)
        check(fast.MinimumMs = previous, "Repeated frames, short steps and long interruptions cannot teach the wrong speed")
        Dim near As New Point(115, 100)
        check(MapNavigator.BeyondObstruction(near, Spawn, Midpoint, Finish, Town).Equals(New Point(126, 100)),
              "A blocked straight waypoint can be approached by aiming six units beyond it")
        check(Not MapNavigator.BeyondObstruction(near, Spawn, Midpoint, New Point(120, 120), Town).HasValue AndAlso
              Not MapNavigator.BeyondObstruction(Spawn, Spawn, Midpoint, Finish, Town).HasValue AndAlso
              Not MapNavigator.BeyondObstruction(near, Spawn, Midpoint, Nothing, Town).HasValue,
              "Recovery cannot cut corners, skip distant points or overshoot the farm")
        CheckHistory(check)
        CheckRestart(check)
    End Sub

    Private Sub CheckHistory(check As Action(Of Boolean, String))
        Dim folder = Directory.CreateTempSubdirectory("farm-scale-")
        Try
            Dim route As New ReturnMap With {.Route = {Spawn, Midpoint, Finish}.ToList()}
            Dim cache As New FarmCameraHistory(folder.FullName, "ScoutOne", Town, route)
            cache.RecordSuccess(0, 1.1, 1)
            check(Not cache.VerifiedScale(0, 1).HasValue, "An unconfirmed camera measurement is discarded")
            cache.RecordSuccess(0, 1.1, 4)
            Dim loaded As New FarmCameraHistory(folder.FullName, "ScoutOne", Town, route)
            check(loaded.VerifiedScale(Math.Tau - 0.05, 1).Equals(1.1) AndAlso
                  Not loaded.VerifiedScale(Math.PI / 2, 1).HasValue AndAlso Not loaded.VerifiedScale(0, 0.6).HasValue,
                  "A fresh matching observation can use the saved scale across north but rejects camera turns and zoom changes")
            Dim other As New FarmCameraHistory(folder.FullName, "ScoutTwo", Town, route)
            route.Route(1) = New Point(121, 102)
            Dim edited As New FarmCameraHistory(folder.FullName, "ScoutOne", Town, route)
            check(Not other.VerifiedScale(0, 1).HasValue AndAlso Not edited.VerifiedScale(0, 1).HasValue,
                  "A different character or edited route cannot inherit a scale")
        Finally
            folder.Delete(True)
        End Try
    End Sub

    Private Sub CheckRestart(check As Action(Of Boolean, String))
        Using game As New WaypointRecoveryChecks.Game() With {.TrackCoordinates = True}
            game.Plan.Route = {Spawn, Midpoint, Finish}.ToList()
            game.State.AwaitOrdinaryRespawn(game.ActiveCharacter, game.Clock)
            game.Observe(Spawn)
            game.Observe(Spawn)
            Dim watch = DirectCast(GetType(MapNavigator).GetField("_farmProgress", Members).GetValue(game.Nav), FarmProgress)
            watch.Reset()
            Dim start = game.Clock - 60001
            watch.Check(game.Remaining.First(), game.Remaining.Length, start, Spawn, start)
            GetType(MapNavigator).GetField("_stillSince", Members).SetValue(game.Nav, start)
            game.Observe(Spawn)
            check(game.Nav.RecoveryNotice.Contains("1/2") AndAlso game.Clicks = 0, "A minute-long stall requires two fresh readings before restarting")
            game.Observe(Spawn)
            check(game.Nav.RecoveryNotice.Contains("Rejoining") AndAlso game.Clicks = 0 AndAlso watch.StalledSeconds >= 60,
                  "Restarting from the nearest breadcrumb preserves the original timeout")
            watch.Retarget(Finish, 1)
            check(watch.Check(Finish, 1, start + 120000, Spawn, start + 120000) = 120,
                  "A new target without verified progress cannot postpone the pause")
        End Using
    End Sub
End Module
