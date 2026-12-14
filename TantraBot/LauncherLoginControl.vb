Imports System.Diagnostics
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text.Json
Imports System.Windows.Forms

Public NotInheritable Class LauncherLoginControl
    Inherits UserControl

    Private Class AccountRow
        Public Include As CheckBox
        Public Saved As Boolean
        Public Username As TextBox
        Public Password As TextBox
        Public ProcessName As TextBox
        Public Status As Label
        Public Unreadable As String
    End Class

    Private ReadOnly _rows As New SortedDictionary(Of Long, AccountRow)
    Private ReadOnly _table As New TableLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .ColumnCount = 5}
    Private ReadOnly _path As New TextBox With {.ReadOnly = True, .Width = 330, .AccessibleName = "HTLauncher executable"}
    Private ReadOnly _nextSlot As New NumericUpDown With {.Minimum = 1, .Maximum = Integer.MaxValue, .Value = 4, .Width = 80}
    Private ReadOnly _notice As New Label With {.AutoSize = True, .Tag = "muted"}
    Private ReadOnly _showCredentials As New CheckBox With {.Text = "Show usernames and passwords", .AutoSize = True}
    Private ReadOnly _launchSelected As New ModernButton With {.Text = "Launch selected", .AutoSize = True}
    Private ReadOnly _launchAll As New ModernButton With {.Text = "Launch all saved", .AutoSize = True}
    Private _launchBusy As Boolean
    Private _savedPath As String
    Public Event SaveRequested As EventHandler
    Friend ReadOnly ReconnectBox As New CheckBox With {.Text = "Click Aceptar and reopen disconnected saved accounts", .AutoSize = True, .Checked = True}
    Friend ReadOnly FreezeBox As New CheckBox With {.Text = "Reopen saved games that stop responding for over 1 minute", .AutoSize = True, .Checked = True}
    Friend ReadOnly MissingBox As New CheckBox With {.Text = "Reopen closed or crashed games from this session and recheck every 5 minutes", .AutoSize = True, .Checked = True}
    Friend ReadOnly PartyInviteBox As New CheckBox With {.Text = "Accept party invitations in numbered games", .AutoSize = True, .Checked = True}
    Friend ReadOnly GameNoticeBox As New CheckBox With {.Text = "Click Aceptar on GM notices in numbered games", .AutoSize = True, .Checked = True}
    Public Event LaunchRequested(slots As Long())

    Public Sub New()
        Dock = DockStyle.Fill
        AutoScroll = True
        Dim layout As New TableLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .ColumnCount = 1, .Padding = New Padding(10)}
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        layout.Controls.Add(New Label With {.Text = "Save your accounts, then select the windows to launch. Leave Process name blank for HTLauncher-1, HTLauncher-2, and so on.",
            .MaximumSize = New Size(620, 0), .AutoSize = True, .Tag = "muted"})
        Dim launcherRow As New FlowLayoutPanel With {.AutoSize = True, .Dock = DockStyle.Fill}
        Dim browse As New ModernButton With {.Text = "Choose HTLauncher.exe", .AutoSize = True}
        AddHandler browse.Click, Sub()
                                     Using dialog As New OpenFileDialog With {.Filter = "HTLauncher|HTLauncher.exe", .CheckFileExists = True}
                                         If dialog.ShowDialog(Me) = DialogResult.OK Then _path.Text = dialog.FileName
                                     End Using
                                 End Sub
        launcherRow.Controls.AddRange({_path, browse})
        layout.Controls.Add(launcherRow)
        AddHandler _showCredentials.CheckedChanged,
            Sub()
                For Each row In _rows.Values
                    row.Username.UseSystemPasswordChar = Not _showCredentials.Checked
                    row.Password.UseSystemPasswordChar = Not _showCredentials.Checked
                Next
            End Sub
        layout.Controls.Add(_showCredentials)
        layout.Controls.Add(ReconnectBox)
        layout.Controls.Add(FreezeBox)
        layout.Controls.Add(MissingBox)
        layout.Controls.Add(PartyInviteBox)
        layout.Controls.Add(GameNoticeBox)
        AddHandler _path.TextChanged, Sub() UpdateLaunchButtons()
        _table.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        _table.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 33))
        _table.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 33))
        _table.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 34))
        _table.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        For Each heading In {"Window", "Username", "Password", "Process name", "Status"}
            _table.Controls.Add(New Label With {.Text = heading, .AutoSize = True, .Tag = "muted"})
        Next
        layout.Controls.Add(_table)
        Dim actions As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True}
        Dim add As New ModernButton With {.Text = "Add window", .AutoSize = True}
        AddHandler add.Click, Sub()
                                  Dim slot = CLng(_nextSlot.Value)
                                  AddRow(slot)
                                  _rows(slot).Username.Focus()
                                  _nextSlot.Value = Math.Min(_nextSlot.Maximum, slot + 1)
                              End Sub
        Dim save As New ModernButton With {.Text = "Save accounts", .AutoSize = True, .Tag = "primary"}
        AddHandler save.Click, Sub() RaiseEvent SaveRequested(Me, EventArgs.Empty)
        actions.Controls.AddRange({_nextSlot, add, save})
        layout.Controls.Add(actions)
        Dim launchRow As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True}
        AddHandler _launchSelected.Click, Sub() RaiseEvent LaunchRequested(LaunchSlots(True))
        AddHandler _launchAll.Click, AddressOf LaunchAllSaved
        launchRow.Controls.AddRange({_launchSelected, _launchAll})
        layout.Controls.Add(launchRow)
        layout.Controls.Add(_notice)
        Controls.Add(layout)
        For slot = 1 To 3
            AddRow(slot)
        Next
        UpdateLaunchButtons()
    End Sub

    Private Function LaunchSlots(selectedOnly As Boolean) As Long()
        Return _rows.Where(Function(entry) entry.Value.Saved AndAlso (Not selectedOnly OrElse entry.Value.Include.Checked)).
            Select(Function(entry) entry.Key).ToArray()
    End Function

    Friend Function IsSavedAccount(slot As Long) As Boolean
        Dim row As AccountRow = Nothing
        Return _rows.TryGetValue(slot, row) AndAlso row.Saved
    End Function

    Private Sub LaunchAllSaved(sender As Object, e As EventArgs)
        If _launchAll.Enabled Then RaiseEvent LaunchRequested(LaunchSlots(False))
    End Sub

    Friend Function CreateLaunchAllShortcut() As Button
        Dim shortcut As New ModernButton With {.Text = _launchAll.Text, .AutoSize = True, .Enabled = _launchAll.Enabled}
        Dim syncEnabled As EventHandler = Sub() shortcut.Enabled = _launchAll.Enabled
        AddHandler _launchAll.EnabledChanged, syncEnabled
        AddHandler shortcut.Disposed, Sub() RemoveHandler _launchAll.EnabledChanged, syncEnabled
        AddHandler shortcut.Click, AddressOf LaunchAllSaved
        Return shortcut
    End Function

    Public Sub SetLaunchBusy(busy As Boolean)
        _launchBusy = busy
        UpdateLaunchButtons()
    End Sub

    Private Sub UpdateLaunchButtons()
        Dim ready = Not _launchBusy AndAlso String.Equals(_path.Text, _savedPath, StringComparison.OrdinalIgnoreCase)
        _launchAll.Enabled = ready AndAlso LaunchSlots(False).Length > 0
        _launchSelected.Enabled = ready AndAlso LaunchSlots(True).Length > 0
    End Sub

    Private Function AddRow(slot As Long) As AccountRow
        Dim row As AccountRow = Nothing
        If _rows.TryGetValue(slot, row) Then Return row
        row = New AccountRow With {
            .Include = New CheckBox With {.AutoSize = True, .Text = slot.ToString(), .AccessibleName = $"Select account {slot}"},
            .Username = New TextBox With {.Dock = DockStyle.Fill, .UseSystemPasswordChar = Not _showCredentials.Checked, .AccessibleName = $"Window {slot} username"},
            .Password = New TextBox With {.Dock = DockStyle.Fill, .UseSystemPasswordChar = Not _showCredentials.Checked, .AccessibleName = $"Window {slot} password"},
            .ProcessName = New TextBox With {.Dock = DockStyle.Fill, .PlaceholderText = $"HTLauncher-{slot}", .MaxLength = 255, .AccessibleName = $"Process name for account {slot}"},
            .Status = New Label With {.AutoSize = True, .MaximumSize = New Size(160, 0), .Tag = "muted", .Text = "Empty"}}
        Dim index = _rows.Count + 1
        _rows.Add(slot, row)
        _table.Controls.Add(row.Include, 0, index)
        _table.Controls.Add(row.Username, 1, index)
        _table.Controls.Add(row.Password, 2, index)
        _table.Controls.Add(row.ProcessName, 3, index)
        _table.Controls.Add(row.Status, 4, index)
        AddHandler row.Include.CheckedChanged, Sub() UpdateLaunchButtons()
        Dim edited As EventHandler = Sub()
                                         row.Saved = False
                                         row.Status.Text = "Unsaved"
                                         UpdateLaunchButtons()
                                     End Sub
        AddHandler row.Username.TextChanged, edited
        AddHandler row.Password.TextChanged, edited
        AddHandler row.ProcessName.TextChanged, edited
        UiTheme.Apply(_table)
        Return row
    End Function

    Public Sub LoadAccounts(settings As KeyPresserSettings)
        ReconnectBox.Checked = settings.ReopenDisconnectedAccounts
        FreezeBox.Checked = settings.ReopenFrozenAccounts
        MissingBox.Checked = settings.ReopenMissingAccounts
        PartyInviteBox.Checked = settings.AcceptPartyInvitations
        GameNoticeBox.Checked = settings.DismissGameNotices
        _path.Text = settings.LoginLauncherPath
        If String.IsNullOrEmpty(_path.Text) Then
            Dim candidates As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each launcher In Process.GetProcessesByName("HTLauncher")
                Using launcher
                    Try
                        candidates.Add(launcher.MainModule.FileName)
                    Catch ex As Exception When TypeOf ex Is System.ComponentModel.Win32Exception OrElse TypeOf ex Is InvalidOperationException
                        ' The user can select an executable if discovery is unavailable.
                    End Try
                End Using
            Next
            If candidates.Count = 1 Then _path.Text = candidates.First()
        End If
        For Each item In settings.LauncherAccounts.OrderBy(Function(entry) entry.Key)
            If item.Key < 1 OrElse item.Key > Integer.MaxValue Then Continue For
            Dim row = AddRow(item.Key)
            row.ProcessName.Text = settings.LauncherProcessNames.GetValueOrDefault(item.Key, "")
            Try
                Dim account = LauncherAccount.Unprotect(item.Value)
                row.Username.Text = account.Username
                row.Password.Text = account.Password
                row.Saved = True
                row.Status.Text = "Saved"
            Catch ex As Exception When TypeOf ex Is CryptographicException OrElse TypeOf ex Is ArgumentException OrElse
                                        TypeOf ex Is FormatException OrElse TypeOf ex Is InvalidDataException OrElse TypeOf ex Is JsonException
                row.Unreadable = item.Value
                row.Status.Text = "Re-enter account"
            End Try
        Next
        _nextSlot.Value = Math.Min(_nextSlot.Maximum, _rows.Keys.Max() + 1)
        _savedPath = settings.LoginLauncherPath
        UpdateLaunchButtons()
    End Sub

    Public Function TryReadAccounts(ByRef accounts As Dictionary(Of Long, String), ByRef executable As String,
                                    ByRef names As Dictionary(Of Long, String)) As Boolean
        accounts = New Dictionary(Of Long, String)
        names = New Dictionary(Of Long, String)
        executable = _path.Text
        For Each entry In _rows
            Dim row = entry.Value
            Dim account As New LauncherAccount With {.Username = row.Username.Text, .Password = row.Password.Text}
            If account.Username.Length = 0 AndAlso account.Password.Length = 0 Then
                If row.Unreadable IsNot Nothing Then accounts.Add(entry.Key, row.Unreadable)
                Continue For
            End If
            If String.IsNullOrWhiteSpace(account.Username) OrElse account.Password.Length = 0 OrElse
                account.Username.Any(AddressOf Char.IsControl) OrElse account.Password.Any(AddressOf Char.IsControl) Then
                SetNotice($"Enter both fields for window {entry.Key}, or clear both to remove it.")
                Return False
            End If
            Try
                accounts.Add(entry.Key, account.Protect())
            Catch ex As CryptographicException
                SetNotice("Windows could not protect the login details.")
                Return False
            End Try
        Next
        If accounts.Count > 0 AndAlso (Not File.Exists(executable) OrElse
            Not String.Equals(Path.GetFileName(executable), "HTLauncher.exe", StringComparison.OrdinalIgnoreCase)) Then
            SetNotice("Choose the HTLauncher.exe that opens your game.")
            Return False
        End If
        For Each slot In accounts.Keys
            Dim name = _rows(slot).ProcessName.Text.Trim()
            If name.Length = 0 Then Continue For
            Try
                Dim destination = ProcessRenameService.LauncherPath(executable, slot, name)
                names(slot) = Path.GetFileName(destination)
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is IOException
                SetNotice($"Window {slot}: {ex.Message}")
                Return False
            End Try
        Next
        Return True
    End Function

    Public Sub MarkSaved(accounts As Dictionary(Of Long, String))
        For Each entry In _rows
            Dim row = entry.Value
            If row.Password.Text.Length > 0 Then row.Unreadable = Nothing
            row.Saved = row.Unreadable Is Nothing AndAlso accounts.ContainsKey(entry.Key)
            row.Status.Text = If(row.Unreadable IsNot Nothing, "Re-enter account", If(accounts.ContainsKey(entry.Key), "Saved", "Empty"))
        Next
        _savedPath = _path.Text
        UpdateLaunchButtons()
        SetNotice("Saved for this Windows user. Clear both fields and save to remove an account.")
    End Sub

    Public Sub SetNotice(message As String)
        _notice.Text = message
    End Sub

    Public Sub SetSlotStatus(slot As Long, message As String)
        Dim row As AccountRow = Nothing
        If _rows.TryGetValue(slot, row) Then row.Status.Text = message
    End Sub
End Class
