Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Security.Cryptography
Imports System.Text

' One driver profile per game folder, owned by the main form. The launcher scan
' runs this on its worker before it can start any manual or recovery processes.
Friend NotInheritable Class GameFrameLimit
    Implements IDisposable

    <DllImport("NeoWindowPixels.dll", ExactSpelling:=True, CharSet:=CharSet.Unicode)>
    Private Shared Function ConfigureGameFps(key As String, directory As String, slots As Long(),
                                             count As Integer, fps As Integer) As Integer
    End Function

    Friend Delegate Function Configure(key As String, directory As String, slots As Long(), count As Integer, fps As Integer) As Integer
    Private ReadOnly _configure As Configure
    Private ReadOnly _gate As New Object()
    Private _folder As String = ""
    Private _lastRequest As String
    Private _lastStatus As String
    Private _closed As Boolean

    Friend Sub New(Optional writer As Configure = Nothing)
        _configure = If(writer, AddressOf ConfigureGameFps)
    End Sub

    Private Function Write(folder As String, slots As Long(), fps As Integer) As Integer
        Dim key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder.ToUpperInvariant()))).Substring(0, 16)
        Try
            Return _configure(key, folder, slots, slots.Length, fps)
        Catch ex As Exception When TypeOf ex Is DllNotFoundException OrElse TypeOf ex Is EntryPointNotFoundException OrElse
                                  TypeOf ex Is BadImageFormatException
            Return -10001
        End Try
    End Function

    Private Shared Function Failure(code As Integer) As String
        Select Case code
            Case -10001, -2, -4, -6 : Return "NVIDIA driver unavailable"
            Case -10002 : Return "Driver profile edited externally"
            Case -10003 : Return "FPS cap could not be verified"
            Case -137 : Return "NVIDIA denied profile access"
            Case Else : Return $"NVIDIA profile error ({code})"
        End Select
    End Function

    Private Shared Function VerifiedCopy(source As String, copy As String, slot As Long) As Boolean
        ' New numbered copies are made and verified by StartLauncher immediately
        ' before launch. Reserve their exact path in advance of DirectX startup.
        If Not File.Exists(copy) Then Return True
        Try
            If (File.GetAttributes(copy) And FileAttributes.ReparsePoint) <> 0 Then Return False
            Using original = File.OpenRead(source), image = File.OpenRead(copy)
                Return ProcessRenameService.SameImage(original, image) OrElse ProcessRenameService.IsOlderNumberedCopy(source, copy, slot)
            End Using
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return False
        End Try
    End Function

    Friend Function Apply(source As String, paths As IReadOnlyDictionary(Of Long, String), fps As Integer,
                          Optional launching As Boolean = False) As String
        SyncLock _gate
            If _closed Then Return ""
            Try
                Dim folder = ""
                If File.Exists(source) AndAlso String.Equals(Path.GetFileName(source), "HTLauncher.exe", StringComparison.OrdinalIgnoreCase) Then
                    Dim parent = Path.GetDirectoryName(Path.GetFullPath(source))
                    If File.Exists(Path.Combine(parent, "HT3DHeaven.dll")) AndAlso
                        (File.Exists(Path.Combine(parent, "system", "HTVisualSettings.ini")) OrElse
                         ImperioLauncher.HasOnlineLayout(parent)) Then folder = parent
                End If
                If Not String.Equals(_folder, folder, StringComparison.OrdinalIgnoreCase) Then
                    If _folder <> "" Then
                        Dim removal = Write(_folder, Array.Empty(Of Long)(), 0)
                        If removal < 0 Then Return Failure(removal)
                    End If
                    _folder = ""
                    _lastRequest = Nothing
                End If
                If folder = "" Then Return If(fps = 0, "Off", "Waiting for Imperio")
                Dim candidates = paths.Keys.Where(Function(slot) slot > 0 AndAlso
                    String.Equals(paths(slot), Path.Combine(folder, $"HTLauncher-{slot}.exe"), StringComparison.OrdinalIgnoreCase)).
                    OrderBy(Function(slot) slot).ToArray()
                ' Scans run every second. Only verify copies and touch the driver on
                ' changes or just before a launch, never on every poll.
                Dim stamp = String.Join(",", candidates.Select(Function(n) $"{n}/{File.GetLastWriteTimeUtc(paths(n)).Ticks}"))
                Dim request = $"{fps}|{File.GetLastWriteTimeUtc(source).Ticks}|{paths.Count}|{stamp}"
                If Not launching AndAlso _lastRequest = request Then Return _lastStatus

                Dim slots = If(fps = 0, Array.Empty(Of Long)(),
                    candidates.Where(Function(slot) VerifiedCopy(source, paths(slot), slot)).ToArray())
                Dim applied = Write(folder, slots, If(slots.Length = 0, 0, fps))
                _folder = folder
                _lastRequest = request
                If applied < 0 Then
                    _lastStatus = Failure(applied)
                ElseIf fps = 0 Then
                    _lastStatus = "Off on next launch"
                ElseIf slots.Length = 0 Then
                    _lastStatus = "No numbered game copies"
                ElseIf applied = 0 Then
                    _lastStatus = "Existing NVIDIA profiles kept"
                Else
                    _lastStatus = $"{applied}/{paths.Count} games · next launch"
                End If
                Return _lastStatus
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                       TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
                Return "Check the game folder"
            End Try
        End SyncLock
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        SyncLock _gate
            If _closed Then Return
            _closed = True
            If _folder <> "" Then Write(_folder, Array.Empty(Of Long)(), 0)
        End SyncLock
    End Sub
End Class
