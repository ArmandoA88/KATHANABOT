Imports System.Drawing

Public Class RegionCalibrator
    Public Function ResolveRegions(frame As Bitmap, clientRect As Rectangle, config As AppConfig) As ResolvedRegions
        Dim regions As New ResolvedRegions With {
            .ClientRect = clientRect,
            .HpBarRect = ToPixelRect(config.Regions.HpBar, frame.Width, frame.Height),
            .MpBarRect = ToPixelRect(config.Regions.MpBar, frame.Width, frame.Height),
            .TargetNameRect = ToPixelRect(config.Regions.TargetName, frame.Width, frame.Height),
            .TargetHpRect = ToPixelRect(config.Regions.TargetHpBar, frame.Width, frame.Height),
            .ChatRect = ToPixelRect(config.Regions.Chat, frame.Width, frame.Height)
        }

        If config.Window.AutoDetectHudBars Then
            AutoTuneBarRegions(frame, regions)
        End If

        ClampRegions(regions, frame.Width, frame.Height)
        Return regions
    End Function

    Private Sub AutoTuneBarRegions(frame As Bitmap, regions As ResolvedRegions)
        Dim tlSearch As New Rectangle(0, 0, CInt(frame.Width * 0.45), CInt(frame.Height * 0.25))
        Dim hp As Rectangle = FindHorizontalBar(frame, tlSearch, AddressOf IsHpColor)
        If hp.Width > 20 Then
            regions.HpBarRect = InflateHeight(hp, 2)

            Dim mpSearch As New Rectangle(Math.Max(0, hp.Left - 20), hp.Bottom + 2, Math.Min(CInt(frame.Width * 0.45), hp.Width + 40), CInt(frame.Height * 0.15))
            Dim mp As Rectangle = FindHorizontalBar(frame, mpSearch, AddressOf IsMpColor)
            If mp.Width > 20 Then
                regions.MpBarRect = InflateHeight(mp, 2)
            End If
        End If

        Dim trSearch As New Rectangle(CInt(frame.Width * 0.5), 0, CInt(frame.Width * 0.48), CInt(frame.Height * 0.2))
        Dim targetHp As Rectangle = FindHorizontalBar(frame, trSearch, AddressOf IsHpColor)
        If targetHp.Width > 30 Then
            regions.TargetHpRect = InflateHeight(targetHp, 2)
            Dim nameTop As Integer = Math.Max(0, targetHp.Top - CInt(targetHp.Height * 2.5))
            Dim nameHeight As Integer = Math.Max(16, targetHp.Top - nameTop)
            Dim nameLeft As Integer = Math.Max(0, targetHp.Left - CInt(targetHp.Width * 0.25))
            Dim nameWidth As Integer = Math.Min(frame.Width - nameLeft, CInt(targetHp.Width * 1.5))
            regions.TargetNameRect = New Rectangle(nameLeft, nameTop, Math.Max(32, nameWidth), nameHeight)
        End If
    End Sub

    Private Function FindHorizontalBar(frame As Bitmap, search As Rectangle, predicate As Func(Of Color, Boolean)) As Rectangle
        Dim clamped As Rectangle = search
        clamped.Intersect(New Rectangle(0, 0, frame.Width, frame.Height))
        If clamped.Width <= 0 OrElse clamped.Height <= 0 Then
            Return Rectangle.Empty
        End If

        Dim bestStartX As Integer = 0
        Dim bestEndX As Integer = -1
        Dim bestY As Integer = 0

        For y As Integer = clamped.Top To clamped.Bottom - 1 Step 2
            Dim runStart As Integer = -1
            For x As Integer = clamped.Left To clamped.Right - 1
                Dim c As Color = frame.GetPixel(x, y)
                If predicate(c) Then
                    If runStart = -1 Then
                        runStart = x
                    End If
                Else
                    If runStart >= 0 Then
                        Dim runEnd As Integer = x - 1
                        If runEnd - runStart > bestEndX - bestStartX Then
                            bestStartX = runStart
                            bestEndX = runEnd
                            bestY = y
                        End If
                        runStart = -1
                    End If
                End If
            Next

            If runStart >= 0 Then
                Dim runEnd As Integer = clamped.Right - 1
                If runEnd - runStart > bestEndX - bestStartX Then
                    bestStartX = runStart
                    bestEndX = runEnd
                    bestY = y
                End If
            End If
        Next

        If bestEndX <= bestStartX Then
            Return Rectangle.Empty
        End If

        Dim width As Integer = bestEndX - bestStartX + 1
        Dim minWidth As Integer = Math.Max(25, CInt(frame.Width * 0.08))
        If width < minWidth Then
            Return Rectangle.Empty
        End If

        Return New Rectangle(bestStartX, bestY - 1, width, 4)
    End Function

    Private Function InflateHeight(rect As Rectangle, amount As Integer) As Rectangle
        If rect = Rectangle.Empty Then
            Return rect
        End If

        Dim top As Integer = Math.Max(0, rect.Top - amount)
        Dim height As Integer = rect.Height + (amount * 2)
        Return New Rectangle(rect.Left, top, rect.Width, height)
    End Function

    Private Sub ClampRegions(regions As ResolvedRegions, width As Integer, height As Integer)
        Dim bounds As New Rectangle(0, 0, width, height)
        regions.HpBarRect = ClampRect(regions.HpBarRect, bounds)
        regions.MpBarRect = ClampRect(regions.MpBarRect, bounds)
        regions.TargetNameRect = ClampRect(regions.TargetNameRect, bounds)
        regions.TargetHpRect = ClampRect(regions.TargetHpRect, bounds)
        regions.ChatRect = ClampRect(regions.ChatRect, bounds)
    End Sub

    Private Function ClampRect(rect As Rectangle, bounds As Rectangle) As Rectangle
        rect.Intersect(bounds)
        If rect.Width <= 0 OrElse rect.Height <= 0 Then
            Return New Rectangle(bounds.X, bounds.Y, Math.Max(1, bounds.Width), Math.Max(1, Math.Min(24, bounds.Height)))
        End If

        Return rect
    End Function

    Private Function ToPixelRect(normalized As NormalizedRect, width As Integer, height As Integer) As Rectangle
        Dim x As Integer = CInt(Math.Round(normalized.X * width))
        Dim y As Integer = CInt(Math.Round(normalized.Y * height))
        Dim w As Integer = CInt(Math.Round(normalized.Width * width))
        Dim h As Integer = CInt(Math.Round(normalized.Height * height))
        Return New Rectangle(x, y, Math.Max(1, w), Math.Max(1, h))
    End Function

    Private Function IsHpColor(c As Color) As Boolean
        Return c.R > 120 AndAlso c.R > (c.G * 1.25) AndAlso c.R > (c.B * 1.25)
    End Function

    Private Function IsMpColor(c As Color) As Boolean
        Return c.B > 100 AndAlso c.B > (c.R * 1.2) AndAlso c.B > (c.G * 1.1)
    End Function
End Class
