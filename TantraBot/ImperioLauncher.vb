Imports System.IO
Imports System.Security.Cryptography
Imports System.Text.RegularExpressions

Friend Module ImperioLauncher
    ' Only the initial switch of an existing login to a different installation
    ' needs this check. The selected launcher remains free to patch in place.
    Private Const V2Image As String = "0FF06A2ECF8A8035C57D3B849FB9F039CC4801D993AA63127592C5680B8FBB03"

    Friend Function UsesV2Login(executable As String) As Boolean
        If String.Equals(Path.GetFileName(Path.GetDirectoryName(executable)), "ImperioV2.0", StringComparison.OrdinalIgnoreCase) Then Return True
        ' A manually selected copy of the same release may have a different folder name.
        Using image = File.OpenRead(executable)
            Return Convert.ToHexString(SHA256.HashData(image)) = V2Image
        End Using
    End Function

    Friend Sub SelectDefault(settings As KeyPresserSettings, userProfile As String,
                             Optional expectedImage As String = V2Image)
        If settings.LauncherPathConfirmed OrElse String.IsNullOrWhiteSpace(userProfile) Then Return
        Dim downloads = Path.Combine(userProfile, "Downloads")
        Dim previous = Path.Combine(downloads, "ImperioV1.5", "ImperioV1.5", "HTLauncher.exe")
        If Not String.IsNullOrWhiteSpace(settings.LoginLauncherPath) AndAlso
            Not String.Equals(settings.LoginLauncherPath, previous, StringComparison.OrdinalIgnoreCase) Then Return

        Dim current = Path.Combine(downloads, "ImperioV2.0", "ImperioV2.0", "HTLauncher.exe")
        If Not File.Exists(current) Then Return
        Try
            Using image = File.OpenRead(current)
                If Convert.ToHexString(SHA256.HashData(image)) <> expectedImage Then Return
            End Using
            settings.LoginLauncherPath = current
            settings.LauncherPathConfirmed = True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ' Leave the saved selection alone while the patcher is replacing the file.
        End Try
    End Sub

    ' Read just the two version numbers. Never run the batch file or pass
    ' its commands to the shell, including when starting a numbered copy.
    Private ReadOnly VersionLine As New Regex(
        "^\s*(?:start\s+""""\s+)?""?(?:\.\\)?HTLauncher\.exe""?\s+([0-9]{1,5}(?:\.[0-9]{1,5}){3})\s+([0-9]{1,5}(?:\.[0-9]{1,5}){3})\s*$",
        RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)

    Friend Function VersionArguments(source As String) As String
        If Not String.Equals(Path.GetFileName(source), "HTLauncher.exe", StringComparison.OrdinalIgnoreCase) Then Return ""
        Dim script = Path.Combine(Path.GetDirectoryName(source), "IniciarJuego.bat")
        If Not File.Exists(script) Then Return ""
        Try
            If New FileInfo(script).Length > 16384 Then Return ""
            For Each line In File.ReadLines(script)
                Dim match = VersionLine.Match(line)
                If match.Success Then Return match.Groups(1).Value & " " & match.Groups(2).Value
            Next
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ' A missing or inaccessible script must not prevent a direct launch.
        End Try
        Return ""
    End Function
End Module
