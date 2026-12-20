Imports System.Drawing
Imports TantraBot

Friend Module JinaRoadChecks
    Private Const Owner As String = "xBLASTx"
    Private Const Jina As String = RespawnPlan.JinaMap

    Friend Sub CheckRoadSharing(check As Action(Of Boolean, String), path As ReturnMap,
                                mapName As String, wrongMap As String, start As Point)
        Dim road = path.Copy()
        Dim panel As New Rectangle(510, 0, 514, 520)
        For Each marker In {path.RoadOwner, FarmRoadSteering.SharedRoad}
            road.RoadOwner = marker
            For Each invalid As String In {Nothing, "", " ", "bad name"}
                check(FarmRoadSteering.ForRoute(invalid, mapName, road) Is Nothing,
                      $"{mapName} ({marker}) rejects a missing or invalid live character")
            Next
            check(FarmRoadSteering.ForRoute("ScoutOne", wrongMap, road) Is Nothing,
                  $"{mapName} ({marker}) cannot steer on {wrongMap}")
            Dim first = FarmRoadSteering.ForRoute("ScoutOne", mapName, road)
            Dim second = FarmRoadSteering.ForRoute("ScoutTwo", mapName, road)
            check(first IsNot Nothing AndAlso second IsNot Nothing AndAlso first IsNot second AndAlso
                  first.Owner = "ScoutOne" AndAlso second.Owner = "ScoutTwo" AndAlso road.RoadOwner = marker,
                  $"{mapName} ({marker}) binds each walk to its live character without changing the saved road")
            If first Is Nothing OrElse second Is Nothing Then Continue For
            Dim probe = first.Choose(start, panel)
            first.Observe(start, start)
            Dim fresh = second.Choose(start, panel)
            check(probe.HasValue AndAlso fresh.HasValue AndAlso probe.Value = fresh.Value AndAlso
                  first.Recovering AndAlso Not second.Recovering,
                  $"{mapName} ({marker}) keeps one character's blocked click out of the other's walk")
        Next
        For Each untagged As String In {Nothing, "", " "}
            road.RoadOwner = untagged
            check(FarmRoadSteering.ForRoute("ScoutOne", mapName, road) Is Nothing,
                  $"An untagged {mapName} recording keeps standard navigation")
        Next
    End Sub

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim road As New ReturnMap With {.Route = New List(Of Point) From {
            New Point(335, 821), New Point(315, 818), New Point(295, 818), New Point(275, 818),
            New Point(255, 818), New Point(235, 818), New Point(215, 818), New Point(193, 819)}}
        check(FarmRoadSteering.ForRoute(Owner, Jina, road) Is Nothing, "Jina road steering requires explicit profile opt-in")
        road.RoadOwner = Owner
        CheckRoadSharing(check, road, Jina, RespawnPlan.BuiltInMap, New Point(319, 818))
        Dim steering = FarmRoadSteering.ForRoute(Owner, Jina, road)
        check(steering IsNot Nothing, "The verified westbound Jina route ends at 193/819")
        If steering Is Nothing Then Return
        Dim panel As New Rectangle(510, 0, 514, 520), current As New Point(319, 818)
        Dim forward As New Point(529, 553)
        Dim first = steering.Choose(current, panel)
        check(first.HasValue AndAlso first.Value.X < 510 AndAlso Not panel.Contains(first.Value),
              "A new Jina walk measures the camera with a short exposed click")
        check(steering.StepStatus.Contains("camera"), "Jina reports its initial camera measurement")
        steering.Observe(current, current)
        Dim retry = steering.Choose(current, panel)
        check(retry.HasValue AndAlso retry.Value <> first.Value AndAlso Not panel.Contains(retry.Value),
              "A blocked step chooses exposed ground away from the obstacle")
        check(steering.StepStatus.Contains("No movement") AndAlso steering.StepStatus.Contains("retry 1"),
              "A stationary character gets a reason and a retry count")
        Dim aside As New Point(317, 820)
        steering.Observe(current, aside)
        check(steering.Choose(aside, panel).HasValue, "A successful detour continues toward the farm")
        check(Not steering.StepStatus.Contains("retry"), "Progress clears the previous retry status")
        Dim beyond As New Point(313, 820)
        steering.Observe(aside, beyond)
        check(steering.Passed(beyond, road.Route(1)) AndAlso Not steering.Passed(current, road.Route(1)) AndAlso
              Not steering.Passed(New Point(313, 850), road.Route(1)), "Only a westbound in-corridor bypass clears an intermediate waypoint")
        check(steering.Choose(beyond, panel).HasValue AndAlso Not steering.Choose(New Point(313, 850), panel).HasValue,
              "The next leg remains walkable, but a distant coordinate cannot authorize a click")

        Dim stuck = FarmRoadSteering.ForRoute(Owner, Jina, road)
        Dim attempts As New List(Of Point)
        For i = 1 To 32
            Dim click = stuck.Choose(current, panel)
            If Not click.HasValue Then Continue For
            attempts.Add(click.Value)
            stuck.Observe(current, current)
        Next
        check(attempts.Count >= 28 AndAlso attempts.All(Function(p) Not panel.Contains(p)) AndAlso
              attempts.Skip(20).Distinct().Count() >= 5 AndAlso attempts.Any(Function(p) p.Y < 350),
              "Persistent obstructions get new sweeps, including backward steps, without touching the map")
        check(stuck.Choose(current, panel, canExpose:=True).HasValue AndAlso stuck.StepStatus.Contains($"retry {attempts.Count})"),
              "The status counts unsuccessful steps across changes of direction")
        Dim away As New Point(323, 818)
        stuck.Observe(current, away)
        check(stuck.Choose(away, panel, canExpose:=True).HasValue AndAlso stuck.StepStatus.Contains("Moved without progress"),
              "A detour away from the road goal is distinguished from staying still")

        Dim cover As New Rectangle(Point.Empty, MapNavigator.GameSize)
        check(Not stuck.Choose(away, cover).HasValue AndAlso stuck.StepStatus.Contains("map") AndAlso
              Not stuck.Choose(away, panel, cover).HasValue AndAlso stuck.StepStatus.Contains("HUD") AndAlso
              Not stuck.Choose(away, panel, notices:={cover}).HasValue AndAlso stuck.StepStatus.Contains("notice"),
              "Unusable ground names the panel blocking the available clicks")

        Dim hud As New Rectangle(510, 532, 170, 76)
        Dim clear = steering.Choose(current, panel, hud)
        check(clear.HasValue AndAlso Not hud.Contains(clear.Value) AndAlso Not panel.Contains(clear.Value),
              "A moved HUD leaves alternative ground available")
        For Each dock In {panel, New Rectangle(0, 0, 514, 520)}
            Dim correction = steering.Choose(New Point(193, 820), dock)
            check(correction.HasValue AndAlso Not dock.Contains(correction.Value), "A short Jina correction clears either map dock")
        Next
        Dim level = FarmRoadSteering.ForRoute(Owner, Jina, road)
        check(level.Choose(New Point(303, 818), panel).GetValueOrDefault() = forward, "The reference camera clears the expanded map")
        level.Observe(New Point(303, 818), New Point(295, 818))
        check(level.Choose(New Point(201, 818), panel).GetValueOrDefault() = New Point(548, 551) AndAlso
              Not level.Choose(New Point(193, 819), panel).HasValue, "The measured last stride stops exactly at 193/819")

        Dim live = FarmRoadSteering.ForRoute(Owner, Jina, road)
        Dim origin As New Point(332, 821), afterProbe As New Point(327, 820), advancing As New Point(322, 819)
        live.Choose(origin, panel)
        check(Not live.CanContinueMoving(origin, afterProbe, 800), "Wait for the first measurement to settle")
        live.Observe(origin, afterProbe)
        Dim rotated = live.Choose(afterProbe, panel)
        check(rotated.HasValue AndAlso rotated.Value.X < 410 AndAlso live.CanContinueMoving(afterProbe, advancing, 800),
              "The rotated spawn camera aims down-left and renews the run before it stops")
        check(Not live.CanContinueMoving(afterProbe, advancing, 200) AndAlso Not live.CanContinueMoving(afterProbe, New Point(322, 826), 800) AndAlso
              Not live.CanContinueMoving(New Point(204, 818), New Point(199, 818), 800),
              "Early, off-road and final steps cannot advance from a moving sample")

        road.Route.Insert(2, New Point(318, 818))
        check(FarmRoadSteering.ForRoute(Owner, Jina, road) Is Nothing, "A deliberate backtrack retains standard navigation")
        road.Route.RemoveAt(2)
        road.Route.RemoveAt(2)
        road.HasManualGaps = True
        check(FarmRoadSteering.ForRoute(Owner, Jina, road) Is Nothing, "A recorded gap cannot be bypassed by Jina steering")
        road.Route.Insert(2, New Point(295, 818))
        road.HasManualGaps = False
        road.Route(road.Route.Count - 1) = New Point(194, 819)
        check(FarmRoadSteering.ForRoute(Owner, Jina, road) Is Nothing, "A different Jina destination keeps its own route behavior")
    End Sub
End Module
