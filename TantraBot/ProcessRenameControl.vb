Imports System.Diagnostics
Imports System.IO
Imports System.Threading.Tasks

Public Class ProcessRenameControl
    Inherits UserControl

    Private ReadOnly _source As New TextBox With {.ReadOnly = True, .Dock = DockStyle.Fill, .AccessibleName = "Source executable"}
    Private ReadOnly _name As New TextBox With {.Dock = DockStyle.Fill, .MaxLength = 251, .AccessibleName = "New executable process name"}
    Private ReadOnly _mode As New ModernComboBox With {.Dock = DockStyle.Fill, .DropDownStyle = ComboBoxStyle.DropDownList, .AccessibleName = "Executable rename mode"}
    Private ReadOnly _useSelected As New ModernButton With {.Text = "Use selected process", .AutoSize = True}
    Private ReadOnly _browse As New ModernButton With {.Text = "Browse EXE...", .AutoSize = True}
    Private ReadOnly _useNeoBot As New ModernButton With {.Text = "Use NeoBot", .AutoSize = True}
    Private ReadOnly _prepare As New ModernButton With {.Text = "Create renamed copy", .AutoSize = True}
    Private ReadOnly _launch As New ModernButton With {.Text = "Launch prepared EXE", .AutoSize = True, .Enabled = False}
    Private ReadOnly _result As New TextBox With {.ReadOnly = True, .Dock = DockStyle.Fill, .AccessibleName = "Prepared executable path"}
    Private ReadOnly _status As New Label With {.AutoSize = True, .Dock = DockStyle.Fill, .Text = "Choose an EXE and enter the new process name."}
    Private _preparedPath As String
    Private _busy As Boolean

    Public Event UseSelectedProcessRequested As EventHandler

    Public Sub New()
        Dock = DockStyle.Fill
        AutoScroll = True
        Dim layout As New TableLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .Padding = New Padding(10), .ColumnCount = 1}
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        layout.Controls.Add(New Label With {
            .Text = "The EXE filename becomes the name in Task Manager > Details after launch. Existing processes keep their current name until restarted.",
            .AutoSize = True, .Dock = DockStyle.Fill, .Margin = New Padding(3, 3, 3, 10)
        }, 0, 0)
        Dim sources As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True}
        sources.Controls.AddRange({_useSelected, _browse, _useNeoBot})
        layout.Controls.Add(sources, 0, 1)
        layout.Controls.Add(_source, 0, 2)
        layout.Controls.Add(New Label With {.Text = "New process name (.exe is added automatically)", .AutoSize = True, .Margin = New Padding(3, 10, 3, 3)}, 0, 3)
        layout.Controls.Add(_name, 0, 4)
        _mode.Items.AddRange({"Create renamed copy", "Rename original EXE"})
        _mode.SelectedIndex = 0
        layout.Controls.Add(_mode, 0, 5)
        layout.Controls.Add(New Label With {
            .Text = "Copy keeps the original EXE. Rename original requires the source app to be closed. Some launchers require the original filename. Task Manager's friendly description can stay unchanged.",
            .AutoSize = True, .Dock = DockStyle.Fill, .Margin = New Padding(3, 8, 3, 8)
        }, 0, 6)
        Dim actions As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True}
        actions.Controls.AddRange({_prepare, _launch})
        layout.Controls.Add(actions, 0, 7)
        layout.Controls.Add(_result, 0, 8)
        layout.Controls.Add(_status, 0, 9)
        Controls.Add(layout)
        _prepare.Tag = "primary"
        UiTheme.Apply(Me)
        AddHandler _useSelected.Click, Sub() RaiseEvent UseSelectedProcessRequested(Me, EventArgs.Empty)
        AddHandler _useNeoBot.Click, Sub() SetSourceExecutable(Environment.ProcessPath)
        AddHandler _browse.Click, AddressOf BrowseExecutable
        AddHandler _source.TextChanged, Sub() InvalidatePreparedExecutable()
        AddHandler _name.TextChanged, Sub() InvalidatePreparedExecutable()
        AddHandler _mode.SelectedIndexChanged,
            Sub()
                _prepare.Text = If(_mode.SelectedIndex = 1, "Rename original EXE", "Create renamed copy")
                InvalidatePreparedExecutable()
            End Sub
        AddHandler _prepare.Click, Async Sub() Await PrepareExecutableAsync()
        AddHandler _launch.Click, AddressOf LaunchPreparedExecutable
    End Sub

    Public Sub SetSourceExecutable(path As String)
        If _busy Then Return
        _source.Text = path
        _status.Text = "Source selected. Enter a new name, then prepare the EXE."
        _status.ForeColor = UiTheme.Muted
    End Sub

    Public Sub ShowStatus(message As String)
        _status.Text = message
    End Sub

    Private Sub BrowseExecutable(sender As Object, e As EventArgs)
        Using picker As New OpenFileDialog With {.Filter = "Windows executable (*.exe)|*.exe", .CheckFileExists = True, .Multiselect = False, .Title = "Select an executable to rename"}
            If picker.ShowDialog(Me) = DialogResult.OK Then SetSourceExecutable(picker.FileName)
        End Using
    End Sub

    Private Sub InvalidatePreparedExecutable()
        _preparedPath = Nothing
        _result.Text = String.Empty
        _launch.Enabled = False
    End Sub

    Private Sub SetBusy(busy As Boolean)
        _busy = busy
        _useSelected.Enabled = Not busy
        _browse.Enabled = Not busy
        _useNeoBot.Enabled = Not busy
        _name.Enabled = Not busy
        _mode.Enabled = Not busy
        _prepare.Enabled = Not busy
        _launch.Enabled = Not busy AndAlso _preparedPath IsNot Nothing
    End Sub

    Private Async Function PrepareExecutableAsync() As Task
        If _busy Then Return
        Dim sourcePath = _source.Text
        Dim newName = _name.Text
        Dim mode = If(_mode.SelectedIndex = 1, ExecutableRenameMode.RenameOriginal, ExecutableRenameMode.CreateCopy)
        InvalidatePreparedExecutable()
        SetBusy(True)
        _status.Text = If(mode = ExecutableRenameMode.CreateCopy, "Creating renamed executable...", "Renaming executable...")
        Try
            Dim path = Await Task.Run(Function() ProcessRenameService.PrepareExecutable(sourcePath, newName, mode))
            If IsDisposed OrElse Disposing Then Return
            If mode = ExecutableRenameMode.RenameOriginal Then _source.Text = path
            _preparedPath = path
            _result.Text = path
            _status.Text = "Ready. Close any old instance as needed, then Launch prepared EXE to use the new process name."
            _status.ForeColor = UiTheme.Success
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is IOException OrElse
            TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is InvalidOperationException OrElse
            TypeOf ex Is NotSupportedException OrElse TypeOf ex Is System.ComponentModel.Win32Exception
            If Not IsDisposed Then
                _status.Text = ex.Message
                _status.ForeColor = UiTheme.Health
            End If
        Finally
            If Not IsDisposed Then SetBusy(False)
        End Try
    End Function

    Private Sub LaunchPreparedExecutable(sender As Object, e As EventArgs)
        If _busy OrElse _preparedPath Is Nothing Then Return
        Try
            Using launched = Process.Start(ProcessRenameService.BuildLaunchInfo(_preparedPath))
                _status.Text = "Launched the renamed EXE. Refresh NeoBot's target list to select its new process."
                _status.ForeColor = UiTheme.Success
            End Using
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is IOException OrElse
            TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is InvalidOperationException OrElse
            TypeOf ex Is System.ComponentModel.Win32Exception
            _status.Text = ex.Message
            _status.ForeColor = UiTheme.Health
        End Try
    End Sub
End Class
