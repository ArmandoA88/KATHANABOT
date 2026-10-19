Imports System.Drawing
Imports System.Reflection
Imports System.Threading
Imports System.Threading.Tasks

Module DirectKpBuffWatchTests
    Private ReadOnly Flags As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic

    Public Sub Run()
        TestLiteConfigUsesSharedBuffSettings()
        TestSharedVisionAndCooldown()
        TestNoCaptureAndBlockedInput()
        TestCancellationAndFailures()
        TestDirectKpCannotSplitRecast()
    End Sub

    Private Sub TestLiteConfigUsesSharedBuffSettings()
        Dim owner = Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(GetType(Form1))
        Using enabled As New CheckBox With {.Checked = True}, selfTarget As New CheckBox With {.Checked = True},
              slots As New DataGridView With {.AllowUserToAddRows = False}, regions As New DataGridView With {.AllowUserToAddRows = False}
            slots.Columns.Add(New DataGridViewCheckBoxColumn With {.Name = "Enabled"})
            For Each name In {"Name", "Key", "Tolerance", "CooldownSec"}
                slots.Columns.Add(name, name)
            Next
            slots.Columns.Add(New DataGridViewCheckBoxColumn With {.Name = "SelfClick"})
            Dim index = slots.Rows.Add(True, "shield", "5", "12", "3", True)
            slots.Rows(index).Tag = "test.png"
            For Each name In {"Region", "X", "Y", "W", "H"}
                regions.Columns.Add(name, name)
            Next
            regions.Rows.Add("buff_area_rect", "10", "20", "300", "40")
            GetType(Form1).GetField("chkBuffWatchEnabled", Flags).SetValue(owner, enabled)
            GetType(Form1).GetField("chkBuffWatchSelfClickEnabled", Flags).SetValue(owner, selfTarget)
            GetType(Form1).GetField("dgvBuffWatch", Flags).SetValue(owner, slots)
            GetType(Form1).GetField("dgvRegions", Flags).SetValue(owner, regions)
            GetType(Form1).GetField("_liteActionEnabledChecks", Flags).SetValue(owner, New Dictionary(Of String, CheckBox))
            GetType(Form1).GetField("_liteActionCooldownInputs", Flags).SetValue(owner, New Dictionary(Of String, NumericUpDown))

            Dim cfg = DirectCast(GetType(Form1).GetMethod("BuildLiteConfig", Flags).Invoke(owner, Nothing), BotConfig)
            Check(cfg.LiteModeEnabled AndAlso cfg.BuffWatchEnabled AndAlso cfg.BuffWatchSelfClickEnabled, "Lite config dropped shared Buff Watch enable/self-target settings")
            Check(cfg.BuffAreaRect.X = 10 AndAlso cfg.BuffAreaRect.Y = 20 AndAlso cfg.BuffAreaRect.W = 300 AndAlso cfg.BuffAreaRect.H = 40,
                "Lite config did not reuse the calibrated Buff Area Rect")
            Check(cfg.BuffWatchSlots.Count = 1 AndAlso cfg.BuffWatchSlots(0).KeyName = "5" AndAlso cfg.BuffWatchSlots(0).IconRelativePath = "test.png" AndAlso
                cfg.BuffWatchSlots(0).Tolerance = 12 AndAlso cfg.BuffWatchSlots(0).CooldownSec = 3D AndAlso cfg.BuffWatchSlots(0).SelfClickBeforeCast,
                "Lite config lost a shared buff slot setting")
            enabled.Checked = False
            cfg = DirectCast(GetType(Form1).GetMethod("BuildLiteConfig", Flags).Invoke(owner, Nothing), BotConfig)
            Check(Not cfg.BuffWatchEnabled, "Lite config did not honor disabling Buff Watch")
        End Using
    End Sub

    Private Function Config(Optional lite As Boolean = False) As BotConfig
        Return New BotConfig With {.DirectKpEnabled = Not lite, .LiteModeEnabled = lite,
            .BuffWatchEnabled = True, .BuffWatchSelfClickEnabled = True, .BuffAreaRect = New RectRegion(0, 0, 8, 8),
            .BuffWatchSlots = New List(Of BuffWatchSlot) From {
                New BuffWatchSlot With {.Enabled = True, .Name = "shield", .IconRelativePath = "test.png", .KeyName = "5", .CooldownSec = 3D, .Tolerance = 1, .SelfClickBeforeCast = True}}}
    End Function

    Private Function Solid(color As Color, Optional size As Integer = 8) As Bitmap
        Dim result As New Bitmap(size, size)
        Using canvas As Graphics = Graphics.FromImage(result)
            canvas.Clear(color)
        End Using
        Return result
    End Function

    Private Function RunCore(engine As BotEngine, cfg As BotConfig, now As DateTime, capture As Func(Of Bitmap), reference As Func(Of String, Bitmap),
        send As Func(Of String, Boolean), Optional allowed As Func(Of Boolean) = Nothing, Optional token As CancellationToken = Nothing) As Boolean
        If allowed Is Nothing Then allowed = Function() True
        Return CBool(GetType(BotEngine).GetMethod("TryHandleBuffWatchCore", Flags).Invoke(engine,
            {cfg, New IntPtr(123), now, token, capture, reference, send, allowed, Nothing}))
    End Function

    Private Sub TestSharedVisionAndCooldown()
        For Each lite In {False, True}
            Dim cfg = Config(lite)
            Dim engine As New BotEngine
            Dim keys As New List(Of String)
            Dim captures = 0
            Dim capture As Func(Of Bitmap) = Function()
                                                captures += 1
                                                Return Solid(Color.Blue)
                                            End Function
            Dim send As Func(Of String, Boolean) = Function(key)
                                                      keys.Add(key)
                                                      Return True
                                                  End Function
            Using icon = Solid(Color.Red, 2)
                Dim now = DateTime.UtcNow
                Check(RunCore(engine, cfg, now, capture, Function(path) icon, send), "Missing buff did not reserve a turn in Direct KP/Lite")
                Check(keys.SequenceEqual({"`", "5"}), "Missing buff did not self-target then recast")
                Check(Not RunCore(engine, cfg, now.AddSeconds(1), capture, Function(path) icon, send) AndAlso captures = 1, "Buff cooldown still captured or sent keys")
                Check(RunCore(engine, cfg, now.AddSeconds(3), capture, Function(path) icon, send) AndAlso captures = 2, "Elapsed buff cooldown did not recheck")
            End Using
            keys.Clear()
            engine = New BotEngine
            Using icon = Solid(Color.Blue, 2)
                Check(Not RunCore(engine, cfg, DateTime.UtcNow, capture, Function(path) icon, send) AndAlso keys.Count = 0, "Present buff was recast")
            End Using
            engine = New BotEngine
            cfg.BuffWatchSelfClickEnabled = False
            Using icon = Solid(Color.Red, 2)
                Check(RunCore(engine, cfg, DateTime.UtcNow, capture, Function(path) icon, send) AndAlso keys.SequenceEqual({"5"}),
                    "Disabled self-target option still sent the self-target key")
            End Using
        Next

        Dim many = Config()
        many.BuffWatchSlots.Add(New BuffWatchSlot With {.Name = "second", .IconRelativePath = "test2.png", .KeyName = "6", .CooldownSec = 3D})
        Dim multiEngine As New BotEngine
        Dim multiKeys As New List(Of String)
        Dim multiSend As Func(Of String, Boolean) = Function(key)
                                                       multiKeys.Add(key)
                                                       Return True
                                                   End Function
        Using icon = Solid(Color.Red, 2)
            Dim now = DateTime.UtcNow
            RunCore(multiEngine, many, now, Function() Solid(Color.Blue), Function(path) icon, multiSend)
            Check(multiKeys.SequenceEqual({"`", "5"}), "Multiple buffs prevented a recovery check between slots")
            RunCore(multiEngine, many, now.AddMilliseconds(80), Function() Solid(Color.Blue), Function(path) icon, multiSend)
            Check(multiKeys.SequenceEqual({"`", "5", "6"}), "Next missing buff was starved by the first slot cooldown")
        End Using
    End Sub

    Private Sub TestNoCaptureAndBlockedInput()
        Dim cfg = Config()
        Dim engine As New BotEngine
        Dim captures = 0
        Dim sent = 0
        Dim capture As Func(Of Bitmap) = Function()
                                            captures += 1
                                            Return Solid(Color.Blue)
                                        End Function
        Dim send As Func(Of String, Boolean) = Function(key)
                                                  sent += 1
                                                  Return True
                                              End Function
        Using icon = Solid(Color.Red, 2)
            cfg.BuffWatchEnabled = False
            RunCore(engine, cfg, DateTime.UtcNow, capture, Function(path) icon, send)
            cfg.BuffWatchEnabled = True
            cfg.BuffWatchSlots(0).Enabled = False
            RunCore(engine, cfg, DateTime.UtcNow, capture, Function(path) icon, send)
            cfg.BuffWatchSlots(0).Enabled = True
            cfg.BuffWatchSlots(0).KeyName = "not a key"
            RunCore(engine, cfg, DateTime.UtcNow, capture, Function(path) icon, send)
            cfg.BuffWatchSlots(0).KeyName = "5"
            RunCore(engine, cfg, DateTime.UtcNow, capture, Function(path) icon, send, Function() False)
            Check(captures = 0 AndAlso sent = 0, "Disabled/invalid/paused Buff Watch performed capture or input")
            Check(Not RunCore(engine, cfg, DateTime.UtcNow, Function() Nothing, Function(path) icon, send) AndAlso sent = 0, "Failed capture produced a buff key")
            Check(Not RunCore(engine, cfg, DateTime.UtcNow, capture, Function(path) Nothing, send) AndAlso sent = 0, "Missing reference icon produced a buff key")
            Using oversizedIcon = Solid(Color.Red, 16)
                Check(Not RunCore(engine, cfg, DateTime.UtcNow, capture, Function(path) oversizedIcon, send) AndAlso sent = 0,
                    "Reference larger than the calibrated area produced a buff key")
            End Using

            Dim active = True
            Dim revokeDuringCapture As Func(Of Bitmap) = Function()
                                                            active = False
                                                            Return Solid(Color.Blue)
                                                        End Function
            Check(Not RunCore(engine, cfg, DateTime.UtcNow, revokeDuringCapture, Function(path) icon, send, Function() active) AndAlso sent = 0,
                "Toggle off/focus gate after capture did not suppress recast")
        End Using
    End Sub

    Private Sub TestCancellationAndFailures()
        Dim keys As New List(Of String)
        Using cancel As New CancellationTokenSource
            cancel.Cancel()
            Dim result = BuffWatchSequence.SendRecast(Function(key)
                                                         keys.Add(key)
                                                         Return True
                                                     End Function, Function() True, "5", True, cancel.Token)
            Check(Not result.AnyKeySent AndAlso keys.Count = 0, "Cancelled buff sequence sent input")
        End Using
        Using cancel As New CancellationTokenSource
            Dim result = BuffWatchSequence.SendRecast(Function(key)
                                                         keys.Add(key)
                                                         cancel.Cancel()
                                                         Return True
                                                     End Function, Function() True, "5", True, cancel.Token)
            Check(result.AnyKeySent AndAlso Not result.RecastSent AndAlso keys.SequenceEqual({"`"}), "Stop between self-target and buff did not cancel the cast")
        End Using
        keys.Clear()
        Dim failed = BuffWatchSequence.SendRecast(Function(key)
                                                     keys.Add(key)
                                                     Return False
                                                 End Function, Function() True, "5", True, CancellationToken.None)
        Check(Not failed.AnyKeySent AndAlso keys.SequenceEqual({"`"}), "Failed self-target still cast the buff")
        keys.Clear()
        Dim active = True
        Dim paused = BuffWatchSequence.SendRecast(Function(key)
                                                     keys.Add(key)
                                                     active = False
                                                     Return True
                                                 End Function, Function() active, "5", True, CancellationToken.None)
        Check(paused.AnyKeySent AndAlso Not paused.RecastSent AndAlso keys.SequenceEqual({"`"}), "Gate revoked between keys still cast the buff")
    End Sub

    Private Sub TestDirectKpCannotSplitRecast()
        Dim keys As New List(Of String)
        Dim directTask As Task = Nothing
        Using attempting As New ManualResetEventSlim
            Dim result = BuffWatchSequence.SendRecast(
                Function(key)
                    keys.Add(key)
                    If key = "`" Then
                        directTask = Task.Run(Sub()
                                                  attempting.Set()
                                                  DirectKpSequence.SendPair(Function(directKey)
                                                                                keys.Add(directKey)
                                                                                Return True
                                                                            End Function, Function() True, CancellationToken.None)
                                              End Sub)
                        Check(attempting.Wait(1000), "Direct KP contender did not start")
                    End If
                    Return True
                End Function, Function() True, "5", True, CancellationToken.None)
            Check(directTask IsNot Nothing AndAlso directTask.Wait(2000), "Direct KP contender did not finish")
            Check(result.RecastSent AndAlso keys.SequenceEqual({"`", "5", "E", "R"}), "Direct KP split the self-target/buff sequence")
        End Using
    End Sub

    Private Sub Check(condition As Boolean, message As String)
        If Not condition Then Throw New Exception(message)
    End Sub
End Module
