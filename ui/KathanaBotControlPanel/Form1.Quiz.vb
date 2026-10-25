Imports System.Threading
Imports System.Threading.Tasks
Imports System.Text.Json
Imports System.Text.Json.Serialization
Imports System.Diagnostics

Partial Public Class Form1
    Private Const DefaultQuizModel As String = QuizOpenAiClient.DefaultModel
    Private ReadOnly _quizScanTimer As New System.Windows.Forms.Timer()
    Private _quizCancellation As CancellationTokenSource
    Private _quizSolveInProgress As Boolean
    ' Retained for the party-message collection editor's legacy mode switch.
    ' Feature access is permanent; it no longer depends on a Home-page code or saved marker.
    Private _quizUnlocked As Boolean = True
    Private _quizSettingsLoading As Boolean
    Private ReadOnly _quizApiKeyStore As New QuizApiKeyStore()
    Private _quizApiKey As String = ""
    Private _quizReferenceWidth As Integer
    Private _quizReferenceHeight As Integer
    Private _quizRegion As RectRegion
    Private _quizAnswersRegion As RectRegion
    Private _quizLastClickedHash As String = ""
    Private _quizLastClickedUtc As DateTime = DateTime.MinValue
    Private _quizRetryAfterUtc As DateTime = DateTime.MinValue
    Private _quizLastClickNormalizedX As Double = -1.0R
    Private _quizLastClickNormalizedY As Double = -1.0R
    Private _quizLastClickedButtonNumber As Integer
    Private ReadOnly _quizAnswerDatabase As New List(Of PersistedQuizAnswer)()
    Private chkQuizSolverEnabled As CheckBox
    Private chkQuizDatabaseRandomMode As CheckBox
    Private nudQuizScanMs As NumericUpDown
    Private cboQuizModel As ComboBox
    Private lblQuizApiKey As Label
    Private lblQuizCalibration As Label
    Private lblQuizStatus As Label
    Private lblQuizEvidence As LinkLabel
    Private picQuizPreview As PictureBox
    Private dgvQuizAnswerDatabase As DataGridView
    Private lblQuizDatabaseCount As Label

    Private NotInheritable Class QuizModelChoice
        Public ReadOnly Property ApiId As String
        Public ReadOnly Property DisplayLabel As String

        Public Sub New(apiId As String, displayLabel As String)
            Me.ApiId = apiId
            Me.DisplayLabel = displayLabel
        End Sub

        Public Overrides Function ToString() As String
            Return DisplayLabel
        End Function
    End Class

    Private Class PersistedQuizAnswer
        Public Property SolvedAtLocal As DateTime
        Public Property Question As String = ""
        Public Property Answer As String = ""
        Public Property ButtonNumber As Integer
        Public Property Confidence As Double
        Public Property WasGuess As Boolean
        Public Property AnswerMethod As String = "Legacy"
        Public Property Evidence As String = ""
        Public Property SourceUrl As String = ""
    End Class

    Private Class PersistedQuizState
        Public Property KeywordNoticesEnabled As Boolean = True
        Public Property DatabaseRandomMode As Boolean
        ' Legacy keys may have come from an imported/shared profile. Ignore them in
        ' both directions; only an explicit save in this user's Quiz dialog is valid.
        <JsonIgnore>
        Public Property EncryptedApiKey As String = ""
        Public Property ScanIntervalMs As Decimal = 350D
        Public Property Model As String = DefaultQuizModel
        Public Property ReferenceClientWidth As Integer
        Public Property ReferenceClientHeight As Integer
        Public Property QuizRegion As RectRegion
        Public Property AnswersRegion As RectRegion
        Public Property EncryptedAnswerDatabase As String = ""
        <JsonPropertyName("AnswerDatabase"), JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
        Public Property LegacyAnswerDatabase As List(Of PersistedQuizAnswer)
    End Class

    Private Function BuildQuizTab() As TabPage
        Dim tab As New TabPage("Quiz") With {.BackColor = ThemeBg}
        Dim scroller As New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = ThemeBg, .Padding = New Padding(34, 24, 34, 24)}
        Dim body As New TableLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .ColumnCount = 1, .RowCount = 9, .BackColor = ThemeBg}
        body.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        scroller.Controls.Add(body)
        tab.Controls.Add(scroller)

        Dim heading As New Label With {
            .Text = "QUIZ & RAFFLE",
            .Dock = DockStyle.Top,
            .Height = 38,
            .Font = New Font("Segoe UI", 18.0F, FontStyle.Bold),
            .ForeColor = ThemeTextPrimary
        }
        Dim description As New Label With {
            .Text = "Checks the bundled Kathana database first. Enable Database + random (no API) to choose randomly when an answer is not in the database; random answers may be wrong. Turn that option OFF and set your own OpenAI API key to use ChatGPT instead. AI and web lookups incur API charges.",
            .Dock = DockStyle.Top,
            .Height = 54,
            .Font = New Font("Segoe UI", 9.5F),
            .ForeColor = ThemeTextSecondary
        }
        body.Controls.Add(heading)
        body.Controls.Add(BuildQuizNoticeControls())
        body.Controls.Add(description)

        Dim settings As New TableLayoutPanel With {.Dock = DockStyle.Top, .Height = 164, .ColumnCount = 6, .RowCount = 3, .Padding = New Padding(14), .BackColor = ThemeCard, .Margin = New Padding(0, 8, 0, 12)}
        settings.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 210))
        settings.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 115))
        settings.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 110))
        settings.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 190))
        settings.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 80))
        settings.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        settings.RowStyles.Add(New RowStyle(SizeType.Absolute, 44))
        settings.RowStyles.Add(New RowStyle(SizeType.Absolute, 44))
        settings.RowStyles.Add(New RowStyle(SizeType.Absolute, 44))

        chkQuizSolverEnabled = New CheckBox With {.Text = "Quiz Solver", .Dock = DockStyle.Fill, .Font = New Font("Segoe UI", 10.0F, FontStyle.Bold), .ForeColor = ThemeTextPrimary}
        nudQuizScanMs = New NumericUpDown With {.Minimum = 100D, .Maximum = 10000D, .Increment = 50D, .Value = 350D, .Dock = DockStyle.Fill}
        cboQuizModel = BuildQuizModelSelector()
        settings.Controls.Add(chkQuizSolverEnabled, 0, 0)
        settings.Controls.Add(New Label With {.Text = "Scan every", .Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleRight, .ForeColor = ThemeTextSecondary}, 1, 0)
        settings.Controls.Add(nudQuizScanMs, 2, 0)
        settings.Controls.Add(New Label With {.Text = "milliseconds", .Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleLeft, .ForeColor = ThemeTextSecondary}, 3, 0)
        settings.Controls.Add(New Label With {.Text = "Model", .Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleRight, .ForeColor = ThemeTextSecondary}, 0, 1)
        settings.Controls.Add(cboQuizModel, 1, 1)
        settings.SetColumnSpan(cboQuizModel, 3)
        chkQuizDatabaseRandomMode = New CheckBox With {.Name = "QuizDatabaseRandomMode", .Text = "Database + random (no API)", .Dock = DockStyle.Fill, .ForeColor = ThemeTextPrimary}
        settings.Controls.Add(chkQuizDatabaseRandomMode, 0, 2)
        settings.SetColumnSpan(chkQuizDatabaseRandomMode, 6)
        body.Controls.Add(settings)
        Dim modelLegend As New Label With {.Name = "QuizModelLegend", .Text = "Luna: Fast / Cheap. Astra: Ultrafast / Expensive. Web search charges are additional.", .Dock = DockStyle.Top, .Height = 28, .TextAlign = ContentAlignment.MiddleLeft, .ForeColor = ThemeTextSecondary}
        body.Controls.Add(modelLegend)

        Dim actions As New FlowLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .FlowDirection = FlowDirection.LeftToRight, .WrapContents = True, .BackColor = ThemeBg, .Margin = New Padding(0, 0, 0, 8)}
        Dim keyButton = CreateQuizButton("Set API Key")
        Dim clearKeyButton = CreateQuizButton("Remove Saved Key")
        Dim calibrationButton = CreateQuizButton("Calibrate Overlay")
        Dim previewButton = CreateQuizButton("Preview Mapping")
        Dim solveButton = CreateQuizButton("Solve Now")
        actions.Controls.AddRange({keyButton, clearKeyButton, calibrationButton, previewButton, solveButton})
        body.Controls.Add(actions)

        Dim information As New TableLayoutPanel With {.Dock = DockStyle.Top, .Height = 94, .ColumnCount = 1, .RowCount = 3, .BackColor = ThemeCard, .Padding = New Padding(14), .Margin = New Padding(0, 4, 0, 10)}
        lblQuizApiKey = New Label With {.Dock = DockStyle.Fill, .ForeColor = ThemeTextSecondary, .Text = "Enter your own Quiz API key for ChatGPT, or enable Database + random (no API)."}
        lblQuizCalibration = New Label With {.Dock = DockStyle.Fill, .ForeColor = ThemeTextSecondary, .Text = "Calibration: not configured"}
        lblQuizStatus = New Label With {.Dock = DockStyle.Fill, .ForeColor = ThemeAccent, .Text = "Solver is off."}
        information.Controls.Add(lblQuizApiKey)
        information.Controls.Add(lblQuizCalibration)
        information.Controls.Add(lblQuizStatus)
        body.Controls.Add(information)

        lblQuizEvidence = New LinkLabel With {.Text = "Answer sources will appear here. Historical guesses are not reused as verified answers.", .Dock = DockStyle.Top, .Height = 56, .ForeColor = ThemeTextSecondary, .LinkColor = ThemeAccent, .AutoEllipsis = True}
        AddHandler lblQuizEvidence.LinkClicked, Sub(sender, args) OpenQuizSource(TryCast(args.Link.LinkData, String))
        body.Controls.Add(lblQuizEvidence)

        Dim safety As New Label With {
            .Text = "Click safety: the button layout is detected again immediately before input. The selected answer receives 10 complete left-clicks, 50 ms apart. The cursor is restored afterward.",
            .Dock = DockStyle.Top,
            .Height = 44,
            .ForeColor = ThemeTextSecondary
        }
        body.Controls.Add(safety)
        picQuizPreview = New PictureBox With {.Dock = DockStyle.Top, .Height = 390, .BackColor = Color.Black, .BorderStyle = BorderStyle.FixedSingle, .SizeMode = PictureBoxSizeMode.Zoom}
        body.Controls.Add(picQuizPreview)

        Dim databaseHeader As New TableLayoutPanel With {.Dock = DockStyle.Top, .Height = 42, .ColumnCount = 2, .BackColor = ThemeBg, .Margin = New Padding(0, 16, 0, 4)}
        databaseHeader.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        databaseHeader.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 210.0F))
        databaseHeader.Controls.Add(New Label With {.Text = "QUESTION / ANSWER DATABASE", .Dock = DockStyle.Fill, .Font = New Font("Segoe UI", 11.0F, FontStyle.Bold), .ForeColor = ThemeTextPrimary, .TextAlign = ContentAlignment.MiddleLeft}, 0, 0)
        lblQuizDatabaseCount = New Label With {.Text = "0 solved questions", .Dock = DockStyle.Fill, .ForeColor = ThemeTextSecondary, .TextAlign = ContentAlignment.MiddleRight}
        databaseHeader.Controls.Add(lblQuizDatabaseCount, 1, 0)
        body.Controls.Add(databaseHeader)

        dgvQuizAnswerDatabase = New DataGridView With {
            .Dock = DockStyle.Top,
            .Height = 250,
            .ReadOnly = True,
            .AllowUserToAddRows = False,
            .AllowUserToDeleteRows = False,
            .AllowUserToResizeRows = False,
            .RowHeadersVisible = False,
            .AutoGenerateColumns = False,
            .SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            .MultiSelect = False,
            .BackgroundColor = ThemeSurface,
            .BorderStyle = BorderStyle.FixedSingle
        }
        dgvQuizAnswerDatabase.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "SolvedAt", .HeaderText = "Solved", .Width = 145})
        dgvQuizAnswerDatabase.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Question", .HeaderText = "Question", .AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, .FillWeight = 52.0F})
        dgvQuizAnswerDatabase.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Answer", .HeaderText = "Answer", .AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, .FillWeight = 30.0F})
        dgvQuizAnswerDatabase.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Button", .HeaderText = "Button", .Width = 68})
        dgvQuizAnswerDatabase.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Confidence", .HeaderText = "Confidence", .Width = 92})
        dgvQuizAnswerDatabase.Columns.Add(New DataGridViewCheckBoxColumn With {.Name = "Guess", .HeaderText = "Guess", .Width = 58})
        dgvQuizAnswerDatabase.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Method", .HeaderText = "Method", .Width = 115})
        dgvQuizAnswerDatabase.Columns.Add(New DataGridViewLinkColumn With {.Name = "Source", .HeaderText = "Source", .Width = 150, .LinkColor = ThemeAccent, .VisitedLinkColor = ThemeAccent})
        AddHandler dgvQuizAnswerDatabase.CellContentClick,
            Sub(sender, args)
                If args.RowIndex >= 0 AndAlso args.ColumnIndex = dgvQuizAnswerDatabase.Columns("Source").Index Then
                    OpenQuizSource(TryCast(dgvQuizAnswerDatabase.Rows(args.RowIndex).Cells("Source").Value, String))
                End If
            End Sub
        body.Controls.Add(dgvQuizAnswerDatabase)

        AddHandler chkQuizSolverEnabled.CheckedChanged, AddressOf QuizSolverEnabledChanged
        AddHandler chkQuizDatabaseRandomMode.CheckedChanged, AddressOf QuizDatabaseRandomModeChanged
        AddHandler nudQuizScanMs.ValueChanged, AddressOf QuizScanIntervalChanged
        AddHandler cboQuizModel.SelectedIndexChanged, Sub() If Not _quizSettingsLoading Then SavePersistedListState(False)
        AddHandler keyButton.Click, Sub() ConfigureQuizApiKey()
        AddHandler clearKeyButton.Click, Sub() RemoveQuizApiKey()
        AddHandler calibrationButton.Click, Sub() CalibrateQuizOverlay()
        AddHandler previewButton.Click, Sub() RefreshQuizPreview()
        AddHandler solveButton.Click, Async Sub() Await RunQuizSolverOnceAsync(True)
        AddHandler _quizScanTimer.Tick, AddressOf QuizScanTimerTick
        _quizScanTimer.Interval = CInt(nudQuizScanMs.Value)
        Return tab
    End Function

    Private Function BuildQuizModelSelector() As ComboBox
        Dim selector As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Dock = DockStyle.Fill}
        selector.Items.AddRange({New QuizModelChoice(DefaultQuizModel, "GPT-6 Luna — Fast / Cheap"), New QuizModelChoice(QuizOpenAiClient.UltrafastModel, "GPT-6 Astra — Ultrafast / Expensive")})
        selector.SelectedIndex = 0
        Return selector
    End Function

    Private Function GetSelectedQuizModel() As String
        Return QuizOpenAiClient.NormalizeModel(TryCast(cboQuizModel?.SelectedItem, QuizModelChoice)?.ApiId)
    End Function

    Private Sub ApplyQuizModelSelection(model As String)
        If cboQuizModel Is Nothing Then Return
        Dim wanted = QuizOpenAiClient.NormalizeModel(model)
        For index As Integer = 0 To cboQuizModel.Items.Count - 1
            If TryCast(cboQuizModel.Items(index), QuizModelChoice)?.ApiId = wanted Then
                cboQuizModel.SelectedIndex = index
                Return
            End If
        Next
        cboQuizModel.SelectedIndex = 0
    End Sub

    Private Async Sub QuizScanTimerTick(sender As Object, e As EventArgs)
        ' Notices remain independent of answer solving, API waits, calibration,
        ' combat state and the currently displayed tab. Each path is single-flight.
        Dim notices = RunQuizNoticeScanAsync()
        If Not _quizSolveInProgress Then Await RunQuizSolverOnceAsync(False)
        Await notices
    End Sub

    Private Shared Function CreateQuizButton(text As String) As Button
        Return New Button With {
            .Text = text,
            .Size = New Size(150, 38),
            .Margin = New Padding(0, 0, 10, 8),
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(31, 81, 125),
            .ForeColor = Color.White
        }
    End Function

    Private Sub RestoreHiddenTabUnlock()
        ' Keep this startup entry point so old profiles need no migration or version-specific file.
        _quizUnlocked = True
        UpdatePartyAskEditorMode()
        RefreshMainTabsVisibility()
    End Sub

    Private Sub ConfigureQuizApiKey()
        Using dialog As New QuizApiKeyDialog(_quizApiKey)
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
            Try
                _quizApiKeyStore.SaveEnteredKey(dialog.ApiKey)
                _quizApiKey = dialog.ApiKey
                UpdateQuizUiState()
                SavePersistedListState(True)
            Catch
                SilentMessageBox.Show(Me, "Your Quiz API key could not be saved securely. Enter your own key again; no key was imported from Windows or another application.", "Quiz Solver", MessageBoxButtons.OK, MessageBoxIcon.Error)
            End Try
        End Using
    End Sub

    Private Sub RemoveQuizApiKey()
        Try
            _quizApiKeyStore.Clear()
            _quizApiKey = ""
            _quizCancellation?.Cancel()
            UpdateQuizUiState()
            SavePersistedListState(True)
        Catch
            SilentMessageBox.Show(Me, "The saved Quiz API key could not be removed. Close other bot instances and try again.", "Quiz Solver", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Sub CalibrateQuizOverlay()
        Dim selected = GetSelectedProcessWindowForEdition(BotEdition.Full)
        If selected Is Nothing OrElse Not IsUsableQuizWindow(selected.MainWindowHandle) Then
            SilentMessageBox.Show(Me, "Select a running Full game window first.", "Quiz Calibration", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Try
            Using screenshot = BotEngine.CaptureClient(selected.MainWindowHandle)
                Dim existingQuiz As Rectangle = Rectangle.Empty
                Dim existingAnswers As Rectangle = Rectangle.Empty
                If _quizReferenceWidth > 0 AndAlso _quizReferenceHeight > 0 Then
                    existingQuiz = QuizImageTools.ScaleRegion(_quizRegion, _quizReferenceWidth, _quizReferenceHeight, screenshot.Width, screenshot.Height)
                    existingAnswers = QuizImageTools.ScaleRegion(_quizAnswersRegion, _quizReferenceWidth, _quizReferenceHeight, screenshot.Width, screenshot.Height)
                End If
                Using dialog As New QuizCalibrationForm(screenshot, existingQuiz, existingAnswers)
                    If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
                    _quizReferenceWidth = screenshot.Width
                    _quizReferenceHeight = screenshot.Height
                    _quizRegion = dialog.QuizRegionResult
                    _quizAnswersRegion = dialog.AnswersRegionResult
                End Using
            End Using
            UpdateQuizUiState()
            SavePersistedListState(True)
            RefreshQuizPreview()
        Catch ex As Exception
            SilentMessageBox.Show(Me, "Unable to capture the selected game window: " & ex.Message, "Quiz Calibration", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Async Sub QuizSolverEnabledChanged(sender As Object, e As EventArgs)
        If _quizSettingsLoading Then Return
        If WindowsInput.BackgroundOnly AndAlso chkQuizSolverEnabled.Checked Then
            chkQuizSolverEnabled.Checked = False
            RejectForegroundWorkflow("Quiz solver")
            Return
        End If
        If chkQuizSolverEnabled.Checked Then
            If Not ValidateQuizSetup(True) Then
                _quizSettingsLoading = True
                chkQuizSolverEnabled.Checked = False
                _quizSettingsLoading = False
                Return
            End If
            SetQuizStatus("Loading and indexing the encrypted quiz database...", ThemeAccent)
            Dim indexReady = True
            Try
                Await QuizLocalKnowledge.WarmUpAsync()
            Catch ex As Exception
                indexReady = False
                AppendLog("Quiz database preload failed; the selected fallback will be used: " & ex.Message)
            End Try
            If Not chkQuizSolverEnabled.Checked Then Return
            UpdateQuizScanTimer()
            SetQuizStatus(If(indexReady, "Solver is watching for a quiz; local database is ready. ", "Watching for a quiz; database unavailable. ") &
                If(chkQuizDatabaseRandomMode.Checked, "Unresolved answers will be random; no API is used.", "ChatGPT requires your own API key; unresolved answers without a key are skipped."), If(indexReady, ThemeGood, ThemeWarn))
            Await RunQuizSolverOnceAsync(False)
        Else
            UpdateQuizScanTimer()
            If _quizCancellation IsNot Nothing Then _quizCancellation.Cancel()
            SetQuizStatus("Solver is off.", ThemeTextSecondary)
        End If
    End Sub

    Private Sub QuizDatabaseRandomModeChanged(sender As Object, e As EventArgs)
        If _quizSettingsLoading Then Return
        _quizCancellation?.Cancel()
        _quizRetryAfterUtc = DateTime.MinValue
        UpdateQuizUiState()
        SetQuizStatus(If(chkQuizDatabaseRandomMode.Checked,
            "Database + random (no API): database first, then a random answer that may be wrong. Enable Quiz Solver when ready.",
            "Database + ChatGPT: your own API key is required outside the database; without it, unknown questions are skipped."), ThemeWarn)
        SavePersistedListState(False)
    End Sub

    Private Sub QuizScanIntervalChanged(sender As Object, e As EventArgs)
        If nudQuizScanMs Is Nothing Then Return
        UpdateQuizScanTimer()
        If Not _quizSettingsLoading Then SavePersistedListState(False)
    End Sub

    Private Function ValidateQuizSetup(showMessages As Boolean) As Boolean
        If _quizReferenceWidth <= 0 OrElse _quizReferenceHeight <= 0 OrElse _quizRegion Is Nothing OrElse _quizAnswersRegion Is Nothing Then
            If showMessages Then
                SilentMessageBox.Show(Me, "Calibrate the quiz and answer areas before enabling the solver.", "Quiz Solver", MessageBoxButtons.OK, MessageBoxIcon.Information)
            End If
            Return False
        End If
        Dim selected = GetSelectedProcessWindowForEdition(BotEdition.Full)
        If selected Is Nothing OrElse Not IsUsableQuizWindow(selected.MainWindowHandle) Then
            If showMessages Then SilentMessageBox.Show(Me, "Select a running Full game window first.", "Quiz Solver", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return False
        End If
        Return True
    End Function

    Private Shared Function IsUsableQuizWindow(hwnd As IntPtr) As Boolean
        Return hwnd <> IntPtr.Zero AndAlso NativeMethods.IsWindowVisible(hwnd) AndAlso Not NativeMethods.IsIconic(hwnd)
    End Function

    Private Async Function RunQuizSolverOnceAsync(manual As Boolean) As Task
        If WindowsInput.BackgroundOnly OrElse WindowsInput.KeyboardOnlyMode Then
            If manual Then RejectForegroundWorkflow("Quiz solver")
            Return
        End If
        If _tradeRunning Then Return
        If _quizSolveInProgress Then Return
        If Not manual AndAlso (chkQuizSolverEnabled Is Nothing OrElse Not chkQuizSolverEnabled.Checked) Then Return
        If Not manual AndAlso DateTime.UtcNow < _quizRetryAfterUtc Then
            RefreshQuizLivePreview(False)
            Return
        End If
        If Not ValidateQuizSetup(manual) Then Return
        If Not _workflowModes.Transition(OperatingMode.Quiz, "quiz scan") Then Return
        _quizSolveInProgress = True
        _quizCancellation?.Cancel()
        _quizCancellation?.Dispose()
        _quizCancellation = New CancellationTokenSource()
        Dim cancellationToken = _quizCancellation.Token
        Dim lookupStarted As Boolean = False
        Dim answerClicked As Boolean = False
        Dim totalWatch = Stopwatch.StartNew()
        Dim detectionWatch = Stopwatch.StartNew()
        Dim detectionMs As Long = 0
        Dim localTiming As New QuizLocalKnowledge.SolveTiming()
        Dim verificationMs As Long = 0
        Dim clickMs As Long = 0
        Try
            Dim selected = GetSelectedProcessWindowForEdition(BotEdition.Full)
            Dim hwnd = selected.MainWindowHandle
            Dim clientRect As New NativeMethods.RECT()
            If Not NativeMethods.GetClientRect(hwnd, clientRect) Then Throw New InvalidOperationException("Could not read the game client size.")
            Dim clientWidth = clientRect.Right - clientRect.Left
            Dim clientHeight = clientRect.Bottom - clientRect.Top
            Dim quizArea = QuizImageTools.ScaleRegion(_quizRegion, _quizReferenceWidth, _quizReferenceHeight, clientWidth, clientHeight)
            Dim answersArea = QuizImageTools.ScaleRegion(_quizAnswersRegion, _quizReferenceWidth, _quizReferenceHeight, clientWidth, clientHeight)
            If quizArea.IsEmpty OrElse answersArea.IsEmpty OrElse Not quizArea.Contains(answersArea) Then Throw New InvalidOperationException("The scaled answer area is outside the quiz area. Recalibrate it.")

            Dim visualHash As String
            Dim buttons As List(Of Rectangle)
            Using frame = BotEngine.CaptureClient(hwnd),
                  quizImage = QuizImageTools.Crop(frame, quizArea),
                  answerImage = QuizImageTools.Crop(frame, answersArea)
                buttons = QuizImageTools.DetectAnswerButtons(answerImage)
                detectionMs = detectionWatch.ElapsedMilliseconds
                Dim relativeAnswers As New Rectangle(answersArea.X - quizArea.X, answersArea.Y - quizArea.Y, answersArea.Width, answersArea.Height)
                Dim marker = GetQuizClickMarker(quizArea, clientWidth, clientHeight)
                Dim markedButton = If(marker.HasValue, _quizLastClickedButtonNumber, 0)
                Using annotated = QuizImageTools.CreateAnnotatedQuiz(quizImage, relativeAnswers, buttons, markedButton, marker)
                    SetQuizPreview(annotated)
                End Using
                If Not QuizImageTools.IsPlausibleQuizLayout(buttons) Then
                    If (DateTime.UtcNow - _quizLastClickedUtc).TotalSeconds >= 2 Then _quizLastClickedHash = ""
                    SetQuizStatus($"Watching — no complete quiz layout detected ({buttons.Count} button candidate(s)).", ThemeTextSecondary)
                    Return
                End If
                visualHash = QuizImageTools.PerceptualHash(answerImage)
                Dim expectedQuizHash = QuizImageTools.PerceptualHash(quizImage)
                Dim quizIdentity = expectedQuizHash & ":" & visualHash
                If quizIdentity = _quizLastClickedHash OrElse (DateTime.UtcNow - _quizLastClickedUtc).TotalSeconds < 15 Then
                    SetQuizStatus("Already answered this visible quiz; waiting for the next one.", ThemeTextSecondary)
                    Return
                End If
                Using annotated = QuizImageTools.CreateAnnotatedQuiz(quizImage, relativeAnswers, buttons)
                    SetQuizPreview(annotated)
                    SetQuizStatus($"Reading {buttons.Count} choices; checking the local Kathana index first...", ThemeAccent)
                    lblQuizEvidence.Links.Clear()
                    Dim databaseRandomMode = chkQuizDatabaseRandomMode IsNot Nothing AndAlso chkQuizDatabaseRandomMode.Checked
                    lblQuizEvidence.Text = If(databaseRandomMode, "Reading locally; an unresolved answer will be random. No API is used.", "Reading locally; ChatGPT requires your own API key if the bundled index cannot answer confidently.")
                    Dim model = GetSelectedQuizModel()
                    Dim localAttempt As QuizLocalKnowledge.SolveAttempt = Nothing
                    lookupStarted = True
                    Dim outcome = Await QuizSolveCoordinator.SolveAsync(buttons.Count,
                        Async Function(token)
                            localAttempt = Await QuizLocalKnowledge.SolveAsync(quizImage, relativeAnswers, buttons, token)
                            localTiming = localAttempt.Timing
                            Return localAttempt.Answer
                        End Function,
                        Async Function(token)
                            SetQuizStatus($"Database did not establish an answer; querying {model} and web sources...", ThemeAccent)
                            AppendLog($"Quiz: local database inconclusive; sending lookup to selected model {model}.")
                            Return Await QuizOpenAiClient.SolveAsync(_quizApiKey, model, quizImage, annotated, token,
                                If(localAttempt?.QuestionText, ""), localAttempt?.Choices, If(localAttempt?.Context, ""))
                        End Function,
                        Function()
                            If manual AndAlso String.IsNullOrWhiteSpace(_quizApiKey) Then ConfigureQuizApiKey()
                            Return Not String.IsNullOrWhiteSpace(_quizApiKey)
                        End Function, cancellationToken, databaseRandomMode)
                    cancellationToken.ThrowIfCancellationRequested()
                    If outcome.LocalFailure.Length > 0 Then AppendLog("Quiz local lookup failed; applying the selected fallback: " & outcome.LocalFailure)
                    Dim answer = outcome.Answer
                    If answer Is Nothing Then
                        SetQuizStatus("Skipped: " & outcome.SkipReason, ThemeWarn)
                        AppendLog("Quiz skipped: " & outcome.SkipReason)
                        Return
                    End If
                    If outcome.UsedRandom Then
                        If Not String.IsNullOrWhiteSpace(localAttempt?.QuestionText) Then answer.QuestionText = localAttempt.QuestionText
                        If localAttempt?.Choices IsNot Nothing AndAlso localAttempt.Choices.Count = buttons.Count AndAlso
                            Not String.IsNullOrWhiteSpace(localAttempt.Choices(answer.ButtonNumber - 1)) Then
                            answer.AnswerText = localAttempt.Choices(answer.ButtonNumber - 1)
                        End If
                    End If
                    ShowQuizEvidence(answer)
                    Dim skipReason As String = ""
                    If Not QuizAnswerPolicy.CanClick(answer, buttons.Count, skipReason, outcome.UsedRandom AndAlso databaseRandomMode) Then
                        SetQuizStatus("Skipped: " & skipReason, ThemeWarn)
                        AppendLog($"Quiz solver skipped: {answer.QuestionText}; {skipReason} {answer.Evidence}")
                        Return
                    End If
                    Dim targetIndex = answer.ButtonNumber - 1
                    Dim currentWindow = GetSelectedProcessWindowForEdition(BotEdition.Full)
                    If currentWindow Is Nothing OrElse currentWindow.MainWindowHandle <> hwnd Then
                        SetQuizStatus("Skipped: the selected game changed during lookup.", ThemeWarn)
                        Return
                    End If
                    Dim currentClient As NativeMethods.RECT
                    If Not NativeMethods.GetClientRect(hwnd, currentClient) OrElse currentClient.Right - currentClient.Left <> clientWidth OrElse currentClient.Bottom - currentClient.Top <> clientHeight Then
                        SetQuizStatus("Skipped: game window size changed during lookup.", ThemeWarn)
                        Return
                    End If

                    Dim clickedClientPoint As System.Drawing.Point
                    If Not RevalidateAndClickQuizAnswer(hwnd, quizArea, answersArea, targetIndex, visualHash, expectedQuizHash, clickedClientPoint, verificationMs, clickMs) Then
                        SetQuizStatus("Quiz changed before the click; skipped it and will scan again.", ThemeWarn)
                        Return
                    End If
                    _quizLastClickedHash = quizIdentity
                    _quizLastClickedUtc = DateTime.UtcNow
                    answerClicked = True
                    _quizLastClickNormalizedX = clickedClientPoint.X / CDbl(Math.Max(1, clientWidth))
                    _quizLastClickNormalizedY = clickedClientPoint.Y / CDbl(Math.Max(1, clientHeight))
                    _quizLastClickedButtonNumber = targetIndex + 1
                    Dim methodText = $" ({If(outcome.UsedAi, model & " / ", "")}{QuizAnswerPolicy.MethodLabel(answer)})"
                    Dim timingText = $"Detection {detectionMs} ms | OCR {localTiming.OcrMs} ms | Search {localTiming.SearchMs} ms | Verification {verificationMs} ms | Clicking {clickMs} ms | Total {totalWatch.ElapsedMilliseconds} ms"
                    Dim resultColor = If(outcome.UsedRandom, ThemeWarn, ThemeGood)
                    Dim confidenceText = If(outcome.UsedRandom, "unverified random choice; may be wrong", $"{answer.Confidence:P0} confidence")
                    SetQuizStatus($"Clicked answer {targetIndex + 1} x10 (50 ms): {answer.AnswerText}{methodText} — {confidenceText}", resultColor)
                    AppendLog($"Quiz solver: {answer.QuestionText} -> {answer.AnswerText}; button {targetIndex + 1}; sent 10 left-clicks 50 ms apart; confidence {answer.Confidence:P0}{methodText}. {answer.Evidence} {answer.SourceUrl}")
                    AddQuizDatabaseEntry(answer, targetIndex + 1)
                    SetQuizStatus($"Clicked answer {targetIndex + 1}: {answer.AnswerText}{methodText} - {confidenceText}. {timingText}", resultColor)
                    AppendLog("Quiz timing: " & timingText)
                    RefreshQuizLivePreview(False)
                End Using
            End Using
        Catch ex As OperationCanceledException
        Catch ex As Exception
            SetQuizStatus("Solver error: " & ex.Message, ThemeWarn)
            AppendLog("Quiz solver error: " & ex.Message)
        Finally
            _workflowModes.Transition(OperatingMode.Idle, "quiz attempt finished")
            _quizSolveInProgress = False
            ' Keep screen refreshes cheap after an unresolved answer, timeout, or API error.
            If lookupStarted AndAlso Not answerClicked Then _quizRetryAfterUtc = DateTime.UtcNow.AddSeconds(15)
        End Try
    End Function

    Private Function RevalidateAndClickQuizAnswer(hwnd As IntPtr,
                                                  quizArea As Rectangle,
                                                  answersArea As Rectangle,
                                                  targetIndex As Integer,
                                                  expectedHash As String,
                                                  expectedQuizHash As String,
                                                  ByRef clickedClientPoint As System.Drawing.Point,
                                                  ByRef verificationMs As Long,
                                                  ByRef clickMs As Long) As Boolean
        clickedClientPoint = System.Drawing.Point.Empty
        Dim phaseWatch = Stopwatch.StartNew()
        Dim selected = GetSelectedProcessWindowForEdition(BotEdition.Full)
        If selected Is Nothing OrElse selected.MainWindowHandle <> hwnd OrElse Not IsUsableQuizWindow(hwnd) Then Return False
        Using liveQuiz = BotEngine.CaptureClientRegion(hwnd, New RectRegion(quizArea.X, quizArea.Y, quizArea.Width, quizArea.Height)),
              liveAnswer = QuizImageTools.Crop(liveQuiz, New Rectangle(answersArea.X - quizArea.X, answersArea.Y - quizArea.Y, answersArea.Width, answersArea.Height))
            If PerceptualHashDistance(expectedQuizHash, QuizImageTools.PerceptualHash(liveQuiz)) > 6 Then Return False
            Dim liveButtons = QuizImageTools.DetectAnswerButtons(liveAnswer)
            If targetIndex < 0 OrElse targetIndex >= liveButtons.Count Then Return False
            Dim liveHash = QuizImageTools.PerceptualHash(liveAnswer)
            If PerceptualHashDistance(expectedHash, liveHash) > 12 Then Return False
            Dim target = liveButtons(targetIndex)
            Dim clientPoint As New NativeMethods.POINT With {
                .X = answersArea.Left + target.Left + target.Width \ 2,
                .Y = answersArea.Top + target.Top + target.Height \ 2
            }
            clickedClientPoint = New System.Drawing.Point(clientPoint.X, clientPoint.Y)
            If Not NativeMethods.ClientToScreen(hwnd, clientPoint) Then Return False
            verificationMs = phaseWatch.ElapsedMilliseconds
            phaseWatch.Restart()
            Dim clicked = PerformQuizClickBurst(hwnd, clientPoint)
            clickMs = phaseWatch.ElapsedMilliseconds
            Return clicked
        End Using
    End Function

    Private Shared Function PerceptualHashDistance(first As String, second As String) As Integer
        Dim a As ULong
        Dim b As ULong
        If Not ULong.TryParse(first, Globalization.NumberStyles.HexNumber, Globalization.CultureInfo.InvariantCulture, a) OrElse
           Not ULong.TryParse(second, Globalization.NumberStyles.HexNumber, Globalization.CultureInfo.InvariantCulture, b) Then Return 64
        Dim value = a Xor b
        Dim count As Integer = 0
        While value <> 0
            count += CInt(value And 1UL)
            value >>= 1
        End While
        Return count
    End Function

    Private Shared Function PerformQuizClickBurst(hwnd As IntPtr, screenPoint As NativeMethods.POINT) As Boolean
        If WindowsInput.KeyboardOnlyMode Then Return False
        SyncLock WindowsInput.SequenceLock
        WindowsInput.BindTarget(hwnd)
        If WindowsInput.BackgroundOnly Then Return False
        Dim previous As New NativeMethods.POINT()
        Dim hadCursor = NativeMethods.GetCursorPos(previous)
        Try
            If NativeMethods.IsIconic(hwnd) Then
                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE)
            End If
            ForceSetForegroundWindow(hwnd)
            NativeMethods.BringWindowToTop(hwnd)
            If Not NativeMethods.MoveCursorInput(screenPoint.X, screenPoint.Y) Then Return False
            For clickIndex = 1 To 10
                NativeMethods.SendMouseInput(NativeMethods.MOUSEEVENTF_LEFTDOWN, 0UI, 0UI, 0UI, UIntPtr.Zero)
                NativeMethods.SendMouseInput(NativeMethods.MOUSEEVENTF_LEFTUP, 0UI, 0UI, 0UI, UIntPtr.Zero)
                If clickIndex < 10 Then Thread.Sleep(50)
            Next
            Return True
        Finally
            If hadCursor AndAlso Not WindowsInput.UsesTargetedInput Then NativeMethods.MoveCursorInput(previous.X, previous.Y)
        End Try
        End SyncLock
    End Function

    Private Sub RefreshQuizPreview()
        RefreshQuizLivePreview(True)
    End Sub

    Private Sub RefreshQuizLivePreview(showMessages As Boolean)
        If _quizReferenceWidth <= 0 OrElse _quizReferenceHeight <= 0 OrElse _quizRegion Is Nothing OrElse _quizAnswersRegion Is Nothing Then
            If showMessages Then SilentMessageBox.Show(Me, "Calibrate the quiz and answer areas first.", "Quiz Preview", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Dim selected = GetSelectedProcessWindowForEdition(BotEdition.Full)
        If selected Is Nothing OrElse Not IsUsableQuizWindow(selected.MainWindowHandle) Then
            If showMessages Then SilentMessageBox.Show(Me, "Select a running Full game window first.", "Quiz Preview", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Try
            Using frame = BotEngine.CaptureClient(selected.MainWindowHandle)
                Dim quizArea = QuizImageTools.ScaleRegion(_quizRegion, _quizReferenceWidth, _quizReferenceHeight, frame.Width, frame.Height)
                Dim answersArea = QuizImageTools.ScaleRegion(_quizAnswersRegion, _quizReferenceWidth, _quizReferenceHeight, frame.Width, frame.Height)
                If quizArea.IsEmpty OrElse answersArea.IsEmpty OrElse Not quizArea.Contains(answersArea) Then Return
                Using quizImage = QuizImageTools.Crop(frame, quizArea), answerImage = QuizImageTools.Crop(frame, answersArea)
                    Dim buttons = QuizImageTools.DetectAnswerButtons(answerImage)
                    Dim relativeAnswers As New Rectangle(answersArea.X - quizArea.X, answersArea.Y - quizArea.Y, answersArea.Width, answersArea.Height)
                    Dim marker = GetQuizClickMarker(quizArea, frame.Width, frame.Height)
                    Dim markedButton = If(marker.HasValue, _quizLastClickedButtonNumber, 0)
                    Using annotated = QuizImageTools.CreateAnnotatedQuiz(quizImage, relativeAnswers, buttons, markedButton, marker)
                        SetQuizPreview(annotated)
                    End Using
                    If showMessages Then
                        Dim plausible = QuizImageTools.IsPlausibleQuizLayout(buttons)
                        SetQuizStatus($"Preview updated: {buttons.Count} candidate(s); quiz layout {If(plausible, "recognized", "not recognized")}.", If(plausible, ThemeGood, ThemeWarn))
                    End If
                End Using
            End Using
        Catch ex As Exception
            If showMessages OrElse Not _quizSolveInProgress Then SetQuizStatus("Preview error: " & ex.Message, ThemeWarn)
        End Try
    End Sub

    Private Function GetQuizClickMarker(quizArea As Rectangle, clientWidth As Integer, clientHeight As Integer) As System.Drawing.Point?
        If _quizLastClickNormalizedX < 0 OrElse _quizLastClickNormalizedY < 0 OrElse
           (DateTime.UtcNow - _quizLastClickedUtc).TotalSeconds > 30 Then Return Nothing
        Dim clientX = CInt(Math.Round(_quizLastClickNormalizedX * clientWidth))
        Dim clientY = CInt(Math.Round(_quizLastClickNormalizedY * clientHeight))
        Dim local As New System.Drawing.Point(clientX - quizArea.Left, clientY - quizArea.Top)
        If local.X < 0 OrElse local.Y < 0 OrElse local.X >= quizArea.Width OrElse local.Y >= quizArea.Height Then Return Nothing
        Return local
    End Function

    Private Sub AddQuizDatabaseEntry(answer As QuizSolveResult, buttonNumber As Integer)
        If answer Is Nothing Then Return
        _quizAnswerDatabase.Insert(0, New PersistedQuizAnswer With {
            .SolvedAtLocal = DateTime.Now,
            .Question = If(answer.QuestionText, "").Trim(),
            .Answer = If(answer.AnswerText, "").Trim(),
            .ButtonNumber = buttonNumber,
            .Confidence = Math.Max(0.0R, Math.Min(1.0R, answer.Confidence)),
            .WasGuess = answer.IsGuess,
            .AnswerMethod = QuizAnswerPolicy.MethodLabel(answer),
            .Evidence = If(answer.Evidence, ""),
            .SourceUrl = If(answer.SourceUrl, "")
        })
        If _quizAnswerDatabase.Count > 2000 Then _quizAnswerDatabase.RemoveRange(2000, _quizAnswerDatabase.Count - 2000)
        RefreshQuizDatabaseGrid()
        SavePersistedListState(False)
    End Sub

    Private Sub RefreshQuizDatabaseGrid()
        If dgvQuizAnswerDatabase Is Nothing Then Return
        dgvQuizAnswerDatabase.Rows.Clear()
        For Each entry In _quizAnswerDatabase
            dgvQuizAnswerDatabase.Rows.Add(
                entry.SolvedAtLocal.ToString("yyyy-MM-dd HH:mm:ss"),
                entry.Question,
                entry.Answer,
                entry.ButtonNumber,
                entry.Confidence.ToString("P0"),
                entry.WasGuess,
                entry.AnswerMethod,
                entry.SourceUrl)
            dgvQuizAnswerDatabase.Rows(dgvQuizAnswerDatabase.Rows.Count - 1).Cells("Answer").ToolTipText = If(entry.Evidence, "")
        Next
        If lblQuizDatabaseCount IsNot Nothing Then lblQuizDatabaseCount.Text = $"{_quizAnswerDatabase.Count:N0} solved question(s)"
    End Sub

    Private Shared Function CloneQuizAnswer(entry As PersistedQuizAnswer) As PersistedQuizAnswer
        If entry Is Nothing Then Return Nothing
        Return New PersistedQuizAnswer With {
            .SolvedAtLocal = entry.SolvedAtLocal,
            .Question = If(entry.Question, ""),
            .Answer = If(entry.Answer, ""),
            .ButtonNumber = entry.ButtonNumber,
            .Confidence = entry.Confidence,
            .WasGuess = entry.WasGuess,
            .AnswerMethod = If(entry.AnswerMethod, "Legacy"),
            .Evidence = If(entry.Evidence, ""),
            .SourceUrl = QuizOpenAiClient.NormalizeSourceUrl(entry.SourceUrl)
        }
    End Function

    Private Sub ShowQuizEvidence(answer As QuizSolveResult)
        lblQuizEvidence.Links.Clear()
        Dim description = If(answer.CanAnswer, QuizAnswerPolicy.MethodLabel(answer), "Unresolved") & ": " & If(answer.Evidence, "")
        lblQuizEvidence.Text = description
        If answer.SourceVerified AndAlso Not String.IsNullOrWhiteSpace(answer.SourceUrl) Then
            lblQuizEvidence.Text &= Environment.NewLine & answer.SourceUrl
            lblQuizEvidence.Links.Add(description.Length + Environment.NewLine.Length, answer.SourceUrl.Length, answer.SourceUrl)
        End If
    End Sub

    Private Sub OpenQuizSource(value As String)
        Dim source = QuizOpenAiClient.NormalizeSourceUrl(value)
        If source.Length = 0 Then Return
        Try
            Process.Start(New ProcessStartInfo(source) With {.UseShellExecute = True})
        Catch ex As Exception
            AppendLog("Unable to open quiz source: " & ex.Message)
        End Try
    End Sub

    Private Sub SetQuizPreview(image As Bitmap)
        If picQuizPreview Is Nothing OrElse image Is Nothing Then Return
        Dim replacement As New Bitmap(image)
        Dim previous = picQuizPreview.Image
        picQuizPreview.Image = replacement
        If previous IsNot Nothing Then previous.Dispose()
    End Sub

    Private Sub SetQuizStatus(text As String, color As Color)
        If lblQuizStatus Is Nothing Then Return
        lblQuizStatus.Text = text
        lblQuizStatus.ForeColor = color
    End Sub

    Private Sub UpdateQuizUiState()
        Dim randomMode = chkQuizDatabaseRandomMode IsNot Nothing AndAlso chkQuizDatabaseRandomMode.Checked
        If cboQuizModel IsNot Nothing Then cboQuizModel.Enabled = Not randomMode
        If lblQuizApiKey IsNot Nothing Then lblQuizApiKey.Text = If(randomMode,
            "Database + random (no API) is ON; ChatGPT and saved API keys are not used.",
            If(String.IsNullOrWhiteSpace(_quizApiKey), "Enter your own Quiz API key for ChatGPT, or enable Database + random (no API).", "Your explicitly saved Quiz API key is protected for this Windows user; excluded from profiles and releases."))
        If lblQuizCalibration IsNot Nothing Then
            If _quizReferenceWidth > 0 AndAlso _quizReferenceHeight > 0 AndAlso _quizRegion IsNot Nothing AndAlso _quizAnswersRegion IsNot Nothing Then
                lblQuizCalibration.Text = $"Calibration: client {_quizReferenceWidth}x{_quizReferenceHeight}; quiz {_quizRegion.X},{_quizRegion.Y} {_quizRegion.W}x{_quizRegion.H}; answers {_quizAnswersRegion.X},{_quizAnswersRegion.Y} {_quizAnswersRegion.W}x{_quizAnswersRegion.H}"
            Else
                lblQuizCalibration.Text = "Calibration: not configured"
            End If
        End If
    End Sub

    Private Sub ApplyPersistedQuizState(state As PersistedQuizState)
        _quizSettingsLoading = True
        Try
            state = If(state, New PersistedQuizState())
            ' Profile/default keys are never imported. Normal construction initializes
            ' this dedicated store; an uninitialized offline UI fixture has no store.
            _quizApiKey = If(_quizApiKeyStore Is Nothing, "", _quizApiKeyStore.Load())
            _quizReferenceWidth = Math.Max(0, state.ReferenceClientWidth)
            _quizReferenceHeight = Math.Max(0, state.ReferenceClientHeight)
            _quizRegion = CloneQuizRegion(state.QuizRegion)
            _quizAnswersRegion = CloneQuizRegion(state.AnswersRegion)
            _quizAnswerDatabase.Clear()
            Dim savedAnswers As List(Of PersistedQuizAnswer) = Nothing
            If Not String.IsNullOrWhiteSpace(state.EncryptedAnswerDatabase) Then
                Dim clearDatabase = QuizSecretStore.Unprotect(state.EncryptedAnswerDatabase)
                If Not String.IsNullOrWhiteSpace(clearDatabase) Then
                    Try
                        savedAnswers = JsonSerializer.Deserialize(Of List(Of PersistedQuizAnswer))(clearDatabase)
                    Catch
                    End Try
                End If
            End If
            If savedAnswers Is Nothing Then savedAnswers = state.LegacyAnswerDatabase
            If savedAnswers IsNot Nothing Then
                _quizAnswerDatabase.AddRange(savedAnswers.Where(Function(entry) entry IsNot Nothing).Take(2000).Select(Function(entry) CloneQuizAnswer(entry)))
            End If
            If nudQuizScanMs IsNot Nothing Then nudQuizScanMs.Value = Math.Max(nudQuizScanMs.Minimum, Math.Min(nudQuizScanMs.Maximum, state.ScanIntervalMs))
            ApplyQuizModelSelection(state.Model)
            If chkQuizDatabaseRandomMode IsNot Nothing Then chkQuizDatabaseRandomMode.Checked = state.DatabaseRandomMode
            If chkQuizSolverEnabled IsNot Nothing Then chkQuizSolverEnabled.Checked = False
            If chkQuizNoticesEnabled IsNot Nothing Then chkQuizNoticesEnabled.Checked = state.KeywordNoticesEnabled
        Finally
            _quizSettingsLoading = False
        End Try
        UpdateQuizUiState()
        RefreshQuizDatabaseGrid()
        ResetQuizNoticeCancellation()
        UpdateQuizScanTimer()
    End Sub

    Private Function BuildPersistedQuizState() As PersistedQuizState
        Return New PersistedQuizState With {
            .KeywordNoticesEnabled = If(chkQuizNoticesEnabled IsNot Nothing, chkQuizNoticesEnabled.Checked, True),
            .DatabaseRandomMode = chkQuizDatabaseRandomMode IsNot Nothing AndAlso chkQuizDatabaseRandomMode.Checked,
            .ScanIntervalMs = If(nudQuizScanMs IsNot Nothing, nudQuizScanMs.Value, 350D),
            .Model = GetSelectedQuizModel(),
            .ReferenceClientWidth = _quizReferenceWidth,
            .ReferenceClientHeight = _quizReferenceHeight,
            .QuizRegion = CloneQuizRegion(_quizRegion),
            .AnswersRegion = CloneQuizRegion(_quizAnswersRegion),
            .EncryptedAnswerDatabase = QuizSecretStore.Protect(JsonSerializer.Serialize(_quizAnswerDatabase.Where(Function(entry) entry IsNot Nothing).Take(2000).Select(Function(entry) CloneQuizAnswer(entry)).ToList())),
            .LegacyAnswerDatabase = Nothing
        }
    End Function

    Private Shared Function CloneQuizRegion(region As RectRegion) As RectRegion
        If region Is Nothing Then Return Nothing
        Return New RectRegion(region.X, region.Y, region.W, region.H)
    End Function

    Private Sub ShutdownQuizSolver()
        _quizScannerStarted = False
        _quizScanTimer.Stop()
        _quizNoticeCancellation.Cancel()
        _quizNoticeCancellation.Dispose()
        If _quizCancellation IsNot Nothing Then
            _quizCancellation.Cancel()
            _quizCancellation.Dispose()
            _quizCancellation = Nothing
        End If
        If picQuizPreview IsNot Nothing AndAlso picQuizPreview.Image IsNot Nothing Then
            picQuizPreview.Image.Dispose()
            picQuizPreview.Image = Nothing
        End If
    End Sub
End Class
