Public Class WidgetInfo
    Public Property TargetName As String = "Choose a game"
    Public Property DeliveryMode As String = "BACKGROUND"
    Public Property Activity As String = "READY"
    Public Property ActiveKeyCount As Integer
    Public Property SentCount As Long
    Public Property Elapsed As TimeSpan
    Public Property Health As String = "OFF"
    Public Property Mana As String = "OFF"
    Public Property Breadcrumbs As String = ""
End Class
