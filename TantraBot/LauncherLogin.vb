Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Threading

Public NotInheritable Class LauncherAccount
    Public Property Username As String
    Public Property Password As String

    Public Function Protect() As String
        Dim data = JsonSerializer.SerializeToUtf8Bytes(Me)
        Try
            Return Convert.ToBase64String(ProtectedData.Protect(data, Nothing, DataProtectionScope.CurrentUser))
        Finally
            CryptographicOperations.ZeroMemory(data)
        End Try
    End Function

    Public Shared Function Unprotect(value As String) As LauncherAccount
        Dim data = ProtectedData.Unprotect(Convert.FromBase64String(value), Nothing, DataProtectionScope.CurrentUser)
        Try
            Dim account = JsonSerializer.Deserialize(Of LauncherAccount)(data)
            If account Is Nothing OrElse String.IsNullOrWhiteSpace(account.Username) OrElse String.IsNullOrEmpty(account.Password) OrElse
                account.Username.Any(AddressOf Char.IsControl) OrElse account.Password.Any(AddressOf Char.IsControl) Then
                Throw New InvalidDataException("Incomplete account.")
            End If
            Return account
        Finally
            CryptographicOperations.ZeroMemory(data)
        End Try
    End Function
End Class

Public NotInheritable Class LauncherLogin
    Private Const ProbeIntervalMs As Integer = 200
    Private Shared ReadOnly FollowUpDelay As TimeSpan = TimeSpan.FromSeconds(10)
    Private Shared ReadOnly SubmitGate As New SemaphoreSlim(1, 1)
    Private Shared _nextSubmit As Long

    Public Shared Function SendAsync(window As LauncherWindowNumbering.NumberedLauncher, executable As String,
                                     protectedAccount As String, token As CancellationToken) As Task(Of Boolean)
        Return SendAsync(window, executable, protectedAccount, token, sendFollowUp:=True)
    End Function

    Public Shared Async Function SendAsync(window As LauncherWindowNumbering.NumberedLauncher, executable As String,
                                           protectedAccount As String, token As CancellationToken,
                                           sendFollowUp As Boolean) As Task(Of Boolean)
        token.ThrowIfCancellationRequested()
        Try
            Using instance = Process.GetProcessById(window.Pid)
                If instance.StartTime.ToUniversalTime().Ticks <> window.Started OrElse
                    Not String.Equals(instance.MainModule.FileName, executable, StringComparison.OrdinalIgnoreCase) Then Return False
                If Not Await WaitForResponsiveWindowAsync(window, instance, token).ConfigureAwait(False) Then Return False
                Dim account = LauncherAccount.Unprotect(protectedAccount)
                Dim press As Func(Of Keys, Boolean) =
                    Function(key)
                        token.ThrowIfCancellationRequested()
                        Dim reason As String = Nothing
                        Return IsCurrent(window, instance) AndAlso
                            KeyPresserInput.TryPressBackgroundKey(window.Handle, window.Pid, CUInt(key), reason)
                    End Function
                Dim imperioV2 = ImperioLauncher.UsesV2Login(executable)
                If imperioV2 Then
                    If Not Await SubmitImperioLoginAsync(window, instance, account, token).ConfigureAwait(False) Then Return False
                Else
                    If Not press(Keys.Space) Then Return False
                    Await Task.Delay(400, token).ConfigureAwait(False)
                    If Not Await WaitForResponsiveWindowAsync(window, instance, token, consecutiveReplies:=1).ConfigureAwait(False) Then Return False
                    Dim usernameField = KeyPresserInput.BackgroundReceiver(window.Handle, window.Pid)
                    ' The opening Space may also have been typed into the username field.
                    If Not IsCurrent(window, instance) OrElse Not PrepareLoginField(window, usernameField, token) Then Return False
                    If Not SendText(window, instance, account.Username, usernameField, token) Then Return False
                    ' Give the launcher a chance to consume the last username character before changing fields.
                    If Not Await WaitForResponsiveWindowAsync(window, instance, token, consecutiveReplies:=1).ConfigureAwait(False) Then Return False
                    Dim tabError As String = Nothing
                    token.ThrowIfCancellationRequested()
                    If Not KeyPresserInput.TryPressBackgroundKey(window.Handle, window.Pid, CUInt(Keys.Tab), tabError, usernameField) Then Return False
                    Await Task.Delay(250, token).ConfigureAwait(False)
                    If Not Await WaitForResponsiveWindowAsync(window, instance, token, consecutiveReplies:=1).ConfigureAwait(False) Then Return False
                    Dim passwordField = KeyPresserInput.BackgroundReceiver(window.Handle, window.Pid)
                    If Not IsCurrent(window, instance) OrElse Not PrepareLoginField(window, passwordField, token, usernameField) Then Return False
                    If Not SendText(window, instance, account.Password, passwordField, token) Then Return False
                    If Not press(Keys.Enter) Then Return False
                End If
                If Not sendFollowUp Then Return True
                If imperioV2 Then Return Await CharacterEntry.JoinServerAsync(window, token).ConfigureAwait(False)
                Await Task.Delay(FollowUpDelay, token).ConfigureAwait(False)
                If Not Await WaitForResponsiveWindowAsync(window, instance, token).ConfigureAwait(False) Then Return False
                Return press(Keys.Enter)
            End Using
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException OrElse
                                   TypeOf ex Is ComponentModel.Win32Exception OrElse TypeOf ex Is CryptographicException OrElse
                                   TypeOf ex Is FormatException OrElse TypeOf ex Is JsonException OrElse TypeOf ex Is InvalidDataException OrElse
                                   TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return False
        End Try
    End Function

    Private Shared Async Function SubmitImperioLoginAsync(window As LauncherWindowNumbering.NumberedLauncher, instance As Process,
                                                          account As LauncherAccount, token As CancellationToken) As Task(Of Boolean)
        Using capture As New BackgroundPixelCapture(window.Handle, window.Pid)
            If Not Await ImperioLoginPanel.WaitAsync(capture, token).ConfigureAwait(False) Then Return False
            token.ThrowIfCancellationRequested()
            If Not IsCurrent(window, instance) OrElse
                Not KeyPresserInput.TryClickBackground(window.Handle, window.Pid, ImperioLoginPanel.UsernamePoint) Then Return False
            If Not Await WaitForResponsiveWindowAsync(window, instance, token, 1).ConfigureAwait(False) Then Return False
            Dim receiver = KeyPresserInput.BackgroundReceiver(window.Handle, window.Pid)
            ' The client may have remembered an ID and placed the cursor in the password row.
            If Not SendText(window, instance, New String(ChrW(8), 32), receiver, token) Then Return False
            If Not Await ImperioLoginPanel.WaitAsync(capture, token, ImperioLoginPanel.Field.Username).ConfigureAwait(False) Then Return False
            If Not SendText(window, instance, account.Username, receiver, token) Then Return False
            If Not Await WaitForResponsiveWindowAsync(window, instance, token, 1).ConfigureAwait(False) Then Return False
            If Not KeyPresserInput.TryClickBackground(window.Handle, window.Pid, ImperioLoginPanel.PasswordPoint) Then Return False
            If Not Await ImperioLoginPanel.WaitAsync(capture, token, ImperioLoginPanel.Field.Password).ConfigureAwait(False) Then Return False
            If Not SendText(window, instance, account.Password, receiver, token) Then Return False
            ' Seven clients can finish loading together. Let each render the masked
            ' field and stagger only the final Aceptar clicks, never the server scans.
            If Not Await WaitForResponsiveWindowAsync(window, instance, token, 1).ConfigureAwait(False) OrElse
                Not Await ImperioLoginPanel.WaitAsync(capture, token, ImperioLoginPanel.Field.Filled).ConfigureAwait(False) Then Return False
            Await SubmitGate.WaitAsync(token).ConfigureAwait(False)
            Try
                Dim delay = _nextSubmit - Environment.TickCount64
                If delay > 0 Then Await Task.Delay(CInt(delay), token).ConfigureAwait(False)
                If Not Await ImperioLoginPanel.WaitAsync(capture, token, ImperioLoginPanel.Field.Filled, 1000).ConfigureAwait(False) Then Return False
                token.ThrowIfCancellationRequested()
                If Not IsCurrent(window, instance) OrElse KeyPresserInput.BackgroundReceiver(window.Handle, window.Pid) <> receiver OrElse
                    Not KeyPresserInput.TryClickBackground(window.Handle, window.Pid, ImperioLoginPanel.AcceptPoint) Then Return False
                _nextSubmit = Environment.TickCount64 + 2000
                Return True
            Finally
                SubmitGate.Release()
            End Try
        End Using
    End Function

    Private Shared Async Function WaitForResponsiveWindowAsync(window As LauncherWindowNumbering.NumberedLauncher,
                                                               instance As Process, token As CancellationToken,
                                                               Optional consecutiveReplies As Integer = 2) As Task(Of Boolean)
        Dim replies As Integer
        Do
            ' Keep the bounded cross-process call off the WinForms UI thread.
            Await Task.Delay(ProbeIntervalMs, token).ConfigureAwait(False)
            If Not IsCurrent(window, instance) Then Return False
            Dim client As NativeMethods.RECT
            Dim answer As UIntPtr
            If IsWindowEnabled(window.Handle) AndAlso NativeMethods.GetClientRect(window.Handle, client) AndAlso
                client.Right > client.Left AndAlso client.Bottom > client.Top Then
                ' WM_NULL probes the message pump without changing the game. Its
                ' reply value is normally zero; the function return indicates delivery.
                If SendMessageTimeout(window.Handle, 0UI, IntPtr.Zero, IntPtr.Zero, &H23UI, 150UI, answer) <> IntPtr.Zero Then
                    replies += 1
                    If replies >= consecutiveReplies Then
                        token.ThrowIfCancellationRequested()
                        Return IsCurrent(window, instance)
                    End If
                    Continue Do
                End If
                If Marshal.GetLastWin32Error() = 5 Then Return False
            End If
            replies = 0
        Loop
    End Function

    <DllImport("user32.dll", EntryPoint:="SendMessageTimeoutW", ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function SendMessageTimeout(hwnd As IntPtr, message As UInteger, wParam As IntPtr, lParam As IntPtr,
                                               flags As UInteger, timeout As UInteger, ByRef answer As UIntPtr) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function IsWindowEnabled(hwnd As IntPtr) As Boolean
    End Function

    Private Shared Function IsCurrent(window As LauncherWindowNumbering.NumberedLauncher, instance As Process) As Boolean
        instance.Refresh()
        Return Not instance.HasExited AndAlso instance.MainWindowHandle = window.Handle AndAlso
            KeyPresserInput.IsValidTarget(window.Handle, window.Pid)
    End Function

    Private Shared Function PrepareLoginField(window As LauncherWindowNumbering.NumberedLauncher, receiver As IntPtr,
                                             token As CancellationToken, Optional previousField As IntPtr = Nothing) As Boolean
        token.ThrowIfCancellationRequested()
        If Not KeyPresserInput.IsValidTarget(receiver, window.Pid) OrElse
            KeyPresserInput.BackgroundReceiver(window.Handle, window.Pid) <> receiver Then Return False
        Dim className As New StringBuilder(256)
        If GetClassName(receiver, className, className.Capacity) = 0 Then Return False
        Dim name = className.ToString()
        Dim nativeEdit = name.Equals("Edit", StringComparison.OrdinalIgnoreCase) OrElse
            name.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) OrElse
            name.StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase)
        If receiver = previousField AndAlso name.Contains("Edit", StringComparison.OrdinalIgnoreCase) Then Return False
        If nativeEdit Then
            ' EM_SETSEL selects all existing text. The first saved character
            ' replaces the selection without reading the old value or using the clipboard.
            Return NativeMethods.PostMessage(receiver, &HB1, IntPtr.Zero, New IntPtr(-1))
        End If

        ' Games can implement both fields inside a single render window. Remove
        ' the stray first character before queuing the saved text. Home and
        ' Delete produce no translated text; character-based editors handle BS.
        Dim reason As String = Nothing
        If Not KeyPresserInput.TryPressBackgroundKey(window.Handle, window.Pid, CUInt(Keys.Home), reason, receiver) OrElse
            Not KeyPresserInput.TryPressBackgroundKey(window.Handle, window.Pid, CUInt(Keys.Delete), reason, receiver) Then Return False
        token.ThrowIfCancellationRequested()
        Return KeyPresserInput.IsValidTarget(receiver, window.Pid) AndAlso
            KeyPresserInput.BackgroundReceiver(window.Handle, window.Pid) = receiver AndAlso
            NativeMethods.PostMessage(receiver, &H102, New IntPtr(8), New IntPtr(1))
    End Function

    Private Shared Function SendText(window As LauncherWindowNumbering.NumberedLauncher, instance As Process,
                                     value As String, ByRef receiver As IntPtr, token As CancellationToken) As Boolean
        If Not IsCurrent(window, instance) Then Return False
        Dim current = KeyPresserInput.BackgroundReceiver(window.Handle, window.Pid)
        If current = IntPtr.Zero OrElse (receiver <> IntPtr.Zero AndAlso receiver <> current) Then Return False
        receiver = current
        For Each ch In value
            token.ThrowIfCancellationRequested()
            If Not KeyPresserInput.IsValidTarget(receiver, window.Pid) OrElse
                KeyPresserInput.BackgroundReceiver(window.Handle, window.Pid) <> receiver OrElse
                Not NativeMethods.PostMessage(receiver, &H102, New IntPtr(Convert.ToInt32(ch)), New IntPtr(1)) Then Return False
        Next
        Return True
    End Function

    <Runtime.InteropServices.DllImport("user32.dll", EntryPoint:="GetClassNameW", CharSet:=Runtime.InteropServices.CharSet.Unicode)>
    Private Shared Function GetClassName(hwnd As IntPtr, className As StringBuilder, capacity As Integer) As Integer
    End Function
End Class
