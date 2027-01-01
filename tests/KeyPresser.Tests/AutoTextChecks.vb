Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms
Imports TantraBot

Friend Module AutoTextChecks
    Private Const Owner As String = "seiya"
    Private Const Messages As String = "  Hello, How are you , , I'm fine, "

    Friend Sub Run(check As Action(Of Boolean, String))
        Dim folder = Directory.CreateTempSubdirectory("MANCO-AutoText-")
        Try
            Dim fileName = Path.Combine(folder.FullName, "game.json")
            File.WriteAllText(fileName, "{}")
            Dim config = KeyPresserSettings.Load(fileName)
            check(Not config.AutoText.Enabled AndAlso config.AutoText.IntervalSeconds = 60 AndAlso config.AutoText.Messages = "",
                  "Old character files start with empty, disabled local chat")
            config.AutoText = New AutoTextSettings With {.Messages = Messages, .Enabled = True, .IntervalSeconds = 3}
            config.Save(fileName)
            Dim restored = KeyPresserSettings.Load(fileName).AutoText
            check(restored.Enabled AndAlso restored.Messages = Messages AndAlso restored.IntervalSeconds = 3,
                  "Each numbered character saves its own messages, toggle and seconds")
            Dim clock As New AutoTextCycle(restored, 1500)
            check(Not clock.Due(4499) AndAlso clock.Due(4500) AndAlso clock.Count = 3 AndAlso clock.Current = "Hello",
                  "Wait a full interval, trimming blanks and empty entries")
            clock.Complete(5000, True)
            check(clock.Current = "How are you" AndAlso Not clock.Due(7999) AndAlso clock.Due(8000), "One message per interval")
            clock.Complete(200000, False)
            check(Not clock.Due(200001) AndAlso clock.Current = "How are you", "Missed sends neither skip messages nor create a backlog")
            clock.Complete(203000, True)
            check(clock.Current = "I'm fine", "Apostrophes stay in their message")
            clock.Complete(206000, True)
            check(clock.Current = "Hello" AndAlso clock.Index = 0, "The third message wraps to the first")
            Dim singleMessage As New AutoTextCycle(New AutoTextSettings With {.Enabled = True, .Messages = "One" & vbCrLf & "line"}, 0)
            singleMessage.Complete(0, True)
            check(singleMessage.Current = "One line" AndAlso singleMessage.Due(60000), "Paste cannot inject extra Enters")
            Dim invalid As New AutoTextSettings With {.Enabled = True, .Messages = ", ,", .IntervalSeconds = -1}
            invalid.Normalize()
            check(Not invalid.Enabled AndAlso invalid.IntervalSeconds = 60, "An empty list cannot send")
        Finally
            folder.Delete(True)
        End Try
        Dim sample = Frame()
        check(GameChat.LocalChat(sample, Owner) AndAlso GameChat.EmptyInput(sample), "A blank local chat input matches its character")
        check(Not GameChat.LocalChat(sample, "Other"), "Do not send to a different character")
        ValuableLootChecks.DrawGameText(sample, "Todos", 8, 708, &HFFFFFF)
        check(GameChat.LocalChat(sample, Owner), "The explicit Todos label is also normal chat")
        sample = Frame()
        ValuableLootChecks.DrawGameText(sample, "Mage", 8, 708, &HFFFFFF)
        check(Not GameChat.LocalChat(sample, Owner), "A whisper recipient prevents sending")
        sample = Frame()
        sample.Pixels(328 * 1024 + 353) = &HC08B59
        sample.Pixels(329 * 1024 + 355) = &H855320
        check(Not GameChat.LocalChat(sample, Owner), "Do not press Enter over a game dialog")
        sample = Frame("Other")
        check(Not GameChat.EmptyInput(sample) AndAlso Not GameChat.DraftVisible(sample, "Hello"), "Never submit an existing or different draft")
        check(Not GameChat.DraftVisible(Frame("H"), "Hello"), "Never accept an incomplete word as the intended greeting")
        sample = Frame("Hello")
        Array.Fill(sample.Pixels, &HFFFFFF, 721 * 1024 + 114, 8)
        check(GameChat.DraftVisible(sample, "Hello"), "A blinking underline after the last letter leaves the word intact")
        sample = Frame()
        Array.Fill(sample.Pixels, &HFFFFFF, 721 * 1024 + 86, 8)
        check(Not GameChat.EmptyInput(sample) AndAlso Not GameChat.DraftVisible(sample, "Hello"), "A blinking cursor is not a typed message")
        CheckWindow(check)
    End Sub

    Private Function Frame(Optional draft As String = "") As GameTextReading
        Dim size = MapNavigator.GameSize
        Dim result As New GameTextReading With {.CapturedArea = New Rectangle(Point.Empty, size), .ClientSize = size,
            .Pixels = New Integer(size.Width * size.Height - 1) {}}
        ManaRefillChecks.Stamp(result, "CharacterHud.png", New Point(419, 636), 76)
        result.Pixels(703 * 1024 + 8) = &H8D7E64
        result.Pixels(706 * 1024 + 73) = &H9D8657
        result.Pixels(717 * 1024 + 73) = &HA38D88
        result.Pixels(707 * 1024 + 362) = &H60482A
        result.Pixels(735 * 1024 + 89) = &HFFFFFF
        result.Pixels(737 * 1024 + 91) = &HE6D4D4
        ValuableLootChecks.DrawGameText(result, draft.Replace("'"c, "-"c), 86, 709, &HFFFFFF)
        Return result
    End Function

    Private NotInheritable Class ChatWindow
        Inherits MobFilterCombatChecks.Receiver
        Private _image As Bitmap
        Private _opened As Boolean
        Private _draft As String = ""
        Friend ReadOnly Sent As New List(Of String)
        Friend DiscardTyping As Boolean

        Friend Sub New()
            ShowInTaskbar = False
            StartPosition = FormStartPosition.Manual
            Location = New Point(-1000, 10)
            FormBorderStyle = FormBorderStyle.None
            AutoScaleMode = AutoScaleMode.None
            ClientSize = MapNavigator.GameSize
            Display("")
        End Sub

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Friend Sub Display(draft As String)
            _image?.Dispose()
            _image = Frame(draft).CreateBitmap()
            Invalidate()
            Update()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            e.Graphics.DrawImageUnscaled(_image, 0, 0)
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = NativeMethods.WM_KEYDOWN AndAlso m.WParam.ToInt32() = CInt(Keys.Enter) Then
                If _opened Then
                    Sent.Add(_draft)
                    _draft = ""
                    Display("")
                End If
                _opened = Not _opened
            ElseIf m.Msg = &H102 AndAlso _opened AndAlso m.WParam.ToInt32() >= 32 AndAlso Not DiscardTyping Then
                _draft &= ChrW(m.WParam.ToInt32())
                Display(_draft)
            End If
            MyBase.WndProc(m)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _image?.Dispose()
            MyBase.Dispose(disposing)
        End Sub
    End Class

    Private Sub CheckWindow(check As Action(Of Boolean, String))
        Dim game As New ChatWindow()
        game.Show()
        Using s As New MobFilterCombatChecks.Session(Owner, game)
            Dim options = DirectCast(s.Field("_autoText"), CheckBox)
            Dim editor = DirectCast(s.Field("_messages"), TextBox)
            Dim seconds = DirectCast(s.Field("_chatSeconds"), NumericUpDown)
            Dim once = DirectCast(s.Field("_chatOnce"), Button)
            Dim page = DirectCast(editor.Parent.Parent, TabPage)
            Dim tabs = DirectCast(page.Parent, TabControl)
            Dim parentTab = DirectCast(s.Account.Parent, TabPage)
            Dim parentTabs = DirectCast(parentTab.Parent, TabControl)
            Using host As New UserControl With {.Size = New Size(744, 601), .Font = s.Root.Font}
                host.Controls.Add(parentTabs)
                host.CreateControl()
                parentTabs.SelectedTab = parentTab
                tabs.SelectedTab = page
                host.PerformLayout()
                check(page.Text = "Text triggers" AndAlso editor.Visible AndAlso Not options.Checked AndAlso Not once.Enabled,
                      "The character Text triggers tab starts empty, with Send once disabled")
                editor.Text = Messages
                seconds.Value = 3
                options.Checked = True
                s.CallMethod("SaveSettings")
                check(s.Rules.AutoText.Enabled AndAlso s.Rules.AutoText.IntervalSeconds = 3 AndAlso editor.ReadOnly AndAlso
                      Not once.Enabled AndAlso Not s.Rules.TextWatch.Active(0), "Live toggle starts the cycle without requiring a marked text area")
                For Each size In {New Size(744, 601), New Size(960, 840)}
                    host.Size = size
                    host.PerformLayout()
                    Dim grid = DirectCast(s.Field("_textGrid"), DataGridView)
                    check(editor.Width >= 170 AndAlso editor.Parent.ClientRectangle.Contains(once.Bounds) AndAlso grid.Height > 55,
                          $"Chat controls and original text rules fit at {size} (input {editor.Width}, grid {grid.Height})")
                    Dim output = Environment.GetEnvironmentVariable("NEOBOT_RENDER_CHECKS")
                    If Directory.Exists(output) Then
                        Using image As New Bitmap(host.Width, host.Height)
                            host.DrawToBitmap(image, host.ClientRectangle)
                            image.Save(Path.Combine(output, $"chat-{size.Width}.png"))
                        End Using
                    End If
                Next
                s.SetField("_characterName", Owner)
                Dim run As Action = Sub()
                    s.SetField("_hudReadAt", Environment.TickCount64)
                    s.CallMethod("PollAutoText", DirectCast(s.Field("_clock"), Diagnostics.Stopwatch).ElapsedMilliseconds)
                    Dim deadline = Environment.TickCount64 + 12000
                    While CBool(s.Field("_autoTextBusy")) AndAlso Environment.TickCount64 < deadline
                        Application.DoEvents()
                        Threading.Thread.Sleep(5)
                    End While
                    Application.DoEvents()
                End Sub
                Dim cycle = DirectCast(s.Field("_chatCycle"), AutoTextCycle)
                run()
                check(game.Received.Count = 0, "Starting a live timer does not immediately type")
                cycle.DueAt = 0
                Dim pauseAll = s.Root.GetType().GetMethod("SetGroupPause", Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic)
                pauseAll.Invoke(s.Root, {True})
                run()
                check(game.Received.Count = 0 AndAlso cycle.Index = 0, "A group pause leaves the next message intact")
                pauseAll.Invoke(s.Root, {False})
                For Each hold In {"_pauseRepeats", "_potionDragActive", "_bagInputBusy", "_disconnectActive"}
                    s.SetField(hold, True)
                    run()
                    s.SetField(hold, False)
                    check(game.Received.Count = 0 AndAlso cycle.Index = 0, hold & " blocks chat without advancing")
                Next
                s.SetField("_characterName", "Other")
                run()
                check(game.Received.Count = 0, "An account mismatch prevents even the first Enter")
                s.SetField("_characterName", Owner)
                For Each expected In {"Hello", "How are you", "I'm fine", "Hello"}
                    cycle.DueAt = 0
                    Dim count = game.Sent.Count
                    run()
                    check(game.Sent.Count = count + 1 AndAlso game.Sent.Last() = expected AndAlso
                          game.Received.Count = 2 * game.Sent.Count AndAlso game.Received.All(Function(k) k = Keys.Enter),
                          $"Real background window gets one Enter pair around {expected} (submitted {game.Sent.Count}, keys {game.Received.Count})")
                Next
                options.Checked = False
                editor.Text = "Hello"
                Dim before = game.Sent.Count
                once.PerformClick()
                run()
                run()
                check(Not options.Checked AndAlso game.Sent.Count = before + 1 AndAlso game.Sent.Last() = "Hello",
                      "Send once keeps the repeating timer off")
                Dim keyCount = game.Received.Count
                game.Display("Existing")
                once.PerformClick()
                run()
                check(game.Received.Count = keyCount AndAlso CBool(s.Field("_running")), "Leave a pre-existing draft unchanged")
                game.Display("")
                game.DiscardTyping = True
                once.PerformClick()
                run()
                check(game.Received.Count = keyCount + 1 AndAlso Not CBool(s.Field("_running")) AndAlso Not options.Checked,
                      "Missing typed text never submits or retries Enter and stops this character's keys")
                s.Root.Controls.Add(parentTabs)
            End Using
        End Using
    End Sub
End Module
