Imports MapPoint = System.Drawing.Point

Friend NotInheritable Class MandaraRoute
    ' The upper Mandara Village label remains visible when inventory overlaps the Tomb of Avatara label.
    Friend Shared ReadOnly Village As New PromptPattern With {
        .Area = New Rectangle(689, 76, 128, 18),
        .Light = {898, 1668, 520, 779, 1421, 1807, 274, 1812, 1943, 1306, 285, 1951, 1826, 805,
                  1320, 811, 430, 1840, 1716, 1207, 1848, 958, 1600, 839, 1227, 846, 1490, 598,
                  1111, 1500, 1887, 613, 999, 1643, 1006, 368, 1650, 758, 2039, 762},
        .Dark = {897, 1667, 519, 778, 1422, 1935, 275, 1684, 2071, 1307, 157, 2079, 1698, 677,
                 1319, 939, 431, 1712, 1715, 1206, 1720, 957, 1601, 840, 1355, 718, 1489, 597,
                 1112, 1501, 1759, 612, 1000, 1642, 1005, 240, 1651, 759, 2167, 634}}

    Private Shared ReadOnly Recorded As MapPoint() = {
        New MapPoint(507, 175), New MapPoint(502, 175), New MapPoint(498, 175), New MapPoint(496, 174),
        New MapPoint(493, 172), New MapPoint(490, 170), New MapPoint(488, 169), New MapPoint(485, 167),
        New MapPoint(483, 165), New MapPoint(481, 162), New MapPoint(479, 160), New MapPoint(478, 157),
        New MapPoint(476, 155), New MapPoint(473, 154), New MapPoint(469, 154), New MapPoint(465, 154),
        New MapPoint(461, 155), New MapPoint(458, 156), New MapPoint(455, 156), New MapPoint(450, 157),
        New MapPoint(447, 157), New MapPoint(443, 158), New MapPoint(439, 158), New MapPoint(435, 158),
        New MapPoint(431, 158), New MapPoint(427, 158), New MapPoint(423, 158), New MapPoint(418, 158),
        New MapPoint(414, 158), New MapPoint(410, 158), New MapPoint(405, 158), New MapPoint(401, 158),
        New MapPoint(397, 158), New MapPoint(393, 158), New MapPoint(388, 159), New MapPoint(385, 159),
        New MapPoint(381, 159), New MapPoint(377, 159), New MapPoint(373, 160), New MapPoint(369, 160),
        New MapPoint(365, 160), New MapPoint(361, 159), New MapPoint(357, 159), New MapPoint(353, 159),
        New MapPoint(350, 160), New MapPoint(347, 161), New MapPoint(343, 162), New MapPoint(340, 163),
        New MapPoint(337, 164), New MapPoint(334, 165), New MapPoint(331, 166)}

    Friend Shared Function Create() As ReturnMap
        Return New ReturnMap With {.RoadOwner = FarmRoadSteering.SharedRoad, .Landmark = Village,
                                   .Route = Recorded.ToList(), .SpawnRadius = ReturnMap.DefaultSpawnRadius}
    End Function
End Class
