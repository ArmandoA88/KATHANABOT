Imports System.IO
Imports System.Security.Cryptography
Imports System.Text.RegularExpressions

Friend Module ImperioLauncher
    ' Only the initial switch of an existing login to a different installation
    ' needs this check. The selected launcher remains free to patch in place.
    Private Const V2Image As String = "0FF06A2ECF8A8035C57D3B849FB9F039CC4801D993AA63127592C5680B8FBB03"
    Private Const OnlineImage As String = "F3721216ED4D19A5784F5184809C43330E7161EBAC57DB9CD137D55FF50CE830"

    ' The installer supplies these files before the first launch. Visual
    ' preferences are optional and may never be written by this client.
    Friend Function HasOnlineLayout(folder As String) As Boolean
        Return File.Exists(Path.Combine(folder, "Imperio.exe")) AndAlso
               File.Exists(Path.Combine(folder, ".imperio-update-v1", "installed.json")) AndAlso
               File.Exists(Path.Combine(folder, "system", "HTStartup.cfg"))
    End Function

    Private Function ImageHash(executable As String) As String
        Using image = File.OpenRead(executable)
            Return Convert.ToHexString(SHA256.HashData(image))
        End Using
    End Function

    Friend Function UsesV2Login(executable As String) As Boolean
        Dim folder = Path.GetDirectoryName(executable)
        If String.Equals(Path.GetFileName(folder), "ImperioV2.0", StringComparison.OrdinalIgnoreCase) OrElse
            HasOnlineLayout(folder) Then Return True
        ' A manually selected copy of the same release may have a different folder name.
        Dim hash = ImageHash(executable)
        Return hash = V2Image OrElse hash = OnlineImage
    End Function

    Friend Sub SelectDefault(settings As KeyPresserSettings, userProfile As String,
                             Optional expectedImage As String = V2Image, Optional expectedOnlineImage As String = OnlineImage)
        If settings.ImperioOnlineUpgradeHandled OrElse String.IsNullOrWhiteSpace(userProfile) Then Return
        Dim downloads = Path.Combine(userProfile, "Downloads")
        Dim previous = Path.Combine(downloads, "ImperioV1.5", "ImperioV1.5", "HTLauncher.exe")
        Dim v2 = Path.Combine(downloads, "ImperioV2.0", "ImperioV2.0", "HTLauncher.exe")
        ' Earlier releases marked the automatic V2 selection as confirmed.
        ' Only that exact old default is eligible for a one-time upgrade.
        Dim fromV2 = String.Equals(settings.LoginLauncherPath, v2, StringComparison.OrdinalIgnoreCase)
        If Not fromV2 AndAlso (settings.LauncherPathConfirmed OrElse
            (Not String.IsNullOrWhiteSpace(settings.LoginLauncherPath) AndAlso
             Not String.Equals(settings.LoginLauncherPath, previous, StringComparison.OrdinalIgnoreCase))) Then Return

        Dim folder = Path.Combine(userProfile, "Desktop", "Imperio Online")
        Dim online = Path.Combine(folder, "HTLauncher.exe")
        Try
            If File.Exists(online) AndAlso HasOnlineLayout(folder) AndAlso File.Exists(Path.Combine(folder, "HT3DHeaven.dll")) AndAlso
                ImageHash(online) = expectedOnlineImage Then
                settings.LoginLauncherPath = online
                settings.LauncherPathConfirmed = True
                settings.ImperioOnlineUpgradeHandled = True
            ElseIf Not fromV2 AndAlso File.Exists(v2) AndAlso ImageHash(v2) = expectedImage Then
                settings.LoginLauncherPath = v2
                settings.LauncherPathConfirmed = True
            End If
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
