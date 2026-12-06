Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Windows.Forms
Imports TantraBot

Friend Module GameOverlayChecks
    Public Sub Run(check As Action(Of Boolean, String))
        CheckConstraints(check)
        CheckSettings(check)
        CheckAnchoring(check)
        CheckUnavailableTargets(check)
    End Sub

    Private Sub CheckConstraints(check As Action(Of Boolean, String))
        Dim game As New Rectangle(100, 200, 1024, 768)
        Dim overlaySize As New Size(212, 80)
        check(FloatingToggleForm.ConstrainToGame(game, New Point(20, 30), overlaySize) = New Rectangle(120, 230, 212, 80),
              "Game overlay offset maps to an exact position inside the game client")
        check(FloatingToggleForm.ConstrainToGame(New Rectangle(-900, 100, 1024, 768), New Point(20, 30), overlaySize) = New Rectangle(-880, 130, 212, 80),
              "Game overlay anchoring supports game windows on negative-coordinate monitors")
        check(FloatingToggleForm.ConstrainToGame(game, New Point(-20, -30), overlaySize) = New Rectangle(100, 200, 212, 80),
              "Negative game-relative offsets stay inside the client top-left")
        check(FloatingToggleForm.ConstrainToGame(game, New Point(1000, 740), overlaySize) = New Rectangle(912, 888, 212, 80),
              "Game overlay position clamps its complete rectangle inside right and bottom game edges")
        check(FloatingToggleForm.ConstrainToGame(New Rectangle(100, 200, 400, 200), New Point(800, 700), overlaySize) = New Rectangle(288, 320, 212, 80),
              "Shrinking the game clamps a previously valid overlay offset")
        check(FloatingToggleForm.ConstrainToGame(game, Point.Empty, New Size(1, 1)).Size = New Size(148, 62),
              "Overlay size is bounded by its minimum usable dimensions")
        check(FloatingToggleForm.ConstrainToGame(game, Point.Empty, New Size(1000, 1000)).Size = New Size(600, 240),
              "Overlay size is bounded by its maximum dimensions")
        Dim tinyGame As New Rectangle(300, 400, 100, 40)
        check(FloatingToggleForm.ConstrainToGame(tinyGame, New Point(20, 30), overlaySize) = tinyGame,
              "A tiny game client takes precedence over overlay minimum size so no overlay pixel escapes")
        check(FloatingToggleForm.ConstrainToGame(Rectangle.Empty, Point.Empty, overlaySize) = Rectangle.Empty AndAlso
              FloatingToggleForm.ConstrainToGame(New Rectangle(0, 0, -1, 20), Point.Empty, overlaySize) = Rectangle.Empty,
              "Unavailable game dimensions cannot produce an overlay rectangle")
        For Each extreme In {New Point(Integer.MinValue, Integer.MaxValue), New Point(Integer.MaxValue, Integer.MinValue)}
            Dim constrained = FloatingToggleForm.ConstrainToGame(game, extreme, overlaySize)
            check(game.Contains(constrained), $"Extreme game-relative offset {extreme} stays inside the game without overflow")
        Next
    End Sub

    Private Sub CheckAnchoring(check As Action(Of Boolean, String))
        Dim originalForeground = NativeMethods.GetForegroundWindow()
        Using overlay As New FloatingToggleForm()
            Dim requests = 0
            Dim userResizes = 0
            AddHandler overlay.ToggleRequested, Sub() requests += 1
            AddHandler overlay.SizeChangedByUser, Sub() userResizes += 1
            Dim game As New Rectangle(100, 200, 1024, 768)
            overlay.SetGameBounds(game)
            check(game.Contains(overlay.Bounds) AndAlso overlay.Bounds.Right = game.Right - 16 AndAlso overlay.GameOffset.Y = 16,
                  "A new game overlay starts inside the game's top-right corner with a margin")
            overlay.RestoreOverlaySize(New Size(300, 120))
            overlay.SetGameBounds(New Rectangle(100, 200, 1024, 768), New Point(30, 40))
            check(overlay.Bounds = New Rectangle(130, 240, 300, 120) AndAlso overlay.GameOffset = New Point(30, 40),
                  "Saved overlay size and relative offset restore inside the selected game")
            overlay.SetGameBounds(New Rectangle(200, 300, 1024, 768))
            check(overlay.Bounds = New Rectangle(230, 340, 300, 120) AndAlso overlay.GameOffset = New Point(30, 40),
                  "Moving the game preserves the overlay's relative offset")
            Dim smallerGame As New Rectangle(200, 300, 200, 100)
            overlay.SetGameBounds(smallerGame)
            check(smallerGame.Contains(overlay.Bounds), "Programmatic game resize keeps the whole overlay inside the client")
            overlay.RestoreOverlaySize(New Size(600, 240))
            check(smallerGame.Contains(overlay.Bounds), "Restoring a larger overlay size still respects an attached small client")
            Dim resizeGrip = DirectCast(GetType(FloatingToggleForm).GetMethod("ResizeGripBounds", BindingFlags.Instance Or BindingFlags.NonPublic).Invoke(overlay, Nothing), Rectangle)
            check(overlay.ClientRectangle.Contains(resizeGrip) AndAlso resizeGrip.Contains(New Point(overlay.ClientSize.Width - 1, overlay.ClientSize.Height - 1)) AndAlso
                  Not resizeGrip.Contains(New Point(overlay.ClientSize.Width \ 2, overlay.ClientSize.Height \ 2)),
                  "Resize grip occupies the lower-right client corner and excludes the central toggle area")
            check(requests = 0 AndAlso userResizes = 0 AndAlso Not overlay.IsRunning,
                  "Programmatic anchoring and size restore never toggle input or report a user drag-resize")
        End Using
        check(NativeMethods.GetForegroundWindow() = originalForeground, "Hidden anchoring tests leave foreground focus unchanged")
    End Sub

    Private Sub CheckSettings(check As Action(Of Boolean, String))
        Dim defaults As New KeyPresserSettings
        check(Not defaults.FloatingButtonWidth.HasValue AndAlso Not defaults.FloatingButtonHeight.HasValue AndAlso
              Not defaults.FloatingButtonOffsetX.HasValue AndAlso Not defaults.FloatingButtonOffsetY.HasValue,
              "New overlay settings leave size and game-relative placement unspecified")
        Dim directoryPath = Path.Combine(Path.GetTempPath(), "GameOverlay.Tests-" & Guid.NewGuid().ToString("N"))
        Dim filePath = Path.Combine(directoryPath, "settings.json")
        Try
            defaults.FloatingButtonWidth = 300
            defaults.FloatingButtonHeight = 120
            defaults.FloatingButtonOffsetX = 30
            defaults.FloatingButtonOffsetY = 40
            defaults.Save(filePath)
            Dim loaded = KeyPresserSettings.Load(filePath)
            check(loaded.FloatingButtonWidth.GetValueOrDefault() = 300 AndAlso loaded.FloatingButtonHeight.GetValueOrDefault() = 120 AndAlso
                  loaded.FloatingButtonOffsetX.GetValueOrDefault() = 30 AndAlso loaded.FloatingButtonOffsetY.GetValueOrDefault() = 40,
                  "Overlay size and game-relative offset round-trip through settings")
            File.WriteAllText(filePath, "{""FloatingButtonX"":-1200,""FloatingButtonY"":80}")
            loaded = KeyPresserSettings.Load(filePath)
            check(loaded.FloatingButtonVisible AndAlso Not loaded.FloatingButtonOffsetX.HasValue AndAlso Not loaded.FloatingButtonOffsetY.HasValue AndAlso
                  Not loaded.FloatingButtonWidth.HasValue AndAlso Not loaded.FloatingButtonHeight.HasValue,
                  "Old desktop coordinates do not become an invalid game-relative position during migration")
        Finally
            If File.Exists(filePath) Then File.Delete(filePath)
            If File.Exists(filePath & ".tmp") Then File.Delete(filePath & ".tmp")
            If Directory.Exists(directoryPath) Then Directory.Delete(directoryPath)
        End Try
    End Sub

    Private Sub CheckUnavailableTargets(check As Action(Of Boolean, String))
        Dim originalForeground = NativeMethods.GetForegroundWindow()
        RejectTarget(IntPtr.Zero, Environment.ProcessId, "missing", check)
        Using hidden As New HiddenGame()
            RejectTarget(hidden.Handle, Environment.ProcessId + 1, "wrong-process", check)
            RejectTarget(hidden.Handle, Environment.ProcessId, "hidden/nonforeground", check)
        End Using
        Dim closedHandle As IntPtr
        Using closed As New HiddenGame()
            closedHandle = closed.Handle
        End Using
        RejectTarget(closedHandle, Environment.ProcessId, "closed", check)
        Using minimized As New HiddenGame(minimized:=True)
            RejectTarget(minimized.Handle, Environment.ProcessId, "minimized", check)
        End Using
        check(NativeMethods.GetForegroundWindow() = originalForeground, "Game-visibility rejection tests preserve foreground focus")
    End Sub

    Private Sub RejectTarget(hwnd As IntPtr, pid As Integer, description As String, check As Action(Of Boolean, String))
        Dim bounds As New Rectangle(1, 2, 3, 4)
        check(Not GameOverlayTarget.TryGetVisibleClient(hwnd, pid, bounds) AndAlso bounds = Rectangle.Empty,
              $"Game-only overlay rejects {description} target and clears stale client bounds")
    End Sub

    Private NotInheritable Class HiddenGame
        Inherits NativeWindow
        Implements IDisposable

        Public Sub New(Optional minimized As Boolean = False)
            Dim parameters As New CreateParams With {.Caption = "Hidden overlay test game", .Width = 100, .Height = 100, .Style = &HCF0000}
            If minimized Then parameters.Style = parameters.Style Or &H20000000
            CreateHandle(parameters)
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            DestroyHandle()
        End Sub
    End Class
End Module
