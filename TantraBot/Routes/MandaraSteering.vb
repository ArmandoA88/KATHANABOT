Imports MapPoint = System.Drawing.Point

Friend NotInheritable Class MandaraSteering
    Inherits WestboundSteering

    Private Shared ReadOnly Maiden As New MapPoint(494, 190)
    Private ReadOnly _route As MapPoint()

    Private Sub New(character As String, path As ReturnMap)
        MyBase.New(character, RespawnPlan.BuiltInMap, path, townTolerance:=20, lateralLimit:=6)
        _route = path.Route.ToArray()
        ConfigureScale(minimumScale:=1.0, probeLength:=4.0, probeTravel:=2.5)
    End Sub

    Friend Shared Function Create(character As String, path As ReturnMap) As FarmRoadSteering
        If path.Route.First() <> New MapPoint(507, 175) OrElse path.Route.Last() <> New MapPoint(331, 166) OrElse
            path.Route.Any(Function(p) p.Y < 150 OrElse p.Y > 180) OrElse Not IsWestbound(path) Then Return Nothing
        Return New MandaraSteering(character, path)
    End Function

    ' A confirmed spawn can be beside the Maiden, outside the original
    ' spawn circle. Limit this exception to the verified path.
    Friend Shared Function AtApproach(character As String, mapName As String, path As ReturnMap, p As MapPoint) As Boolean
        Return mapName = RespawnPlan.BuiltInMap AndAlso path IsNot Nothing AndAlso
            RespawnPlan.Distance(p, Maiden) <= Math.Min(4, path.SpawnRadius) AndAlso
            ForRoute(character, mapName, path) IsNot Nothing
    End Function

    Friend Overrides Function NearRoute(p As MapPoint) As Boolean
        ' Allow the first short probe beside the Maiden to measure the camera.
        Return RespawnPlan.Distance(p, Maiden) <= 10 OrElse MyBase.NearRoute(p)
    End Function

    Friend Overrides Function InTownApproach(p As MapPoint) As Boolean
        Return RespawnPlan.Distance(p, Maiden) <= 4 OrElse MyBase.InTownApproach(p)
    End Function

    Protected Overrides Function TownProbe(deviation As Integer) As MapPoint?
        Return New MapPoint(502, 321)
    End Function

    Protected Overrides Function RoadY(x As Integer) As Integer
        ' Keep every recorded sample through the bends, even when several
        ' of them have been collapsed into a single navigation waypoint.
        If x >= Spawn.X Then Return Spawn.Y
        For i = 1 To _route.Length - 1
            Dim a = _route(i - 1), b = _route(i)
            If x >= b.X Then Return CInt(a.Y + (b.Y - a.Y) * (a.X - x) / (a.X - b.X))
        Next
        Return Farm.Y
    End Function
End Class
