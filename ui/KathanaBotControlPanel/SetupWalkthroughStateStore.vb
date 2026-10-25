Imports System.IO
Imports System.Text.Json

Public NotInheritable Class SetupWalkthroughProgress
    Public Property Version As Integer = 1
    Public Property AutoShown As Boolean
    Public Property Completed As Boolean
    Public Property StepIndex As Integer
    Public Property StepKey As String = ""
    Public Property Language As String = "en"
End Class

Public NotInheritable Class SetupWalkthroughStateStore
    Private ReadOnly _path As String

    Public Sub New(Optional path As String = Nothing)
        _path = If(path, IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KathanaBotControlPanel", "setup-walkthrough.v1.json"))
    End Sub

    Public Function Load() As SetupWalkthroughProgress
        Try
            If Not File.Exists(_path) Then Return New SetupWalkthroughProgress()
            Dim info As New FileInfo(_path)
            If info.Length <= 0 OrElse info.Length > 32768 Then Return New SetupWalkthroughProgress()
            Dim progress = JsonSerializer.Deserialize(Of SetupWalkthroughProgress)(File.ReadAllText(_path))
            If progress Is Nothing OrElse progress.Version <> 1 Then Return New SetupWalkthroughProgress()
            progress.StepIndex = Math.Clamp(progress.StepIndex, 0, Math.Max(0, SetupWalkthroughContent.Steps.Count - 1))
            progress.StepKey = If(progress.StepKey, "")
            progress.Language = NormalizeLanguage(progress.Language)
            Return progress
        Catch
            Return New SetupWalkthroughProgress()
        End Try
    End Function

    Public Sub Save(progress As SetupWalkthroughProgress)
        If progress Is Nothing Then Throw New ArgumentNullException(NameOf(progress))
        Dim record As New SetupWalkthroughProgress With {
            .AutoShown = progress.AutoShown, .Completed = progress.Completed,
            .StepIndex = Math.Clamp(progress.StepIndex, 0, Math.Max(0, SetupWalkthroughContent.Steps.Count - 1)),
            .StepKey = If(progress.StepKey, ""), .Language = NormalizeLanguage(progress.Language)}
        Directory.CreateDirectory(IO.Path.GetDirectoryName(IO.Path.GetFullPath(_path)))
        Dim temporary = _path & ".pending"
        Try
            Dim data = JsonSerializer.SerializeToUtf8Bytes(record)
            Using stream As New FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)
                stream.Write(data)
                stream.Flush(True)
            End Using
            File.Move(temporary, _path, True)
        Finally
            If File.Exists(temporary) Then File.Delete(temporary)
        End Try
    End Sub

    Public Shared Function NormalizeLanguage(value As String) As String
        Dim code = If(value, "en").ToLowerInvariant()
        If code = "fil" Then code = "tl"
        Return If(code = "es" OrElse code = "tl", code, "en")
    End Function

    Public Shared Function ShouldOfferOnFirstRun(progress As SetupWalkthroughProgress) As Boolean
        Return progress Is Nothing OrElse (Not progress.AutoShown AndAlso Not progress.Completed)
    End Function
End Class
