Friend Module Program

    Friend ReadOnly BotName As String = GetType(Program).Assembly.GetName().Name
    Friend ReadOnly BotWindowTitle As String = BotName & " - Keys, Health and Mana"

    <STAThread()>
    Friend Sub Main(args As String())
        Application.SetHighDpiMode(HighDpiMode.SystemAware)
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Using workspace As New SimpleKeyPresserForm()
            workspace.InitializeSharedRoutes()
            workspace.ReadReturnHandoff(args)
            If args.Contains("--launch-saved", StringComparer.OrdinalIgnoreCase) Then
                AddHandler workspace.Shown, Sub() workspace.BeginInvoke(New Action(AddressOf workspace.LaunchSavedAccounts))
            End If
            Application.Run(workspace)
        End Using
    End Sub

End Module
