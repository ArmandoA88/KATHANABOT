Partial Public Class SimpleKeyPresserForm
    Private Const FirstBuffRule As Integer = 5
    Private ReadOnly _buffWatches As PixelWatchControl() = Enumerable.Range(0, BuffIcon.MaxBuffs).
        Select(Function(i) New PixelWatchControl($"Buff {i + 1}", KeyPresserSettings.DefaultBuff(i).Key, Color.White, allowBar:=True, buff:=True)).ToArray()
    Private ReadOnly _buffCount As New NumericUpDown With {.Minimum = 1, .Maximum = BuffIcon.MaxBuffs, .Width = 48, .AccessibleName = "Icons in buff row"}
    Private ReadOnly _learnRow As New ModernButton With {.Text = "Learn row…", .AutoSize = True}
    Private _buffRenewals As BuffRenewal()
    Private _buffPending(BuffIcon.MaxBuffs - 1) As Boolean
    Private _nextBuff As Integer
    Private _nextBuffCastAt As Long

    Private Function BuildBuffPanel() As Panel
        Dim panel As New Panel With {.MinimumSize = New Size(420, 260), .Height = 260}
        Dim toolbar As New FlowLayoutPanel With {.AutoSize = True, .Dock = DockStyle.Top, .WrapContents = False}
        Dim slot As New ModernComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 78, .AccessibleName = "Edit buff slot"}
        toolbar.Controls.AddRange({New Label With {.Text = "Icons", .AutoSize = True, .Margin = New Padding(3, 7, 2, 3)}, _buffCount, _learnRow,
                                   New Label With {.Text = "Edit", .AutoSize = True, .Margin = New Padding(10, 7, 2, 3)}, slot})
        Dim editor As New Panel With {.Dock = DockStyle.Fill}
        For Each watch In _buffWatches
            watch.Dock = DockStyle.Fill
            editor.Controls.Add(watch)
            slot.Items.Add(watch.Text)
        Next
        AddHandler slot.SelectedIndexChanged, Sub()
            For i = 0 To _buffWatches.Length - 1
                _buffWatches(i).Visible = i = slot.SelectedIndex
            Next
        End Sub
        slot.SelectedIndex = 0
        AddHandler _learnRow.Click, Async Sub() Await PickPixelAsync(_buffWatches(0), "Learn buff row", markBar:=True, rowCount:=CInt(_buffCount.Value))
        panel.Controls.Add(editor)
        panel.Controls.Add(toolbar)
        ResetBuffRuntime()
        Return panel
    End Function

    Private Sub LearnBuffRow(area As Rectangle, count As Integer, preview As Bitmap)
        Dim areas = BuffIcon.RowAreas(area, count)
        For i = 0 To _buffWatches.Length - 1
            If i < count Then
                _buffWatches(i).SetIcon(areas(i), preview)
            Else
                Dim rule = _buffWatches(i).ReadRule()
                rule.Icon = Nothing
                rule.HasPoint = False
                rule.Enabled = False
                _buffWatches(i).LoadRule(rule)
                _buffWatches(i).SetRuntimeStatus("Off")
            End If
        Next
    End Sub

    Private Sub ResetBuffRuntime()
        _buffRenewals = Enumerable.Range(0, BuffIcon.MaxBuffs).Select(Function(i) New BuffRenewal()).ToArray()
        Array.Clear(_buffPending)
        _nextBuff = 0
        _nextBuffCastAt = 0
    End Sub

    Private Shared Function DuplicateBuffKey(rules As IEnumerable(Of PixelTriggerRule)) As String
        Dim seen As New HashSet(Of String)
        For Each rule In rules
            If rule.Enabled AndAlso Not seen.Add(rule.Key) Then Return rule.Key
        Next
        Return Nothing
    End Function

    Private Function SendDueBuff(now As Long) As Boolean
        If now < _nextBuffCastAt OrElse now - _barsReadAt > BarReadingLifetimeMs Then Return True
        For stepIndex = 0 To _buffWatches.Length - 1
            Dim slot = (_nextBuff + stepIndex) Mod _buffWatches.Length
            If Not _buffPending(slot) Then Continue For
            Dim key = _settings.BuffRules()(slot).Key
            If Not SendConfiguredKey(key) Then Return False
            _buffPending(slot) = False
            _buffRenewals(slot).RecordSent(now)
            _buffWatches(slot).SetRuntimeStatus($"Queued {key} · waiting for icon")
            _nextBuff = (slot + 1) Mod _buffWatches.Length
            _nextBuffCastAt = now + 300
            Exit For
        Next
        Return True
    End Function
End Class
