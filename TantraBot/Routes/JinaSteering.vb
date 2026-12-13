Imports MapPoint = System.Drawing.Point

Friend NotInheritable Class JinaSteering
    Inherits WestboundSteering

    Private Const CenterY As Integer = 818

    Private Sub New(character As String, path As ReturnMap)
        MyBase.New(character, RespawnPlan.JinaMap, path, townTolerance:=13, lateralLimit:=4)
    End Sub

    Friend Shared Function Create(character As String, path As ReturnMap) As FarmRoadSteering
        If path.Route.First() <> New MapPoint(335, 821) OrElse path.Route.Last() <> New MapPoint(193, 819) OrElse
            path.Route.Any(Function(p) Math.Abs(p.Y - CenterY) > 3) OrElse Not IsWestbound(path) Then Return Nothing
        Return New JinaSteering(character, path)
    End Function

    Protected Overrides Function RoadY(x As Integer) As Integer
        Return CenterY
    End Function

    Protected Overrides Function LaneWidth(x As Integer) As Integer
        ' Keep detours narrow on the bridge.
        Return If(x >= 221 AndAlso x <= 266, 2, MyBase.LaneWidth(x))
    End Function

    Protected Overrides Function TownProbe(deviation As Integer) As MapPoint?
        If deviation >= 11 Then Return New MapPoint(499, 293)
        Return Nothing
    End Function
End Class
