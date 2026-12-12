Imports System.Drawing.Drawing2D
Imports MapPoint = System.Drawing.Point

Friend NotInheritable Class FarmBreadcrumbTrail
    Inherits Control

    Private _points As IReadOnlyList(Of MapPoint) = Array.Empty(Of MapPoint)()
    Private _traveled As IReadOnlyList(Of MapPoint?) = Array.Empty(Of MapPoint?)()
    Private _travelCount As Integer
    Private _map As String = ""
    Private _recording As Boolean
    Private _count As Integer
    Private _last As MapPoint?
    Private _layoutParent As FlowLayoutPanel

    Public Sub New()
        Name = NameOf(FarmBreadcrumbTrail)
        AccessibleName = "Farming route breadcrumbs"
        AccessibleRole = AccessibleRole.Graphic
        TabStop = False
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        Width = 660
        UpdateHeight()
        UpdateDescription()
    End Sub

    Friend ReadOnly Property BreadcrumbCount As Integer
        Get
            Return _count
        End Get
    End Property

    Friend ReadOnly Property LastBreadcrumb As MapPoint?
        Get
            Return _last
        End Get
    End Property

    Friend ReadOnly Property Recording As Boolean
        Get
            Return _recording
        End Get
    End Property

    Friend ReadOnly Property TrailMap As String
        Get
            Return _map
        End Get
    End Property

    Friend Sub SetTrail(mapName As String, points As IReadOnlyList(Of MapPoint), recording As Boolean,
                        Optional traveled As IReadOnlyList(Of MapPoint?) = Nothing)
        points = If(points, Array.Empty(Of MapPoint)())
        traveled = If(traveled, Array.Empty(Of MapPoint?)())
        mapName = If(mapName, "")
        Dim last As MapPoint? = Nothing
        If points.Count > 0 Then last = points(points.Count - 1)
        ' The recorder appends to its list on the UI thread. Keep a read-only view and
        ' invalidate on a new breadcrumb, changed endpoint, or different saved route.
        If ReferenceEquals(_points, points) AndAlso _count = points.Count AndAlso Nullable.Equals(_last, last) AndAlso
            ReferenceEquals(_traveled, traveled) AndAlso _travelCount = traveled.Count AndAlso
            _map = mapName AndAlso _recording = recording Then Return
        _points = points
        _traveled = traveled
        _travelCount = traveled.Count
        _map = mapName
        _recording = recording
        _count = points.Count
        _last = last
        UpdateHeight()
        UpdateDescription()
        Invalidate()
    End Sub

    Private Function Heading() As String
        If _count = 0 Then
            If _recording Then Return "Waiting for the first breadcrumb"
            Return If(_map.Length = 0, "No saved breadcrumbs", $"No saved breadcrumbs for {_map}")
        End If
        Dim kind = If(_recording, "Recording", "Saved route")
        Return If(_map.Length = 0, kind, $"{_map} · {kind}")
    End Function

    Private Function CountText() As String
        Return $"{_count} {If(_count = 1, "breadcrumb", "breadcrumbs")}"
    End Function

    Private Sub UpdateDescription()
        AccessibleDescription = Heading() & ". " & CountText() & "."
        If _count > 0 Then
            Dim first = _points(0), last = _last.Value
            AccessibleDescription &= $" Spawn X {first.X}, Y {first.Y}. {If(_recording, "Latest", "Farm")} X {last.X}, Y {last.Y}."
        End If
        If _travelCount > 0 Then
            Dim actual = _traveled(_travelCount - 1).Value
            AccessibleDescription &= $" Yellow line shows the traveled path. Last verified X {actual.X}, Y {actual.Y}."
        End If
    End Sub

    Private Sub UpdateHeight()
        Height = If(_count = 0, Font.Height + LogicalToDeviceUnits(10), 2 * Font.Height + LogicalToDeviceUnits(124))
    End Sub

    Protected Overrides Sub OnFontChanged(e As EventArgs)
        MyBase.OnFontChanged(e)
        UpdateHeight()
    End Sub

    Protected Overrides Sub OnParentChanged(e As EventArgs)
        If _layoutParent IsNot Nothing Then RemoveHandler _layoutParent.ClientSizeChanged, AddressOf FitWidth
        MyBase.OnParentChanged(e)
        _layoutParent = TryCast(Parent, FlowLayoutPanel)
        If _layoutParent IsNot Nothing Then
            AddHandler _layoutParent.ClientSizeChanged, AddressOf FitWidth
            FitWidth(Me, EventArgs.Empty)
        End If
    End Sub

    Private Sub FitWidth(sender As Object, e As EventArgs)
        Dim available = _layoutParent.ClientSize.Width - _layoutParent.Padding.Horizontal - Margin.Horizontal
        If available > 0 Then Width = Math.Min(LogicalToDeviceUnits(660), available)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Dim graphics = e.Graphics
        Dim inset = LogicalToDeviceUnits(8), rowHeight = Font.Height + LogicalToDeviceUnits(6)
        Dim contentWidth = Width - 2 * inset
        If contentWidth <= 0 Then Return
        Dim titleArea As New Rectangle(inset, 0, contentWidth, rowHeight)
        If _count = 0 Then
            DrawLabel(graphics, Heading(), titleArea, UiTheme.Muted)
            Return
        End If

        Dim countArea = titleArea
        countArea.Width = Math.Min(contentWidth \ 2, TextRenderer.MeasureText(graphics, CountText(), Font).Width)
        countArea.X = Width - inset - countArea.Width
        titleArea.Width = Math.Max(0, countArea.Left - inset - titleArea.Left)
        DrawLabel(graphics, Heading(), titleArea, UiTheme.Text)
        DrawLabel(graphics, CountText(), countArea, UiTheme.Muted, TextFormatFlags.Right)

        Dim plot As New Rectangle(inset, rowHeight, contentWidth, Height - 2 * rowHeight)
        If plot.Width <= 2 * inset OrElse plot.Height <= 2 * inset Then Return
        Using background As New SolidBrush(UiTheme.Canvas), border As New Pen(UiTheme.Border)
            graphics.FillRectangle(background, plot)
            graphics.DrawRectangle(border, plot.X, plot.Y, plot.Width - 1, plot.Height - 1)
        End Using
        Dim padding = LogicalToDeviceUnits(12)
        Dim traceArea = Rectangle.Inflate(plot, -padding, -padding)
        If traceArea.Width <= 0 OrElse traceArea.Height <= 0 Then Return
        Dim project = TrailProjection(traceArea)
        Dim locations = _points.Select(project).ToArray()
        graphics.SmoothingMode = SmoothingMode.AntiAlias
        Dim dot = CSng(LogicalToDeviceUnits(2))
        Dim endpointColor = If(_recording, UiTheme.AccentInk, UiTheme.Success)
        Using line As New Pen(UiTheme.AccentInk, Math.Max(1.5F, If(_travelCount > 0, 2 * dot, dot))), crumbs As New SolidBrush(UiTheme.Text),
              start As New Pen(UiTheme.Warning, Math.Max(1.5F, dot)), endpoint As New SolidBrush(endpointColor)
            line.LineJoin = LineJoin.Round
            For i = 1 To locations.Length - 1
                If Not ReturnMap.IsManualGap(_points(i - 1), _points(i)) Then graphics.DrawLine(line, locations(i - 1), locations(i))
            Next
            For Each position In locations
                graphics.FillEllipse(crumbs, position.X - dot, position.Y - dot, 2 * dot, 2 * dot)
            Next
            If _travelCount > 0 Then
                ' Use the same coordinate projection for both lines. The wider cyan path stays visible on exact overlaps.
                Using travelPen As New Pen(Color.Gold, Math.Max(1.5F, dot))
                    Dim previous As PointF? = Nothing
                    For Each observed In _traveled
                        If observed.HasValue Then
                            Dim here = project(observed.Value)
                            If previous.HasValue Then graphics.DrawLine(travelPen, previous.Value, here)
                            graphics.FillEllipse(Brushes.Gold, here.X - dot / 2, here.Y - dot / 2, dot, dot)
                            previous = here
                        Else
                            previous = Nothing
                        End If
                    Next
                End Using
            End If
            Dim first = locations(0), last = locations(locations.Length - 1)
            graphics.DrawRectangle(start, first.X - 3 * dot, first.Y - 3 * dot, 6 * dot, 6 * dot)
            graphics.FillEllipse(endpoint, last.X - 2 * dot, last.Y - 2 * dot, 4 * dot, 4 * dot)
            If _travelCount > 0 Then
                Dim actual = project(_traveled(_travelCount - 1).Value)
                graphics.FillEllipse(Brushes.Gold, actual.X - 1.5F * dot, actual.Y - 1.5F * dot, 3 * dot, 3 * dot)
            End If
        End Using

        Dim origin = _points(0), tip = _last.Value
        Dim footer As New Rectangle(inset, plot.Bottom, contentWidth \ If(_travelCount > 0, 3, 2), rowHeight)
        DrawLabel(graphics, $"Spawn  {origin.X} / {origin.Y}", footer, UiTheme.Warning)
        If _travelCount > 0 Then
            footer.X += footer.Width
            Dim actual = _traveled(_travelCount - 1).Value
            DrawLabel(graphics, $"Traveled  {actual.X} / {actual.Y}", footer, Color.Gold, TextFormatFlags.HorizontalCenter)
        End If
        footer.X = Width - inset - footer.Width
        DrawLabel(graphics, $"{If(_recording, "Latest", "Farm")}  {tip.X} / {tip.Y}", footer, endpointColor, TextFormatFlags.Right)
    End Sub

    Private Sub DrawLabel(graphics As Graphics, caption As String, area As Rectangle, ink As Color,
                          Optional alignment As TextFormatFlags = TextFormatFlags.Left)
        TextRenderer.DrawText(graphics, caption, Font, area, ink, alignment Or TextFormatFlags.VerticalCenter Or
                              TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis)
    End Sub

    Private Function TrailProjection(area As Rectangle) As Func(Of MapPoint, PointF)
        Dim first = _points(0)
        Dim minX = first.X, maxX = first.X, minY = first.Y, maxY = first.Y
        For Each position In _points.Concat(_traveled.Where(Function(p) p.HasValue).Select(Function(p) p.Value))
            minX = Math.Min(minX, position.X)
            maxX = Math.Max(maxX, position.X)
            minY = Math.Min(minY, position.Y)
            maxY = Math.Max(maxY, position.Y)
        Next
        Dim spanX = maxX - minX, spanY = maxY - minY
        Dim scale = Math.Min(area.Width / Math.Max(1, spanX), area.Height / Math.Max(1, spanY))
        Dim left = area.X + (area.Width - spanX * scale) / 2
        Dim top = area.Y + (area.Height - spanY * scale) / 2
        Return Function(p) New PointF(CSng(left + (p.X - minX) * scale), CSng(top + (maxY - p.Y) * scale))
    End Function
End Class
