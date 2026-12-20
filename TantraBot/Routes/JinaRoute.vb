Imports MapPoint = System.Drawing.Point

Friend NotInheritable Class JinaRoute
    Friend Const MaxSpawnRadius As Integer = 25

    ' Paired light and dark strokes across the native JINA TOWN label, relative to the default map layout.
    Friend Shared ReadOnly Town As New PromptPattern With {
        .Area = New Rectangle(670, 363, 70, 17),
        .Light = {911, 843, 774, 566, 916, 637, 219, 709, 500, 222, 364, 644, 646, 296,
                  928, 511, 441, 513, 793, 654, 656, 797, 240, 593, 733, 525, 1014, 1015,
                  878, 878, 949, 1020, 882, 604, 325, 814, 466, 677, 397, 608, 610, 680,
                  1031, 334, 966, 478, 899, 689, 621, 342, 622, 763, 415, 345, 276, 837},
        .Dark = {912, 913, 775, 565, 986, 638, 218, 708, 501, 292, 363, 645, 645, 297,
                 927, 510, 442, 512, 863, 724, 655, 796, 170, 592, 734, 524, 1084, 1085,
                 877, 879, 879, 950, 812, 603, 324, 884, 465, 676, 398, 609, 609, 681,
                 1101, 335, 965, 477, 898, 690, 620, 341, 623, 693, 414, 346, 346, 836}}
    ' Independent native FARMING AREA and FERRY OF JINA text can remain visible when inventory covers JINA TOWN.
    Private Shared ReadOnly FarmingArea As New PromptPattern With {
        .Area = New Rectangle(562, 228, 96, 20),
        .Light = {482, 1346, 388, 1252, 870, 490, 1260, 1167, 688, 882, 1554, 1172,
                  1559, 410, 892, 702, 1090, 1475, 997, 1286, 424, 1098, 620, 1294,
                  1007, 913, 435, 1588, 1589, 1499, 1501, 448, 1026, 548, 1316, 1318,
                  647, 456, 650, 461, 750, 463, 1615, 1617, 756, 1333, 1432, 1338},
        .Dark = {481, 1347, 484, 1253, 774, 489, 1356, 1166, 689, 881, 1555, 1173,
                  1655, 314, 891, 701, 1089, 1476, 996, 1287, 328, 1002, 621, 1293,
                  1008, 912, 339, 1492, 1685, 1498, 1500, 352, 1025, 547, 1317, 1319,
                  551, 552, 746, 557, 749, 559, 1711, 1713, 755, 1332, 1433, 1339}}
    Private Shared ReadOnly Ferry As New PromptPattern With {
        .Area = New Rectangle(838, 310, 89, 19),
        .Light = {269, 271, 894, 1161, 896, 456, 990, 725, 815, 1172, 908, 287,
                  377, 734, 290, 292, 648, 1004, 472, 741, 653, 477, 568, 570,
                  1109, 1111, 490, 1026, 494, 319, 321, 596, 1397, 599, 955, 1402,
                  870, 337, 783, 873, 1231, 522, 878, 791, 348, 883, 1330, 1243},
        .Dark = {180, 182, 805, 1162, 985, 367, 991, 814, 814, 1173, 819, 198,
                  466, 733, 201, 203, 649, 1003, 473, 742, 742, 476, 569, 481,
                  1108, 1110, 401, 1027, 493, 408, 410, 597, 1486, 600, 956, 1491,
                  871, 426, 784, 874, 1230, 521, 877, 790, 259, 972, 1329, 1244}}

    Private Shared ReadOnly Recorded As MapPoint() = {
        New MapPoint(335, 821), New MapPoint(334, 821), New MapPoint(331, 821), New MapPoint(328, 821),
        New MapPoint(325, 821), New MapPoint(322, 821), New MapPoint(319, 820), New MapPoint(316, 820),
        New MapPoint(314, 820), New MapPoint(311, 820), New MapPoint(308, 819), New MapPoint(305, 819),
        New MapPoint(303, 819), New MapPoint(300, 819), New MapPoint(296, 819), New MapPoint(294, 819),
        New MapPoint(291, 818), New MapPoint(288, 818), New MapPoint(285, 818), New MapPoint(282, 818),
        New MapPoint(279, 818), New MapPoint(276, 818), New MapPoint(273, 818), New MapPoint(270, 818),
        New MapPoint(267, 818), New MapPoint(264, 818), New MapPoint(261, 818), New MapPoint(258, 818),
        New MapPoint(255, 818), New MapPoint(252, 818), New MapPoint(249, 818), New MapPoint(246, 818),
        New MapPoint(243, 818), New MapPoint(240, 818), New MapPoint(237, 818), New MapPoint(234, 818),
        New MapPoint(231, 818), New MapPoint(228, 818), New MapPoint(225, 818), New MapPoint(222, 818),
        New MapPoint(219, 817), New MapPoint(216, 817), New MapPoint(213, 817), New MapPoint(211, 817),
        New MapPoint(208, 817), New MapPoint(205, 817), New MapPoint(202, 816), New MapPoint(199, 817),
        New MapPoint(193, 819)}

    Friend Shared Function Create() As ReturnMap
        Return New ReturnMap With {.RoadOwner = FarmRoadSteering.SharedRoad, .Landmark = Town,
                                   .Route = Recorded.ToList(), .SpawnRadius = 4}
    End Function

    Friend Shared Function IsVisible(frame As GameTextReading) As Boolean
        Return Town.Matches(frame) OrElse (FarmingArea.Matches(frame) AndAlso Ferry.Matches(frame))
    End Function

End Class
