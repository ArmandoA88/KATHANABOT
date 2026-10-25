Imports System.IO
Imports System.Reflection

Public Enum BotEdition
    Full
    Lite
End Enum

Friend Module Program
    <STAThread()>
    Friend Sub Main(args As String())
        If args.Contains("--input-diagnostics") Then
            Application.SetHighDpiMode(HighDpiMode.SystemAware)
            Environment.ExitCode = InputDiagnostics.Run(args)
            Return
        End If
        AddHandler AppDomain.CurrentDomain.UnhandledException, AddressOf OnUnhandledDomainException
        AddHandler Application.ThreadException, AddressOf OnUnhandledThreadException
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException)
        Try
            Velopack.VelopackApp.Build().Run()
            Application.SetHighDpiMode(HighDpiMode.SystemAware)
            Application.EnableVisualStyles()
            Application.SetCompatibleTextRenderingDefault(False)
            OcrReader.PrewarmAsync()
            Try
                Application.Run(New Form1())
            Finally
                WindowsInput.Shutdown()
            End Try
        Catch ex As Exception
            LogStartupCrash(ex)
            Throw
        End Try
    End Sub

    Private Sub OnUnhandledDomainException(sender As Object, e As UnhandledExceptionEventArgs)
        LogStartupCrash(TryCast(e.ExceptionObject, Exception))
    End Sub

    Private Sub OnUnhandledThreadException(sender As Object, e As Threading.ThreadExceptionEventArgs)
        LogStartupCrash(e.Exception)
    End Sub

    ' Without this, a crash before the main window ever opens (or on a non-UI thread) leaves no
    ' trace at all - the process just exits and the user has no way to tell us why. crash.log sits
    ' next to the exe so it survives even a startup failure inside Form1's own constructor.
    Private Sub LogStartupCrash(ex As Exception)
        Try
            Dim exeDirectory As String = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)
            Dim logPath As String = Path.Combine(If(String.IsNullOrEmpty(exeDirectory), ".", exeDirectory), "crash.log")
            Dim entry As String = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} - {If(ex Is Nothing, "(unknown exception)", ex.ToString())}{Environment.NewLine}{Environment.NewLine}"
            File.AppendAllText(logPath, entry)
        Catch
        End Try
    End Sub

End Module
