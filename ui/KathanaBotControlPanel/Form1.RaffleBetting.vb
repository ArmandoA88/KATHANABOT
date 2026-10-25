Imports System.Drawing
Imports System.Threading
Imports System.Threading.Tasks

Partial Public Class Form1
    Private _rafflesTab As TabPage
    Private _raffleTimer As System.Windows.Forms.Timer
    Private _raffleSettings As New RaffleBettingSettings()
    Private _raffleSession As RaffleBettingSession
    Private _raffleLedgerError As String = ""
    Private _raffleEditors As New List(Of RaffleEditor)()
    Private _raffleBusy As Boolean
    Private _raffleSetupBusy As Boolean
    Private _raffleSessionLease As IO.FileStream
    Private _raffleLoading As Boolean
    Private _raffleClosing As Boolean
    Private _raffleCancellation As CancellationTokenSource
    Private _raffleCalibration As RaffleBettingCalibrationForm
    Private Shared ReadOnly Property RaffleLedgerPath As String
        Get
            Return IO.Path.Combine(PersistDirectoryPath, "raffle-betting-session.json")
        End Get
    End Property

    Private NotInheritable Class RaffleEditor
        Public Kind As RaffleBettingKind
        Public Profile As RaffleBettingProfile
        Public Armed As CheckBox
        Public NumberMode As ComboBox
        Public Number As NumericUpDown
        Public Maximum As NumericUpDown
        Public Calibration As Label
        Public Page As TabPage
        Public Preview As PictureBox
        Public PreviewStatus As Label
        Public Choice As New RaffleBettingNumberChoice()
        Public Status As Label
        Public Gate As New RaffleBettingGate()
        Public BoundWindow As IntPtr
        Public BoundPid As Integer
        Public ReadOnly Property Caption As String
            Get
                Return If(Kind = RaffleBettingKind.Raffle, "Raffles", "Regular betting")
            End Get
        End Property
    End Class

    Private NotInheritable Class RaffleObservation
        Implements IDisposable
        Public Frame As Bitmap
        Public CapturedTick As Long
        Public PanelText As String = ""
        Public Present As Boolean
        Public EntryCost As RaffleEntryCost
        Public EffectiveProfile As RaffleBettingProfile
        Public Layout As RaffleBettingDetectedLayout
        Public Cell As Rectangle
        Public LayoutIdentity As String = ""
        Public DetectionReason As String = ""
        Public CostText As String = ""
        Public SubmitText As String = ""
        Public NumberMatches As Boolean
        Public OldControlsVisible As Boolean
        Public ReadOnly Property Actionable As Boolean
            Get
                Return Present AndAlso EntryCost IsNot Nothing AndAlso NumberMatches AndAlso Not Cell.IsEmpty
            End Get
        End Property
        Public Sub Dispose() Implements IDisposable.Dispose
            Frame?.Dispose()
        End Sub
    End Class

    Private Function BuildRaffleBettingTab(Optional loadSession As Boolean = True) As TabPage
        _rafflesTab = New TabPage("Raffles & Betting") With {.BackColor = ThemeBg}
        _raffleEditors = New List(Of RaffleEditor)()
        _raffleSettings = If(_raffleSettings, New RaffleBettingSettings())
        Dim pages As New RaffleWorkflowTabControl With {.Name = "RaffleWorkflowTabs", .Dock = DockStyle.Fill}
        pages.TabPages.Add(BuildAutomaticRafflesPage())
        pages.TabPages.Add(BuildRegularBettingPage())
        _rafflesTab.Controls.Add(pages)
        _raffleTimer = New System.Windows.Forms.Timer With {.Interval = 1000}
        AddHandler _raffleTimer.Tick, AddressOf RaffleTimerTick
        If loadSession Then LoadRaffleSession()
        Return _rafflesTab
    End Function

    Private Function BuildAutomaticRafflesPage() As TabPage
        Return BuildRaffleWorkflowPage(RaffleBettingKind.Raffle, _raffleSettings.Raffle)
    End Function

    Private Function BuildRegularBettingPage() As TabPage
        Return BuildRaffleWorkflowPage(RaffleBettingKind.RegularBet, _raffleSettings.RegularBet)
    End Function

    Private Shared Function RaffleNumberControl(maximum As Decimal, value As Decimal) As NumericUpDown
        Return New NumericUpDown With {.Minimum = 0, .Maximum = maximum, .Value = Math.Clamp(value, 0D, maximum), .Dock = DockStyle.Fill, .ThousandsSeparator = True}
    End Function

    Private Function BuildRaffleWorkflowPage(kind As RaffleBettingKind, profile As RaffleBettingProfile) As TabPage
        profile = If(profile, New RaffleBettingProfile())
        RaffleBettingRules.ApplySimpleDefaults(profile, kind)
        Dim editor As New RaffleEditor With {.Kind = kind, .Profile = profile}
        If kind = RaffleBettingKind.Raffle Then _raffleSettings.Raffle = profile Else _raffleSettings.RegularBet = profile
        editor.Page = New TabPage(If(kind = RaffleBettingKind.Raffle, "Raffles", "Regular Betting")) With {.Name = "RafflePage" & kind.ToString(), .BackColor = ThemeBg}
        Dim scroll As New Panel With {.Name = "RaffleScroller" & kind.ToString(), .Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = ThemeBg, .Padding = New Padding(34, 24, 34, 24)}
        Dim body As New TableLayoutPanel With {.Name = "RaffleBody" & kind.ToString(), .Dock = DockStyle.Top, .AutoSize = True, .ColumnCount = 1, .BackColor = ThemeBg}
        body.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        scroll.Controls.Add(body)
        editor.Page.Controls.Add(scroll)
        Dim heading As New Label With {.Name = "RaffleHeading" & kind.ToString(), .Text = If(kind = RaffleBettingKind.Raffle, "AUTOMATIC RAFFLES", "REGULAR BETTING"),
            .Dock = DockStyle.Top, .Height = 38, .Font = New Font("Segoe UI", 18.0F, FontStyle.Bold), .ForeColor = ThemeTextPrimary}
        Dim description As New Label With {.Name = "RaffleDescription" & kind.ToString(), .Text = If(kind = RaffleBettingKind.Raffle,
            "Enters raffles with Random or your number. Set a maximum Rupiahs per entry. One broad search area follows changing dialogs; Preview Mapping shows the buttons it finds.",
            "Places regular bets with Random or your number. Set a maximum Rupiahs per entry. One broad search area follows changing dialogs; betting keeps its own preview."),
            .Dock = DockStyle.Top, .Height = 54, .Font = New Font("Segoe UI", 9.5F), .ForeColor = ThemeTextSecondary}
        body.Controls.Add(heading)
        body.Controls.Add(description)
        Dim card As New TableLayoutPanel With {.Name = "RaffleSettings" & kind.ToString(), .Dock = DockStyle.Top, .Height = 164, .ColumnCount = 2, .RowCount = 3,
            .Padding = New Padding(14), .Margin = New Padding(0, 8, 0, 12), .BackColor = ThemeCard}
        card.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 210))
        card.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        For rowIndex = 0 To 2
            card.RowStyles.Add(New RowStyle(SizeType.Absolute, 44))
        Next
        editor.Armed = New CheckBox With {.Name = "RaffleEnabled" & kind.ToString(), .Text = If(kind = RaffleBettingKind.Raffle, "Enable automatic raffles", "Enable regular betting"),
            .Dock = DockStyle.Fill, .Font = New Font("Segoe UI", 10.0F, FontStyle.Bold), .ForeColor = ThemeTextPrimary}
        card.Controls.Add(editor.Armed, 0, 0) : card.SetColumnSpan(editor.Armed, 2)
        editor.NumberMode = New ComboBox With {.Name = "RaffleNumberMode" & kind.ToString(), .DropDownStyle = ComboBoxStyle.DropDownList, .Dock = DockStyle.Fill}
        editor.NumberMode.Items.AddRange({"Random", "Use my number"})
        editor.NumberMode.SelectedIndex = If(profile.RandomNumberEnabled, 0, 1)
        editor.Number = RaffleNumberControl(100, Math.Clamp(profile.SelectedNumber, 1, 100)) : editor.Number.Minimum = 1
        editor.Number.Name = "RaffleNumber" & kind.ToString()
        Dim numberRow As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 2, .Margin = New Padding(0)}
        numberRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 65))
        numberRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 35))
        numberRow.Controls.Add(editor.NumberMode, 0, 0) : numberRow.Controls.Add(editor.Number, 1, 0)
        editor.Maximum = RaffleNumberControl(Long.MaxValue, Math.Max(0L, profile.MaximumEntryCost))
        editor.Maximum.Name = "RaffleMaximum" & kind.ToString()
        card.Controls.Add(New Label With {.Text = "Pick a number", .Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleRight, .ForeColor = ThemeTextSecondary}, 0, 1)
        card.Controls.Add(numberRow, 1, 1)
        card.Controls.Add(New Label With {.Text = "Maximum Rupiahs per entry", .Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleRight, .ForeColor = ThemeTextSecondary}, 0, 2)
        card.Controls.Add(editor.Maximum, 1, 2)
        body.Controls.Add(card)
        If kind = RaffleBettingKind.Raffle Then
            Dim itemNote As New Label With {.Name = "RaffleItemFeeNote", .AutoSize = True, .Dock = DockStyle.Top, .ForeColor = ThemeTextSecondary,
                .Margin = New Padding(0, 0, 0, 8), .Text = "Raffles may use 1 Vantu per entry; other item fees are skipped."}
            body.Controls.Add(itemNote)
            AddHandler scroll.SizeChanged, Sub() itemNote.MaximumSize = New Size(Math.Max(100, scroll.ClientSize.Width - scroll.Padding.Horizontal - 8), 0)
        End If
        Dim mappingButtons As New FlowLayoutPanel With {.AutoSize = True, .Dock = DockStyle.Top, .WrapContents = True, .FlowDirection = FlowDirection.LeftToRight,
            .BackColor = ThemeBg, .Margin = New Padding(0, 0, 0, 8)}
        Dim calibrate = CreateQuizButton("Calibrate Overlay") : calibrate.Name = "CalibrateRaffle" & kind.ToString()
        Dim preview = CreateQuizButton("Preview Mapping") : preview.Name = "PreviewRaffle" & kind.ToString()
        mappingButtons.Controls.AddRange({calibrate, preview})
        body.Controls.Add(mappingButtons)
        Dim information As New TableLayoutPanel With {.Name = "RaffleInformation" & kind.ToString(), .Dock = DockStyle.Top, .AutoSize = True, .MinimumSize = New Size(0, 94),
            .Height = 94, .ColumnCount = 1, .RowCount = 3, .BackColor = ThemeCard, .Padding = New Padding(14), .Margin = New Padding(0, 4, 0, 10)}
        For rowIndex = 0 To 2
            information.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        Next
        editor.Calibration = New Label With {.Name = "RaffleCalibration" & kind.ToString(), .AutoSize = True, .Dock = DockStyle.Top, .MinimumSize = New Size(0, 22), .Margin = New Padding(0), .ForeColor = ThemeTextSecondary}
        editor.Status = New Label With {.Name = "RaffleStatus" & kind.ToString(), .AutoSize = True, .Dock = DockStyle.Top, .MinimumSize = New Size(0, 22), .Margin = New Padding(0), .ForeColor = ThemeAccent, .Text = "OFF - enable when the selected game is ready."}
        editor.PreviewStatus = New Label With {.Name = "RafflePreviewStatus" & kind.ToString(), .AutoSize = True, .Dock = DockStyle.Top, .MinimumSize = New Size(0, 22), .Margin = New Padding(0), .ForeColor = ThemeTextSecondary,
            .Text = "Preview: open the event and choose Preview Mapping. No clicks are sent."}
        information.Controls.Add(editor.Calibration)
        information.Controls.Add(editor.Status)
        information.Controls.Add(editor.PreviewStatus)
        body.Controls.Add(information)
        Dim safety As New Label With {.Name = "RaffleSafety" & kind.ToString(), .Dock = DockStyle.Top, .Height = 44, .ForeColor = ThemeTextSecondary,
            .Text = "Keep the selected game in front, Background OFF and other automation stopped. One entry per event. Stop Bot / F12 turns both switches OFF. Maximum 0 allows free Rupiah entries."}
        body.Controls.Add(safety)
        editor.Preview = New PictureBox With {.Name = "RafflePreview" & kind.ToString(), .Dock = DockStyle.Top, .Height = 390, .BackColor = Color.Black,
            .BorderStyle = BorderStyle.FixedSingle, .SizeMode = PictureBoxSizeMode.Zoom, .TabStop = False}
        body.Controls.Add(editor.Preview)
        AddHandler scroll.SizeChanged,
            Sub()
                Dim available = Math.Max(100, scroll.ClientSize.Width - scroll.Padding.Horizontal - 8)
                description.MaximumSize = New Size(available, 0)
                description.Height = Math.Max(54, TextRenderer.MeasureText(description.Text, description.Font, New Size(available, Integer.MaxValue), TextFormatFlags.WordBreak).Height + 4)
                safety.MaximumSize = New Size(available, 0)
                safety.Height = Math.Max(44, TextRenderer.MeasureText(safety.Text, safety.Font, New Size(available, Integer.MaxValue), TextFormatFlags.WordBreak).Height + 4)
                Dim labelWidth = Math.Max(80, available - information.Padding.Horizontal - 6)
                For Each infoLabel As Label In New Label() {editor.Calibration, editor.Status, editor.PreviewStatus}
                    infoLabel.MaximumSize = New Size(labelWidth, 0)
                Next
                card.ColumnStyles(0).Width = Math.Min(210, Math.Max(150, available * 0.42F))
            End Sub
        _raffleEditors.Add(editor)
        ReadRaffleEditor(editor)
        UpdateRaffleEditorMode(editor)
        AddHandler editor.Armed.CheckedChanged, Sub() RaffleArmChanged(editor)
        AddHandler editor.NumberMode.SelectedIndexChanged, Sub()
            UpdateRaffleEditorMode(editor)
            RaffleSettingChanged(editor)
        End Sub
        AddHandler editor.Number.ValueChanged, Sub() RaffleSettingChanged(editor)
        AddHandler editor.Maximum.ValueChanged, Sub() RaffleSettingChanged(editor)
        AddHandler calibrate.Click, Async Sub() Await CalibrateRaffleAsync(editor)
        AddHandler preview.Click, Async Sub() Await PreviewRaffleAsync(editor)
        Return editor.Page
    End Function

    Private NotInheritable Class RaffleWorkflowTabControl
        Inherits TabControl

        Public Sub New()
            DrawMode = TabDrawMode.OwnerDrawFixed
            SizeMode = TabSizeMode.Fixed
            ItemSize = New Size(160, 36)
            Appearance = TabAppearance.FlatButtons
            Font = New Font("Segoe UI", 9.0F, FontStyle.Bold)
            BackColor = ThemeBg
        End Sub

        Protected Overrides Sub OnDrawItem(e As DrawItemEventArgs)
            If e.Index < 0 OrElse e.Index >= TabPages.Count Then Return
            Dim selected = e.Index = SelectedIndex
            Using fill As New SolidBrush(If(selected, ThemeCard, ThemeBg))
                e.Graphics.FillRectangle(fill, e.Bounds)
            End Using
            TextRenderer.DrawText(e.Graphics, TabPages(e.Index).Text, Font, e.Bounds, If(selected, ThemeAccent, ThemeTextSecondary),
                                  TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
            If selected Then
                Using accent As New Pen(ThemeAccent, 2)
                    e.Graphics.DrawLine(accent, e.Bounds.Left + 4, e.Bounds.Bottom - 2, e.Bounds.Right - 4, e.Bounds.Bottom - 2)
                End Using
            End If
        End Sub

        Protected Overrides Sub WndProc(ByRef message As Message)
            Const EraseBackground As Integer = &H14
            If message.Msg = EraseBackground Then
                Using drawing = Graphics.FromHdc(message.WParam), fill As New SolidBrush(ThemeBg)
                    drawing.FillRectangle(fill, New Rectangle(0, 0, ClientSize.Width, Math.Max(ItemSize.Height + 5, DisplayRectangle.Top)))
                End Using
                message.Result = New IntPtr(1)
                Return
            End If
            MyBase.WndProc(message)
        End Sub
    End Class

    Private Sub UpdateRaffleEditorMode(editor As RaffleEditor)
        editor.Number.Enabled = editor.NumberMode.SelectedIndex = 1
        If editor.Calibration IsNot Nothing Then editor.Calibration.Text = If(editor.Profile.UseCalibratedAreas,
            $"Search: one saved area ({editor.Profile.ReferenceWidth} x {editor.Profile.ReferenceHeight}); buttons are located again each scan.",
            "Search: full game window. Calibrate Overlay can narrow it to one broad area. Scans about once a second while enabled.")
    End Sub

    Private Sub ReadRaffleEditor(editor As RaffleEditor)
        RaffleBettingRules.ApplySimpleDefaults(editor.Profile, editor.Kind)
        editor.Profile.RandomNumberEnabled = editor.NumberMode.SelectedIndex = 0
        editor.Profile.SelectedNumber = CInt(editor.Number.Value)
        editor.Profile.MaximumEntryCost = CLng(editor.Maximum.Value)
    End Sub
    Private Sub RaffleSettingChanged(editor As RaffleEditor)
        If _raffleLoading OrElse _applyingSettings Then Return
        DisarmRaffleBetting("Settings changed; inspect the setup and enable manually.")
        ReadRaffleEditor(editor)
        editor.Choice = New RaffleBettingNumberChoice()
        SavePersistedListState(False)
    End Sub

    Private Function RaffleArmed() As Boolean
        Return _raffleEditors IsNot Nothing AndAlso _raffleEditors.Any(Function(e) e.Armed.Checked)
    End Function

    Private Function RaffleBlockReason(Optional allowSetup As Boolean = False) As String
        If _raffleClosing Then Return "Application is closing."
        If _raffleSetupBusy AndAlso Not allowSetup Then Return "Wait for the preview to finish."
        If WindowsInput.FocusBorrowEnabled OrElse WindowsInput.KeyboardOnlyMode Then Return "Turn Background mode OFF in Combat Full."
        If (_fullEngine IsNot Nothing AndAlso _fullEngine.IsRunning()) OrElse (_liteEngine IsNot Nothing AndAlso _liteEngine.IsRunning()) Then Return "Stop combat before enabling automatic entries."
        If _tradeRunning OrElse _tradeAnalyzing OrElse _resuRunning OrElse _quizSolveInProgress OrElse (chkQuizSolverEnabled IsNot Nothing AndAlso chkQuizSolverEnabled.Checked) Then Return "Stop Trade / RESU and turn Quiz Solver OFF first."
        If _workflowModes.Current <> OperatingMode.Idle AndAlso _workflowModes.Current <> OperatingMode.RaffleBetting Then Return "Another workflow owns game input."
        If IsLaunchAutoStartPending() Then Return "Stop automatic combat startup before enabling entries."
        If _extrasBusy OrElse Not Enabled Then Return "Finish the current operation first."
        Return ""
    End Function

    Private Sub RaffleArmChanged(editor As RaffleEditor)
        If _raffleLoading Then Return
        If Not editor.Armed.Checked Then
            _raffleCancellation?.Cancel()
            SetRaffleStatus(editor, "OFF. Reserved spending and the current event are retained.")
        Else
            ReadRaffleEditor(editor)
            Dim problem = RaffleBlockReason()
            Dim selected = GetSelectedProcessWindowForEdition(BotEdition.Full)
            If problem.Length = 0 AndAlso (Not IsPreferredKathanaWindow(selected) OrElse Not IsUsableQuizWindow(selected.MainWindowHandle)) Then problem = "Select a restored Full game window first."
            If problem.Length = 0 Then
                Dim client As NativeMethods.RECT
                If Not NativeMethods.GetClientRect(selected.MainWindowHandle, client) OrElse client.Right <= client.Left OrElse client.Bottom <= client.Top Then
                    problem = "Cannot read the game window. Restore it and turn this switch ON again."
                Else
                    If Not editor.Profile.UseCalibratedAreas Then RaffleBettingRules.ApplySimpleDefaults(editor.Profile, editor.Kind, client.Right - client.Left, client.Bottom - client.Top)
                    Dim runtimeProfile = editor.Profile.Clone()
                    RaffleBettingRules.ApplySimpleDefaults(runtimeProfile, editor.Kind, client.Right - client.Left, client.Bottom - client.Top)
                    If Not RaffleBettingRules.TryBindAutomaticFrame(runtimeProfile, client.Right - client.Left, client.Bottom - client.Top) Then
                        problem = "The saved search area is invalid. Draw one broad area in Calibrate Overlay or choose Use automatic detection."
                    Else
                        problem = RaffleBettingRules.ValidateProfile(runtimeProfile)
                    End If
                End If
            End If
            If problem.Length = 0 Then
                Try
                    AcquireRaffleSessionLease()
                Catch ex As Exception
                    problem = "Another bot copy is using the spending ledger, or it is not writable: " & ex.Message
                End Try
            End If
            If problem.Length = 0 Then problem = _raffleLedgerError
            If problem.Length > 0 Then
                _raffleLoading = True : editor.Armed.Checked = False : _raffleLoading = False
                SetRaffleStatus(editor, "Cannot enable: " & problem)
            Else
                editor.BoundWindow = selected.MainWindowHandle
                editor.BoundPid = selected.ProcessId
                SetRaffleStatus(editor, "ON — click the selected game window and keep it in front. Waiting for a matching event.")
            End If
        End If
        If RaffleArmed() Then _raffleTimer.Start() Else _raffleTimer.Stop()
        ReleaseRaffleSessionLeaseIfIdle()
        UpdateAttackButtonAppearance(False)
    End Sub

    Private Sub SetRaffleStatus(editor As RaffleEditor, text As String)
        Dim record = RaffleRecord(editor)
        editor.Status.Text = text & If(record.Latched, " This event was already attempted; waiting for it to close.", "")
    End Sub

    Private Shared Function RaffleReservedItems(ledger As RaffleBettingLedger, name As String) As Long
        Dim count As Long
        If ledger.ItemSpent IsNot Nothing Then ledger.ItemSpent.TryGetValue(RaffleBettingRules.NormalizeWords(name), count)
        Return count
    End Function

    Private Function RaffleRecord(editor As RaffleEditor) As RaffleBettingSessionRecord
        If _raffleSession Is Nothing Then _raffleSession = New RaffleBettingSession()
        Return If(editor.Kind = RaffleBettingKind.Raffle, _raffleSession.Raffle, _raffleSession.RegularBet)
    End Function

    Private Sub LoadRaffleSession()
        Try
            _raffleSession = RaffleBettingSessionStore.Load(RaffleLedgerPath)
            _raffleLedgerError = ""
        Catch ex As Exception
            _raffleSession = New RaffleBettingSession()
            _raffleLedgerError = "Entry history cannot be read; automatic entries are paused. " & ex.Message
        End Try
        For Each editor In _raffleEditors
            editor.Gate = New RaffleBettingGate(RaffleRecord(editor).Latched)
            SetRaffleStatus(editor, If(_raffleLedgerError.Length > 0, _raffleLedgerError, "OFF - enable when the selected game is ready."))
        Next
    End Sub

    Private Sub SaveRaffleSession()
        If _raffleSessionLease Is Nothing Then Throw New InvalidOperationException("Exclusive spending ledger ownership was lost.")
        RaffleBettingSessionStore.Save(RaffleLedgerPath, _raffleSession)
    End Sub

    Private Sub AcquireRaffleSessionLease()
        If _raffleSessionLease IsNot Nothing Then Return
        IO.Directory.CreateDirectory(PersistDirectoryPath)
        _raffleSessionLease = New IO.FileStream(RaffleLedgerPath & ".lock", IO.FileMode.OpenOrCreate, IO.FileAccess.ReadWrite, IO.FileShare.None)
        LoadRaffleSession()
    End Sub

    Private Sub ReleaseRaffleSessionLeaseIfIdle()
        If _raffleBusy OrElse RaffleArmed() Then Return
        _raffleSessionLease?.Dispose()
        _raffleSessionLease = Nothing
    End Sub

    Private Sub DisarmRaffleBetting(reason As String)
        _raffleCancellation?.Cancel()
        _raffleTimer?.Stop()
        If _raffleEditors Is Nothing Then Return
        _raffleLoading = True
        Try
            For Each editor In _raffleEditors
                editor.Armed.Checked = False
                SetRaffleStatus(editor, reason)
            Next
        Finally
            _raffleLoading = False
        End Try
        ReleaseRaffleSessionLeaseIfIdle()
    End Sub

    Private Async Sub RaffleTimerTick(sender As Object, args As EventArgs)
        If _raffleBusy OrElse Not RaffleArmed() Then Return
        Dim block = RaffleBlockReason()
        If block.Length > 0 Then
            DisarmRaffleBetting("Paused: " & block & " Enable manually when ready.")
            Return
        End If
        _raffleBusy = True
        _raffleCancellation?.Dispose()
        _raffleCancellation = New CancellationTokenSource()
        Dim token = _raffleCancellation.Token
        Dim ownsMode As Boolean
        Try
            Dim selected = GetSelectedProcessWindowForEdition(BotEdition.Full)
            If Not IsPreferredKathanaWindow(selected) Then Throw New InvalidOperationException("Selected game window changed or closed; select it again.")
            Dim hwnd = selected.MainWindowHandle, pid = selected.ProcessId
            If _raffleEditors.Any(Function(e) e.Armed.Checked AndAlso (e.BoundWindow <> hwnd OrElse e.BoundPid <> pid)) Then Throw New InvalidOperationException("The selected window changed after enabling. Check the character and enable again.")
            If Not RaffleWindowValid(hwnd, pid, Nothing, False) Then
                For Each editor In _raffleEditors.Where(Function(e) e.Armed.Checked)
                    SetRaffleStatus(editor, "Waiting — restore the selected game and click it to give it foreground focus.")
                    editor.Gate.Observe(False, False, DateTimeOffset.UtcNow)
                Next
                Return
            End If
            ownsMode = _workflowModes.Transition(OperatingMode.RaffleBetting, "raffle/betting observation")
            If Not ownsMode Then Return
            Dim candidates As New List(Of (Editor As RaffleEditor, Profile As RaffleBettingProfile))()
            Dim matchingPanels As Integer
            For Each editor In _raffleEditors.Where(Function(e) e.Armed.Checked)
                Dim profile = editor.Profile.Clone()
                Using observation = Await ReadRaffleObservationAsync(hwnd, pid, profile, token, editor.Gate.IsLatched)
                    Dim wasLatched = editor.Gate.IsLatched
                    Dim observedAt = DateTimeOffset.UtcNow
                    Dim eventVisible = observation.Present OrElse observation.OldControlsVisible
                    Dim readable = Not String.IsNullOrWhiteSpace(observation.PanelText)
                    Dim eligible = editor.Gate.Observe(eventVisible, readable, observedAt)
                    editor.Choice.Observe(eventVisible, readable, observedAt)
                    If observation.Present AndAlso observation.Layout IsNot Nothing Then
                        If Not editor.Gate.IsLatched Then
                            profile.SelectedNumber = editor.Choice.Choose(observation.Layout.Buttons.Keys, profile.RandomNumberEnabled, profile.SelectedNumber, observedAt)
                        ElseIf profile.RandomNumberEnabled AndAlso editor.Choice.CurrentNumber > 0 Then
                            profile.SelectedNumber = editor.Choice.CurrentNumber
                        End If
                        observation.NumberMatches = observation.Layout.Buttons.TryGetValue(profile.SelectedNumber, observation.Cell)
                        If Not observation.NumberMatches Then observation.DetectionReason = $"number {profile.SelectedNumber} is not available in this dialog"
                    End If
                    If observation.Present Then matchingPanels += 1
                    If wasLatched <> editor.Gate.IsLatched Then
                        RaffleRecord(editor).Latched = editor.Gate.IsLatched
                        SaveRaffleSession()
                    End If
                    ShowRaffleFrame(editor, observation.Frame, profile, observation.Layout)
                    If Not observation.Present Then
                        SetRaffleStatus(editor, If(observation.DetectionReason.Length > 0, "Waiting — " & observation.DetectionReason, "Watching — matching event words are absent or unreadable."))
                    ElseIf editor.Gate.IsLatched OrElse Not eligible Then
                        SetRaffleStatus(editor, "Already attempted this event. Waiting for it to clear.")
                    ElseIf Not observation.Actionable OrElse Not RaffleBettingRules.MatchesTrigger(observation.SubmitText, profile.SubmitWords) Then
                        SetRaffleStatus(editor, "Skipped — " & If(observation.DetectionReason.Length > 0, observation.DetectionReason, "unreadable entry cost, selected number or submit button") & ". Entry OCR: " & observation.CostText)
                    Else
                        candidates.Add((editor, profile))
                    End If
                End Using
            Next
            If matchingPanels > 1 Then
                For Each candidate In candidates
                    SetRaffleStatus(candidate.Editor, "Skipped - the dialog type is ambiguous. Enable only the matching raffle or betting switch.")
                Next
                Return
            End If
            If candidates.Count = 1 Then Await SubmitRaffleEntryAsync(candidates(0).Editor, candidates(0).Profile, hwnd, pid, token)
        Catch ex As OperationCanceledException
            ' Stop, F12, changed settings and toggle changes cancel every pending stage.
        Catch ex As Exception
            DisarmRaffleBetting("Paused: " & ex.Message & " Inspect the game, then enable manually.")
            AppendLog("Raffles / betting paused: " & ex.Message)
        Finally
            If ownsMode AndAlso _workflowModes.Current = OperatingMode.RaffleBetting Then _workflowModes.Transition(OperatingMode.Idle, "raffle/betting observation finished")
            _raffleBusy = False
            ReleaseRaffleSessionLeaseIfIdle()
            If Not _raffleClosing Then UpdateAttackButtonAppearance(False)
        End Try
    End Sub

    Private Function RaffleWindowValid(hwnd As IntPtr, pid As Integer, profile As RaffleBettingProfile, requireIdle As Boolean) As Boolean
        Dim current = GetSelectedProcessWindowForEdition(BotEdition.Full)
        If current Is Nothing OrElse current.MainWindowHandle <> hwnd OrElse current.ProcessId <> pid OrElse pid <= 0 OrElse Not IsUsableQuizWindow(hwnd) Then Return False
        Dim actualPid As UInteger
        If NativeMethods.GetWindowThreadProcessId(hwnd, actualPid) = 0 OrElse actualPid <> CUInt(pid) OrElse NativeMethods.GetForegroundWindow() <> hwnd Then Return False
        If WindowsInput.FocusBorrowEnabled OrElse WindowsInput.KeyboardOnlyMode OrElse _raffleClosing Then Return False
        If requireIdle AndAlso RaffleBlockReason().Length > 0 Then Return False
        If profile IsNot Nothing Then
            Dim client As NativeMethods.RECT
            If Not NativeMethods.GetClientRect(hwnd, client) OrElse Not RaffleBettingRules.IsSameLayout(profile, client.Right - client.Left, client.Bottom - client.Top) Then Return False
        End If
        Return True
    End Function

    Private Async Function ReadRaffleObservationAsync(hwnd As IntPtr, pid As Integer, profile As RaffleBettingProfile, token As CancellationToken, Optional readAbsentControls As Boolean = False, Optional allowClientResize As Boolean = True) As Task(Of RaffleObservation)
        token.ThrowIfCancellationRequested()
        If Not RaffleWindowValid(hwnd, pid, If(allowClientResize AndAlso profile.AutomaticLayoutEnabled, Nothing, profile), True) Then Throw New InvalidOperationException("Game focus, process or active entry size changed. Restore the selected game and inspect it before enabling again.")
        Dim observation As New RaffleObservation()
        Try
            observation.Frame = BotEngine.CaptureClient(hwnd)
            observation.CapturedTick = Environment.TickCount64
            If observation.Frame Is Nothing Then Throw New InvalidOperationException("Fresh game capture unavailable.")
            If Not allowClientResize AndAlso Not RaffleBettingRules.IsSameLayout(profile, observation.Frame.Width, observation.Frame.Height) Then Throw New InvalidOperationException("The game resized during entry. No further click will be sent.")
            Await Task.Run(Sub() AnalyzeRaffleObservation(observation, profile, token, readAbsentControls), token)
            token.ThrowIfCancellationRequested()
            If Not RaffleWindowValid(hwnd, pid, profile, True) Then Throw New InvalidOperationException("The selected game changed during OCR.")
            Return observation
        Catch
            observation.Dispose()
            Throw
        End Try
    End Function

    Private Shared Sub AnalyzeRaffleObservation(observation As RaffleObservation, profile As RaffleBettingProfile, token As CancellationToken, readAbsentControls As Boolean,
                                               Optional readRegions As Func(Of Bitmap, List(Of OcrReader.OcrTextRegion)) = Nothing,
                                               Optional readNumber As Func(Of Bitmap, String) = Nothing)
        token.ThrowIfCancellationRequested()
        If observation.Frame Is Nothing OrElse Not RaffleBettingRules.TryBindAutomaticFrame(profile, observation.Frame.Width, observation.Frame.Height) Then Throw New InvalidOperationException("The saved search area is invalid for this game image. Use Calibrate Overlay or automatic full-window detection.")
        observation.EffectiveProfile = profile.Clone()
        If profile.AutomaticLayoutEnabled Then
            Dim search As New Rectangle(profile.PanelRegion.X, profile.PanelRegion.Y, profile.PanelRegion.W, profile.PanelRegion.H)
            Dim lines As List(Of OcrReader.OcrTextRegion)
            Using crop = RaffleBettingImages.CropExact(observation.Frame, profile, profile.PanelRegion)
                If crop Is Nothing Then Throw New InvalidOperationException("Calibrate a valid search area inside the current game snapshot.")
                lines = If(readRegions, AddressOf OcrReader.ReadScreenTextRegionsIsolated).Invoke(crop)
            End Using
            token.ThrowIfCancellationRequested()
            observation.PanelText = String.Join(Environment.NewLine, lines.Select(Function(line) line.Text))
            observation.Present = RaffleBettingRules.MatchesTrigger(observation.PanelText, profile.TriggerWords)
            Dim reason As String = ""
            observation.Layout = RaffleBettingLayoutDetector.Detect(observation.Frame, search, lines, profile.SubmitWords, reason, If(readNumber, Function(crop) ReadRaffleNumberCrop(crop, token)))
            If observation.Layout IsNot Nothing AndAlso Not RaffleBettingRules.MatchesCalibratedAreas(profile, observation.Layout) Then
                observation.Layout = Nothing
                reason = "the complete dialog extends outside the search area; enlarge it in Calibrate Overlay"
            End If
            observation.DetectionReason = reason
            If observation.Layout Is Nothing Then
                observation.Present = False
                observation.OldControlsVisible = RaffleBettingLayoutDetector.HasEventEvidence(observation.Frame, search, lines, profile.SubmitWords)
                Return
            End If
            Dim layout = observation.Layout
            observation.Present = RaffleBettingRules.MatchesTrigger(layout.SubmitText, profile.SubmitWords)
            observation.LayoutIdentity = layout.Identity
            observation.EffectiveProfile.PanelRegion = ToRaffleRegion(layout.PanelRegion)
            observation.EffectiveProfile.GridRegion = ToRaffleRegion(layout.GridRegion)
            observation.EffectiveProfile.CostRegion = ToRaffleRegion(layout.CostRegion)
            observation.EffectiveProfile.SubmitRegion = ToRaffleRegion(layout.SubmitRegion)
            observation.CostText = layout.EntryText
            observation.SubmitText = layout.SubmitText
            observation.EntryCost = RaffleBettingRules.ParseEntryCost(observation.CostText)
            observation.OldControlsVisible = True
            observation.NumberMatches = layout.Buttons.TryGetValue(profile.SelectedNumber, observation.Cell)
            If Not observation.NumberMatches Then observation.DetectionReason = $"selected number {profile.SelectedNumber} is unavailable in the detected 1–{layout.NumberCount} grid"
        Else
            observation.PanelText = ReadRaffleCrop(observation.Frame, profile, profile.PanelRegion)
            observation.Present = RaffleBettingRules.MatchesTrigger(observation.PanelText, profile.TriggerWords)
            If Not observation.Present AndAlso Not readAbsentControls Then Return
            observation.CostText = ReadRaffleCrop(observation.Frame, profile, profile.CostRegion)
            observation.EntryCost = RaffleBettingRules.ParseEntryCost(observation.CostText)
            observation.SubmitText = ReadRaffleCrop(observation.Frame, profile, profile.SubmitRegion)
            observation.Cell = RaffleBettingRules.CellBounds(profile, profile.SelectedNumber)
            Using image = QuizImageTools.Crop(observation.Frame, observation.Cell)
                observation.NumberMatches = RaffleBettingRules.IsSelectedNumber(OcrReader.ReadScreenTextIsolated(image), profile.SelectedNumber)
            End Using
            observation.LayoutIdentity = "manual:" & observation.Cell.ToString() & ":" & profile.SubmitRegion.X.ToString() & ":" & profile.SubmitRegion.Y.ToString()
            observation.OldControlsVisible = observation.EntryCost IsNot Nothing AndAlso observation.NumberMatches AndAlso RaffleBettingRules.MatchesTrigger(observation.SubmitText, profile.SubmitWords)
        End If
    End Sub

    Private Shared Function ToRaffleRegion(area As Rectangle) As RectRegion
        Return New RectRegion(area.X, area.Y, area.Width, area.Height)
    End Function

    Private Shared Function ReadRaffleNumberCrop(crop As Bitmap, token As CancellationToken) As String
        token.ThrowIfCancellationRequested()
        Dim scale = Math.Max(1, Math.Min(3, Math.Min(2048 \ Math.Max(1, crop.Width), 512 \ Math.Max(1, crop.Height))))
        Using enlarged As New Bitmap(crop.Width * scale, crop.Height * scale, Imaging.PixelFormat.Format24bppRgb)
            Using drawing = System.Drawing.Graphics.FromImage(enlarged)
                drawing.InterpolationMode = Drawing2D.InterpolationMode.NearestNeighbor
                drawing.PixelOffsetMode = Drawing2D.PixelOffsetMode.Half
                drawing.DrawImage(crop, New Rectangle(0, 0, enlarged.Width, enlarged.Height))
            End Using
            Dim text = OcrReader.ReadScreenTextIsolated(enlarged)
            token.ThrowIfCancellationRequested()
            Return text
        End Using
    End Function

    Private Shared Function RaffleEntryLabel(cost As RaffleEntryCost) As String
        If cost Is Nothing Then Return "unreadable"
        Return If(cost.Kind = RaffleEntryCostKind.Item, cost.ItemName & " x" & cost.ItemCount.ToString("N0"), cost.Rupiahs.ToString("N0") & " Rupiahs")
    End Function

    Private Shared Function ReadRaffleCrop(frame As Bitmap, profile As RaffleBettingProfile, area As RectRegion) As String
        Using crop = RaffleBettingImages.CropExact(frame, profile, area)
            If crop Is Nothing Then Throw New InvalidOperationException("The detected dialog moved outside the current game image.")
            Return OcrReader.ReadScreenTextIsolated(crop)
        End Using
    End Function

    Private Async Function SubmitRaffleEntryAsync(editor As RaffleEditor, profile As RaffleBettingProfile, hwnd As IntPtr, pid As Integer, token As CancellationToken) As Task
        ' Two independently captured observations must agree before any reservation/input.
        ' Each resize-enabled read starts from saved calibration. Repeatedly
        ' scaling an already rounded runtime area would gradually widen it.
        Dim configured = editor.Profile.Clone()
        configured.SelectedNumber = profile.SelectedNumber
        Dim firstProfile = configured.Clone()
        Using first = Await ReadRaffleObservationAsync(hwnd, pid, firstProfile, token)
            Await Task.Delay(250, token)
            Dim secondProfile = configured.Clone()
            Using second = Await ReadRaffleObservationAsync(hwnd, pid, secondProfile, token)
                profile = secondProfile
                If first.Frame.Size <> second.Frame.Size OrElse Not first.Actionable OrElse Not second.Actionable OrElse first.EntryCost.Identity <> second.EntryCost.Identity OrElse first.LayoutIdentity <> second.LayoutIdentity OrElse
                    Not RaffleBettingRules.MatchesTrigger(first.SubmitText, profile.SubmitWords) OrElse Not RaffleBettingRules.MatchesTrigger(second.SubmitText, profile.SubmitWords) Then
                    SetRaffleStatus(editor, "Skipped — event, price, number or submit control did not remain stable.")
                    Return
                End If
                Dim cost = second.EntryCost
                Dim record = RaffleRecord(editor)
                token.ThrowIfCancellationRequested()
                If Not editor.Armed.Checked Then Return
                Dim cell = second.Cell
                Dim diagnostic As String = ""
                If Not RaffleObservationFresh(hwnd, pid, profile, second, token, diagnostic) Then
                    SetRaffleStatus(editor, "Skipped before reserving — " & diagnostic)
                    Return
                End If
                If Not record.Ledger.TryReserveEntry(cost, profile) Then
                    SetRaffleStatus(editor, "Skipped - " & RaffleEntryLabel(cost) & " exceeds your per-entry Rupiah maximum or is an unsupported item fee. Raffles support only 1 Vantu; regular bets support Rupiahs or free entry.")
                    Return
                End If
                editor.Gate.Observe(True, True, DateTimeOffset.UtcNow)
                If Not editor.Gate.TryLatch() Then Throw New InvalidOperationException("This event is already consumed.")
                record.Latched = True
                ' A durable reservation precedes even number selection. Never retry uncertain input.
                SaveRaffleSession()
                token.ThrowIfCancellationRequested()
                If Not editor.Armed.Checked OrElse Not RaffleWindowValid(hwnd, pid, profile, True) Then Throw New OperationCanceledException(token)
                If Not ClickFreshRaffleControl(hwnd, pid, profile, second, cell, token, diagnostic) Then Throw New InvalidOperationException("Number selection was uncertain or stale: " & diagnostic)
                Await Task.Delay(300, token)
                Using ready = Await ReadRaffleObservationAsync(hwnd, pid, profile, token, allowClientResize:=False)
                    If Not ready.Present OrElse Not ready.NumberMatches OrElse ready.EntryCost Is Nothing OrElse ready.EntryCost.Identity <> cost.Identity OrElse ready.LayoutIdentity <> second.LayoutIdentity OrElse ready.Cell <> cell OrElse Not RaffleBettingRules.MatchesTrigger(ready.SubmitText, profile.SubmitWords) Then Throw New InvalidOperationException("The dialog changed after number selection. No retry will be sent for this event.")
                    Dim baseline = RaffleBettingImages.SampleCellColor(ready.Frame, cell)
                    token.ThrowIfCancellationRequested()
                    If baseline Is Nothing OrElse Not editor.Armed.Checked OrElse Not RaffleWindowValid(hwnd, pid, profile, True) Then Throw New InvalidOperationException("Cannot verify selected cell before submission.")
                    Dim submit = ready.EffectiveProfile.SubmitRegion
                    If Not ClickFreshRaffleControl(hwnd, pid, profile, ready, New Rectangle(submit.X, submit.Y, submit.W, submit.H), token, diagnostic) Then Throw New InvalidOperationException("Submit delivery was uncertain or stale: " & diagnostic)
                    SetRaffleStatus(editor, "Submitted once — waiting for the number's stable color change.")
                    Dim previous As RaffleBettingColorSignature = Nothing
                    For attempt = 1 To 8
                        Await Task.Delay(400, token)
                        token.ThrowIfCancellationRequested()
                        If Not RaffleWindowValid(hwnd, pid, profile, True) Then Throw New InvalidOperationException("Focus/window changed after submission; result uncertain.")
                        Using frame = BotEngine.CaptureClient(hwnd)
                            If frame Is Nothing OrElse Not RaffleBettingRules.IsSameLayout(profile, frame.Width, frame.Height) Then Throw New InvalidOperationException("Capture unavailable after submission.")
                            Dim changed = RaffleBettingImages.ColorChanged(frame, cell, baseline, profile.ConfirmationColorDelta)
                            Dim current = RaffleBettingImages.SampleCellColor(frame, cell)
                            If changed Then
                                Dim confirmationValid = Await Task.Run(Function()
                                    If Not RaffleBettingRules.MatchesTrigger(ReadRaffleCrop(frame, profile, ready.EffectiveProfile.PanelRegion), profile.TriggerWords) Then Return False
                                    Using crop = QuizImageTools.Crop(frame, cell)
                                        Return RaffleBettingRules.IsSelectedNumber(OcrReader.ReadScreenTextIsolated(crop), profile.SelectedNumber)
                                    End Using
                                End Function, token)
                                token.ThrowIfCancellationRequested()
                                changed = confirmationValid AndAlso RaffleWindowValid(hwnd, pid, profile, True)
                            End If
                            If changed AndAlso previous IsNot Nothing AndAlso RaffleBettingImages.SimilarColors(previous, current) Then
                                ShowRaffleFrame(editor, frame, profile, ready.Layout)
                                SetRaffleStatus(editor, $"Confirmed: number {profile.SelectedNumber} changed color after submission. Reserved {RaffleEntryLabel(cost)}.")
                                AppendLog($"{editor.Caption}: submitted number {profile.SelectedNumber} once; color confirmed; reserved {RaffleEntryLabel(cost)}.")
                                Return
                            End If
                            previous = If(changed, current, Nothing)
                        End Using
                    Next
                    Throw New InvalidOperationException("No stable post-submit color change. No retry will be sent; reserved cost retained. Inspect the game before enabling again.")
                End Using
            End Using
        End Using
    End Function

    Private Function ClickFreshRaffleControl(hwnd As IntPtr, pid As Integer, profile As RaffleBettingProfile, expected As RaffleObservation, target As Rectangle, token As CancellationToken, ByRef diagnostic As String) As Boolean
        If Not RaffleObservationFresh(hwnd, pid, profile, expected, token, diagnostic) Then Return False
        Return BotEngine.LeftClickVerifiedAtClientPoint(hwnd, target.X + target.Width \ 2, target.Y + target.Height \ 2, diagnostic)
    End Function

    Private Function RaffleObservationFresh(hwnd As IntPtr, pid As Integer, profile As RaffleBettingProfile, expected As RaffleObservation, token As CancellationToken, ByRef diagnostic As String) As Boolean
        token.ThrowIfCancellationRequested()
        diagnostic = ""
        If Environment.TickCount64 - expected.CapturedTick > 1500 OrElse Not RaffleWindowValid(hwnd, pid, profile, True) Then
            diagnostic = "observation older than 1.5 seconds or focus/window changed"
            Return False
        End If
        Using fresh = BotEngine.CaptureClient(hwnd)
            If fresh Is Nothing OrElse Not RaffleBettingRules.IsSameLayout(profile, fresh.Width, fresh.Height) Then Return False
            Dim cell = expected.Cell
            Dim geometry = expected.EffectiveProfile
            If geometry Is Nothing OrElse cell.IsEmpty Then Return False
            ' The search area and other players' numbers can animate. Only the observed entry
            ' price and the two controls about to receive input must remain visually unchanged.
            Dim targets = If(profile.AutomaticLayoutEnabled,
                New RectRegion() {geometry.CostRegion, geometry.SubmitRegion, ToRaffleRegion(cell)},
                New RectRegion() {geometry.PanelRegion, geometry.GridRegion, geometry.CostRegion, geometry.SubmitRegion, ToRaffleRegion(cell)})
            For Each area In targets
                Using oldCrop = RaffleBettingImages.CropExact(expected.Frame, profile, area), newCrop = RaffleBettingImages.CropExact(fresh, profile, area)
                    If oldCrop Is Nothing OrElse newCrop Is Nothing OrElse QuizImageTools.PerceptualHash(oldCrop) <> QuizImageTools.PerceptualHash(newCrop) Then
                        diagnostic = "event controls changed since OCR"
                        Return False
                    End If
                End Using
            Next
        End Using
        token.ThrowIfCancellationRequested()
        If Environment.TickCount64 - expected.CapturedTick > 1500 OrElse Not RaffleWindowValid(hwnd, pid, profile, True) Then Return False
        Return True
    End Function

    Private Sub ShowRaffleFrame(editor As RaffleEditor, frame As Bitmap, profile As RaffleBettingProfile, Optional layout As RaffleBettingDetectedLayout = Nothing)
        If editor Is Nothing OrElse frame Is Nothing OrElse editor.Preview Is Nothing OrElse editor.Preview.IsDisposed Then Return
        Dim annotated = RaffleBettingImages.BuildOverlayPreview(frame, profile, layout)
        If annotated Is Nothing Then Return
        Dim old = editor.Preview.Image : editor.Preview.Image = annotated : old?.Dispose()
        If editor.PreviewStatus IsNot Nothing Then
            Dim current = profile.Clone()
            editor.PreviewStatus.Text = If(Not RaffleBettingRules.TryBindAutomaticFrame(current, frame.Width, frame.Height),
                $"{editor.Caption} preview: invalid search area; draw a new area or use automatic detection.",
                If(layout IsNot Nothing, $"{editor.Caption} preview: {layout.NumberCount} current numbers; {layout.SubmitText}. Green = detected numbers, cyan = current submit button.",
                    If(profile.UseCalibratedAreas, $"{editor.Caption} preview: gold = search area. Number and submit positions are found again when a dialog appears.", $"{editor.Caption} preview: full game search; waiting for a recognized dialog.")))
        End If
    End Sub

    Private Async Function CalibrateRaffleAsync(editor As RaffleEditor) As Task
        If _raffleSetupBusy Then Return
        _raffleSetupBusy = True
        Dim saved As Boolean
        Try
            Using frame = Await RaffleSetupSnapshotAsync(editor)
                Using dialog As New RaffleBettingCalibrationForm(frame, editor.Profile, editor.Caption)
                    _raffleCalibration = dialog
                    If dialog.ShowDialog(Me) <> DialogResult.OK OrElse _raffleClosing Then Return
                    Dim result = dialog.ResultProfile
                    If result Is Nothing Then Return
                    RaffleBettingRules.ApplySimpleDefaults(result, editor.Kind)
                    Dim problem = RaffleBettingRules.ValidateProfile(result)
                    If problem.Length > 0 Then Throw New InvalidOperationException(problem)
                    editor.Profile = result
                    If editor.Kind = RaffleBettingKind.Raffle Then _raffleSettings.Raffle = result Else _raffleSettings.RegularBet = result
                    editor.Choice = New RaffleBettingNumberChoice()
                    ReadRaffleEditor(editor)
                    UpdateRaffleEditorMode(editor)
                    SavePersistedListState(True)
                    ShowRaffleFrame(editor, frame, editor.Profile)
                    SetRaffleStatus(editor, "Search area saved. Both switches remain OFF; check Preview Mapping before enabling.")
                    saved = True
                End Using
            End Using
        Catch ex As Exception
            SetRaffleStatus(editor, "Calibration: " & ex.Message)
        Finally
            _raffleCalibration = Nothing
            _raffleSetupBusy = False
        End Try
        If saved AndAlso Not _raffleClosing Then Await PreviewRaffleAsync(editor)
    End Function
    Private Async Function RaffleSetupSnapshotAsync(editor As RaffleEditor) As Task(Of Bitmap)
        DisarmRaffleBetting("Setup / preview — both workflows OFF.")
        If _raffleBusy Then Throw New InvalidOperationException("Wait for the cancelled scan to finish, then retry.")
        If RaffleBlockReason(True).Length > 0 Then Throw New InvalidOperationException(RaffleBlockReason(True))
        Dim selected = GetSelectedProcessWindowForEdition(BotEdition.Full)
        If Not IsPreferredKathanaWindow(selected) OrElse Not IsUsableQuizWindow(selected.MainWindowHandle) Then Throw New InvalidOperationException("Select a restored Full game window first.")
        If Not WindowsInput.TryRestoreGameForeground(selected.MainWindowHandle, CUInt(selected.ProcessId)) Then Throw New InvalidOperationException("Click the game window, then refresh the preview.")
        Await Task.Delay(250)
        If _raffleClosing OrElse RaffleBlockReason(True).Length > 0 OrElse Not RaffleWindowValid(selected.MainWindowHandle, selected.ProcessId, Nothing, False) Then Throw New InvalidOperationException("Game focus/window changed before the snapshot.")
        Dim frame = BotEngine.CaptureClient(selected.MainWindowHandle)
        If frame Is Nothing Then Throw New InvalidOperationException("Cannot capture the selected game window.")
        Return frame
    End Function

    Private Async Function PreviewRaffleAsync(editor As RaffleEditor) As Task
        If _raffleSetupBusy Then Return
        _raffleSetupBusy = True
        Try
            Using frame = Await RaffleSetupSnapshotAsync(editor)
                Dim profile = editor.Profile.Clone()
                RaffleBettingRules.ApplySimpleDefaults(profile, editor.Kind, frame.Width, frame.Height)
                If Not RaffleBettingRules.TryBindAutomaticFrame(profile, frame.Width, frame.Height) Then Throw New InvalidOperationException("The saved search area is invalid. Draw a new broad area or use automatic detection.")
                ShowRaffleFrame(editor, frame, profile)
                Dim problem = RaffleBettingRules.ValidateProfile(profile)
                If problem.Length > 0 Then Throw New InvalidOperationException(problem)
                Using observation As New RaffleObservation With {.Frame = New Bitmap(frame), .CapturedTick = Environment.TickCount64}
                    Await Task.Run(Sub() AnalyzeRaffleObservation(observation, profile, CancellationToken.None, True))
                    If observation.Layout IsNot Nothing Then
                        ShowRaffleFrame(editor, observation.Frame, profile, observation.Layout)
                        SetRaffleStatus(editor, $"Preview: {observation.Layout.NumberCount} numbers detected; entry {RaffleEntryLabel(observation.EntryCost)}; button {observation.SubmitText}. Both switches are OFF; no clicks sent.")
                    Else
                        ShowRaffleFrame(editor, observation.Frame, profile)
                        SetRaffleStatus(editor, "Preview: " & If(observation.DetectionReason.Length > 0, observation.DetectionReason, "open the matching raffle or betting dialog in the selected game") & If(profile.UseCalibratedAreas, ". Search area shown; no clicks sent.", ". Screenshot shown; no clicks sent."))
                    End If
                End Using
            End Using
        Catch ex As Exception
            SetRaffleStatus(editor, "Preview: " & ex.Message)
        Finally
            _raffleSetupBusy = False
        End Try
    End Function
    Private Function BuildPersistedRaffleBettingState() As RaffleBettingSettings
        If _raffleSettings Is Nothing Then Return New RaffleBettingSettings()
        Return New RaffleBettingSettings With {.Raffle = _raffleSettings.Raffle.Clone(), .RegularBet = _raffleSettings.RegularBet.Clone()}
    End Function

    Private Sub ApplyPersistedRaffleBettingState(settings As RaffleBettingSettings)
        DisarmRaffleBetting("Settings loaded - enable manually when the game is ready.")
        _raffleSettings = If(settings, New RaffleBettingSettings())
        If _raffleEditors Is Nothing Then Return
        _raffleLoading = True
        Try
            For Each editor In _raffleEditors
                Dim profile = If(If(editor.Kind = RaffleBettingKind.Raffle, _raffleSettings.Raffle, _raffleSettings.RegularBet), New RaffleBettingProfile())
                RaffleBettingRules.ApplySimpleDefaults(profile, editor.Kind)
                editor.Profile = profile
                editor.Choice = New RaffleBettingNumberChoice()
                If editor.Kind = RaffleBettingKind.Raffle Then _raffleSettings.Raffle = profile Else _raffleSettings.RegularBet = profile
                editor.NumberMode.SelectedIndex = If(profile.RandomNumberEnabled, 0, 1)
                editor.Number.Value = Math.Clamp(profile.SelectedNumber, 1, 100)
                editor.Maximum.Value = Math.Max(0L, profile.MaximumEntryCost)
                ReadRaffleEditor(editor)
                UpdateRaffleEditorMode(editor)
                SetRaffleStatus(editor, "OFF - settings loaded. Your number and per-entry maximum are saved.")
            Next
        Finally
            _raffleLoading = False
        End Try
    End Sub
    Private Sub ShutdownRaffleBetting()
        _raffleClosing = True
        DisarmRaffleBetting("Application closing.")
        _raffleCalibration?.Close()
        _raffleTimer?.Dispose()
        If _raffleEditors Is Nothing Then Return
        For Each editor In _raffleEditors
            If editor.Preview Is Nothing OrElse editor.Preview.IsDisposed Then Continue For
            editor.Preview.Image?.Dispose()
            editor.Preview.Image = Nothing
        Next
    End Sub
End Class
