Partial Public Class SimpleKeyPresserForm
    Private ReadOnly _manaRefillButton As New ModernButton With {
        .Text = "Mana refill…", .AutoSize = True, .AccessibleName = "Auto refill mana slot"}
    Private ReadOnly _hpRefillButton As New ModernButton With {
        .Text = "HP refill…", .AutoSize = True, .AccessibleName = "Auto refill HP slot"}

    Private Function BuildManaRefillButton() As ModernButton
        _optionTips.SetToolTip(_manaRefillButton, "Refill slot 10 (number row 0) with blue mana potions, including 400 and 800.")
        AddHandler _manaRefillButton.Click, Sub() ShowRefillSettings(hp:=False)
        Return _manaRefillButton
    End Function

    Private Function BuildHpRefillButton() As ModernButton
        _optionTips.SetToolTip(_hpRefillButton, "Refill the selected Critical health or Health shortcut with red HP potions.")
        AddHandler _hpRefillButton.Click, Sub() ShowRefillSettings(hp:=True)
        Return _hpRefillButton
    End Function

    Private Sub ShowRefillSettings(hp As Boolean)
        Dim owner = If(_workspace, Me)
        Dim general = _boundLauncher Is Nothing
        Using dialog = If(hp, New PotionRefillDialog(_settings, _criticalWatch.ReadRule(), _healthWatch.ReadRule(), general),
                              New PotionRefillDialog(_settings, _manaWatch.ReadRule(), general))
            dialog.Font = Font
            If dialog.ShowDialog(owner) <> DialogResult.OK OrElse IsDisposed OrElse _running OrElse _pickingPixel Then Return
            If _boundLauncher IsNot Nothing AndAlso owner._sessions.GetValueOrDefault(_boundLauncher.Number) IsNot Me Then Return
            Dim previous = If(hp, _settings.HpRefillSnapshot(), _settings.ManaRefillSnapshot())
            dialog.ApplyTo(_settings)
            If SaveSettings() Then
                _status.Text = dialog.Text & " settings saved."
            ElseIf hp Then
                _settings.CopyHpRefillFrom(previous)
            Else
                _settings.CopyManaRefillFrom(previous)
            End If
        End Using
    End Sub

    Friend NotInheritable Class PotionRefillDialog
        Inherits Form

        Private ReadOnly _hp As Boolean
        Private ReadOnly _warning As New Label With {.AutoSize = True, .Tag = "warning", .MaximumSize = New Size(365, 0)}
        Private ReadOnly _save As New ModernButton With {.Text = "Save", .Tag = "primary", .AutoSize = True, .DialogResult = DialogResult.OK}
        Private _ready As Boolean
        Friend ReadOnly UseCritical As RadioButton
        Friend ReadOnly UseHealth As RadioButton
        Friend ReadOnly OptIn As CheckBox = New RefillOption With {.AutoSize = True}
        Friend ReadOnly CheckSeconds As NumericUpDown = New RepeatIntervalEditor With {
            .Width = 85, .Minimum = KeyPresserSettings.MinRefillSeconds, .Maximum = KeyPresserSettings.MaxRefillSeconds}
        Friend ReadOnly Attempts As NumericUpDown = New RepeatIntervalEditor With {
            .AccessibleName = "Maximum refill attempts", .Width = 85,
            .Minimum = 1, .Maximum = KeyPresserSettings.MaxRefillAttempts}
        Friend ReadOnly OpenInventory As CheckBox = New RefillOption With {.AutoSize = True, .Text = "Open inventory (I) and check II if needed"}
        Friend ReadOnly RestoreInventory As CheckBox = New RefillOption With {.AutoSize = True, .Text = "Close only panels the bot opened"}

        ' The default disabled label is almost black against the dialog background.
        Private Class RefillOption
            Inherits CheckBox

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                If Enabled Then
                    MyBase.OnPaint(e)
                    Return
                End If
                Dim state = If(Checked, VisualStyles.CheckBoxState.CheckedDisabled, VisualStyles.CheckBoxState.UncheckedDisabled)
                Dim glyph = CheckBoxRenderer.GetGlyphSize(e.Graphics, state)
                CheckBoxRenderer.DrawCheckBox(e.Graphics, New System.Drawing.Point(0, (Height - glyph.Height) \ 2), state)
                Dim labelArea = New Rectangle(glyph.Width + 1, 0, Width - glyph.Width - 1, Height)
                TextRenderer.DrawText(e.Graphics, Text, Font, labelArea, UiTheme.Muted, TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine)
            End Sub
        End Class

        Friend Sub New(settings As KeyPresserSettings, mana As PixelTriggerRule, general As Boolean)
            Text = "Mana refill"
            _ready = mana.Enabled AndAlso mana.Key = "0"
            _warning.Text = "Enable Mana recovery and select key 0 to use refill."
            OptIn.Text = "Auto refill mana slot 10 (number row 0)"
            OptIn.Checked = settings.AutoRefillManaSlot
            CheckSeconds.Value = settings.ManaRefillIntervalSeconds
            Attempts.Value = settings.ManaRefillMaxAttempts
            OpenInventory.Checked = settings.ManaRefillOpenInventory
            RestoreInventory.Checked = settings.ManaRefillRestoreInventory
            BuildOptions(general)
        End Sub

        Friend Sub New(settings As KeyPresserSettings, critical As PixelTriggerRule, health As PixelTriggerRule, general As Boolean)
            Text = "HP refill"
            _hp = True
            UseCritical = New RadioButton With {.AutoSize = True, .Text = $"Critical health (key {critical.Key})", .Checked = Not settings.HpRefillUseHealth}
            UseHealth = New RadioButton With {.AutoSize = True, .Text = $"Health (key {health.Key})", .Checked = settings.HpRefillUseHealth}
            _warning.Text = "Enable the selected recovery rule and assign a number-row key from 1 to 9."
            OptIn.Text = "Auto refill the selected slot with red HP potions"
            OptIn.Checked = settings.AutoRefillHpSlot
            CheckSeconds.Value = settings.HpRefillIntervalSeconds
            Attempts.Value = settings.HpRefillMaxAttempts
            OpenInventory.Checked = settings.HpRefillOpenInventory
            RestoreInventory.Checked = settings.HpRefillRestoreInventory
            Dim validateSelection As Action = Sub()
                _ready = KeyPresserSettings.HpRefillSlot(If(UseHealth.Checked, health, critical)) > 0
                UpdateOptions()
            End Sub
            AddHandler UseHealth.CheckedChanged, Sub() validateSelection()
            validateSelection()
            BuildOptions(general)
        End Sub

        Private Sub BuildOptions(general As Boolean)
            StartPosition = FormStartPosition.CenterParent
            FormBorderStyle = FormBorderStyle.FixedDialog
            MinimizeBox = False
            MaximizeBox = False
            ShowInTaskbar = False
            AutoSize = True
            AutoSizeMode = AutoSizeMode.GrowAndShrink

            CheckSeconds.AccessibleName = Text & " check interval in seconds"
            Dim layout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True, .ColumnCount = 1, .Padding = New Padding(12)}
            If _hp Then
                layout.Controls.Add(New Label With {.Text = "Which shortcut holds your red HP potions?", .AutoSize = True})
                layout.Controls.AddRange({UseCritical, UseHealth})
            End If
            layout.Controls.AddRange({OptIn, _warning})
            If general Then
                layout.Controls.Add(New Label With {.AutoSize = True, .Tag = "muted", .MaximumSize = New Size(365, 0),
                    .Text = "Refills run only in numbered games. Use Match to tabs to copy " &
                            If(_hp, "the selected health rule and HP refill settings.", "Mana settings to selected games.")})
            End If
            Dim limits As New TableLayoutPanel With {.AutoSize = True, .ColumnCount = 2}
            limits.Controls.Add(New Label With {.AutoSize = True, .Anchor = AnchorStyles.Left, .Text = "Check every (seconds)"})
            limits.Controls.Add(CheckSeconds)
            limits.Controls.Add(New Label With {.AutoSize = True, .Anchor = AnchorStyles.Left, .Text = "Maximum attempts"})
            limits.Controls.Add(Attempts)
            layout.Controls.AddRange({limits, OpenInventory, RestoreInventory})
            AddHandler OptIn.CheckedChanged, Sub() UpdateOptions()
            AddHandler OpenInventory.CheckedChanged, Sub() UpdateOptions()
            UpdateOptions()

            Dim cancel As New ModernButton With {.Text = "Cancel", .AutoSize = True, .DialogResult = DialogResult.Cancel}
            Dim buttons As New FlowLayoutPanel With {.AutoSize = True, .Anchor = AnchorStyles.Right}
            buttons.Controls.AddRange({_save, cancel})
            layout.Controls.Add(buttons)
            Controls.Add(layout)
            AcceptButton = _save
            CancelButton = cancel
            UiTheme.Apply(Me)
        End Sub

        Private Sub UpdateOptions()
            _warning.Visible = Not _ready
            OptIn.Enabled = _ready OrElse OptIn.Checked
            _save.Enabled = Not _hp OrElse _ready OrElse Not OptIn.Checked
            CheckSeconds.Enabled = OptIn.Checked
            Attempts.Enabled = OptIn.Checked
            OpenInventory.Enabled = OptIn.Checked
            RestoreInventory.Enabled = OptIn.Checked AndAlso OpenInventory.Checked
        End Sub

        Friend Sub ApplyTo(settings As KeyPresserSettings)
            If _hp Then
                settings.AutoRefillHpSlot = OptIn.Checked AndAlso _ready
                settings.HpRefillUseHealth = UseHealth.Checked
                settings.HpRefillIntervalSeconds = CInt(CheckSeconds.Value)
                settings.HpRefillMaxAttempts = CInt(Attempts.Value)
                settings.HpRefillOpenInventory = OpenInventory.Checked
                settings.HpRefillRestoreInventory = RestoreInventory.Checked
                Return
            End If
            settings.AutoRefillManaSlot = OptIn.Checked
            settings.ManaRefillIntervalSeconds = CInt(CheckSeconds.Value)
            settings.ManaRefillMaxAttempts = CInt(Attempts.Value)
            settings.ManaRefillOpenInventory = OpenInventory.Checked
            settings.ManaRefillRestoreInventory = RestoreInventory.Checked
        End Sub
    End Class
End Class
