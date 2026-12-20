Imports System.Drawing
Imports System.IO
Imports TantraBot

Friend Module RoadRecoveryChecks
    Private ReadOnly Start As New Point(288, 818)
    Private ReadOnly Blocked As New Point(280, 818)
    Private ReadOnly Goal As New Point(264, 818)

    Private Function AtWall(Optional folder As String = Nothing, Optional character As String = "ScoutOne",
                            Optional path As ReturnMap = Nothing) As FarmRoadSteering
        Dim steering = FarmRoadSteering.ForRoute(character, RespawnPlan.JinaMap, If(path, JinaRoute.Create()))
        steering.UseSharedDetours(folder)
        steering.SetLeg(Start, Goal)
        steering.Choose(Start, Rectangle.Empty)
        steering.Observe(Start, Blocked)
        steering.Choose(Blocked, Rectangle.Empty)
        steering.Observe(Blocked, Blocked)
        Return steering
    End Function

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim walk = AtWall()
        walk.ApplyRecoveryStage(5, Blocked)
        Dim alternate = walk.Choose(Blocked, Rectangle.Empty).Value
        Dim via = JinaCameraChecks.Landing(Blocked, alternate, 0)
        check(via.Y <> Blocked.Y AndAlso via.X < Blocked.X, "A stalled road takes a different angle after five seconds")
        walk.Observe(Blocked, via)
        walk.Choose(via, Rectangle.Empty)
        walk.Observe(via, Blocked)
        Dim correction = walk.Choose(Blocked, Rectangle.Empty)
        check(Not walk.MadeProgress AndAlso walk.StepStatus.Contains("Repeated route positions") AndAlso
              correction.HasValue AndAlso correction.Value <> alternate, "A-B-A oscillation cannot clear recovery or reuse the same angle")

        walk = AtWall()
        walk.ApplyRecoveryStage(10, Blocked)
        Dim back = walk.Choose(Blocked, Rectangle.Empty).Value
        check(JinaCameraChecks.Landing(Blocked, back, 0).X > Blocked.X, "At ten seconds the character backs out diagonally")
        walk.Observe(Blocked, Blocked)
        walk.ApplyRecoveryStage(20, Blocked)
        Dim probe = walk.Choose(Blocked, Rectangle.Empty).Value
        check(walk.StepStatus.Contains("camera") AndAlso walk.StepStatus.Contains("retry 2"),
              "Recalibration retains unsuccessful steps and takes a short probe")
        Dim measured = JinaCameraChecks.Landing(Blocked, probe, 0)
        walk.Observe(Blocked, measured)
        walk.ApplyRecoveryStage(30, measured)
        Dim rejoin = walk.Choose(measured, Rectangle.Empty).Value
        Dim landing = JinaCameraChecks.Landing(measured, rejoin, 0)
        check(walk.StepStatus.Contains("another point") AndAlso landing.X >= Goal.X AndAlso landing.X <= Start.X AndAlso landing.Y = 818,
              "A second approach uses only an intermediate point on the current continuous leg")
        walk.Observe(measured, measured)
        walk.ApplyRecoveryStage(60, measured)
        Dim safe = walk.Choose(measured, Rectangle.Empty).Value
        check(walk.StepStatus.Contains("last safe") AndAlso JinaCameraChecks.Landing(measured, safe, 0).X > measured.X,
              "The sixty-second fallback retraces the last confirmed ground")
        Dim cover As New Rectangle(Point.Empty, MapNavigator.GameSize)
        check(Not walk.Choose(measured, Rectangle.Empty, cover, canExpose:=True).HasValue,
              "A covered last safe step never bypasses HUD protection")
        Dim portal = FarmRoadSteering.ForRoute("ScoutOne", ShambalaRoute.MapName, ShambalaRoute.Create())
        portal.SetLeg(ShambalaRoute.Entry, ShambalaRoute.Landing)
        portal.ApplyRecoveryStage(60, ShambalaRoute.Entry)
        check(Not portal.Choose(ShambalaRoute.Entry, Rectangle.Empty).HasValue, "Recovery never bridges a Shambala portal gap")
        CheckSharedDetours(check)
        CheckRetention(check)
    End Sub

    Private Sub CheckSharedDetours(check As Action(Of Boolean, String))
        Dim temp = Directory.CreateTempSubdirectory("MANCO-Detours-")
        Try
            Dim walk = AtWall(temp.FullName)
            walk.ApplyRecoveryStage(5, Blocked)
            Dim click = walk.Choose(Blocked, Rectangle.Empty).Value
            Dim via = JinaCameraChecks.Landing(Blocked, click, 0)
            walk.Observe(Blocked, via)
            walk.ApplyRecoveryStage(0, via)
            Dim nextStep = walk.Choose(via, Rectangle.Empty).Value
            walk.Observe(via, JinaCameraChecks.Landing(via, nextStep, 0))
            check(temp.GetFiles("*", SearchOption.AllDirectories).Length = 0, "A successful sidestep alone cannot change another character's route")
            walk.ConfirmArrival()
            Dim files = temp.GetFiles("detours-*.json", SearchOption.AllDirectories)
            check(files.Length = 1, "Only confirmed arrival saves a separate detour file")
            If files.Length <> 1 Then Return
            Dim other = AtWall(temp.FullName, "ScoutTwo")
            Dim cover As New Rectangle(Point.Empty, MapNavigator.GameSize)
            check(Not other.Choose(Blocked, Rectangle.Empty, notices:={cover}).HasValue,
                  "A learned bypass cannot authorize a click through a notice")
            other = AtWall(temp.FullName, "ScoutTwo")
            Dim learned = other.Choose(Blocked, Rectangle.Empty)
            check(learned.Equals(click) AndAlso other.StepStatus.Contains("verified detour"),
                  "A second character can reuse a proven bypass on the same obstructed leg")
            Dim changed = JinaRoute.Create()
            changed.Route(1) = New Point(changed.Route(1).X, 820)
            Dim edited = AtWall(temp.FullName, "ScoutTwo", changed)
            edited.Choose(Blocked, Rectangle.Empty)
            check(Not edited.StepStatus.Contains("verified detour"), "Changing the recorded path invalidates previous bypasses")
            other.Observe(Blocked, Blocked)
            Dim later = AtWall(temp.FullName)
            later.Choose(Blocked, Rectangle.Empty)
            check(Not later.StepStatus.Contains("verified detour"), "A failed shared detour is removed before the next walk")
            File.WriteAllText(files(0).FullName, "{")
            later = AtWall(temp.FullName)
            check(later.Choose(Blocked, Rectangle.Empty).HasValue, "A damaged detour file cannot prevent normal steering")
        Finally
            temp.Delete(recursive:=True)
        End Try
    End Sub

    Private Sub CheckRetention(check As Action(Of Boolean, String))
        Dim temp = Directory.CreateTempSubdirectory("MANCO-Detours-")
        Try
            Dim road = JinaRoute.Create().Route.ToArray()
            Dim store As New FarmRouteStore.RoadDetourStore(temp.FullName, RespawnPlan.JinaMap, road)
            Dim second As New FarmRouteStore.RoadDetourStore(temp.FullName, RespawnPlan.JinaMap, road)
            Dim hints = Enumerable.Range(1, 40).Select(Function(i) New RoadDetour With {
                .LegStart = i, .LegEnd = i+1, .Origin = road(i), .Via = road(i+1)}).ToArray()
            store.Update(hints.Take(39))
            second.Update(hints.Skip(39))
            Dim saved As New FarmRouteStore.RoadDetourStore(temp.FullName, RespawnPlan.JinaMap, road)
            check(saved.Known.Count = 32 AndAlso saved.Known.First().LegStart = 40 AndAlso
                saved.Known.Last().LegStart = 9 AndAlso saved.Known.All(Function(h) h.Expires > Date.UtcNow AndAlso h.Expires <= Date.UtcNow.AddDays(7)),
                "Parallel characters merge the most recent 32 detours with a seven-day expiration")
            Dim fileName = temp.GetFiles("detours-*.json", SearchOption.AllDirectories).Single().FullName
            Dim expired = saved.Known.First()
            expired.Expires = Date.UtcNow.AddMinutes(-1)
            File.WriteAllText(fileName, System.Text.Json.JsonSerializer.Serialize({expired}))
            Dim clean As New FarmRouteStore.RoadDetourStore(temp.FullName, RespawnPlan.JinaMap, road)
            check(clean.Known.Count = 0, "Expired detours cannot be replayed")
        Finally
            temp.Delete(recursive:=True)
        End Try
    End Sub
End Module
