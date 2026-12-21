Imports System.IO
Imports System.Security.Cryptography
Imports System.Text.Json
Imports MapPoint = System.Drawing.Point

' One bounded trace per verified walk. Incident snapshots share the same
' walk ID, so two recovery stages never count as two failed walks.
Friend NotInheritable Class FarmDiagnostics
    Friend Const TraceLimit As Integer = 256
    Friend Const ReportLimit As Integer = 48
    Private Shared ReadOnly Gate As New Object()
    Private Shared ReadOnly Options As New JsonSerializerOptions With {.IgnoreReadOnlyProperties = True, .WriteIndented = True}
    Private Shared ReadOnly ReportName As New Text.RegularExpressions.Regex("\Awalk-[A-F0-9]{64}-[0-9]{21}-[a-f0-9]{32}\.json\z")

    Friend Class Observation
        Public Property ElapsedMs As Long
        Public Property Position As MapPoint
        Public Property Target As MapPoint?
        Public Property Click As MapPoint?
        Public Property Prediction As MapPoint?
        Public Property AngleRadians As Double?
        Public Property Scale As Double?
        Public Property Movement As String
    End Class

    Friend Class Report
        Public Property Walk As Guid
        Public Property RecordedUtc As Date
        Public Property Map As String
        Public Property Character As String
        Public Property Route As MapPoint()
        Public Property Outcome As String
        Public Property Reason As String
        Public Property ElapsedMs As Long
        Public Property ClickCount As Integer
        Public Property Trace As Observation()
        Public Property Screenshot As String
        Public Property ScreenshotAtMs As Long?

        Public Overrides Function ToString() As String
            Return $"{RecordedUtc.ToLocalTime():g}    {Character}    {Outcome}    {ElapsedMs / 1000:0.0}s    {ClickCount} clicks"
        End Function
    End Class

    Friend Class Hotspot
        Public Property Position As MapPoint
        Public Property Walks As Integer
        Public Property Recovered As Integer
        Public Property Failed As Integer
    End Class

    Friend Class Summary
        Public Property Map As String
        Public Property Completed As Integer
        Public Property Failed As Integer
        Public Property Incidents As Integer
        Public Property MeanCompletionSeconds As Double?
        Public Property Hotspots As Hotspot()
    End Class

    Private ReadOnly _walk As Guid = Guid.NewGuid()
    Private ReadOnly _folder, _key, _map, _owner As String
    Private ReadOnly _route As MapPoint()
    Private ReadOnly _started As Long
    Private ReadOnly _trace As New Queue(Of Observation)
    Private _clicks As Integer
    Private _frame As GameTextReading
    Private _frameAt As Long
    Private _last As Observation

    Friend Sub New(games As String, map As String, route As IReadOnlyList(Of MapPoint), owner As String, started As Long)
        _folder = Path.Combine(games, "routes", "diagnostics")
        _map = map
        _route = route.ToArray()
        _key = RouteKey(map, _route)
        _owner = owner
        _started = started
    End Sub

    Private Shared Function RouteKey(map As String, route As MapPoint()) As String
        Return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(New With {.Map = map, .Route = route})))
    End Function

    Private Sub Append(item As Observation)
        If _trace.Count >= TraceLimit Then _trace.Dequeue()
        _trace.Enqueue(item)
        _last = item
    End Sub

    Friend Sub Observe(owner As String, map As String, position As MapPoint?, target As MapPoint?, captured As Long,
                       frame As GameTextReading)
        ' An unverified reading immediately invalidates the previous image.
        _frame = Nothing
        If owner <> _owner OrElse map <> _map OrElse Not position.HasValue OrElse captured < _started Then Return
        If frame IsNot Nothing AndAlso frame.ClientSize = MapNavigator.GameSize AndAlso
            frame.CapturedArea = New Rectangle(MapPoint.Empty, MapNavigator.GameSize) AndAlso
            frame.Pixels IsNot Nothing AndAlso frame.Pixels.Length = frame.ClientSize.Width * frame.ClientSize.Height Then
            _frame = frame
            _frameAt = captured
        End If
        If _last IsNot Nothing AndAlso _last.Position = position.Value AndAlso _last.Target.Equals(target) Then Return
        Append(New Observation With {.ElapsedMs = captured - _started, .Position = position.Value, .Target = target})
    End Sub

    Friend Sub Sent(position As MapPoint, target As MapPoint?, click As MapPoint, now As Long, movement As String,
                    prediction As MapPoint?, angle As Double?, scale As Double?)
        _clicks += 1
        If angle.HasValue AndAlso Not Double.IsFinite(angle.Value) Then angle = Nothing
        If scale.HasValue AndAlso Not Double.IsFinite(scale.Value) Then scale = Nothing
        Append(New Observation With {.ElapsedMs = Math.Max(0L, now - _started), .Position = position,
            .Target = target, .Click = click, .Movement = Left(If(movement, ""), 256),
            .Prediction = prediction, .AngleRadians = angle, .Scale = scale})
    End Sub

    ' Snapshot on the UI thread, then encode and write off the input path.
    ' The original capture belongs to the game client. Never capture the desktop.
    Friend Function SaveAsync(outcome As String, reason As String, now As Long) As Task
        Dim item As New Report With {.Walk = _walk, .RecordedUtc = Date.UtcNow, .Map = _map, .Character = _owner,
            .Route = _route, .Outcome = outcome, .Reason = Left(If(reason, ""), 768), .ElapsedMs = Math.Max(0L, now - _started),
            .ClickCount = _clicks, .Trace = _trace.ToArray()}
        Dim picture As GameTextReading = Nothing
        If outcome <> "Arrived" AndAlso _frame IsNot Nothing AndAlso _frameAt <= now AndAlso now - _frameAt <= 1600 Then
            picture = _frame
            item.ScreenshotAtMs = _frameAt - _started
        End If
        Return Task.Run(Sub() Store(item, picture))
    End Function

    Private Sub Store(item As Report, picture As GameTextReading)
        Try
            SyncLock Gate
                Directory.CreateDirectory(_folder)
                Dim id = $"walk-{_key}-{item.RecordedUtc:yyyyMMddHHmmssfffffff}-{Guid.NewGuid():N}"
                Dim imagePath = Path.Combine(_folder, id & ".jpg")
                If picture IsNot Nothing Then
                    Try
                        Using bitmap = picture.CreateBitmap()
                            ' Exclude the chat and lower controls from diagnostic images.
                            Using g = Graphics.FromImage(bitmap)
                                g.FillRectangle(Brushes.Black, 0, 495, 420, bitmap.Height - 495)
                                g.FillRectangle(Brushes.Black, 0, 620, bitmap.Width, bitmap.Height - 620)
                            End Using
                            bitmap.Save(imagePath, Imaging.ImageFormat.Jpeg)
                            item.Screenshot = id & ".jpg"
                        End Using
                    Catch ex As Exception
                        item.ScreenshotAtMs = Nothing
                        Diagnostics.Debug.WriteLine(ex.Message)
                    End Try
                End If
                Try
                    WriteJson(id & ".json", item)
                Finally
                    If picture IsNot Nothing AndAlso (item.Screenshot Is Nothing OrElse Not File.Exists(Path.Combine(_folder, id & ".json"))) Then
                        File.Delete(imagePath)
                    End If
                End Try
                TrimArchive()
                WriteJson($"summary-{_key}.json", Analyze(ReadReports()))
            End SyncLock
        Catch ex As Exception
            ' A locked or unavailable report folder must not stop another walk.
            Diagnostics.Debug.WriteLine(ex.Message)
        End Try
    End Sub

    Private Sub WriteJson(name As String, value As Object)
        Dim destination = Path.Combine(_folder, name), temporary = destination & ".tmp"
        Try
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(value, Options))
            File.Move(temporary, destination, overwrite:=True)
        Finally
            If File.Exists(temporary) Then File.Delete(temporary)
        End Try
    End Sub

    Private Shared Function ReadReport(file As FileInfo) As Report
        Try
            If Not ReportName.IsMatch(file.Name) OrElse file.Length > 1024 * 1024 OrElse
                (file.Attributes And FileAttributes.ReparsePoint) <> 0 Then Return Nothing
            Using stream = file.OpenRead()
                Dim item = JsonSerializer.Deserialize(Of Report)(stream)
                If item Is Nothing OrElse item.Walk = Guid.Empty OrElse Not KeyPresserSettings.IsCharacterName(item.Character) OrElse
                    String.IsNullOrWhiteSpace(item.Map) OrElse item.Route Is Nothing OrElse item.Route.Length < 2 OrElse
                    (item.Outcome <> "Arrived" AndAlso item.Outcome <> "Failed" AndAlso item.Outcome <> "Stalled") OrElse
                    item.Trace Is Nothing OrElse item.Trace.Length > TraceLimit OrElse
                    item.Trace.Any(Function(o) o Is Nothing OrElse o.Position.X < 0 OrElse o.Position.Y < 0 OrElse
                                   o.Position.X > 9999 OrElse o.Position.Y > 9999) Then Return Nothing
                If Not file.Name.StartsWith($"walk-{RouteKey(item.Map, item.Route)}-{item.RecordedUtc:yyyyMMddHHmmssfffffff}-",
                                            StringComparison.Ordinal) Then Return Nothing
                ' Only the sibling JPEG written with this report may be opened.
                If item.Screenshot <> Path.ChangeExtension(file.Name, ".jpg") Then item.Screenshot = Nothing
                Return item
            End Using
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is JsonException OrElse TypeOf ex Is UnauthorizedAccessException
            Return Nothing
        End Try
    End Function

    Private Shared Sub DeleteDiagnostic(fileName As String)
        Try
            File.Delete(fileName)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Diagnostics.Debug.WriteLine(ex.Message)
        End Try
    End Sub

    Private Sub TrimArchive()
        Dim folder As New DirectoryInfo(_folder)
        Dim files = folder.EnumerateFiles("walk-*.json").Where(Function(f) ReportName.IsMatch(f.Name)).ToArray()
        If files.Length > ReportLimit Then
            Dim reports = files.Select(Function(f) (Name:=f.Name, Item:=ReadReport(f))).
                Where(Function(r) r.Item IsNot Nothing).OrderByDescending(Function(r) r.Item.RecordedUtc).ToArray()
            ' Protect one failure per character across maps. Distribute the remaining
            ' space by recency within each character so frequent deaths cannot crowd
            ' out a quieter account's evidence. Both groups share the same cap.
            Dim keep = reports.Where(Function(r) r.Item.Outcome = "Failed").
                DistinctBy(Function(r) r.Item.Character).Take(ReportLimit).Select(Function(r) r.Name).ToHashSet()
            Dim recent = reports.Where(Function(r) Not keep.Contains(r.Name)).
                GroupBy(Function(r) r.Item.Character).
                SelectMany(Function(group) group.Select(Function(r, rank) (r.Name, r.Item.RecordedUtc, rank))).
                OrderBy(Function(r) r.rank).ThenByDescending(Function(r) r.RecordedUtc).
                Take(ReportLimit - keep.Count).Select(Function(r) r.Name).ToArray()
            keep.UnionWith(recent)
            For Each reportFile In files
                If keep.Contains(reportFile.Name) Then Continue For
                ' Never use any path read from JSON for cleanup.
                DeleteDiagnostic(Path.ChangeExtension(reportFile.FullName, ".jpg"))
                DeleteDiagnostic(reportFile.FullName)
            Next
        End If
        For Each summaryFile In folder.EnumerateFiles("summary-*.json").
            Where(Function(f) Text.RegularExpressions.Regex.IsMatch(f.Name, "\Asummary-[A-F0-9]{64}\.json\z")).
            OrderByDescending(Function(f) f.LastWriteTimeUtc).Skip(ReportLimit)
            DeleteDiagnostic(summaryFile.FullName)
        Next
    End Sub

    Friend Function ReadReports() As List(Of Report)
        Dim items As New List(Of Report)
        SyncLock Gate
            If Not Directory.Exists(_folder) Then Return items
            For Each file In New DirectoryInfo(_folder).EnumerateFiles($"walk-{_key}-*.json")
                Dim item = ReadReport(file)
                If item IsNot Nothing AndAlso item.Map = _map AndAlso item.Route.SequenceEqual(_route) Then items.Add(item)
            Next
        End SyncLock
        Return items.OrderByDescending(Function(r) r.RecordedUtc).Take(ReportLimit).ToList()
    End Function

    ' Count a trouble spot at most once per walk. A completed run that
    ' encountered a stall also provides evidence of successful recovery.
    Friend Function Analyze(items As IEnumerable(Of Report)) As Summary
        Dim result As New Summary With {.Map = _map}
        Dim spots As New List(Of Hotspot)
        Dim total As Double
        For Each run In items.GroupBy(Function(r) r.Walk)
            Dim arrived = run.Any(Function(r) r.Outcome = "Arrived")
            Dim failed = run.Any(Function(r) r.Outcome = "Failed")
            If arrived Then
                result.Completed += 1
                total += run.First(Function(r) r.Outcome = "Arrived").ElapsedMs
            ElseIf failed Then
                result.Failed += 1
            End If
            Dim seen As New HashSet(Of Hotspot)
            For Each item In run
                If item.Outcome = "Stalled" Then result.Incidents += 1
                Dim blocked As New List(Of MapPoint)
                If item.Outcome <> "Arrived" AndAlso item.Trace.Length > 0 Then blocked.Add(item.Trace.Last().Position)
                Dim clicks = item.Trace.Where(Function(o) o.Click.HasValue).ToArray()
                For i = 1 To clicks.Length - 1
                    If clicks(i).Target.Equals(clicks(i - 1).Target) AndAlso
                        (clicks(i).Position = clicks(i - 1).Position OrElse
                         (i > 1 AndAlso clicks(i).Position = clicks(i - 2).Position)) Then blocked.Add(clicks(i).Position)
                Next
                For Each position In blocked
                    Dim p = position
                    Dim spot = spots.FirstOrDefault(Function(s) RespawnPlan.Distance(s.Position, p) <= 3)
                    If spot Is Nothing Then
                        spot = New Hotspot With {.Position = p}
                        spots.Add(spot)
                    End If
                    If Not seen.Add(spot) Then Continue For
                    spot.Walks += 1
                    If arrived Then spot.Recovered += 1
                    If failed Then spot.Failed += 1
                Next
            Next
        Next
        If result.Completed > 0 Then result.MeanCompletionSeconds = Math.Round(total / (1000 * result.Completed), 1)
        result.Hotspots = spots.OrderByDescending(Function(s) s.Walks).ThenByDescending(Function(s) s.Failed).Take(8).ToArray()
        Return result
    End Function
End Class

Partial Friend NotInheritable Class MapNavigator
    Private _farmDiagnostics As FarmDiagnostics
    Private _pendingReports As Task = Task.CompletedTask

    Friend ReadOnly Property FarmReportsSaved As Task
        Get
            Return _pendingReports
        End Get
    End Property

    Private Sub SaveReport(outcome As String, reason As String)
        If _farmDiagnostics Is Nothing Then Return
        Dim pending = _farmDiagnostics.SaveAsync(outcome, reason, Environment.TickCount64)
        _pendingReports = If(_pendingReports.IsCompleted, pending, Task.WhenAll(_pendingReports, pending))
    End Sub

    Private Sub BeginFarmDiagnostics(mapName As String, route As IReadOnlyList(Of MapPoint), character As String)
        _farmDiagnostics = Nothing
        If route Is Nothing OrElse route.Count < 2 OrElse String.IsNullOrWhiteSpace(mapName) OrElse
            Not KeyPresserSettings.IsCharacterName(character) OrElse String.IsNullOrWhiteSpace(Path.GetDirectoryName(_file)) Then Return
        _farmDiagnostics = New FarmDiagnostics(Path.GetDirectoryName(_file), mapName, route, character, Environment.TickCount64)
    End Sub

    Private Function DiagnosticTarget() As MapPoint?
        If _targets Is Nothing OrElse _targets.Count = 0 Then Return Nothing
        Return _targets.Peek()
    End Function

    Private Sub NoteFarmReading(sample As NavigationReading)
        If _farmDiagnostics Is Nothing OrElse sample Is Nothing Then Return
        Dim now = Environment.TickCount64
        Dim verified = sample.RouteLayoutVerified AndAlso sample.Hp.GetValueOrDefault() > 0 AndAlso sample.Prompt.Equals(False) AndAlso
            Not sample.OrdinaryDeathPrompt AndAlso sample.CapturedAt <= now AndAlso now - sample.CapturedAt <= FreshFarmSampleMs
        Dim safe = verified AndAlso sample.CanRequestMap AndAlso sample.MapPanelVisible AndAlso sample.InventoryInspected AndAlso
            Not sample.OtherPanelOpen AndAlso Not sample.NpcChatOpen AndAlso sample.Inventory.IsEmpty AndAlso sample.ExtraInventory.IsEmpty AndAlso
            sample.SkillPanel.IsEmpty AndAlso sample.NoticePanels.Count = 0 AndAlso sample.Portal = PortalView.None AndAlso
            _window IsNot Nothing AndAlso KeyPresserInput.IsValidTarget(_window.Handle, _window.Pid)
        _farmDiagnostics.Observe(sample.Character, sample.MapName, If(verified, sample.Position, Nothing), DiagnosticTarget(),
                                 sample.CapturedAt, If(safe, sample.GameFrame, Nothing))
    End Sub

    Private Sub NoteFarmClick(current As MapPoint, click As MapPoint, now As Long, Optional prediction As MapPoint? = Nothing,
                              Optional angle As Double? = Nothing, Optional scale As Double? = Nothing)
        _farmDiagnostics?.Sent(current, DiagnosticTarget(), click, now, _lastMovement, prediction, angle, scale)
    End Sub

    Private Sub NoteFarmStall(reason As String)
        SaveReport("Stalled", reason)
    End Sub

    Private Sub EndFarmDiagnostics(success As Boolean, reason As String)
        SaveReport(If(success, "Arrived", "Failed"), reason)
        _farmDiagnostics = Nothing
    End Sub

    Private Sub ShowFarmDiagnostics()
        ViewFarmDiagnostics(1)
    End Sub

    Private Async Sub ViewFarmDiagnostics(slot As Integer)
        Dim name = EditingMap, pathInfo = _returnPlan?.ForMap(name)
        If slot > 1 Then pathInfo = _sharedRoutes?.ReadAlternative(name, pathInfo, slot)
        Dim route = pathInfo?.Route?.ToArray()
        If route Is Nothing OrElse route.Length < 2 Then
            _notice.Text = "Save a route before viewing its report."
            Return
        End If
        Try
            Await FarmReportsSaved
            Dim archive As New FarmDiagnostics(Path.GetDirectoryName(_file), name, route, "", 0)
            Dim snapshot = Await Task.Run(Function()
                                              Dim items = archive.ReadReports()
                                              Return (Reports:=items, Summary:=archive.Analyze(items))
                                          End Function)
            If IsDisposed Then Return
            If snapshot.Reports.Count = 0 Then
                _notice.Text = $"No completed walks or stalls recorded for this {name} path yet."
                Return
            End If
            Dim viewer = CreateRouteReport(If(slot > 1, $"{name} alternative {slot}", name), route, snapshot.Reports, snapshot.Summary)
            viewer.Show(FindForm())
        Catch ex As Exception
            If Not IsDisposed Then _notice.Text = "Could not read local route reports. " & ex.Message
        End Try
    End Sub

    Private Sub ViewStallImage(owner As Form, item As FarmDiagnostics.Report)
        If String.IsNullOrEmpty(item.Screenshot) OrElse Path.GetFileName(item.Screenshot) <> item.Screenshot Then Return
        Try
            Dim fileName = Path.Combine(Path.GetDirectoryName(_file), "routes", "diagnostics", item.Screenshot)
            If (File.GetAttributes(fileName) And FileAttributes.ReparsePoint) <> 0 Then Throw New InvalidDataException()
            Dim picture As Bitmap
            Using stream = File.OpenRead(fileName)
                If stream.Length > 4194304 Then Throw New InvalidDataException()
                Using frame = Image.FromStream(stream)
                    If frame.Size <> GameSize Then Throw New InvalidDataException()
                    picture = New Bitmap(frame)
                End Using
            End Using
            Dim viewer As New Form With {.Text = item.ToString(), .ClientSize = GameSize,
                .StartPosition = FormStartPosition.CenterParent, .ShowInTaskbar = False}
            viewer.Controls.Add(New PictureBox With {.Dock = DockStyle.Fill, .Image = picture, .SizeMode = PictureBoxSizeMode.Zoom})
            AddHandler viewer.FormClosed, Sub() picture.Dispose()
            viewer.Show(owner)
        Catch ex As Exception
            MessageBox.Show(owner, "This screenshot is unavailable. The recorded positions can still be replayed.", "Route report")
        End Try
    End Sub

    ' Replay draws the recorded positions only. No capture, keyboard or
    ' movement calls are made by the report window.
    Friend Function CreateRouteReport(name As String, route As MapPoint(), reports As List(Of FarmDiagnostics.Report),
                                      summary As FarmDiagnostics.Summary) As Form
        Dim viewer As New Form With {.Text = $"MANCO-BOT · {name} route report", .ClientSize = New Size(740, 475),
            .MinimumSize = New Size(620, 470), .StartPosition = FormStartPosition.CenterParent, .ShowInTaskbar = False}
        Dim grid As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 1, .Padding = New Padding(12)}
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        For Each rowSize In {30, 68, 35, 48, 0, 44, 62}
            grid.RowStyles.Add(If(rowSize = 0, New RowStyle(SizeType.Percent, 100), New RowStyle(SizeType.Absolute, rowSize)))
        Next
        Dim heading = $"{summary.Completed} completed  ·  {summary.Failed} failed  ·  {summary.Incidents} stalls"
        If summary.MeanCompletionSeconds.HasValue Then heading &= $"  ·  {summary.MeanCompletionSeconds.Value:0.0}s average completion"
        Dim locations = summary.Hotspots.Take(3).Select(Function(s) $"{s.Position.X} / {s.Position.Y}    {s.Walks} walks, {s.Recovered} recovered, {s.Failed} failed")
        Dim selector As New ComboBox With {.Dock = DockStyle.Fill, .DropDownStyle = ComboBoxStyle.DropDownList, .AccessibleName = "Recorded walk"}
        Dim reason As New Label With {.Dock = DockStyle.Fill, .UseMnemonic = False, .AutoEllipsis = True}
        Dim trail As New FarmBreadcrumbTrail With {.Dock = DockStyle.Fill}
        Dim seek As New TrackBar With {.Dock = DockStyle.Fill, .TickStyle = TickStyle.None, .AccessibleName = "Recorded step"}
        Dim play As New Button With {.Text = "Replay", .AutoSize = True, .Tag = "primary"}
        Dim imageButton As New Button With {.Text = "Screenshot", .AutoSize = True}
        Dim buttons As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 3}
        buttons.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        buttons.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        buttons.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        buttons.Controls.AddRange({play, seek, imageButton})
        AddHandler imageButton.Click, Sub() ViewStallImage(viewer, DirectCast(selector.SelectedItem, FarmDiagnostics.Report))
        Dim detail As New Label With {.Dock = DockStyle.Fill, .UseMnemonic = False, .AutoEllipsis = True}
        grid.Controls.AddRange({New Label With {.Text = heading, .Dock = DockStyle.Fill},
            New Label With {.Dock = DockStyle.Fill, .Text = If(summary.Hotspots.Length = 0, "No repeated trouble spots.",
                String.Join(Environment.NewLine, locations))}, selector, reason, trail, buttons, detail})
        viewer.Controls.Add(grid)
        Dim clock As New System.Windows.Forms.Timer With {.Interval = 250}
        Dim render As Action =
            Sub()
                Dim item = DirectCast(selector.SelectedItem, FarmDiagnostics.Report)
                Dim traveled As New List(Of MapPoint?)
                For Each observation In item.Trace.Take(seek.Value + 1)
                    If traveled.Count > 0 AndAlso Distance(traveled.Last().Value, observation.Position) > MaxFarmStep Then traveled.Add(Nothing)
                    traveled.Add(observation.Position)
                Next
                trail.SetTrail(name, route, False, traveled)
                If item.Trace.Length = 0 Then
                    detail.Text = "No verified position was recorded."
                    Return
                End If
                Dim s = item.Trace(seek.Value)
                detail.Text = $"{s.ElapsedMs / 1000:0.0}s    X/Y {s.Position.X} / {s.Position.Y}"
                If s.Target.HasValue Then detail.Text &= $"    Next {s.Target.Value.X} / {s.Target.Value.Y}"
                If s.Click.HasValue Then detail.Text &= $"    Click {s.Click.Value.X} / {s.Click.Value.Y}"
                If s.Prediction.HasValue Then detail.Text &= $"    Predicted {s.Prediction.Value.X} / {s.Prediction.Value.Y}"
                If s.AngleRadians.HasValue Then detail.Text &= $"    Camera {s.AngleRadians.Value * 180 / Math.PI:0}°"
                If s.Scale.HasValue Then detail.Text &= $"    Scale {s.Scale.Value:0.00}"
                If s.Movement <> "" Then detail.Text &= Environment.NewLine & s.Movement
            End Sub
        AddHandler seek.ValueChanged, Sub() render()
        AddHandler selector.SelectedIndexChanged,
            Sub()
                clock.Stop()
                play.Text = "Replay"
                Dim selected = DirectCast(selector.SelectedItem, FarmDiagnostics.Report)
                imageButton.Enabled = Not String.IsNullOrEmpty(selected.Screenshot)
                reason.Text = selected.Reason
                seek.Maximum = Math.Max(0, selected.Trace.Length - 1)
                seek.Value = seek.Maximum
                play.Enabled = seek.Maximum > 0
                render()
            End Sub
        AddHandler play.Click,
            Sub()
                If seek.Value = seek.Maximum Then seek.Value = 0
                clock.Enabled = Not clock.Enabled
                play.Text = If(clock.Enabled, "Pause", "Replay")
            End Sub
        AddHandler clock.Tick,
            Sub()
                If seek.Value < seek.Maximum Then seek.Value += 1
                If seek.Value = seek.Maximum Then
                    clock.Stop()
                    play.Text = "Replay"
                End If
            End Sub
        AddHandler viewer.Disposed, Sub() clock.Dispose()
        UiTheme.Apply(viewer)
        selector.Items.AddRange(reports.ToArray())
        selector.SelectedIndex = 0
        Return viewer
    End Function
End Class
