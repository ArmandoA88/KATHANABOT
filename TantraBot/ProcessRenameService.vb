Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography

Public Enum ExecutableRenameMode
    CreateCopy
    RenameOriginal
End Enum

Public NotInheritable Class ProcessRenameService
    Private Sub New()
    End Sub

    Public Shared Function LauncherPath(source As String, slot As Long, processName As String) As String
        Dim name = If(String.IsNullOrWhiteSpace(processName), $"HTLauncher-{slot}", processName.Trim())
        If String.Equals(name, Path.GetFileName(source), StringComparison.OrdinalIgnoreCase) OrElse
            String.Equals(name, Path.GetFileNameWithoutExtension(source), StringComparison.OrdinalIgnoreCase) Then Return Path.GetFullPath(source)
        Return GetDestinationPath(source, name)
    End Function

    Public Shared Function StartLauncher(source As String, destination As String, Optional arguments As String = "") As Process
        source = GetExecutablePath(source)
        If Not String.Equals(Path.GetDirectoryName(destination), Path.GetDirectoryName(source), StringComparison.OrdinalIgnoreCase) Then
            Throw New ArgumentException("The launcher copy must be in the game folder.")
        End If
        Using original = File.OpenRead(source)
            If Not File.Exists(destination) Then
                PrepareExecutable(source, Path.GetFileName(destination), ExecutableRenameMode.CreateCopy)
            End If
            Using image = File.OpenRead(destination)
                If Not String.Equals(source, destination, StringComparison.OrdinalIgnoreCase) AndAlso
                    Not SameImage(original, image) Then
                    Throw New IOException("Process name already used by a different file. Choose a new name.")
                End If
                Return Process.Start(New ProcessStartInfo(destination, arguments) With {
                    .WorkingDirectory = Path.GetDirectoryName(source), .UseShellExecute = False, .CreateNoWindow = True})
            End Using
        End Using
    End Function

    Friend Shared Function SameImage(original As Stream, image As Stream) As Boolean
        Return original.Length = image.Length AndAlso SHA256.HashData(original).SequenceEqual(SHA256.HashData(image))
    End Function

    Public Shared Function GetDestinationPath(sourcePath As String, newName As String) As String
        Dim source = GetExecutablePath(sourcePath)
        Dim name = If(newName, String.Empty).Trim()
        If name.Length = 0 OrElse name.Any(Function(character) Char.IsControl(character) OrElse
            Path.GetInvalidFileNameChars().Contains(character)) Then
            Throw New ArgumentException("Enter a filename without folders or special filename characters.")
        End If
        If Not name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) Then name &= ".exe"
        Dim stem = name.Substring(0, name.Length - 4)
        If stem.Length = 0 OrElse stem.EndsWith(".", StringComparison.Ordinal) OrElse stem.EndsWith(" ", StringComparison.Ordinal) OrElse name.Length > 255 Then
            Throw New ArgumentException("Choose a name of up to 251 characters, with no trailing dot or space.")
        End If
        Dim deviceName = stem.Split("."c)(0).ToUpperInvariant()
        If {"CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$"}.Contains(deviceName) OrElse
            (deviceName.Length = 4 AndAlso (deviceName.StartsWith("COM", StringComparison.Ordinal) OrElse
                                           deviceName.StartsWith("LPT", StringComparison.Ordinal)) AndAlso
             "123456789¹²³".Contains(deviceName(3))) Then
            Throw New ArgumentException("That filename is reserved by Windows. Choose a different name.")
        End If
        Dim destination = Path.Combine(Path.GetDirectoryName(source), name)
        If String.Equals(source, destination, StringComparison.OrdinalIgnoreCase) Then
            Throw New ArgumentException("Choose a name different from the current executable name.")
        End If
        Return destination
    End Function

    Public Shared Function PrepareExecutable(sourcePath As String, newName As String, mode As ExecutableRenameMode) As String
        Dim source = GetExecutablePath(sourcePath)
        Dim destination = GetDestinationPath(source, newName)
        If File.Exists(destination) OrElse Directory.Exists(destination) Then
            Throw New IOException("A file or folder with that name already exists. Choose another name.")
        End If
        Select Case mode
            Case ExecutableRenameMode.CreateCopy
                Dim temporaryPath = Path.Combine(Path.GetDirectoryName(source), ".neobot-rename-" & Guid.NewGuid().ToString("N") & ".tmp")
                Try
                    File.Copy(source, temporaryPath, overwrite:=False)
                    File.Move(temporaryPath, destination, overwrite:=False)
                Finally
                    Try
                        If File.Exists(temporaryPath) Then File.Delete(temporaryPath)
                    Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                        ' A failed cleanup must not hide the original copy error.
                    End Try
                End Try
            Case ExecutableRenameMode.RenameOriginal
                Dim running = FindRunningProcessIds(source)
                If running.Count > 0 Then
                    Throw New InvalidOperationException("Close the source application before renaming its EXE, or choose Create renamed copy. Running PID(s): " & String.Join(", ", running))
                End If
                File.Move(source, destination, overwrite:=False)
            Case Else
                Throw New ArgumentException("Choose Create renamed copy or Rename original EXE.")
        End Select
        Return destination
    End Function

    Public Shared Function BuildLaunchInfo(executablePath As String) As ProcessStartInfo
        Dim path = GetExecutablePath(executablePath)
        Return New ProcessStartInfo With {
            .FileName = path,
            .WorkingDirectory = IO.Path.GetDirectoryName(path),
            .UseShellExecute = True
        }
    End Function

    Public Shared Function FindRunningProcessIds(executablePath As String) As List(Of Integer)
        Dim path = GetExecutablePath(executablePath)
        Dim result As New List(Of Integer)
        ' Match the full path so unrelated programs with the same filename are not stopped or changed.
        For Each candidate In Process.GetProcessesByName(IO.Path.GetFileNameWithoutExtension(path))
            Using candidate
                Try
                    Dim moduleInfo = candidate.MainModule
                    If moduleInfo IsNot Nothing AndAlso String.Equals(IO.Path.GetFullPath(moduleInfo.FileName), path, StringComparison.OrdinalIgnoreCase) Then
                        result.Add(candidate.Id)
                    End If
                Catch ex As Exception When TypeOf ex Is System.ComponentModel.Win32Exception OrElse
                    TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is NotSupportedException
                    ' An inaccessible same-name process may be using this file; do not rename through it.
                    Try
                        If Not candidate.HasExited Then result.Add(candidate.Id)
                    Catch
                        ' The process ended during enumeration.
                    End Try
                End Try
            End Using
        Next
        Return result
    End Function

    Private Shared Function GetExecutablePath(value As String) As String
        If String.IsNullOrWhiteSpace(value) Then Throw New ArgumentException("Choose an executable first.")
        Dim path = IO.Path.GetFullPath(value)
        If Not String.Equals(IO.Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase) Then
            Throw New ArgumentException("Choose a Windows .exe file.")
        End If
        If Not File.Exists(path) Then Throw New FileNotFoundException("The selected executable no longer exists.", path)
        Return path
    End Function
End Class
