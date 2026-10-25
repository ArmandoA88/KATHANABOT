Imports System.Drawing
Imports System.Reflection
Imports System.Windows.Forms

Partial Public Class Form1
    Private _setupWalkthroughStore As SetupWalkthroughStateStore
    Private _setupWalkthroughProgress As SetupWalkthroughProgress
    Private _setupWalkthroughForm As SetupWalkthroughForm
    Private _setupWalkthroughAutoStartHeld As Boolean
    Private _setupWalkthroughDeferredUpdates As Boolean

    Private Sub InitializeSetupWalkthroughState()
        If _setupWalkthroughStore Is Nothing Then _setupWalkthroughStore = New SetupWalkthroughStateStore()
        If _setupWalkthroughProgress Is Nothing Then _setupWalkthroughProgress = _setupWalkthroughStore.Load()
    End Sub

    Private Function OfferFirstRunWalkthrough() As Boolean
        InitializeSetupWalkthroughState()
        If Not SetupWalkthroughStateStore.ShouldOfferOnFirstRun(_setupWalkthroughProgress) Then Return False
        _setupWalkthroughAutoStartHeld = True
        _setupWalkthroughDeferredUpdates = True
        CancelLaunchAutoStart()
        BeginInvoke(New Action(Sub() OpenSetupWalkthrough()))
        Return True
    End Function

    Private Function BuildSetupWalkthroughButton(topicKey As String) As Button
        Dim button As New Button With {.Name = "OpenSetupWalkthrough", .Text = "Setup Walkthrough", .Dock = DockStyle.Left, .Width = 180,
            .FlatStyle = FlatStyle.Flat, .BackColor = ThemeAccentDim, .ForeColor = Color.White, .Font = New Font("Segoe UI", 9.0F, FontStyle.Bold),
            .Tag = "walkthrough-cta", .AccessibleName = "Open picture setup walkthrough", .AccessibleDescription = topicKey}
        button.FlatAppearance.BorderColor = ThemeAccent
        AddHandler button.Click, Sub() OpenSetupWalkthrough(topicKey)
        Return button
    End Function

    Private Sub OpenSetupWalkthrough(Optional topicKey As String = Nothing)
        InitializeSetupWalkthroughState()
        _setupWalkthroughAutoStartHeld = True
        CancelLaunchAutoStart()
        ' The feature button also restores a guide minimized by Open this setting.
        ' Do not restart its chapter when the player returns to finish a step.
        If _setupWalkthroughForm IsNot Nothing AndAlso Not _setupWalkthroughForm.IsDisposed Then
            _setupWalkthroughForm.WindowState = FormWindowState.Normal
            _setupWalkthroughForm.Show()
            _setupWalkthroughForm.Activate()
            Return
        End If
        Dim index = ResumeWalkthroughIndex()
        If Not String.IsNullOrWhiteSpace(topicKey) AndAlso topicKey <> "home" AndAlso SetupWalkthroughContent.Steps(index).TopicKey <> topicKey Then
            For candidate = 0 To SetupWalkthroughContent.Steps.Count - 1
                If SetupWalkthroughContent.Steps(candidate).TopicKey = topicKey Then
                    index = candidate
                    Exit For
                End If
            Next
        End If
        Dim guide As New SetupWalkthroughForm(index, _setupWalkthroughProgress.Language,
            AddressOf CaptureWalkthroughStep, Sub(stepInfo) NavigateWalkthroughStep(stepInfo, True), AddressOf OpenWalkthroughDetailedHelp, AddressOf SaveWalkthroughProgress)
        _setupWalkthroughForm = guide
        AddHandler guide.Shown, Sub()
                                    _setupWalkthroughProgress.AutoShown = True
                                    SaveWalkthroughProgress(guide.CurrentStepIndex, guide.SelectedLanguageCode, guide.Completed)
                                End Sub
        AddHandler guide.FormClosed, Sub()
                                         _setupWalkthroughForm = Nothing
                                         If _setupWalkthroughDeferredUpdates Then
                                             _setupWalkthroughDeferredUpdates = False
                                             CheckWalkthroughDeferredUpdates()
                                         End If
                                     End Sub
        guide.Show()
    End Sub

    Private Async Sub CheckWalkthroughDeferredUpdates()
        If IsDisposed OrElse Disposing Then Return
        RefreshUpdateInstallMode()
        If chkUpdateCheckAtStartup IsNot Nothing AndAlso chkUpdateCheckAtStartup.Checked Then Await CheckForUpdatesAsync(False)
    End Sub

    Private Sub OpenWalkthroughDetailedHelp(topicKey As String)
        If _userGuidesView IsNot Nothing Then _userGuidesView.SelectedLanguageCode = If(_setupWalkthroughForm?.SelectedLanguageCode, "en")
        OpenUserGuide(topicKey)
        Activate()
    End Sub

    Private Function ResumeWalkthroughIndex() As Integer
        If _setupWalkthroughProgress Is Nothing Then Return 0
        For index = 0 To SetupWalkthroughContent.Steps.Count - 1
            If SetupWalkthroughContent.Steps(index).Key = _setupWalkthroughProgress.StepKey Then Return index
        Next
        Return Math.Clamp(_setupWalkthroughProgress.StepIndex, 0, Math.Max(0, SetupWalkthroughContent.Steps.Count - 1))
    End Function

    Private Sub SaveWalkthroughProgress(index As Integer, language As String, completed As Boolean)
        InitializeSetupWalkthroughState()
        _setupWalkthroughProgress.StepIndex = Math.Clamp(index, 0, Math.Max(0, SetupWalkthroughContent.Steps.Count - 1))
        _setupWalkthroughProgress.StepKey = SetupWalkthroughContent.Steps(_setupWalkthroughProgress.StepIndex).Key
        _setupWalkthroughProgress.Language = SetupWalkthroughStateStore.NormalizeLanguage(language)
        _setupWalkthroughProgress.Completed = _setupWalkthroughProgress.Completed OrElse completed
        Try
            _setupWalkthroughStore.Save(_setupWalkthroughProgress)
        Catch
            RuntimeJournal.Record("Setup walkthrough", "Progress could not be saved. The walkthrough can still be reopened with its button.")
        End Try
    End Sub

    Private Function WalkthroughPage(topicKey As String) As TabPage
        Select Case topicKey
            Case "home" : Return _dashboardTab
            Case "combat", "lite", "background" : Return _combatTab
            Case "vision" : Return _visionTab
            Case "autopot" : Return _autoPotTab
            Case "support" : Return _fullSupportTab
            Case "autoloot" : Return _autoLootTab
            Case "leveling" : Return _levelingTab
            Case "maxrange" : Return _holdPlaceTab
            Case "buffwatch" : Return _buffWatchTab
            Case "quiz" : Return _quizTab
            Case "betting" : Return _rafflesTab
            Case "resu" : Return _resuTab
            Case "trade" : Return _tradeTab
            Case "extras" : Return _extrasTab
            Case "diagnostics" : Return _diagnosticsTab
            Case "update" : Return _updateTab
            Case Else : Return _userGuideTab
        End Select
    End Function

    Private Function NavigateWalkthroughStep(stepInfo As SetupWalkthroughStep, activateMain As Boolean) As Control
        If stepInfo Is Nothing Then Return Nothing
        Dim page = WalkthroughPage(stepInfo.TopicKey)
        If page Is Nothing OrElse page.IsDisposed OrElse _mainTabs Is Nothing Then Return Nothing
        If _mainTabs.TabPages.Contains(page) Then _mainTabs.SelectedTab = page
        Dim scope As Control = page
        If stepInfo.TopicKey = "betting" AndAlso _raffleEditors IsNot Nothing Then
            Dim kind = If(stepInfo.WorkflowKind = "bet", RaffleBettingKind.RegularBet, RaffleBettingKind.Raffle)
            Dim editor = _raffleEditors.FirstOrDefault(Function(item) item.Kind = kind)
            If editor IsNot Nothing AndAlso editor.Page IsNot Nothing Then
                Dim inner = TryCast(editor.Page.Parent, TabControl)
                If inner IsNot Nothing Then inner.SelectedTab = editor.Page
                scope = editor.Page
            End If
        End If
        Dim target = FindWalkthroughTarget(scope, stepInfo)
        If target IsNot Nothing Then
            Dim ancestors As New List(Of Control)()
            Dim current = target
            While current IsNot Nothing AndAlso current IsNot page
                ancestors.Add(current)
                current = current.Parent
            End While
            ancestors.Reverse()
            For Each ancestor In ancestors
                Dim childPage = TryCast(ancestor, TabPage)
                Dim tabs = TryCast(childPage?.Parent, TabControl)
                If tabs IsNot Nothing Then tabs.SelectedTab = childPage
            Next
            For Each ancestor In ancestors
                Dim scroll = TryCast(ancestor, ScrollableControl)
                If scroll IsNot Nothing AndAlso scroll.AutoScroll Then scroll.ScrollControlIntoView(target)
            Next
            Dim grid = TryCast(target, DataGridView)
            If grid IsNot Nothing Then
                Dim caption = RaffleBettingRules.NormalizeWords(stepInfo.TargetCaption)
                For Each row As DataGridViewRow In grid.Rows
                    If row.IsNewRow OrElse Not row.Visible Then Continue For
                    If row.Cells.Cast(Of DataGridViewCell)().Any(Function(cell) RaffleBettingRules.NormalizeWords(If(cell.Value, "").ToString()) = caption) Then
                        Try
                            grid.FirstDisplayedScrollingRowIndex = row.Index
                        Catch
                        End Try
                        Exit For
                    End If
                Next
            End If
        End If
        page.PerformLayout()
        If activateMain Then
            WindowState = FormWindowState.Normal
            Activate()
            If target IsNot Nothing AndAlso target.CanFocus Then target.Focus()
        End If
        Return target
    End Function

    Private Function FindWalkthroughTarget(scope As Control, stepInfo As SetupWalkthroughStep) As Control
        Dim controls = WalkthroughDescendants(scope).Prepend(scope).ToArray()
        If Not String.IsNullOrWhiteSpace(stepInfo.TargetControlName) Then
            Dim named = controls.FirstOrDefault(Function(control) control.Name.Equals(stepInfo.TargetControlName, StringComparison.OrdinalIgnoreCase))
            If named IsNot Nothing Then Return named
            Dim field = GetType(Form1).GetField(stepInfo.TargetControlName, BindingFlags.Instance Or BindingFlags.NonPublic)
            Dim candidate = TryCast(field?.GetValue(Me), Control)
            If candidate IsNot Nothing AndAlso controls.Contains(candidate) Then Return candidate
        End If
        Dim caption = RaffleBettingRules.NormalizeWords(stepInfo.TargetCaption)
        If caption.Length = 0 Then Return Nothing
        Dim captionControls = controls.Where(Function(control) TypeOf control Is ButtonBase OrElse TypeOf control Is Label OrElse TypeOf control Is GroupBox OrElse TypeOf control Is TabPage).ToArray()
        Dim exact = captionControls.FirstOrDefault(Function(control) RaffleBettingRules.NormalizeWords(control.Text) = caption)
        If exact IsNot Nothing Then Return exact
        Return captionControls.FirstOrDefault(Function(control) RaffleBettingRules.NormalizeWords(control.Text).StartsWith(caption & " ", StringComparison.Ordinal))
    End Function

    Private Iterator Function WalkthroughDescendants(parent As Control) As IEnumerable(Of Control)
        For Each child As Control In parent.Controls
            Yield child
            For Each descendant In WalkthroughDescendants(child)
                Yield descendant
            Next
        Next
    End Function

    Private Function CaptureWalkthroughStep(stepInfo As SetupWalkthroughStep) As Bitmap
        Dim target = NavigateWalkthroughStep(stepInfo, False)
        Dim page = WalkthroughPage(stepInfo.TopicKey)
        If page Is Nothing OrElse page.IsDisposed OrElse page.ClientSize.Width <= 0 OrElse page.ClientSize.Height <= 0 Then
            Return SetupWalkthroughPictures.CreateOverview(stepInfo.Title(If(_setupWalkthroughForm?.SelectedLanguageCode, _setupWalkthroughProgress.Language)), stepInfo.TargetCaption, stepInfo.TopicKey)
        End If
        Return SetupWalkthroughPictures.Capture(page, target, stepInfo.TargetCaption, SetupWalkthroughContent.Steps.Select(Function(item) item.TargetCaption))
    End Function

    Private Sub ShutdownSetupWalkthrough()
        _setupWalkthroughDeferredUpdates = False
        _setupWalkthroughForm?.Close()
    End Sub
End Class
