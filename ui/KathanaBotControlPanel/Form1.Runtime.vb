Partial Public Class Form1
    Private ReadOnly _modes As New OperatingModeController
    Private _workflowModeStore As OperatingModeController
    Private ReadOnly Property _workflowModes As OperatingModeController
        Get
            If _workflowModeStore Is Nothing Then _workflowModeStore = New OperatingModeController()
            Return _workflowModeStore
        End Get
    End Property
    Private _runtimeBanner As Label
    Private _changesLabel As Label
    Private _runtimeTimer As System.Windows.Forms.Timer
    Private _saveState As String = "Saved"
    Private _applyState As String = "Applied"

    Private Sub InitializeRuntimeTools()
        Dim bar As New TableLayoutPanel With {.Dock = DockStyle.Fill, .Height = 72, .ColumnCount = 1, .BackColor = Color.FromArgb(20, 35, 52)}
        bar.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        _runtimeBanner = New Label With {.Dock = DockStyle.Fill, .ForeColor = Color.White, .Font = New Font("Segoe UI", 11, FontStyle.Bold), .AutoEllipsis = True}
        _changesLabel = New Label With {.Dock = DockStyle.Fill, .ForeColor = Color.Gold}
        bar.Controls.Add(_runtimeBanner, 0, 0)
        bar.Controls.Add(_changesLabel, 0, 1)
        Dim diagnosticsContent = _diagnosticsTab.Controls(0)
        _diagnosticsTab.Controls.Remove(diagnosticsContent)
        Dim diagnosticsLayout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 2, .Margin = New Padding(0)}
        diagnosticsLayout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        diagnosticsLayout.RowStyles.Add(New RowStyle(SizeType.Absolute, 72))
        diagnosticsLayout.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        diagnosticsLayout.Controls.Add(bar, 0, 0)
        diagnosticsLayout.Controls.Add(diagnosticsContent, 0, 1)
        _diagnosticsTab.Controls.Add(diagnosticsLayout)
        diagnosticsLayout.BringToFront()
        WatchSettingEdits(Me)
        _runtimeTimer = New System.Windows.Forms.Timer With {.Interval = 500}
        AddHandler _runtimeTimer.Tick, AddressOf RefreshRuntimeTools
        AddHandler FormClosed, Sub() _runtimeTimer.Dispose()
        _runtimeTimer.Start()
    End Sub

    Private Sub WatchSettingEdits(parent As Control)
        For Each child As Control In parent.Controls
            If TypeOf child Is DataGridView AndAlso Not DirectCast(child, DataGridView).ReadOnly Then
                AddHandler DirectCast(child, DataGridView).CellBeginEdit, Sub()
                                                                           _saveState = "Unsaved edit"
                                                                           _applyState = "Unapplied cell edit - finish editing to apply"
                                                                       End Sub
            End If
            WatchSettingEdits(child)
        Next
    End Sub

    Private Sub RefreshRuntimeTools(sender As Object, e As EventArgs)
        Dim status = If(_liteEngine.IsRunning(), _liteEngine.GetStatus(), _fullEngine.GetStatus())
        Dim reason = If(status.ErrorMessage <> "", status.ErrorMessage, If(status.NotAttackingReason <> "", status.NotAttackingReason, If(status.Running, "Running: " & status.LastAction, "Stopped: press Attack or Start when ready")))
        If _tradeRunning Then reason = _tradeStatus.Text
        If _tradeAnalyzing Then reason = "Waiting for AI listing analysis"
        If _resuRunning Then reason = _resuStatus.Text
        If _quizSolveInProgress Then reason = "Quiz: " & lblQuizStatus.Text
        If Not status.Running AndAlso Not _tradeRunning AndAlso Not _tradeAnalyzing AndAlso Not _resuRunning AndAlso Not _quizSolveInProgress Then reason = "Stopped: " & If(status.ErrorMessage <> "", status.ErrorMessage, "press Attack or Start when ready")
        _runtimeBanner.Text = reason
        _changesLabel.Text = _saveState & " | " & _applyState
    End Sub
End Class
