Imports System.Drawing
Imports TantraBot

Friend Module MandaraRoadChecks
    Private Const Owner As String = "xHOMEROx"
    Private ReadOnly Farm As New Point(331, 166)
    Private ReadOnly Panel As New Rectangle(510, 0, 514, 520)

    Friend Function RecordedRoute() As List(Of Point)
        Return New List(Of Point) From {
            New Point(507, 175), New Point(496, 174), New Point(483, 165), New Point(476, 155),
            New Point(473, 154), New Point(469, 154), New Point(465, 154), New Point(461, 155),
            New Point(439, 158), New Point(414, 158), New Point(393, 158), New Point(369, 160),
            New Point(350, 160), Farm}
    End Function

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim path As New ReturnMap With {.RoadOwner = Owner, .Route = RecordedRoute()}
        JinaRoadChecks.CheckRoadSharing(check, path, RespawnPlan.BuiltInMap, RespawnPlan.JinaMap, New Point(494, 190))
        Dim steering = FarmRoadSteering.ForRoute(Owner, RespawnPlan.BuiltInMap, path)
        check(steering IsNot Nothing, "The recorded Mandara road accepts the extra samples along the bend")
        If steering Is Nothing Then Return
        Dim detour = FarmRoadSteering.ForRoute(Owner, RespawnPlan.BuiltInMap, path)
        detour.SetLeg(New Point(439, 158), New Point(414, 158))
        Dim drift As New Point(427, 183)
        Dim rejoin = detour.Choose(drift, Panel, canExpose:=True)
        check(rejoin.HasValue AndAlso JinaCameraChecks.Landing(drift, rejoin.Value, 0).Y < drift.Y AndAlso
              detour.StepStatus.Contains("427 / 158"), "Mandara backtracks to the active road after a nearby drift")
        check(steering.Passed(New Point(472, 154), New Point(476, 155)) AndAlso
              Not steering.Passed(New Point(472, 175), New Point(476, 155)) AndAlso
              Not steering.Passed(New Point(330, 166), Farm),
              "Only an on-road crossing clears a Mandara bend, and the farm cannot be skipped")

        Dim totalBlocked = 0
        For Each start In {path.Route.First(), New Point(494, 190)}
            For Each degrees In {0, 55, 180, 270}
                For Each obstructed In {False, True}
                    totalBlocked += Walk(check, path, start, degrees, obstructed)
                Next
            Next
        Next
        check(totalBlocked > 0, "The Mandara simulations exercised recovery after a blocked click")
        CheckTownReturn(check, path)
        CheckAccountSettings(check, path)
    End Sub

    Private Sub CheckTownReturn(check As Action(Of Boolean, String), path As ReturnMap)
        Dim live = FarmRoadSteering.ForRoute(Owner, RespawnPlan.BuiltInMap, path)
        Dim start As New Point(492, 187), moved As New Point(489, 184)
        check(live.Choose(start, Panel).Equals(New Point(492, 245)), "The doubled Mandara camera probe clears the right map")
        live.Observe(start, moved)
        Dim correction = live.Choose(moved, Panel, canExpose:=True)
        check(correction.Equals(New Point(605, 273)) AndAlso Not live.Passed(moved, New Point(496, 174)),
              "The measured Mandara probe corrects toward the road before clearing the first turn")
        check(live.StepStatus.Contains("Rejoining the road"), "Mandara explains its correction toward the road")
        live.Observe(moved, New Point(489, 178))
        check(live.Passed(New Point(489, 172), New Point(496, 174)), "Rejoining at 489/172 continues to the next turn")

        ' At the first bend a wall cuts across a five-tile strip of the road.
        ' Reproject the actual click, including the variation in ground distance.
        For Each scale In {0.75, 1.0, 1.3}
            For degrees = 0 To 355 Step 5
                For Each origin In {path.Route.First(), New Point(494, 190), New Point(491, 192), New Point(489, 172)}
                    Dim road = FarmRoadSteering.ForRoute(Owner, RespawnPlan.BuiltInMap, path)
                    Dim current = origin
                    For i = 1 To 80
                        Dim aim = road.Choose(current, Panel, New Rectangle(429, 608, 170, 76), canExpose:=True)
                        If Not aim.HasValue Then Exit For
                        Dim landing = JinaCameraChecks.Landing(current, aim.Value, degrees * Math.PI / 180, scale)
                        If current.X >= 488 AndAlso landing.X <= 488 AndAlso current.X > landing.X Then
                            Dim crossing = current.Y + (landing.Y - current.Y) * (current.X - 488.0) / (current.X - landing.X)
                            If Math.Abs(crossing - 169) <= 2 Then landing = current
                        End If
                        road.Observe(current, landing)
                        current = landing
                        If current = Farm Then Exit For
                    Next
                    If current <> Farm Then
                        check(False, $"Mandara bend blocked from {origin} at {degrees} degrees, scale {scale}, last {current}")
                        Return
                    End If
                Next
            Next
        Next
        check(True, "Mandara clears the town wall from four starts at 72 rotations and three travel scales")
    End Sub

    Private Sub CheckAccountSettings(check As Action(Of Boolean, String), path As ReturnMap)
        Dim plan As New RespawnPlan With {.Route = path.Route, .MandaraRoadOwner = Owner}
        plan.OtherMaps(RespawnPlan.JinaMap) = New ReturnMap With {.RoadOwner = "Other"}
        Dim saved = System.Text.Json.JsonSerializer.Serialize(plan.Copy())
        Dim loaded = System.Text.Json.JsonSerializer.Deserialize(Of RespawnPlan)(saved)
        check(saved.Contains("""JinaRoadOwner""") AndAlso loaded.ForMap(RespawnPlan.BuiltInMap).RoadOwner = Owner AndAlso
              loaded.ForMap(RespawnPlan.JinaMap).RoadOwner = "Other", "Mandara and legacy Jina settings keep separate owners")
        For Each marker In {Owner, FarmRoadSteering.SharedRoad}
            plan.MandaraRoadOwner = marker
            For Each character In {Owner, "xBLASTx"}
                For Each position In {path.Route.First(), New Point(494, 190), New Point(492, 187), New Point(494, 200), New Point(494, 236)}
                    Dim state As New RespawnState
                    state.AwaitOrdinaryRespawn(character, 1000)
                    Dim first = state.Observe(plan, 1100, character, 90, False, position)
                    Dim repeated = state.Observe(plan, 1200, character, 90, False, position, capturedAt:=1100)
                    Dim second = state.Observe(plan, 1250, character, 90, False, position)
                    check(first = RespawnAction.None AndAlso repeated = RespawnAction.None AndAlso
                          second = If(position.Y = 236, RespawnAction.WaitForSavedSpawn, RespawnAction.StartRoute),
                          $"Mandara ({marker}) verifies two readings and limits the distance to the nearest breadcrumb for {character} at {position}")
                Next
            Next
        Next
        plan.MandaraRoadOwner = Nothing
        check(Not FarmRoadSteering.AtMandaraApproach(Owner, RespawnPlan.BuiltInMap, plan.ForMap(RespawnPlan.BuiltInMap), New Point(494, 190)),
              "An untagged Mandara route keeps its original spawn check")
    End Sub

    Private Function Walk(check As Action(Of Boolean, String), path As ReturnMap, start As Point,
                          degrees As Integer, obstructed As Boolean) As Integer
        Dim steering = FarmRoadSteering.ForRoute(Owner, RespawnPlan.BuiltInMap, path)
        Dim client As New Rectangle(Point.Empty, MapNavigator.GameSize)
        Dim current = start, blocked = 0, bent = False, turned = False
        Dim scenario = $"Mandara from {start} at {degrees} degrees, obstacle {obstructed}"
        For attempt = 1 To 80
            Dim aim = steering.Choose(current, Panel, canExpose:=True)
            If Not aim.HasValue OrElse Not client.Contains(aim.Value) Then Exit For
            Dim landing = JinaCameraChecks.Landing(current, aim.Value, degrees * Math.PI / 180)
            ' An NPC on the straight stretch blocks crossings through the center of the road.
            If obstructed AndAlso current.X > 412 AndAlso landing.X <= 412 Then
                Dim crossingY = current.Y + (landing.Y - current.Y) * (current.X - 412.0) / (current.X - landing.X)
                If Math.Abs(crossingY - 158) <= 1 Then
                    landing = current
                    blocked += 1
                End If
            End If
            steering.Observe(current, landing)
            current = landing
            If Math.Abs(current.X - 476) <= 6 AndAlso Math.Abs(current.Y - 155) <= 5 Then bent = True
            If bent AndAlso Math.Abs(current.X - 350) <= 6 AndAlso Math.Abs(current.Y - 160) <= 4 Then turned = True
            If current = Farm Then Exit For
        Next
        check(turned AndAlso current = Farm AndAlso
              Not steering.Choose(current, Panel, canExpose:=True).HasValue,
              $"{scenario} follows both turns and stops at 331/166 (last {current}, {blocked} blocked)")
        Return blocked
    End Function
End Module
