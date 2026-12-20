Imports System.Drawing
Imports System.Linq

Public Class BarCalibration
    Public Const SampleCount As Integer = 100
    Public Property StartX As Integer
    Public Property StartY As Integer
    Public Property EndX As Integer
    Public Property EndY As Integer
    Public Property FullColors As Integer()
    ' Present on rectangular selections. Older profiles store a directed line and its full-color samples.
    Public Property SampleY As Integer?
    Public Property FillArgb As Integer
    Public Property AlternateFillArgb As Integer?
    Public Property StartBelow As Integer = 40
    Public Property RecoverTo As Integer = 65
    Public Property ReserveBelow As Integer
    Public Property OffensiveKeys As String() = Array.Empty(Of String)()

    Public Function Copy() As BarCalibration
        Dim result = DirectCast(MemberwiseClone(), BarCalibration)
        result.FullColors = FullColors?.ToArray()
        result.OffensiveKeys = If(OffensiveKeys, Array.Empty(Of String)()).ToArray()
        Return result
    End Function

    Public Function Fits(size As Size) As Boolean
        Dim bounds As New Rectangle(Drawing.Point.Empty, size)
        If SampleY.HasValue Then
            Return bounds.Contains(StartX, StartY) AndAlso bounds.Contains(EndX, EndY) AndAlso
                EndX - CLng(StartX) >= 2 AndAlso SampleY.Value >= StartY AndAlso SampleY.Value <= EndY
        End If
        Return bounds.Contains(StartX, StartY) AndAlso bounds.Contains(EndX, EndY) AndAlso
            Math.Max(Math.Abs(CLng(EndX) - StartX), Math.Abs(CLng(EndY) - StartY)) >= 2 AndAlso FullColors?.Length = SampleCount
    End Function

    Public Function PointAt(index As Integer) As Drawing.Point
        If SampleY.HasValue Then
            Return New Drawing.Point(StartX + CInt(Math.Floor((index + 0.5) * (EndX - StartX + 1) / SampleCount)), SampleY.Value)
        End If
        Dim fraction = (index + 0.5) / SampleCount
        Return New Drawing.Point(CInt(Math.Round(StartX + (EndX - StartX) * fraction)),
                                 CInt(Math.Round(StartY + (EndY - StartY) * fraction)))
    End Function

    Friend Function MatchesSample(index As Integer, actual As Color, tolerance As Integer) As Boolean
        Dim reference = Color.FromArgb(If(SampleY.HasValue, FillArgb, FullColors(index)))
        If SampleY.HasValue AndAlso AlternateFillArgb.HasValue Then
            ' The two native HUD shades each vary by one level per channel.
            ' The unfilled section is black even at the loosest user tolerance.
            If (actual.ToArgb() And &HFFFFFF) = 0 Then Return False
            If PixelTriggerState.ColorsMatch(actual, Color.FromArgb(AlternateFillArgb.Value), 1) Then Return True
            tolerance = Math.Max(1, tolerance)
        End If
        Return PixelTriggerState.ColorsMatch(actual, reference, tolerance)
    End Function

    Public Function Estimate(samples As Color?(), offset As Integer, tolerance As Integer) As Integer?
        If SampleY.HasValue Then
            Dim count As Integer
            For i = offset To offset + SampleCount - 1
                If Not samples(i).HasValue Then Return Nothing
                If MatchesSample(i - offset, samples(i).Value, tolerance) Then count += 1
            Next
            Return count
        End If
        ' Fit one filled section followed by one empty section. Isolated text or
        ' highlights should not move the estimated edge across the entire bar.
        Dim matches(SampleCount - 1) As Boolean
        Dim errors As Integer
        For i = 0 To SampleCount - 1
            If Not samples(offset + i).HasValue Then Return Nothing
            matches(i) = MatchesSample(i, samples(offset + i).Value, tolerance)
            If matches(i) Then errors += 1
        Next
        Dim bestErrors = errors, percent = 0
        For i = 0 To SampleCount - 1
            errors += If(matches(i), -1, 1)
            If errors < bestErrors Then
                bestErrors = errors
                percent = i + 1
            End If
        Next
        If bestErrors > 15 Then Return Nothing
        Return percent
    End Function
End Class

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
    Public Property Bar As BarCalibration
    Public Property Icon As BuffIcon

    Public Function NeedsSample() As Boolean
        Return Enabled OrElse Bar IsNot Nothing
    End Function

    Public Shared Function HealthDefault() As PixelTriggerRule
        Return New PixelTriggerRule With {.Red = 255, .Key = "9"}
    End Function

    Public Shared Function CriticalDefault() As PixelTriggerRule
        Return New PixelTriggerRule With {.Red = 255, .Key = "8"}
    End Function

    Public Shared Function ManaDefault() As PixelTriggerRule
        Return New PixelTriggerRule With {.Blue = 255, .Key = "0"}
    End Function

    Public Sub Normalize(defaultRule As PixelTriggerRule)
        If Bar IsNot Nothing Then
            Bar.StartBelow = Math.Clamp(Bar.StartBelow, 1, 100)
            Bar.RecoverTo = Math.Clamp(Bar.RecoverTo, Bar.StartBelow, 100)
            Bar.ReserveBelow = Math.Clamp(Bar.ReserveBelow, 0, 100)
            Bar.OffensiveKeys = KeyPresserSettings.SupportedKeys.Intersect(If(Bar.OffensiveKeys, Array.Empty(Of String)())).ToArray()
            If Not Bar.Fits(New Size(8192, 8192)) Then
                Bar = Nothing
                Enabled = False
                HasPoint = False
            End If
        End If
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
        If Icon IsNot Nothing Then
            If Not Icon.Fits(clientSize) Then Return False
            point = Icon.SamplePoint(4)
            Return True
        End If
        If Bar IsNot Nothing Then
            If Not Bar.Fits(clientSize) Then Return False
            point = Bar.PointAt(0)
            Return True
        End If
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
    Private _rule As PixelTriggerRule
    Private _changedSamples As Integer
    Private _lastSent As Long?
    Private _cooldownSeconds As Decimal
    Private _recovering As Boolean

    Public Sub New(rule As PixelTriggerRule)
        Configure(rule)
    End Sub

    Public Sub Configure(rule As PixelTriggerRule)
        If rule Is Nothing Then Throw New ArgumentNullException(NameOf(rule))
        _rule = rule
        UpdateCooldown(rule.CooldownSeconds)
        _recovering = False
        ResetConfirmation()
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

    Public Function EvaluatePercent(percent As Integer?, now As Long) As Boolean
        If Not _rule.Enabled OrElse Not percent.HasValue Then
            ResetConfirmation()
            Return False
        End If
        If percent.Value >= _rule.Bar.RecoverTo Then _recovering = False
        If Not _recovering AndAlso percent.Value >= _rule.Bar.StartBelow Then
            ResetConfirmation()
            Return False
        End If
        _changedSamples = Math.Min(3, _changedSamples + 1)
        If _changedSamples < 3 Then Return False
        _recovering = True
        Return Not _lastSent.HasValue OrElse now - _lastSent.Value >= CLng(_cooldownSeconds * 1000D)
    End Function

    Public Sub ResetConfirmation()
        _changedSamples = 0
    End Sub
End Class
