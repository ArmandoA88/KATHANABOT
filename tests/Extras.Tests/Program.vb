Module Program
    <STAThread>
    Sub Main(args As String())
        If args.Length = 2 AndAlso args(0) = "--verify-mod-browser-download" Then
            Dim downloaded = ModBrowserService.DownloadAsync(args(1), Threading.CancellationToken.None).GetAwaiter().GetResult()
            Console.WriteLine("PASS live published Mod Browser download: " & ModBrowserService.VerifiedInstalledPath(args(1)))
            Return
        End If
        TextKeywordAlertTests.RunAsync().GetAwaiter().GetResult()
        ZoomTests.RunTests()
        MosaicTests.RunTests()
        ModBrowserTests.Run()
        ExtrasUiTests.Run()
        KeywordAlertUiTests.Run()
    End Sub
End Module
