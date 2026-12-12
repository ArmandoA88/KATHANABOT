Imports System.Drawing
Imports TantraBot

Friend Module WalkingWaypointChecks
    Friend Sub Run(check As Action(Of Boolean, String))
        Dim noisy = Enumerable.Range(0, 7).Select(Function(i) New Point(i * 4, i Mod 2)).ToList()
        Dim route As New ReturnMap With {.Route = noisy.ToList()}
        Dim walk = route.WalkingWaypoints()
        check(walk.SequenceEqual({noisy.First(), noisy.Last()}) AndAlso route.Route.SequenceEqual(noisy),
              "Playback ignores one-unit coordinate jitter while retaining the full recorded trail and both endpoints")

        Dim corner As New Point(8, 0), pause As New Point(8, 6)
        route.Route = {New Point(0, 0), New Point(4, 0), corner, New Point(8, 3), pause, pause, New Point(8, 2), corner}.ToList()
        check(route.WalkingWaypoints().SequenceEqual({New Point(0, 0), corner, pause, pause, corner}),
              "A deliberate turn, stopped sample, reversal and return to an earlier point stay in playback order")

        route.Route = {New Point(0, 0), New Point(4, 1), New Point(8, 2), New Point(12, 2),
                       New Point(16, 2), New Point(20, 1), New Point(24, 0)}.ToList()
        walk = route.WalkingWaypoints()
        Dim largestError As Double = 0
        For leg = 1 To walk.Count - 1
            Dim a = walk(leg - 1), b = walk(leg)
            For Each sample In route.Route.Where(Function(p) p.X >= a.X AndAlso p.X <= b.X)
                Dim cross = (sample.X - a.X) * (b.Y - a.Y) - (sample.Y - a.Y) * (b.X - a.X)
                largestError = Math.Max(largestError, Math.Abs(cross) / RespawnPlan.Distance(a, b))
            Next
        Next
        check(walk.Count > 2 AndAlso largestError <= 1, "A broad two-unit bend cannot be cut straight across")

        route.Route = {New Point(100, 100), New Point(129, 106)}.ToList()
        walk = route.WalkingWaypoints()
        check(walk.Count = 3 AndAlso walk(0) = route.Route(0) AndAlso walk.Last() = route.Route.Last() AndAlso
              walk.Zip(walk.Skip(1), Function(a, b) RespawnPlan.Distance(a, b)).All(Function(d) d <= 25) AndAlso route.Route.Count = 2,
              "A valid legacy leg longer than 25 is split only for playback")

        Dim gapFrom As New Point(104, 100), gapTo As New Point(135, 100)
        Dim trail = {New Point(100, 100), New Point(102, 100), gapFrom, gapTo, New Point(140, 100), New Point(144, 100)}.ToList()
        route.Route = trail
        check(Not route.HasRoute() AndAlso ReturnMap.ContainsManualGap(trail) AndAlso Not ReturnMap.IsManualGap(gapFrom, New Point(134, 100)),
              "An old route with an unexplained long jump stays invalid; a 30-unit leg keeps its legacy behavior")
        route.HasManualGaps = True
        check(route.HasRoute() AndAlso route.WalkingWaypoints().SequenceEqual({trail.First(), gapFrom, gapTo, trail.Last()}) AndAlso
              Not ReturnMap.OnWalkingLeg(gapFrom, gapTo, New Point(120, 100)),
              "A recorded gap retains both exact ends and cannot supply a midpoint or an in-leg restart position")
    End Sub
End Module
