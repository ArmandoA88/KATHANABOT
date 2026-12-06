Imports System.Drawing
Imports System.Linq

Public Class PixelTriggerRule
    Public Property Enabled As Boolean
    Public Property HasPoint As Boolean
    Public Property RelativeX As Double
    Public Property RelativeY As Double
    Public Property UsePixelCoordinates As Boolean
    Public Property PixelX As Integer
    Public Property PixelY As Integer
    Public Property Red As Integer
    Public Property Green As Integer
    Public Property Blue As Integer
    Public Property Tolerance As Integer = 45
    Public Property Key As String = "9"
    Public Property CooldownSeconds As Decimal = 2D

    Public Shared Function HealthDefault() As PixelTriggerRule
        Return New PixelTriggerRule With {.Red = 255, .Key = "9"}
    End Function

    Public Shared Function ManaDefault() As PixelTriggerRule
        Return New PixelTriggerRule With {.Blue = 255, .Key = "0"}
    End Function

    Public Sub Normalize(defaultRule As PixelTriggerRule)
        If PixelX < 0 OrElse PixelX > 8191 OrElse PixelY < 0 OrElse PixelY > 8191 Then
            If UsePixelCoordinates Then HasPoint = False
            PixelX = 0
            PixelY = 0
        End If
        If Not Double.IsFinite(RelativeX) OrElse Not Double.IsFinite(RelativeY) OrElse
            RelativeX < 0 OrElse RelativeX > 1 OrElse RelativeY < 0 OrElse RelativeY > 1 Then
            HasPoint = False
            RelativeX = 0
            RelativeY = 0
        End If
        If Red < 0 OrElse Red > 255 OrElse Green < 0 OrElse Green > 255 OrElse Blue < 0 OrElse Blue > 255 Then
            Red = defaultRule.Red
            Green = defaultRule.Green
            Blue = defaultRule.Blue
            HasPoint = False
        End If
        If Not KeyPresserSettings.SupportedKeys.Contains(Key) Then
            Key = defaultRule.Key
            Enabled = False
        End If
        If Tolerance < 0 OrElse Tolerance > 255 Then Tolerance = 45
        If CooldownSeconds < 0.1D OrElse CooldownSeconds > 86400D Then CooldownSeconds = 2D
    End Sub

    Public Function ReferenceColor() As Color
        Return Color.FromArgb(Red, Green, Blue)
    End Function

    Public Function TryResolvePoint(clientSize As Size, ByRef point As System.Drawing.Point) As Boolean
        point = System.Drawing.Point.Empty
        If clientSize.Width <= 0 OrElse clientSize.Height <= 0 Then Return False
        If UsePixelCoordinates Then
            If PixelX < 0 OrElse PixelY < 0 OrElse PixelX > 8191 OrElse PixelY > 8191 OrElse
                PixelX >= clientSize.Width OrElse PixelY >= clientSize.Height Then Return False
            point = New System.Drawing.Point(PixelX, PixelY)
        Else
            If Not Double.IsFinite(RelativeX) OrElse Not Double.IsFinite(RelativeY) OrElse
                RelativeX < 0 OrElse RelativeX > 1 OrElse RelativeY < 0 OrElse RelativeY > 1 Then Return False
            point = New System.Drawing.Point(CInt(Math.Round(RelativeX * (clientSize.Width - 1))),
                                             CInt(Math.Round(RelativeY * (clientSize.Height - 1))))
        End If
        Return True
    End Function
End Class

Public Class PixelTriggerState
    Private ReadOnly _rule As PixelTriggerRule
    Private _changedSamples As Integer
    Private _lastSent As Long?
    Private _cooldownSeconds As Decimal

    Public Sub New(rule As PixelTriggerRule)
        If rule Is Nothing Then Throw New ArgumentNullException(NameOf(rule))
        _rule = rule
        UpdateCooldown(rule.CooldownSeconds)
    End Sub

    Public ReadOnly Property ChangedSamples As Integer
        Get
            Return _changedSamples
        End Get
    End Property

    Public ReadOnly Property CooldownSeconds As Decimal
        Get
            Return _cooldownSeconds
        End Get
    End Property

    Public Sub UpdateCooldown(seconds As Decimal)
        If seconds < 0.1D OrElse seconds > 86400D Then
            Throw New ArgumentOutOfRangeException(NameOf(seconds), "Choose a cooldown from 0.1 to 86400 seconds.")
        End If
        ' Keep the last successful send and color confirmation while editing timing.
        _cooldownSeconds = seconds
    End Sub

    Public Shared Function ColorsMatch(actual As Color, expected As Color, tolerance As Integer) As Boolean
        Return Math.Abs(CInt(actual.R) - expected.R) <= tolerance AndAlso
            Math.Abs(CInt(actual.G) - expected.G) <= tolerance AndAlso
            Math.Abs(CInt(actual.B) - expected.B) <= tolerance
    End Function

    Public Function Evaluate(sample As Color?, nowMilliseconds As Long) As Boolean
        If Not _rule.Enabled OrElse Not _rule.HasPoint OrElse Not sample.HasValue Then
            ResetConfirmation()
            Return False
        End If
        If ColorsMatch(sample.Value, _rule.ReferenceColor(), _rule.Tolerance) Then
            ResetConfirmation()
            Return False
        End If
        _changedSamples = Math.Min(3, _changedSamples + 1)
        Return _changedSamples = 3 AndAlso
            (Not _lastSent.HasValue OrElse nowMilliseconds - _lastSent.Value >= CLng(_cooldownSeconds * 1000D))
    End Function

    Public Sub RecordSent(nowMilliseconds As Long)
        _lastSent = nowMilliseconds
    End Sub

    Public Sub ResetConfirmation()
        _changedSamples = 0
    End Sub
End Class
