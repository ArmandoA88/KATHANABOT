Imports System.IO
Imports System.Text

Public Class BotLogger
    Private ReadOnly _lock As New Object()

    Public Sub Write(config As AppConfig, level As String, message As String)
        If config Is Nothing OrElse Not config.Logging.Enabled Then
            Return
        End If

        Try
            SyncLock _lock
                Dim folder As String = Path.Combine(AppContext.BaseDirectory, config.Logging.LogFolder)
                Directory.CreateDirectory(folder)

                CleanupOldLogs(folder, config.Logging.RetentionDays)

                Dim filePath As String = Path.Combine(folder, $"bot-{DateTime.Now:yyyyMMdd}.log")
                Dim line As String = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}"
                IO.File.AppendAllText(filePath, line, Encoding.UTF8)
            End SyncLock
        Catch
        End Try
    End Sub

    Private Sub CleanupOldLogs(folder As String, retentionDays As Integer)
        If retentionDays <= 0 Then
            Return
        End If

        Dim cutoff As DateTime = DateTime.Now.AddDays(-retentionDays)
        For Each filePath As String In Directory.GetFiles(folder, "bot-*.log")
            Try
                Dim info As New FileInfo(filePath)
                If info.LastWriteTime < cutoff Then
                    info.Delete()
                End If
            Catch
            End Try
        Next
    End Sub
End Class
