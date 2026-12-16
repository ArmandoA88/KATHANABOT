Partial Public Class SimpleKeyPresserForm
    Private ReadOnly _manaRefillButton As New ModernButton With {
        .Text = "Mana refill…", .AutoSize = True, .AccessibleName = "Auto refill mana slot"}

    Private Function BuildManaRefillButton() As ModernButton
        _optionTips.SetToolTip(_manaRefillButton, "Refill mana potions in slot 10 only (number row 0).")
        AddHandler _manaRefillButton.Click, Sub() ShowManaRefillSettings()
        Return _manaRefillButton
    End Function

    Private Sub ShowManaRefillSettings()
        Dim owner = If(_workspace, Me)
        Using dialog As New ManaRefillDialog(_settings, _manaWatch.ReadRule(), _boundLauncher Is Nothing) With {.Font = Font}
            If dialog.ShowDialog(owner) <> DialogResult.OK OrElse IsDisposed OrElse _running OrElse _pickingPixel Then Return
            If _boundLauncher IsNot Nothing AndAlso owner._sessions.GetValueOrDefault(_boundLauncher.Number) IsNot Me Then Return
            Dim previous = _settings.ManaRefillSnapshot()
            dialog.ApplyTo(_settings)
            If SaveSettings() Then
                _status.Text = "Mana refill settings saved."
            Else
                _settings.CopyManaRefillFrom(previous)
            End If
        End Using
    End Sub

    Friend NotInheritable Class ManaRefillDialog
        Inherits Form

        Friend ReadOnly OptIn As New CheckBox With {.AutoSize = True, .Text = "Auto refill mana slot 10 (number row 0)"}
        Friend ReadOnly CheckSeconds As NumericUpDown = New RepeatIntervalEditor With {
            .AccessibleName = "Mana refill check interval in seconds", .Width = 85,
            .Minimum = KeyPresserSettings.MinManaRefillSeconds, .Maximum = KeyPresserSettings.MaxManaRefillSeconds}
        Friend ReadOnly Attempts As NumericUpDown = New RepeatIntervalEditor With {
            .AccessibleName = "Maximum refill attempts", .Width = 85,
            .Minimum = 1, .Maximum = KeyPresserSettings.MaxManaRefillAttempts}
        Friend ReadOnly OpenInventory As New CheckBox With {.AutoSize = True, .Text = "Open inventory if closed (I)"}
        Friend ReadOnly RestoreInventory As New CheckBox With {.AutoSize = True, .Text = "Close inventory only if the bot opened it"}

        Friend Sub New(settings As KeyPresserSettings, mana As PixelTriggerRule, general As Boolean)
            Text = "Mana refill"
            StartPosition = FormStartPosition.CenterParent
            FormBorderStyle = FormBorderStyle.FixedDialog
            MinimizeBox = False
            MaximizeBox = False
            ShowInTaskbar = False
            AutoSize = True
            AutoSizeMode = AutoSizeMode.GrowAndShrink

            Dim ready = mana.Enabled AndAlso mana.Key = "0"
            OptIn.Checked = settings.AutoRefillManaSlot
            OptIn.Enabled = ready OrElse OptIn.Checked
            CheckSeconds.Value = settings.ManaRefillIntervalSeconds
            Attempts.Value = settings.ManaRefillMaxAttempts
            OpenInventory.Checked = settings.ManaRefillOpenInventory
            RestoreInventory.Checked = settings.ManaRefillRestoreInventory

            Dim layout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True, .ColumnCount = 1, .Padding = New Padding(12)}
            layout.Controls.Add(OptIn)
            If Not ready Then
                layout.Controls.Add(New Label With {.AutoSize = True, .Tag = "warning", .MaximumSize = New Size(365, 0),
                    .Text = "Enable Mana recovery and select key 0 to use refill."})
            End If
            If general Then
                layout.Controls.Add(New Label With {.AutoSize = True, .Tag = "muted", .MaximumSize = New Size(365, 0),
                    .Text = "Refills run only in numbered games. Use Match to tabs to copy Mana settings to selected games."})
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

            Dim save As New ModernButton With {.Text = "Save", .Tag = "primary", .AutoSize = True, .DialogResult = DialogResult.OK}
            Dim cancel As New ModernButton With {.Text = "Cancel", .AutoSize = True, .DialogResult = DialogResult.Cancel}
            Dim buttons As New FlowLayoutPanel With {.AutoSize = True, .Anchor = AnchorStyles.Right}
            buttons.Controls.AddRange({save, cancel})
            layout.Controls.Add(buttons)
            Controls.Add(layout)
            AcceptButton = save
            CancelButton = cancel
            UiTheme.Apply(Me)
        End Sub

        Private Sub UpdateOptions()
            CheckSeconds.Enabled = OptIn.Checked
            Attempts.Enabled = OptIn.Checked
            OpenInventory.Enabled = OptIn.Checked
            RestoreInventory.Enabled = OptIn.Checked AndAlso OpenInventory.Checked
        End Sub

        Friend Sub ApplyTo(settings As KeyPresserSettings)
            settings.AutoRefillManaSlot = OptIn.Checked
            settings.ManaRefillIntervalSeconds = CInt(CheckSeconds.Value)
            settings.ManaRefillMaxAttempts = CInt(Attempts.Value)
            settings.ManaRefillOpenInventory = OpenInventory.Checked
            settings.ManaRefillRestoreInventory = RestoreInventory.Checked
        End Sub
    End Class
End Class
