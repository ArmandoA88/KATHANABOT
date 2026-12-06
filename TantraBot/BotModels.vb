Imports System.Drawing

Public Class ResolvedRegions
    Public Property ClientRect As Rectangle
    Public Property HpBarRect As Rectangle
    Public Property MpBarRect As Rectangle
    Public Property TargetNameRect As Rectangle
    Public Property TargetHpRect As Rectangle
    Public Property ChatRect As Rectangle
End Class

Public Class OcrResult
    Public Property Text As String = ""
    Public Property Confidence As Double
End Class

Public Class FrameSnapshot
    Public Property TimestampUtc As DateTime = DateTime.UtcNow
    Public Property HpPercent As Integer = -1
    Public Property MpPercent As Integer = -1
    Public Property HpOcrPercent As Integer = -1
    Public Property MpOcrPercent As Integer = -1
    Public Property TargetName As String = ""
    Public Property TargetNameConfidence As Double
    Public Property TargetHpPercent As Integer = -1
    Public Property ChatText As String = ""
    Public Property GmOrWhisperDetected As Boolean
    Public Property IsBlackScreen As Boolean
    Public Property OcrFailuresInRow As Integer
    Public Property RegionInfo As ResolvedRegions
End Class

Public Class ActionDecision
    Public Property KeyToPress As String = ""
    Public Property Reason As String = ""
End Class
