Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module FarmAlternativeChecks
    Private Const Members As BindingFlags = BindingFlags.NonPublic Or BindingFlags.Instance
    Private Const Town As String = RespawnPlan.BuiltInMap
    Private ReadOnly Spawn As New Point(100, 100)
    Private ReadOnly Farm As New Point(160, 100)

    Private Function Walk(y As Integer) As List(Of Point)
        Return New List(Of Point) From {Spawn, New Point(120, y), New Point(140, y), Farm}
    End Function

    Private Function Rejected(action As Action) As Boolean
        Try
            action()
            Return False
        Catch ex As InvalidDataException
            Return True
        End Try
    End Function

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim folder = Path.Combine(Path.GetTempPath(), "farm-alternatives-" & Guid.NewGuid().ToString("N"))
        Try
            Dim library As New FarmRouteStore.SharedRoutes(folder)
            Dim writer As New FarmRouteStore(Path.Combine(folder, "return-7.json"))
            Dim primary As New ReturnMap With {.Route = Walk(100)}
            library.Save(writer, Town, primary)
            Dim second = Walk(110), third = Walk(90)
            second(3) = New Point(159, 102)
            library.SaveAlternative(Town, 2, second)
            library.SaveAlternative(Town, 3, third)
            Dim otherTab As New FarmRouteStore.SharedRoutes(folder)
            Dim local = otherTab.Read(Town)
            local.ResumeHp = 85
            Dim saved = otherTab.ReadAlternative(Town, local, 2)
            check(saved IsNot Nothing AndAlso saved.ResumeHp.Equals(85) AndAlso saved.Route.Last() = Farm AndAlso
                saved.Route(1) = second(1) AndAlso saved.PrimaryRoute Is local AndAlso local.Route.SequenceEqual(primary.Route),
                "A second character sees the alternate path, its own settings, the original farm center and the untouched primary")
            check(otherTab.ReadAlternative(Town, local, 3).Route.SequenceEqual(third), "A third path persists independently")
            Dim wrongFarm = Walk(108)
            wrongFarm(3) = New Point(160, 108)
            check(Rejected(Sub() library.SaveAlternative(Town, 1, third)) AndAlso
                Rejected(Sub() library.SaveAlternative(Town, 2, wrongFarm)) AndAlso
                Rejected(Sub() library.SaveAlternative(Town, 2, New List(Of Point) From {Spawn, Farm})) AndAlso
                Rejected(Sub() library.SaveAlternative(ShambalaRoute.MapName, 2, third)) AndAlso
                Rejected(Sub() library.SaveAlternative(Town, 2, third)), "Cannot replace primary, change farms, cross a gap, override a portal or duplicate another alternative")
            Dim clone = primary.Copy()
            clone.Route = Walk(102)
            check(library.ReadAlternative(Town, clone, 2) Is Nothing, "Editing primary geometry invalidates old alternatives")
            CheckSwitch(check, folder)
            library.RemoveAlternative(Town, 2)
            check(otherTab.ReadAlternative(Town, local, 2) Is Nothing AndAlso otherTab.ReadAlternative(Town, local, 3) IsNot Nothing,
                "Removal is visible across tabs and leaves the other alternate intact")
            Using game As New WaypointRecoveryChecks.Game(sharedFolder:=folder)
                game.Nav.RestoreReturnCheckpoint(game.ActiveCharacter, game.ActiveCharacter)
                check(Not game.Nav.WaitingForWaypoint AndAlso Not game.Nav.ReturningToFarm, "A removed alternative checkpoint never selects a primary waypoint by index")
            End Using
            File.WriteAllText(Path.Combine(folder, "routes", "shared", $"alternative-3-{Town}.json"), "{bad")
            check(otherTab.ReadAlternative(Town, local, 3) Is Nothing AndAlso otherTab.Read(Town).HasRoute(Town), "Corrupt secondary data cannot block the primary")
        Finally
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        End Try
    End Sub

    Private Sub CheckSwitch(check As Action(Of Boolean, String), folder As String)
        Dim pending As Point
        Using game As New WaypointRecoveryChecks.Game(sharedFolder:=folder)
            UiTheme.Apply(game.Nav)
            Dim editor = game.Nav.Controls.OfType(Of FlowLayoutPanel)().Single()
            For Each caption In {"Save alternative", "Route report"}
                Dim row = editor.Controls.OfType(Of FlowLayoutPanel)().Single(Function(panel) panel.Controls.Cast(Of Control)().Any(Function(c) c.Text = caption))
                Dim width = row.Controls.Cast(Of Control)().Sum(Function(c) If(c.AutoSize, c.PreferredSize.Width, c.Width) + c.Margin.Horizontal)
                check(width <= game.Nav.LogicalToDeviceUnits(690), $"{caption} row fits in the farm editor ({width}px)")
            Next
            game.TrackCoordinates = True
            game.State.AwaitOrdinaryRespawn(game.ActiveCharacter, game.Clock)
            game.Observe(Spawn)
            game.Observe(Spawn)
            Dim watch = DirectCast(GetType(MapNavigator).GetField("_farmProgress", Members).GetValue(game.Nav), FarmProgress)
            watch.Reset()
            Dim start = game.Clock - 40001
            watch.Check(game.Remaining.First(), game.Remaining.Length, start, Spawn, start)
            game.Observe(Spawn)
            check(game.State.ActiveRoute.AlternativeSlot = 1, "A single 40-second stall frame cannot switch paths")
            game.Observe(Spawn)
            check(game.State.ActiveRoute.AlternativeSlot = 2 AndAlso game.Remaining.First().Y > 100 AndAlso game.Clicks = 0 AndAlso
                watch.StalledSeconds >= 40 AndAlso game.Plan.Route.SequenceEqual(Walk(100)),
                "Two matching live readings switch to the next path without clicking, replacing the primary or resetting the stall deadline")
            Dim checkpoint = ReturnCheckpoint.Load(ReturnCheckpoint.FileFor(folder, 3))
            check(checkpoint.AlternativeSlot = 2 AndAlso checkpoint.MatchesRoute(game.State.ActiveRoute), "Checkpoint identifies the active alternative")
            pending = game.Remaining.First()
        End Using
        Using updated As New WaypointRecoveryChecks.Game(sharedFolder:=folder)
            check(updated.Restore(pending) AndAlso updated.Nav.WaitingForWaypoint AndAlso updated.State.ActiveRoute.AlternativeSlot = 2,
                "A legacy update handoff honors a matching alternative checkpoint and still waits for verification")
        End Using
        Using resumed As New WaypointRecoveryChecks.Game(sharedFolder:=folder)
            resumed.Nav.RestoreReturnCheckpoint(resumed.ActiveCharacter, resumed.ActiveCharacter)
            check(resumed.Nav.WaitingForWaypoint AndAlso resumed.State.ActiveRoute.AlternativeSlot = 2,
                "Reconnect waits for new map evidence on the saved alternative")
        End Using
    End Sub
End Module
