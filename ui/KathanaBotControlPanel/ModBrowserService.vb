Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Security.Cryptography
Imports System.Threading
Imports System.Threading.Tasks

' The browser stays outside the bot package. Only the explicitly published,
' pinned GitHub release is downloaded; no credentials or startup requests.
Friend NotInheritable Class ModBrowserService
    Friend Const BrowserVersion As String = "1.2.0"
    Friend Const ReleaseTag As String = "mod-browser-v1.2.0"
    Friend Const AssetName As String = "HTRD_KAT_MOD_Browser_1.2.0.exe"
    Friend Const ExpectedBytes As Long = 113557049
    Friend Const ExpectedSha256 As String = "a174e52f18c4d2f9980de457e4b0f00f1c54d2e2a6a99db67afed054c21d1c53"
    Friend Const ReleasePageUrl As String = "https://github.com/ArmandoA88/KATHANABOT/releases/tag/" & ReleaseTag
    Friend Const DownloadUrl As String = "https://github.com/ArmandoA88/KATHANABOT/releases/download/" & ReleaseTag & "/" & AssetName
    Friend Const MaximumDownloadBytes As Long = 256L * 1024L * 1024L
    Private Shared ReadOnly InstallGate As New SemaphoreSlim(1, 1)
    Private Shared ReadOnly Client As New HttpClient(New HttpClientHandler With {.AllowAutoRedirect = False}) With {.Timeout = TimeSpan.FromMinutes(10)}

    Private Sub New()
    End Sub

    Friend Shared Function DefaultBaseDirectory() As String
        Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KathanaBotControlPanel")
    End Function

    Friend Shared Function InstalledPath(baseFolder As String) As String
        If String.IsNullOrWhiteSpace(baseFolder) Then Throw New ArgumentException("A browser data folder is required.", NameOf(baseFolder))
        Return Path.Combine(Path.GetFullPath(baseFolder), "Extras", "ModBrowser", "HTRD_KAT_MOD_Browser.exe")
    End Function

    Friend Shared Function DownloadAsync(baseFolder As String, token As CancellationToken) As Task(Of String)
        Return DownloadCoreAsync(baseFolder, token, Client, ExpectedBytes, ExpectedSha256, TimeSpan.FromMinutes(10))
    End Function

    ' Small owned packages and mock transports keep the tests fully offline.
    Friend Shared Function DownloadForTestingAsync(baseFolder As String, token As CancellationToken, transport As HttpClient,
                                                   size As Long, sha256 As String, Optional timeoutMilliseconds As Integer = 5000) As Task(Of String)
        If transport Is Nothing OrElse size < 2 OrElse size > MaximumDownloadBytes OrElse
            Not Text.RegularExpressions.Regex.IsMatch(If(sha256, ""), "\A[0-9a-fA-F]{64}\z") OrElse timeoutMilliseconds < 1 OrElse timeoutMilliseconds > 5000 Then
            Throw New ArgumentException("A bounded owned package, checksum and mock transport are required.")
        End If
        Return DownloadCoreAsync(baseFolder, token, transport, size, sha256, TimeSpan.FromMilliseconds(timeoutMilliseconds))
    End Function

    Private Shared Async Function DownloadCoreAsync(baseFolder As String, token As CancellationToken, http As HttpClient,
                                                    expectedSize As Long, expectedHash As String, timeout As TimeSpan) As Task(Of String)
        Using deadline = CancellationTokenSource.CreateLinkedTokenSource(token)
            deadline.CancelAfter(timeout)
            Dim operationToken = deadline.Token
            Dim acquired As Boolean
            Dim temporary As String = Nothing
            Try
                Await InstallGate.WaitAsync(operationToken).ConfigureAwait(False)
                acquired = True
                Dim target = PrepareDestination(baseFolder)
                If File.Exists(target) AndAlso VerifyFile(target, expectedSize, expectedHash, operationToken) Then Return target
                temporary = Path.Combine(Path.GetDirectoryName(target), ".mod-browser." & Guid.NewGuid().ToString("N") & ".download")
                Using response = Await GetResponseAsync(http, operationToken).ConfigureAwait(False)
                    If response.Content.Headers.ContentLength.HasValue AndAlso response.Content.Headers.ContentLength.Value <> expectedSize Then Throw New InvalidOperationException("Mod Browser download size does not match this published version.")
                    Using source = Await response.Content.ReadAsStreamAsync(operationToken).ConfigureAwait(False),
                          destination As New FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous),
                          hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256)
                        Dim buffer(65535) As Byte
                        Dim total As Long
                        Dim signature(1) As Byte
                        Do
                            Dim count = Await source.ReadAsync(buffer.AsMemory(), operationToken).ConfigureAwait(False)
                            If count = 0 Then Exit Do
                            If total + count > expectedSize OrElse total + count > MaximumDownloadBytes Then Throw New InvalidOperationException("Mod Browser download exceeded its published size.")
                            For index = 0 To Math.Min(count - 1, CInt(Math.Max(-1L, 1L - total)))
                                signature(CInt(total) + index) = buffer(index)
                            Next
                            hash.AppendData(buffer, 0, count)
                            Await destination.WriteAsync(buffer.AsMemory(0, count), operationToken).ConfigureAwait(False)
                            total += count
                        Loop
                        If total <> expectedSize OrElse signature(0) <> &H4D OrElse signature(1) <> &H5A OrElse
                            Not Convert.ToHexString(hash.GetHashAndReset()).Equals(expectedHash, StringComparison.OrdinalIgnoreCase) Then
                            Throw New InvalidOperationException("Mod Browser executable or SHA-256 verification failed; the installed copy was kept.")
                        End If
                        Await destination.FlushAsync(operationToken).ConfigureAwait(False)
                        destination.Flush(True)
                    End Using
                End Using
                operationToken.ThrowIfCancellationRequested()
                ' Recheck linked destinations immediately before committing the download.
                PrepareDestination(baseFolder)
                If File.Exists(target) Then
                    File.Replace(temporary, target, target & ".previous", True)
                Else
                    File.Move(temporary, target)
                End If
                temporary = Nothing
                Return target
            Catch ex As OperationCanceledException When Not token.IsCancellationRequested
                Throw New TimeoutException("Mod Browser download timed out. Retry when the connection is ready; existing files were kept.", ex)
            Finally
                If temporary IsNot Nothing Then
                    Try
                        File.Delete(temporary)
                    Catch
                        ' Keep the original failure; never remove an installed browser.
                    End Try
                End If
                If acquired Then InstallGate.Release()
            End Try
        End Using
    End Function

    Friend Shared Function VerifiedInstalledPath(baseFolder As String, Optional token As CancellationToken = Nothing) As String
        Dim target = InstalledPath(baseFolder)
        If Not File.Exists(target) Then Throw New FileNotFoundException("Click Download Mod Browser first. The browser is downloaded separately from the bot.")
        If Not VerifyFile(target, ExpectedBytes, ExpectedSha256, token) Then Throw New InvalidOperationException("The installed Mod Browser does not match the published copy. Click Download Mod Browser again to repair it.")
        Return target
    End Function

    Private Shared Function VerifyFile(path As String, size As Long, sha256 As String, token As CancellationToken) As Boolean
        token.ThrowIfCancellationRequested()
        If (File.GetAttributes(path) And FileAttributes.ReparsePoint) <> 0 Then Throw New InvalidOperationException("The Mod Browser executable cannot be a redirected file.")
        Using source As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
            If source.Length <> size OrElse source.ReadByte() <> &H4D OrElse source.ReadByte() <> &H5A Then Return False
            source.Position = 0
            Using hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256)
                Dim buffer(65535) As Byte
                Do
                    token.ThrowIfCancellationRequested()
                    Dim count = source.Read(buffer, 0, buffer.Length)
                    If count = 0 Then Exit Do
                    hash.AppendData(buffer, 0, count)
                Loop
                token.ThrowIfCancellationRequested()
                Return Convert.ToHexString(hash.GetHashAndReset()).Equals(sha256, StringComparison.OrdinalIgnoreCase)
            End Using
        End Using
    End Function

    Private Shared Function PrepareDestination(baseFolder As String) As String
        Dim target = InstalledPath(baseFolder)
        For Each folder In {Path.GetDirectoryName(Path.GetDirectoryName(target)), Path.GetDirectoryName(target)}
            If Directory.Exists(folder) AndAlso (File.GetAttributes(folder) And FileAttributes.ReparsePoint) <> 0 Then Throw New InvalidOperationException("The Mod Browser folder cannot be a redirected directory.")
            Directory.CreateDirectory(folder)
        Next
        For Each existing In {target, target & ".previous"}
            If File.Exists(existing) AndAlso (File.GetAttributes(existing) And FileAttributes.ReparsePoint) <> 0 Then Throw New InvalidOperationException("The Mod Browser or backup cannot be a redirected file.")
        Next
        Return target
    End Function

    Private Shared Async Function GetResponseAsync(http As HttpClient, token As CancellationToken) As Task(Of HttpResponseMessage)
        Dim address As New Uri(DownloadUrl)
        For attempt = 0 To 5
            ValidateAddress(address)
            Using request As New HttpRequestMessage(HttpMethod.Get, address)
                request.Headers.TryAddWithoutValidation("User-Agent", "KathanaBot-ModBrowser")
                request.Headers.TryAddWithoutValidation("Accept", "application/octet-stream")
                Dim response = Await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(False)
                Try
                    If response.RequestMessage?.RequestUri IsNot Nothing AndAlso response.RequestMessage.RequestUri <> address Then Throw New InvalidOperationException("The Mod Browser download changed its address unexpectedly.")
                    If {HttpStatusCode.MovedPermanently, HttpStatusCode.Redirect, HttpStatusCode.SeeOther, HttpStatusCode.TemporaryRedirect, HttpStatusCode.PermanentRedirect}.Contains(response.StatusCode) Then
                        Dim location = response.Headers.Location
                        If location Is Nothing Then Throw New InvalidOperationException("GitHub returned a download redirect without an address.")
                        address = If(location.IsAbsoluteUri, location, New Uri(address, location))
                        ValidateAddress(address)
                        response.Dispose()
                        Continue For
                    End If
                    If Not response.IsSuccessStatusCode Then Throw New InvalidOperationException($"GitHub could not provide Mod Browser (HTTP {CInt(response.StatusCode)}). Retry later or use GitHub source.")
                    Return response
                Catch
                    response.Dispose()
                    Throw
                End Try
            End Using
        Next
        Throw New InvalidOperationException("GitHub returned too many Mod Browser download redirects.")
    End Function

    Private Shared Sub ValidateAddress(address As Uri)
        If address Is Nothing OrElse Not address.IsAbsoluteUri OrElse address.Scheme <> Uri.UriSchemeHttps OrElse Not address.IsDefaultPort OrElse
            address.UserInfo.Length <> 0 OrElse address.Fragment.Length <> 0 OrElse
            Not {"github.com", "release-assets.githubusercontent.com", "objects.githubusercontent.com"}.Contains(address.Host, StringComparer.OrdinalIgnoreCase) Then
            Throw New InvalidOperationException("Mod Browser downloads must stay on the published HTTPS GitHub release.")
        End If
        If address.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) AndAlso address.AbsoluteUri <> DownloadUrl Then Throw New InvalidOperationException("Mod Browser download points to a different GitHub asset.")
    End Sub
End Class
