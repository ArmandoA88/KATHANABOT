Imports System.Diagnostics
Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports TantraBot

' These checks create only hidden receiver HWNDs. They never activate a window,
' move focus, or use SendInput, and every posted key is addressed to our receivers.
Friend Module BackgroundChecks
    Public Sub Run(check As Action(Of Boolean, String))
        CheckGroundNavigation(check)
        Dim originalForeground = NativeMethods.GetForegroundWindow()
        Dim pid = Environment.ProcessId
        Using receiver As New MessageReceiver()
            check(KeyPresserInput.IsValidTarget(receiver.Handle, pid), "Hidden background receiver is a valid target")
            check(Not KeyPresserInput.IsTargetForeground(receiver.Handle, pid), "Background receiver does not require foreground")
            CheckAllKeys(receiver, check, "root")

            Dim errorMessage As String = Nothing
            Dim messagesBefore = receiver.Messages.Count
            check(Not KeyPresserInput.TryPressBackground(receiver.Handle, pid + 1, "1", errorMessage), "Background input rejects the wrong process ID")
            check(Not KeyPresserInput.TryPressBackground(receiver.Handle, pid, "A", errorMessage), "Background input rejects unsupported keys")
            check(Not KeyPresserInput.TryPressBackground(IntPtr.Zero, pid, "1", errorMessage), "Background input rejects a missing target")
            check(Not KeyPresserInput.IsValidTarget(receiver.Handle, 0), "Background target requires a positive process ID")
            Application.DoEvents()
            check(receiver.Messages.Count = messagesBefore, "Rejected background requests post no keys")

            Using child As New MessageReceiver(receiver.Handle)
                CheckAllKeys(child, check, "child handle")
                check(receiver.Messages.Count = messagesBefore, "Child-directed messages do not leak into the parent receiver")
            End Using

            Dim closedHandle As IntPtr
            Using closed As New MessageReceiver()
                closedHandle = closed.Handle
            End Using
            check(Not KeyPresserInput.IsValidTarget(closedHandle, pid), "Destroyed background receiver is not a valid target")
            check(Not KeyPresserInput.TryPressBackground(closedHandle, pid, "1", errorMessage), "Background input rejects a closed window")
        End Using

        Using minimized As New MessageReceiver(minimized:=True)
            check(NativeMethods.IsIconic(minimized.Handle), "Test receiver has minimized window state without activation")
            check(KeyPresserInput.IsValidTarget(minimized.Handle, pid), "Minimized windows remain valid background targets")
            CheckAllKeys(minimized, check, "minimized root")
            check(NativeMethods.IsIconic(minimized.Handle), "Background delivery does not restore a minimized target")
        End Using
        check(NativeMethods.GetForegroundWindow() = originalForeground, "Background message delivery leaves foreground window unchanged")
    End Sub

    Private Sub CheckGroundNavigation(check As Action(Of Boolean, String))
        Dim start As New Drawing.Point(100, 100), close As New Drawing.Point(104, 100), goal As New Drawing.Point(105, 100)
        Dim steering As New MapGroundSteering()
        Dim first = steering.Choose(start, goal, Nothing)
        check(first.HasValue AndAlso steering.StepStatus(first).Contains("new direction"), "A first ground click explains its calibration step")
        steering.Sent(first.Value)
        steering.Observe(start, close)
        Dim approach = steering.Choose(close, goal, Nothing)
        check(approach.HasValue AndAlso approach.Value <> first.Value, "A one-unit approach changes the click after a measured four-unit step")
        Dim overshoot As New Drawing.Point(106, 100)
        steering.Sent(approach.Value)
        steering.Observe(close, overshoot)
        Dim correction = steering.Choose(overshoot, goal, Nothing)
        check(correction.HasValue AndAlso correction.Value <> approach.Value, "Overshooting the goal selects a corrective ground click")
        steering.Sent(correction.Value)
        steering.Observe(overshoot, goal)
        steering.ResetLeg()
        Dim again = steering.Choose(goal, start, Nothing)
        check(again.HasValue AndAlso steering.Tracking(start), "A new leg gets its own ground target")
        steering.Sent(again.Value)
        steering.Observe(goal, goal)
        Dim retry = steering.Choose(goal, start, Nothing)
        check(retry.HasValue AndAlso retry.Value <> again.Value AndAlso steering.StepStatus(retry).Contains("No movement (retry 1)"),
              "A stationary click retries a different direction and reports why")
        Dim covered = steering.Choose(goal, start, Function(p) True)
        check(Not covered.HasValue AndAlso steering.StepStatus(covered).Contains("covers all"),
              "No exposed ground returns a coverage hold instead of a keyboard fallback")
        Dim folder = IO.Directory.CreateTempSubdirectory("NeoBot-ground-navigation-")
        Dim mapFile = IO.Path.Combine(folder.FullName, "map-1.json")
        Try
            IO.File.WriteAllText(mapFile, "{""RouteMap"":""Jina"",""Waypoints"":[{""X"":100,""Y"":25}]}")
            Dim slot As New LauncherWindowNumbering.NumberedLauncher With {.Number = 1}
            Using nav As New MapNavigator(slot, mapFile, Function() True)
                Dim controls = ModernUiChecks.Descendants(nav).ToArray()
                check(Not controls.OfType(Of CheckBox)().Any(Function(box) box.Text.Contains("WASD")) AndAlso
                      controls.OfType(Of Label)().Any(Function(label) label.Text.Contains("background mouse clicks only")),
                      "The Farm route editor explains click-only movement and offers no WASD control")
            End Using
            Using nav As New MapNavigator(slot, mapFile, Function() True)
                Dim saved = New FarmRouteStore(IO.Path.Combine(folder.FullName, "return-1.json")).LoadManual("Jina")
                check(Not saved.UseWasd AndAlso saved.RouteMap = "Jina" AndAlso saved.Waypoints.Single() = New Drawing.Point(100, 25),
                      "A route without a legacy movement flag retains its coordinates and defaults to clicks after reopening")
            End Using
        Finally
            folder.Delete(recursive:=True)
        End Try
    End Sub

    Private Sub CheckAllKeys(receiver As MessageReceiver, check As Action(Of Boolean, String), description As String)
        Dim configuredKeys = KeyPresserSettings.SupportedKeys
        Dim startCount = receiver.Messages.Count
        For Each key In configuredKeys
            Dim errorMessage As String = Nothing
            check(KeyPresserInput.TryPressBackground(receiver.Handle, Environment.ProcessId, key, errorMessage),
                  $"Background {description} accepts {key}: {errorMessage}")
        Next
        Dim timeout = Stopwatch.StartNew()
        Do
            Application.DoEvents()
            If receiver.Messages.Count >= startCount + configuredKeys.Count * 2 Then Exit Do
        Loop While timeout.ElapsedMilliseconds < 1000

        Dim delivered = receiver.Messages.Skip(startCount).ToArray()
        check(delivered.Length = configuredKeys.Count * 2, $"Background {description} receives one key-down/up pair per configured key")
        If delivered.Length <> configuredKeys.Count * 2 Then Return
        Dim actualProcessId As UInteger
        Dim threadId = NativeMethods.GetWindowThreadProcessId(receiver.Handle, actualProcessId)
        For index = 0 To configuredKeys.Count - 1
            Dim virtualKey = CUInt(Program.ExpectedVirtualKey(configuredKeys(index)))
            Dim scan = NativeMethods.MapVirtualKeyEx(virtualKey, 0UI, NativeMethods.GetKeyboardLayout(threadId)) And &HFFUI
            Dim expectedDown As UInteger = 1UI Or (scan << 16)
            Dim expectedUp As UInteger = expectedDown Or &HC0000000UI
            Dim down = delivered(index * 2)
            Dim up = delivered(index * 2 + 1)
            check(down.Id = NativeMethods.WM_KEYDOWN AndAlso down.VirtualKey = virtualKey AndAlso down.KeyData = expectedDown AndAlso
                  up.Id = NativeMethods.WM_KEYUP AndAlso up.VirtualKey = virtualKey AndAlso up.KeyData = expectedUp,
                  $"Background {description} {configuredKeys(index)} preserves virtual key, scan code, repeat count and key-up flags")
        Next
    End Sub

    Private Structure CapturedKey
        Public Id As Integer
        Public VirtualKey As UInteger
        Public KeyData As UInteger
    End Structure

    Private NotInheritable Class MessageReceiver
        Inherits NativeWindow
        Implements IDisposable

        Public ReadOnly Messages As New List(Of CapturedKey)

        Public Sub New(Optional parent As IntPtr = Nothing, Optional minimized As Boolean = False)
            Dim parameters As New CreateParams With {
                .Caption = "Isolated background key message receiver",
                .Width = 1,
                .Height = 1,
                .Style = If(parent = IntPtr.Zero, &HCF0000, &H40000000),
                .Parent = parent
            }
            If minimized Then parameters.Style = parameters.Style Or &H20000000
            CreateHandle(parameters)
        End Sub

        Protected Overrides Sub WndProc(ByRef message As Message)
            If message.Msg = NativeMethods.WM_KEYDOWN OrElse message.Msg = NativeMethods.WM_KEYUP Then
                Messages.Add(New CapturedKey With {
                    .Id = message.Msg,
                    .VirtualKey = CUInt(message.WParam.ToInt64()),
                    .KeyData = CUInt(message.LParam.ToInt64() And &HFFFFFFFFL)
                })
            End If
            MyBase.WndProc(message)
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            DestroyHandle()
        End Sub
    End Class
End Module
