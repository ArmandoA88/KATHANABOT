Partial Public Class SimpleKeyPresserForm
    Private ReadOnly _workspace As SimpleKeyPresserForm
    Private ReadOnly _boundLauncher As LauncherWindowNumbering.NumberedLauncher
    Private ReadOnly _sessions As New SortedDictionary(Of Long, SimpleKeyPresserForm)
    Private _gameTabs As ModernTabControl

    Private Sub InitializeGameTabs()
        If _gameTabs IsNot Nothing Then Return
        Dim manualControls = Controls(0)
        _gameTabs = New ModernTabControl With {.Dock = DockStyle.Fill, .AccessibleName = "Game windows"}
        Dim general As New TabPage("General")
        general.Controls.Add(manualControls)
        _gameTabs.TabPages.Add(general)
        Controls.Add(_gameTabs)
    End Sub

    Private Function SyncGameTabs(windows As IEnumerable(Of LauncherWindowNumbering.NumberedLauncher)) As Boolean
        Dim open = windows.ToDictionary(Function(window) window.Number)
        Dim changed As Boolean
        Dim selectedGame = TryCast(_gameTabs.SelectedTab?.Tag, SimpleKeyPresserForm)
        Dim manual = TryCast(_targets.SelectedItem, WindowChoice)
        For Each slot In _sessions.Keys.ToArray()
            Dim game = _sessions(slot)
            Dim current As LauncherWindowNumbering.NumberedLauncher = Nothing
            Dim bound = game._boundLauncher
            If open.TryGetValue(slot, current) AndAlso current.Pid = bound.Pid AndAlso
                current.Started = bound.Started AndAlso current.Handle = bound.Handle Then Continue For
            RemoveGameTab(slot)
            changed = True
        Next
        For Each launcher In open.Values.OrderBy(Function(window) window.Number)
            If _sessions.ContainsKey(launcher.Number) Then Continue For
            If Not KeyPresserInput.IsValidTarget(launcher.Handle, launcher.Pid) Then Continue For
            Dim wasManualTarget = manual IsNot Nothing AndAlso manual.Handle = launcher.Handle AndAlso manual.ProcessId = launcher.Pid
            If wasManualTarget AndAlso _running Then StopPressing($"Game {launcher.Number} now has its own tab.")
            Dim game As New SimpleKeyPresserForm(Me, launcher) With {
                .TopLevel = False, .FormBorderStyle = FormBorderStyle.None, .MinimumSize = Size.Empty, .Dock = DockStyle.Fill
            }
            game.LoadController()
            Dim page As New TabPage(launcher.Number.ToString()) With {.Tag = game}
            page.Controls.Add(game)
            Dim index = 1 + _sessions.Keys.TakeWhile(Function(slot) slot < launcher.Number).Count()
            _sessions.Add(launcher.Number, game)
            _gameTabs.TabPages.Insert(index, page)
            game.Show()
            game._canShowFloating = True
            game._overlayTimer.Start()
            If (selectedGame IsNot Nothing AndAlso selectedGame._boundLauncher.Number = launcher.Number) OrElse
                (selectedGame Is Nothing AndAlso wasManualTarget) Then _gameTabs.SelectedTab = page
            changed = True
        Next
        Return changed
    End Function

    Private Sub RemoveGameTab(slot As Long)
        Dim game = _sessions(slot)
        _sessions.Remove(slot)
        Dim page = DirectCast(game.Parent, TabPage)
        game._timer.Stop()
        game._running = False
        game.SaveSettings()
        _gameTabs.TabPages.Remove(page)
        page.Dispose()
    End Sub

    Private Function HotkeyController() As SimpleKeyPresserForm
        For Each game In _sessions.Values
            Dim launcher = game._boundLauncher
            If KeyPresserInput.IsTargetForeground(launcher.Handle, launcher.Pid) Then Return game
        Next
        Dim manual = TryCast(_targets.SelectedItem, WindowChoice)
        If manual IsNot Nothing AndAlso KeyPresserInput.IsTargetForeground(manual.Handle, manual.ProcessId) Then Return Me
        Return If(TryCast(_gameTabs?.SelectedTab?.Tag, SimpleKeyPresserForm), Me)
    End Function
End Class
