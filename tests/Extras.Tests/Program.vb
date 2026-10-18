Module Program
    <STAThread>
    Sub Main()
        TextKeywordAlertTests.RunAsync().GetAwaiter().GetResult()
        ZoomTests.RunTests()
        MosaicTests.RunTests()
        ExtrasUiTests.Run()
        KeywordAlertUiTests.Run()
    End Sub
End Module
