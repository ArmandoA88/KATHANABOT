Imports MapPoint = System.Drawing.Point

' Only this exact pair of recorded walks uses the Ciudad Anu portal.
Friend NotInheritable Class ShambalaRoute
    Friend Const MapName As String = "Shambala"
    Friend Const LandingRadius As Integer = 20
    Friend Shared ReadOnly Spawn As New MapPoint(122, 512)
    Friend Shared ReadOnly Entry As New MapPoint(78, 513)
    Friend Shared ReadOnly Landing As New MapPoint(171, 369)
    Friend Shared ReadOnly Farm As New MapPoint(132, 325)

    ' Native strokes in the upper Shambala Dungeon Portal label, above
    ' the inventory and the teleport dialog. Relative to the right map dock.
    Private Shared ReadOnly Label As New PromptPattern With {
        .Area = New Rectangle(731, 18, 194, 20),
        .Light = {391, 3109, 978, 2340, 1373, 989, 3125, 1772, 2744, 807, 2170, 2172, 2758, 821,
            1794, 1021, 1995, 2580, 2584, 2781, 2009, 3175, 2209, 2988, 1633, 3189, 476, 1837,
            2619, 2039, 879, 2629, 497, 1664, 1086, 1089, 2838, 3036, 2657, 1107, 1500, 1891,
            1117, 1703, 3259, 1710, 1519, 1522, 1137, 1141, 2308, 1730, 1733, 1348, 3291, 3295},
        .Dark = {390, 2915, 784, 2339, 1374, 988, 2931, 1771, 2938, 808, 2169, 2366, 2757, 627,
            1795, 827, 1996, 2774, 2583, 2975, 2008, 2981, 2210, 2989, 1634, 2995, 670, 2031,
            2618, 1845, 878, 2628, 691, 1665, 1087, 1283, 3032, 3037, 2656, 913, 1499, 1890,
            923, 1704, 3258, 1709, 1520, 1523, 943, 947, 2309, 1729, 1734, 1349, 3097, 3101}}

    Private Shared ReadOnly Recorded As MapPoint() = {
            New MapPoint(122, 512), New MapPoint(121, 513), New MapPoint(120, 513), New MapPoint(119, 513),
            New MapPoint(119, 512), New MapPoint(117, 512), New MapPoint(115, 512), New MapPoint(114, 512),
            New MapPoint(112, 512), New MapPoint(111, 512), New MapPoint(109, 512), New MapPoint(106, 512),
            New MapPoint(104, 512), New MapPoint(103, 512), New MapPoint(102, 511), New MapPoint(101, 511),
            New MapPoint(100, 511), New MapPoint(99, 511), New MapPoint(98, 511), New MapPoint(97, 512),
            New MapPoint(96, 512), New MapPoint(94, 512), New MapPoint(93, 512), New MapPoint(93, 511),
            New MapPoint(92, 510), New MapPoint(91, 511), New MapPoint(89, 512), New MapPoint(89, 513),
            New MapPoint(87, 513), New MapPoint(86, 512), New MapPoint(85, 512), New MapPoint(84, 512),
            New MapPoint(84, 511), New MapPoint(83, 511), New MapPoint(82, 511), New MapPoint(81, 512),
            New MapPoint(80, 513), New MapPoint(79, 513), New MapPoint(78, 513), New MapPoint(171, 369),
            New MapPoint(170, 368), New MapPoint(169, 368), New MapPoint(169, 367), New MapPoint(168, 366),
            New MapPoint(167, 365), New MapPoint(165, 364), New MapPoint(165, 363), New MapPoint(164, 362),
            New MapPoint(164, 361), New MapPoint(164, 359), New MapPoint(163, 357), New MapPoint(163, 355),
            New MapPoint(163, 354), New MapPoint(163, 352), New MapPoint(162, 351), New MapPoint(162, 349),
            New MapPoint(162, 347), New MapPoint(161, 345), New MapPoint(160, 344), New MapPoint(160, 343),
            New MapPoint(159, 341), New MapPoint(158, 340), New MapPoint(158, 339), New MapPoint(157, 338),
            New MapPoint(155, 337), New MapPoint(154, 336), New MapPoint(153, 334), New MapPoint(151, 333),
            New MapPoint(150, 332), New MapPoint(149, 332), New MapPoint(148, 331), New MapPoint(146, 330),
            New MapPoint(145, 330), New MapPoint(144, 329), New MapPoint(142, 328), New MapPoint(142, 327),
            New MapPoint(141, 327), New MapPoint(140, 327), New MapPoint(139, 328), New MapPoint(138, 329),
            New MapPoint(136, 328), New MapPoint(135, 327), New MapPoint(134, 327), New MapPoint(132, 326),
            New MapPoint(132, 325)}

    ' Preserve the short bends on either side of the portal. Never smooth
    ' the discontinuity into a long walking step.
    Private Shared ReadOnly Checkpoints As Integer() = {0, 6, 11, 18, 24, 28, 34, 38, 39, 45, 50, 55, 59, 64, 68, 71, 75, 79, 84}

    Friend Shared Function Waypoints(Optional breadcrumbIndices As List(Of Integer) = Nothing) As List(Of MapPoint)
        breadcrumbIndices?.AddRange(Checkpoints)
        Return Checkpoints.Select(Function(i) Recorded(i)).ToList()
    End Function

    Friend Shared Function Create() As ReturnMap
        Return New ReturnMap With {.RoadOwner = FarmRoadSteering.SharedRoad, .Landmark = Label, .Route = Recorded.ToList(),
                                   .HasManualGaps = True, .SpawnRadius = ReturnMap.DefaultSpawnRadius}
    End Function

    Friend Shared Function IsRecorded(path As ReturnMap) As Boolean
        Return path IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(path.RoadOwner) AndAlso path.HasManualGaps AndAlso
            path.Route IsNot Nothing AndAlso path.Route.SequenceEqual(Recorded)
    End Function

    ' The menu can open at 82/511 on the final bend. This tolerance
    ' only applies when the actual free destination is visible.
    Friend Shared Function NearPortal(position As MapPoint) As Boolean
        Return RespawnPlan.Distance(position, Entry) <= 5
    End Function

    Friend Shared Function AtLanding(position As MapPoint) As Boolean
        Return RespawnPlan.Distance(position, Landing) <= LandingRadius
    End Function

    Private Sub New()
    End Sub
End Class
