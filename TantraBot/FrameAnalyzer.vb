Imports System.Drawing
Imports System.Text

Public Class FrameAnalyzer
    Private ReadOnly _ocr As IOcrService
    Private ReadOnly _nameMatcher As TemplateNameMatcher
    Private ReadOnly _hpHistory As New Queue(Of Integer)()
    Private ReadOnly _mpHistory As New Queue(Of Integer)()
    Private _ocrFailureStreak As Integer
    Private _lastChatOcrUtc As DateTime = DateTime.MinValue
    Private _lastNameOcrUtc As DateTime = DateTime.MinValue

    Public Sub New(ocr As IOcrService, nameMatcher As TemplateNameMatcher)
        _ocr = ocr
        _nameMatcher = nameMatcher
    End Sub

    Public Function Analyze(frame As Bitmap, regions As ResolvedRegions, config As AppConfig, knownMobNames As IEnumerable(Of String)) As FrameSnapshot
        Dim snapshot As New FrameSnapshot With {
            .TimestampUtc = DateTime.UtcNow,
            .RegionInfo = regions
        }

        snapshot.HpPercent = Smooth(_hpHistory, EstimateBarPercent(frame, regions.HpBarRect, AddressOf IsHpColor), config.Detection.HpMpSmoothingFrames)
        snapshot.MpPercent = Smooth(_mpHistory, EstimateBarPercent(frame, regions.MpBarRect, AddressOf IsMpColor), config.Detection.HpMpSmoothingFrames)
        snapshot.TargetHpPercent = EstimateBarPercent(frame, regions.TargetHpRect, AddressOf IsHpColor)

        snapshot.IsBlackScreen = IsMostlyBlack(frame, config.Detection.BlackScreenMinLuma)

        ' OCR on bars if enabled.
        If config.Detection.UseHpMpOcr Then
            Dim hpOcr As OcrResult = OcrRegion(frame, regions.HpBarRect)
            snapshot.HpOcrPercent = ParsePercent(hpOcr.Text)
            Dim mpOcr As OcrResult = OcrRegion(frame, regions.MpBarRect)
            snapshot.MpOcrPercent = ParsePercent(mpOcr.Text)

            If snapshot.HpOcrPercent >= 0 Then
                snapshot.HpPercent = CInt(Math.Round((snapshot.HpPercent * 0.6) + (snapshot.HpOcrPercent * 0.4)))
            End If
            If snapshot.MpOcrPercent >= 0 Then
                snapshot.MpPercent = CInt(Math.Round((snapshot.MpPercent * 0.6) + (snapshot.MpOcrPercent * 0.4)))
            End If
        End If

        Dim shouldDoNameOcr As Boolean = (DateTime.UtcNow - _lastNameOcrUtc).TotalMilliseconds >= config.Detection.OcrThrottleMs
        If shouldDoNameOcr AndAlso config.Detection.UseTargetOcr Then
            _lastNameOcrUtc = DateTime.UtcNow
            Dim targetNameOcr As OcrResult = OcrRegion(frame, regions.TargetNameRect)
            snapshot.TargetName = targetNameOcr.Text
            snapshot.TargetNameConfidence = targetNameOcr.Confidence

            If String.IsNullOrWhiteSpace(snapshot.TargetName) OrElse snapshot.TargetNameConfidence < config.Detection.OcrConfidenceThreshold Then
                If config.Detection.UseTargetTemplateFallback Then
                    Dim candidates As IEnumerable(Of String) = BuildCandidateNames(config, knownMobNames)
                    Using regionBmp As Bitmap = CloneRegion(frame, regions.TargetNameRect)
                        Dim fallback As OcrResult = _nameMatcher.Match(regionBmp, candidates, config.Detection.TemplateFallbackMinScore)
                        If fallback.Confidence > snapshot.TargetNameConfidence Then
                            snapshot.TargetName = fallback.Text
                            snapshot.TargetNameConfidence = fallback.Confidence
                        End If
                    End Using
                End If
            End If

            If String.IsNullOrWhiteSpace(snapshot.TargetName) Then
                _ocrFailureStreak += 1
            Else
                _ocrFailureStreak = 0
            End If
        End If

        Dim shouldDoChatOcr As Boolean = (DateTime.UtcNow - _lastChatOcrUtc).TotalMilliseconds >= config.Detection.OcrThrottleMs
        If shouldDoChatOcr AndAlso config.Detection.UseChatOcrConfirmation Then
            _lastChatOcrUtc = DateTime.UtcNow
            Dim chatOcr As OcrResult = OcrRegion(frame, regions.ChatRect)
            snapshot.ChatText = chatOcr.Text
            snapshot.GmOrWhisperDetected = DetectGmKeywords(chatOcr.Text, config.Alerts.GmWhisperKeywords)
        End If

        snapshot.OcrFailuresInRow = _ocrFailureStreak
        Return snapshot
    End Function

    Private Function BuildCandidateNames(config As AppConfig, knownMobNames As IEnumerable(Of String)) As IEnumerable(Of String)
        Dim names As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        If config.Targeting.BlacklistedNames IsNot Nothing Then
            For Each item As String In config.Targeting.BlacklistedNames
                If Not String.IsNullOrWhiteSpace(item) Then
                    names.Add(item.Trim())
                End If
            Next
        End If

        If config.Targeting.NeverAttackNames IsNot Nothing Then
            For Each item As String In config.Targeting.NeverAttackNames
                If Not String.IsNullOrWhiteSpace(item) Then
                    names.Add(item.Trim())
                End If
            Next
        End If

        If config.Targeting.SafeNpcNames IsNot Nothing Then
            For Each item As String In config.Targeting.SafeNpcNames
                If Not String.IsNullOrWhiteSpace(item) Then
                    names.Add(item.Trim())
                End If
            Next
        End If

        If knownMobNames IsNot Nothing Then
            For Each item As String In knownMobNames
                If Not String.IsNullOrWhiteSpace(item) Then
                    names.Add(item.Trim())
                End If
            Next
        End If

        Return names
    End Function

    Private Function DetectGmKeywords(chatText As String, keywords As IEnumerable(Of String)) As Boolean
        If String.IsNullOrWhiteSpace(chatText) OrElse keywords Is Nothing Then
            Return False
        End If

        For Each keyword As String In keywords
            Dim token As String = If(keyword, String.Empty).Trim()
            If token.Length = 0 Then
                Continue For
            End If

            If chatText.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0 Then
                Return True
            End If
        Next

        Return False
    End Function

    Private Function OcrRegion(frame As Bitmap, rect As Rectangle) As OcrResult
        Using regionBmp As Bitmap = CloneRegion(frame, rect)
            Return _ocr.Recognize(regionBmp)
        End Using
    End Function

    Private Function CloneRegion(frame As Bitmap, rect As Rectangle) As Bitmap
        Dim safeRect As Rectangle = rect
        safeRect.Intersect(New Rectangle(0, 0, frame.Width, frame.Height))
        If safeRect.Width <= 0 OrElse safeRect.Height <= 0 Then
            Return New Bitmap(2, 2)
        End If

        Return frame.Clone(safeRect, frame.PixelFormat)
    End Function

    Private Function ParsePercent(text As String) As Integer
        If String.IsNullOrWhiteSpace(text) Then
            Return -1
        End If

        Dim digits As New StringBuilder()
        For Each ch As Char In text
            If Char.IsDigit(ch) Then
                digits.Append(ch)
            End If
        Next

        Dim value As Integer
        If digits.Length = 0 OrElse Not Integer.TryParse(digits.ToString(), value) Then
            Return -1
        End If

        If value < 0 OrElse value > 100 Then
            Return -1
        End If

        Return value
    End Function

    Private Function Smooth(queue As Queue(Of Integer), value As Integer, frames As Integer) As Integer
        If value < 0 Then
            Return value
        End If

        queue.Enqueue(value)
        While queue.Count > Math.Max(1, frames)
            queue.Dequeue()
        End While

        Return CInt(Math.Round(queue.Average()))
    End Function

    Private Function EstimateBarPercent(frame As Bitmap, rect As Rectangle, predicate As Func(Of Color, Boolean)) As Integer
        Dim safeRect As Rectangle = rect
        safeRect.Intersect(New Rectangle(0, 0, frame.Width, frame.Height))
        If safeRect.Width <= 0 OrElse safeRect.Height <= 0 Then
            Return -1
        End If

        Dim filledColumns As Integer = 0

        For x As Integer = safeRect.Left To safeRect.Right - 1
            Dim matching As Integer = 0
            For y As Integer = safeRect.Top To safeRect.Bottom - 1
                If predicate(frame.GetPixel(x, y)) Then
                    matching += 1
                End If
            Next

            Dim ratio As Double = matching / CDbl(safeRect.Height)
            If ratio >= 0.35 Then
                filledColumns += 1
            End If
        Next

        Return CInt(Math.Round((filledColumns / CDbl(safeRect.Width)) * 100.0))
    End Function

    Private Function IsMostlyBlack(frame As Bitmap, minLuma As Integer) As Boolean
        Dim dark As Integer = 0
        Dim total As Integer = 0

        Dim stepX As Integer = Math.Max(1, frame.Width \ 48)
        Dim stepY As Integer = Math.Max(1, frame.Height \ 36)

        For y As Integer = 0 To frame.Height - 1 Step stepY
            For x As Integer = 0 To frame.Width - 1 Step stepX
                total += 1
                Dim c As Color = frame.GetPixel(x, y)
                Dim luma As Integer = CInt((c.R * 0.299) + (c.G * 0.587) + (c.B * 0.114))
                If luma <= minLuma Then
                    dark += 1
                End If
            Next
        Next

        If total = 0 Then
            Return False
        End If

        Return (dark / CDbl(total)) >= 0.95
    End Function

    Private Function IsHpColor(c As Color) As Boolean
        Return c.R > 120 AndAlso c.R > (c.G * 1.25) AndAlso c.R > (c.B * 1.25)
    End Function

    Private Function IsMpColor(c As Color) As Boolean
        Return c.B > 100 AndAlso c.B > (c.R * 1.2) AndAlso c.B > (c.G * 1.1)
    End Function
End Class
