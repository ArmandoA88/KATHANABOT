Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Security.Cryptography
Imports System.Threading
Imports System.Threading.Tasks

Friend Module ModBrowserTests
    Private checks As Integer

    Public Sub Run()
        Check(ModBrowserService.ExpectedBytes = 113557049 AndAlso ModBrowserService.ExpectedSha256 = "a174e52f18c4d2f9980de457e4b0f00f1c54d2e2a6a99db67afed054c21d1c53", "pin the exact supplied browser")
        Check(Not GetType(Form1).Assembly.GetManifestResourceNames().Any(Function(name) name.Contains("ModBrowser", StringComparison.OrdinalIgnoreCase)), "browser binary must never be embedded in the bot")
        Dim unopened = Path.Combine(Path.GetTempPath(), "KathanaModBrowser-" & Guid.NewGuid().ToString("N"))
        Check(ModBrowserService.InstalledPath(unopened).StartsWith(unopened, StringComparison.Ordinal) AndAlso Not Directory.Exists(unopened), "showing the destination never downloads or creates files")
        SuccessAndCache().GetAwaiter().GetResult()
        FailureCases().GetAwaiter().GetResult()
        CancelAndLock().GetAwaiter().GetResult()
        Console.WriteLine($"PASS: {checks} offline Mod Browser assertions: separate pinned package, GitHub redirects, exact hash/size/header checks, cache, cancellation, locked-file preservation and backups; no real downloads or launches.")
    End Sub

    Private Sub Check(value As Boolean, message As String)
        checks += 1
        If Not value Then Throw New InvalidOperationException("Mod Browser: " & message)
    End Sub

    Private Function Bytes(Optional marker As Byte = 7) As Byte()
        Dim result(127) As Byte
        Array.Fill(result, marker)
        result(0) = &H4D : result(1) = &H5A
        Return result
    End Function

    Private Function Hash(data As Byte()) As String
        Return Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant()
    End Function

    Private Async Function SuccessAndCache() As Task
        Using fixture As New Fixture(), handler As New FakeGitHub(), http As New HttpClient(handler)
            Dim path = Await ModBrowserService.DownloadForTestingAsync(fixture.Root, CancellationToken.None, http, 128, Hash(handler.Data))
            Check(path = fixture.Target AndAlso File.ReadAllBytes(path).SequenceEqual(handler.Data), "install the complete verified package at its stable separate location")
            Check(File.ReadAllBytes(path & ".previous").SequenceEqual(fixture.Original), "keep the previous installed binary")
            Check(handler.Requests.SequenceEqual({ModBrowserService.DownloadUrl, "https://release-assets.githubusercontent.com/owned-fixture/browser.exe"}), "follow only the pinned release and its verified GitHub CDN redirect")
            Check(Not handler.SawAuthorization, "public downloads must never send player credentials")
            Dim count = handler.Requests.Count
            Await ModBrowserService.DownloadForTestingAsync(fixture.Root, CancellationToken.None, http, 128, Hash(handler.Data))
            Check(handler.Requests.Count = count, "reuse an already verified installed copy without another download")
            fixture.NoPartialFiles()
        End Using
    End Function

    Private Async Function FailureCases() As Task
        Dim configurations As Action(Of FakeGitHub)() = {
            Sub(handler) handler.WrongHash = True,
            Sub(handler) handler.Data(0) = 0,
            Sub(handler) handler.DeclaredLength = 129,
            Sub(handler) handler.Data = handler.Data.Take(64).ToArray(),
            Sub(handler) handler.Data = handler.Data.Concat({CByte(1)}).ToArray(),
            Sub(handler) handler.Status = HttpStatusCode.ServiceUnavailable,
            Sub(handler) handler.Redirect = "http://release-assets.githubusercontent.com/browser.exe",
            Sub(handler) handler.Redirect = "https://example.org/browser.exe",
            Sub(handler) handler.Redirect = "https://github.com/another/repository/file.exe",
            Sub(handler) handler.Redirect = "https://user:password@release-assets.githubusercontent.com/file.exe",
            Sub(handler) handler.Redirect = "https://release-assets.githubusercontent.com:8443/file.exe",
            Sub(handler) handler.Redirect = ModBrowserService.DownloadUrl,
            Sub(handler) handler.ChangedResponseAddress = True}
        For Each configure In configurations
            Using fixture As New Fixture(), handler As New FakeGitHub(), http As New HttpClient(handler)
                Dim originalHash = Hash(handler.Data)
                configure(handler)
                ' Isolate the header check with a matching hash for the invalid-MZ package.
                Dim expectedHash = If(handler.Data.Length = 128 AndAlso handler.Data(0) <> &H4D, Hash(handler.Data), originalHash)
                Dim failed As Boolean
                Try
                    Await ModBrowserService.DownloadForTestingAsync(fixture.Root, CancellationToken.None, http, 128, If(handler.WrongHash, New String("0"c, 64), expectedHash))
                Catch ex As InvalidOperationException
                    failed = True
                End Try
                Check(failed, "invalid transport or package must not be installed")
                fixture.OriginalPreserved()
            End Using
        Next
    End Function

    Private Async Function CancelAndLock() As Task
        Using fixture As New Fixture(), cancellation As New CancellationTokenSource(), handler As New FakeGitHub(), http As New HttpClient(handler)
            cancellation.Cancel()
            Dim cancelled As Boolean
            Try
                Await ModBrowserService.DownloadForTestingAsync(fixture.Root, cancellation.Token, http, 128, Hash(handler.Data))
            Catch ex As OperationCanceledException
                cancelled = True
            End Try
            Check(cancelled AndAlso handler.Requests.Count = 0, "pre-cancelled work never contacts GitHub")
            fixture.OriginalPreserved()
        End Using
        Using fixture As New Fixture(), cancellation As New CancellationTokenSource(), handler As New FakeGitHub With {.CancelAfterRead = cancellation}, http As New HttpClient(handler)
            Dim cancelled As Boolean
            Try
                Await ModBrowserService.DownloadForTestingAsync(fixture.Root, cancellation.Token, http, 128, Hash(handler.Data))
            Catch ex As OperationCanceledException
                cancelled = True
            End Try
            Check(cancelled AndAlso handler.Requests.Count = 2, "cancel an in-progress body without replacing the installed file")
            fixture.OriginalPreserved()
        End Using
        Using fixture As New Fixture(), handler As New FakeGitHub(), http As New HttpClient(handler)
            Dim failed As Boolean
            Using locked As New FileStream(fixture.Target, FileMode.Open, FileAccess.Read, FileShare.None)
                Try
                    Await ModBrowserService.DownloadForTestingAsync(fixture.Root, CancellationToken.None, http, 128, Hash(handler.Data))
                Catch ex As IOException
                    failed = True
                End Try
            End Using
            Check(failed, "a locked browser is preserved until it is closed")
            fixture.OriginalPreserved()
            Dim missing As Boolean
            Try
                ModBrowserService.VerifiedInstalledPath(fixture.Root & "-missing")
            Catch ex As FileNotFoundException
                missing = True
            End Try
            Check(missing, "Open before download gives the explicit download-first instruction")
            Dim invalid As Boolean
            Try
                ModBrowserService.VerifiedInstalledPath(fixture.Root)
            Catch ex As InvalidOperationException
                invalid = True
            End Try
            Check(invalid, "Open rejects an unverified installed file")
        End Using
    End Function

    Private NotInheritable Class FakeGitHub
        Inherits HttpMessageHandler
        Public Data As Byte() = Bytes()
        Public WrongHash As Boolean
        Public DeclaredLength As Long = 128
        Public Redirect As String = "https://release-assets.githubusercontent.com/owned-fixture/browser.exe"
        Public Status As HttpStatusCode = HttpStatusCode.OK
        Public ChangedResponseAddress As Boolean
        Public CancelAfterRead As CancellationTokenSource
        Public SawAuthorization As Boolean
        Public Requests As New List(Of String)()
        Protected Overrides Function SendAsync(request As HttpRequestMessage, token As CancellationToken) As Task(Of HttpResponseMessage)
            Requests.Add(request.RequestUri.AbsoluteUri)
            SawAuthorization = SawAuthorization OrElse request.Headers.Authorization IsNot Nothing
            If request.RequestUri.AbsoluteUri = ModBrowserService.DownloadUrl Then
                Dim redirectResponse As New HttpResponseMessage(HttpStatusCode.Redirect)
                redirectResponse.Headers.Location = New Uri(Redirect)
                Return Task.FromResult(redirectResponse)
            End If
            Dim content As New StreamContent(New CancelStream(Data, CancelAfterRead))
            content.Headers.ContentLength = DeclaredLength
            Dim response As New HttpResponseMessage(Status) With {.Content = content}
            If ChangedResponseAddress Then response.RequestMessage = New HttpRequestMessage(HttpMethod.Get, "https://example.org/changed")
            Return Task.FromResult(response)
        End Function
    End Class

    Private NotInheritable Class CancelStream
        Inherits MemoryStream
        Private ReadOnly _cancel As CancellationTokenSource
        Public Sub New(data As Byte(), cancellation As CancellationTokenSource)
            MyBase.New(data)
            _cancel = cancellation
        End Sub
        Public Overrides Function ReadAsync(buffer As Memory(Of Byte), Optional token As CancellationToken = Nothing) As ValueTask(Of Integer)
            token.ThrowIfCancellationRequested()
            Dim count = MyBase.Read(buffer.Span)
            If count > 0 Then _cancel?.Cancel()
            Return New ValueTask(Of Integer)(count)
        End Function
    End Class

    Private NotInheritable Class Fixture
        Implements IDisposable
        Public ReadOnly Root As String = Path.Combine(Path.GetTempPath(), "KathanaModBrowser-" & Guid.NewGuid().ToString("N"))
        Public ReadOnly Target As String
        Public ReadOnly Original As Byte() = Bytes(88)
        Public Sub New()
            Target = ModBrowserService.InstalledPath(Root)
            Directory.CreateDirectory(Path.GetDirectoryName(Target))
            File.WriteAllBytes(Target, Original)
            File.WriteAllText(Target & ".previous", "owned prior backup")
        End Sub
        Public Sub NoPartialFiles()
            Check(Not Directory.EnumerateFiles(Path.GetDirectoryName(Target), ".mod-browser.*.download").Any(), "clean only the owned temporary download")
        End Sub
        Public Sub OriginalPreserved()
            Check(File.ReadAllBytes(Target).SequenceEqual(Original) AndAlso File.ReadAllText(Target & ".previous") = "owned prior backup", "failure keeps both installed file and prior backup intact")
            NoPartialFiles()
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            Dim browserFolder = Path.GetDirectoryName(Target)
            For Each ownedFile In Directory.EnumerateFiles(browserFolder)
                File.Delete(ownedFile)
            Next
            Directory.Delete(browserFolder)
            Directory.Delete(Path.GetDirectoryName(browserFolder))
            Directory.Delete(Root)
        End Sub
    End Class
End Module
