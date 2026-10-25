Imports System.Drawing.Drawing2D
Imports DrawingPoint = System.Drawing.Point

' Modeless, offline guidance. Delegates select/read settings; this form never
' invokes application controls or sends keyboard, mouse, network or game input.
Public NotInheritable Class SetupWalkthroughForm
    Inherits Form

    Private ReadOnly _steps As List(Of SetupWalkthroughStep)
    Private ReadOnly _imageProvider As Func(Of SetupWalkthroughStep, Bitmap)
    Private ReadOnly _navigation As Action(Of SetupWalkthroughStep)
    Private ReadOnly _deepHelp As Action(Of String)
    Private ReadOnly _progressChanged As Action(Of Integer, String, Boolean)
    Private ReadOnly _language As ComboBox
    Private ReadOnly _chapter As ComboBox
    Private ReadOnly _stepChoice As ComboBox
    Private ReadOnly _heading As Label
    Private ReadOnly _counter As Label
    Private ReadOnly _languageLabel As Label
    Private ReadOnly _chapterLabel As Label
    Private ReadOnly _picture As PictureBox
    Private ReadOnly _imageStatus As Label
    Private ReadOnly _body As RichTextBox
    Private ReadOnly _nextAction As Label
    Private ReadOnly _back As Button
    Private ReadOnly _next As Button
    Private ReadOnly _finish As Button
    Private ReadOnly _later As Button
    Private ReadOnly _openSetting As Button
    Private ReadOnly _help As Button
    Private ReadOnly _enlarge As Button
    Private ReadOnly _navigationBar As FlowLayoutPanel
    Private ReadOnly _actionBar As FlowLayoutPanel
    Private _currentIndex As Integer
    Private _languageCode As String = "en"
    Private _updating As Boolean
    Private _shownOnce As Boolean
    Private _completed As Boolean
    Private _pictureWindow As Form

    Private NotInheritable Class Choice
        Public Property Key As String
        Public Property Index As Integer
        Public Property Caption As String
        Public Overrides Function ToString() As String
            Return Caption
        End Function
    End Class

    Public Sub New(Optional initialStepIndex As Integer = 0,
                   Optional initialLanguage As String = "en",
                   Optional imageProvider As Func(Of SetupWalkthroughStep, Bitmap) = Nothing,
                   Optional navigation As Action(Of SetupWalkthroughStep) = Nothing,
                   Optional deepHelp As Action(Of String) = Nothing,
                   Optional progressChanged As Action(Of Integer, String, Boolean) = Nothing,
                   Optional steps As IEnumerable(Of SetupWalkthroughStep) = Nothing)
        _steps = If(steps, SetupWalkthroughContent.Steps).Where(Function(stepItem) stepItem IsNot Nothing).ToList()
        If _steps.Count = 0 Then Throw New ArgumentException("The walkthrough needs at least one step.", NameOf(steps))
        _currentIndex = Math.Clamp(initialStepIndex, 0, _steps.Count - 1)
        _languageCode = NormalizeLanguage(initialLanguage)
        _imageProvider = imageProvider : _navigation = navigation : _deepHelp = deepHelp : _progressChanged = progressChanged
        Text = "Setup walkthrough / Ayuda inicial / Gabay"
        Size = New Size(1060, 820)
        MinimumSize = New Size(760, 600)
        StartPosition = FormStartPosition.CenterScreen
        BackColor = Color.FromArgb(9, 13, 24)
        ForeColor = Color.FromArgb(222, 233, 250)
        Font = New Font("Segoe UI", 10.0F)
        ShowInTaskbar = True
        TopMost = False
        KeyPreview = True

        Dim layout As New TableLayoutPanel With {.Name = "WalkthroughLayout", .Dock = DockStyle.Fill, .Padding = New Padding(12), .ColumnCount = 1, .RowCount = 5}
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 104))
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 54))
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 24))
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 46))
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 96))
        Controls.Add(layout)

        Dim header As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 4, .RowCount = 3, .Margin = New Padding(0)}
        header.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 110))
        header.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 40))
        header.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 90))
        header.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 60))
        header.RowStyles.Add(New RowStyle(SizeType.Absolute, 34))
        header.RowStyles.Add(New RowStyle(SizeType.Absolute, 34))
        header.RowStyles.Add(New RowStyle(SizeType.Absolute, 34))
        _heading = New Label With {.Name = "WalkthroughHeading", .Dock = DockStyle.Fill, .Font = New Font("Segoe UI", 14, FontStyle.Bold), .ForeColor = Color.White, .AutoEllipsis = True, .TextAlign = ContentAlignment.MiddleLeft}
        _counter = New Label With {.Name = "WalkthroughCounter", .Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleRight, .ForeColor = Color.FromArgb(95, 205, 255)}
        header.Controls.Add(_heading, 0, 0) : header.SetColumnSpan(_heading, 3)
        header.Controls.Add(_counter, 3, 0)
        _languageLabel = New Label With {.Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleLeft}
        _language = New ComboBox With {.Name = "WalkthroughLanguage", .Dock = DockStyle.Fill, .DropDownStyle = ComboBoxStyle.DropDownList, .AccessibleName = "Walkthrough language", .BackColor = Color.FromArgb(20, 29, 52), .ForeColor = Color.White, .FlatStyle = FlatStyle.Flat, .TabIndex = 0}
        For Each language In UserGuideContent.Languages
            _language.Items.Add(language)
        Next
        _chapterLabel = New Label With {.Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleLeft}
        _chapter = New ComboBox With {.Name = "WalkthroughChapter", .Dock = DockStyle.Fill, .DropDownStyle = ComboBoxStyle.DropDownList, .AccessibleName = "Walkthrough chapter", .DropDownWidth = 500, .IntegralHeight = False, .MaxDropDownItems = 18, .BackColor = Color.FromArgb(20, 29, 52), .ForeColor = Color.White, .FlatStyle = FlatStyle.Flat, .TabIndex = 1}
        header.Controls.Add(_languageLabel, 0, 1) : header.Controls.Add(_language, 1, 1)
        header.Controls.Add(_chapterLabel, 2, 1) : header.Controls.Add(_chapter, 3, 1)
        _stepChoice = New ComboBox With {.Name = "WalkthroughStep", .Dock = DockStyle.Fill, .DropDownStyle = ComboBoxStyle.DropDownList, .AccessibleName = "Walkthrough step", .DropDownWidth = 700, .IntegralHeight = False, .MaxDropDownItems = 18, .BackColor = Color.FromArgb(20, 29, 52), .ForeColor = Color.White, .FlatStyle = FlatStyle.Flat, .TabIndex = 2}
        header.Controls.Add(_stepChoice, 0, 2) : header.SetColumnSpan(_stepChoice, 4)
        layout.Controls.Add(header, 0, 0)

        _picture = New PictureBox With {.Name = "WalkthroughPicture", .Dock = DockStyle.Fill, .BackColor = Color.Black, .SizeMode = PictureBoxSizeMode.Zoom, .TabStop = False, .AccessibleName = "Illustrated setting"}
        _imageStatus = New Label With {.Name = "WalkthroughImageStatus", .Dock = DockStyle.Fill, .AutoEllipsis = True, .ForeColor = Color.FromArgb(170, 190, 220), .TextAlign = ContentAlignment.MiddleLeft, .Font = New Font("Segoe UI", 9)}
        layout.Controls.Add(_picture, 0, 1) : layout.Controls.Add(_imageStatus, 0, 2)

        Dim textPanel As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 2, .Margin = New Padding(0)}
        textPanel.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        textPanel.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        textPanel.RowStyles.Add(New RowStyle(SizeType.Absolute, 48))
        _body = New RichTextBox With {.Name = "WalkthroughBody", .Dock = DockStyle.Fill, .ReadOnly = True, .DetectUrls = False, .WordWrap = True, .ScrollBars = RichTextBoxScrollBars.Vertical, .BorderStyle = BorderStyle.None, .BackColor = Color.FromArgb(15, 21, 38), .ForeColor = ForeColor, .Font = New Font("Segoe UI", 10.5F), .AccessibleName = "Step instructions"}
        _nextAction = New Label With {.Name = "WalkthroughNextAction", .Dock = DockStyle.Fill, .Font = New Font("Segoe UI", 10.0F, FontStyle.Bold), .ForeColor = Color.Gold, .TextAlign = ContentAlignment.MiddleLeft, .AutoEllipsis = True}
        textPanel.Controls.Add(_body, 0, 0) : textPanel.Controls.Add(_nextAction, 0, 1)
        layout.Controls.Add(textPanel, 0, 3)

        Dim footer As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 2, .Margin = New Padding(0)}
        footer.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        footer.RowStyles.Add(New RowStyle(SizeType.Absolute, 44))
        footer.RowStyles.Add(New RowStyle(SizeType.Absolute, 44))
        _actionBar = New FlowLayoutPanel With {.Dock = DockStyle.Fill, .WrapContents = False, .Margin = New Padding(0)}
        _navigationBar = New FlowLayoutPanel With {.Dock = DockStyle.Fill, .FlowDirection = FlowDirection.RightToLeft, .WrapContents = False, .Margin = New Padding(0)}
        _openSetting = MakeButton("WalkthroughOpenSetting", 170, Color.FromArgb(30, 100, 145))
        _help = MakeButton("WalkthroughDetailedHelp", 145, Color.FromArgb(30, 42, 62))
        _enlarge = MakeButton("WalkthroughEnlarge", 150, Color.FromArgb(30, 42, 62))
        _back = MakeButton("WalkthroughBack", 110, Color.FromArgb(30, 42, 62))
        _next = MakeButton("WalkthroughNext", 120, Color.FromArgb(35, 145, 100))
        _finish = MakeButton("WalkthroughFinish", 120, Color.FromArgb(35, 145, 100))
        _later = MakeButton("WalkthroughLater", 150, Color.FromArgb(30, 42, 62))
        _openSetting.TabIndex = 0 : _help.TabIndex = 1 : _enlarge.TabIndex = 2
        _back.TabIndex = 0 : _next.TabIndex = 1 : _finish.TabIndex = 1 : _later.TabIndex = 2
        _actionBar.Controls.AddRange({_openSetting, _help, _enlarge})
        _navigationBar.Controls.AddRange({_later, _finish, _next, _back})
        footer.Controls.Add(_actionBar, 0, 0) : footer.Controls.Add(_navigationBar, 0, 1)
        layout.Controls.Add(footer, 0, 4)

        AddHandler _language.SelectedIndexChanged, AddressOf LanguageChanged
        AddHandler _chapter.SelectedIndexChanged, AddressOf ChapterChanged
        AddHandler _stepChoice.SelectedIndexChanged, Sub()
            If _updating Then Return
            Dim choice = TryCast(_stepChoice.SelectedItem, Choice)
            If choice IsNot Nothing Then GoToStep(choice.Index)
        End Sub
        AddHandler _back.Click, Sub() GoToStep(_currentIndex - 1)
        AddHandler _next.Click, Sub() GoToStep(_currentIndex + 1)
        AddHandler _finish.Click, AddressOf FinishClicked
        AddHandler _later.Click, Sub() Close()
        AddHandler _openSetting.Click, Sub() OpenCurrentSetting()
        AddHandler _help.Click, Sub() OpenDetailedHelp()
        AddHandler _enlarge.Click, Sub() EnlargePicture()
        AddHandler _picture.DoubleClick, Sub() EnlargePicture()
        AddHandler Shown, Sub()
            If _shownOnce Then Return
            _shownOnce = True
            If StartPosition = FormStartPosition.CenterScreen Then
                Dim working = Screen.GetWorkingArea(Me)
                Size = New Size(Math.Min(Width, Math.Max(MinimumSize.Width, working.Width - 24)), Math.Min(Height, Math.Max(MinimumSize.Height, working.Height - 32)))
                Location = New DrawingPoint(working.Left + Math.Max(0, (working.Width - Width) \ 2), working.Top + Math.Max(0, (working.Height - Height) \ 2))
            End If
            RefreshIllustration()
            NotifyProgress(False)
        End Sub
        CancelButton = _later
        _updating = True
        _language.SelectedIndex = UserGuideContent.Languages.ToList().FindIndex(Function(language) language.Code = _languageCode)
        _updating = False
        RenderStep(False)
    End Sub

    Private Shared Function MakeButton(name As String, width As Integer, color As Color) As Button
        Return New Button With {.Name = name, .Width = width, .Height = 36, .Margin = New Padding(0, 4, 8, 0), .FlatStyle = FlatStyle.Flat, .BackColor = color, .ForeColor = Color.White, .UseMnemonic = True}
    End Function

    Public ReadOnly Property CurrentStepIndex As Integer
        Get
            Return _currentIndex
        End Get
    End Property

    Public ReadOnly Property CurrentStep As SetupWalkthroughStep
        Get
            Return _steps(_currentIndex)
        End Get
    End Property

    Public ReadOnly Property Completed As Boolean
        Get
            Return _completed
        End Get
    End Property

    <System.ComponentModel.Browsable(False), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property SelectedLanguageCode As String
        Get
            Return _languageCode
        End Get
        Set(value As String)
            Dim code = NormalizeLanguage(value)
            For index As Integer = 0 To _language.Items.Count - 1
                If DirectCast(_language.Items(index), UserGuideLanguage).Code = code Then
                    _language.SelectedIndex = index
                    Return
                End If
            Next
        End Set
    End Property

    Public Sub GoToStep(index As Integer)
        Dim bounded = Math.Clamp(index, 0, _steps.Count - 1)
        If bounded = _currentIndex Then Return
        _currentIndex = bounded
        RenderStep(_shownOnce)
        NotifyProgress(False)
    End Sub

    Private Shared Function NormalizeLanguage(code As String) As String
        Select Case If(code, "").ToLowerInvariant()
            Case "es" : Return "es"
            Case "tl", "fil" : Return "tl"
            Case Else : Return "en"
        End Select
    End Function

    Private Function Localized(english As String, spanish As String, tagalog As String) As String
        Select Case _languageCode
            Case "es" : Return spanish
            Case "tl" : Return tagalog
            Case Else : Return english
        End Select
    End Function

    Private Sub LanguageChanged(sender As Object, args As EventArgs)
        If _updating Then Return
        _languageCode = If(TryCast(_language.SelectedItem, UserGuideLanguage)?.Code, "en")
        RenderStep(_shownOnce)
        NotifyProgress(False)
    End Sub

    Private Sub ChapterChanged(sender As Object, args As EventArgs)
        If _updating Then Return
        Dim choice = TryCast(_chapter.SelectedItem, Choice)
        If choice IsNot Nothing Then GoToStep(choice.Index)
    End Sub

    Private Sub RenderStep(capture As Boolean)
        _updating = True
        Try
            Text = Localized("Setup walkthrough", "Guía de configuración", "Gabay sa pag-setup")
            _heading.Text = CurrentStep.Title(_languageCode)
            _counter.Text = Localized("Step", "Paso", "Hakbang") & " " & (_currentIndex + 1).ToString() & " / " & _steps.Count.ToString()
            _languageLabel.Text = Localized("&Language", "&Idioma", "&Wika")
            _chapterLabel.Text = Localized("&Chapter", "&Tema", "&Paksa")
            _chapter.Items.Clear()
            For Each group In _steps.Select(Function(stepItem, index) New With {.Item = stepItem, .Index = index}).GroupBy(Function(item) If(item.Item.TopicKey, ""))
                Dim first = group.First()
                Dim topic = UserGuideContent.GetTopic(group.Key)
                Dim caption = If(topic Is Nothing, first.Item.TargetCaption, topic.Title(_languageCode))
                _chapter.Items.Add(New Choice With {.Key = group.Key, .Index = first.Index, .Caption = If(String.IsNullOrWhiteSpace(caption), first.Item.Title(_languageCode), caption)})
            Next
            For index As Integer = 0 To _chapter.Items.Count - 1
                If DirectCast(_chapter.Items(index), Choice).Key = If(CurrentStep.TopicKey, "") Then _chapter.SelectedIndex = index
            Next
            _stepChoice.Items.Clear()
            For index As Integer = 0 To _steps.Count - 1
                _stepChoice.Items.Add(New Choice With {.Index = index, .Caption = (index + 1).ToString() & ". " & _steps(index).Title(_languageCode)})
            Next
            _stepChoice.SelectedIndex = _currentIndex
            _body.Text = CurrentStep.Body(_languageCode)
            _body.SelectionStart = 0 : _body.ScrollToCaret()
            _nextAction.Text = Localized("Do next: ", "Ahora: ", "Susunod: ") & CurrentStep.NextAction(_languageCode)
            _nextAction.AccessibleDescription = _nextAction.Text
            _back.Text = Localized("&Back", "&Atrás", "&Bumalik")
            _next.Text = Localized("&Next", "&Siguiente", "&Susunod")
            _finish.Text = Localized("&Finish", "&Finalizar", "&Tapusin")
            _later.Text = Localized("&Later / close", "&Después / cerrar", "&Mamaya / isara")
            _openSetting.Text = Localized("&Open this setting", "&Abrir este ajuste", "&Buksan ang setting")
            _help.Text = Localized("Detailed &help", "Ayuda &detallada", "Detalyadong &gabay")
            _enlarge.Text = Localized("&Enlarge picture", "&Ampliar imagen", "&Palakihin ang larawan")
            _openSetting.Enabled = _navigation IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(CurrentStep.TargetCaption)
            _help.Enabled = _deepHelp IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(CurrentStep.TopicKey)
            _back.Enabled = _currentIndex > 0
            Dim lastStep = _currentIndex = _steps.Count - 1
            _next.Visible = Not lastStep
            _finish.Visible = lastStep
            AcceptButton = If(lastStep, _finish, _next)
            _picture.AccessibleDescription = CurrentStep.Title(_languageCode) & ". " & CurrentStep.NextAction(_languageCode)
        Finally
            _updating = False
        End Try
        If capture Then RefreshIllustration() Else ReplacePicture(CreateFallback(), True)
    End Sub

    Public Sub RefreshIllustration()
        If IsDisposed Then Return
        Dim bitmap As Bitmap = Nothing
        Try
            If _imageProvider IsNot Nothing Then bitmap = _imageProvider(CurrentStep)
        Catch
            ' A missing/minimized control cannot prevent reading the instructions.
        End Try
        Dim fallback = bitmap Is Nothing
        If fallback Then bitmap = CreateFallback()
        ReplacePicture(bitmap, fallback)
    End Sub

    Private Sub ReplacePicture(bitmap As Bitmap, fallback As Boolean)
        Dim previous = _picture.Image
        _picture.Image = bitmap
        If previous IsNot bitmap Then previous?.Dispose()
        _enlarge.Enabled = bitmap IsNot Nothing
        _imageStatus.Text = If(fallback,
            Localized("Illustration. Open this setting minimizes the guide; return with Setup Walkthrough or the taskbar.", "Ilustración. Abrir el ajuste minimiza la guía; vuelve con Setup Walkthrough o desde la barra de tareas.", "Ilustrasyon. Mami-minimize ang gabay; bumalik gamit ang Setup Walkthrough o taskbar."),
            Localized("Open this setting minimizes the guide. Return with Setup Walkthrough; enlarge the picture for details.", "Abrir el ajuste minimiza la guía. Vuelve con Setup Walkthrough; amplía la imagen para ver detalles.", "Mami-minimize ang gabay sa pagbukas ng setting. Bumalik gamit ang Setup Walkthrough; palakihin ang larawan."))
    End Sub

    Private Function CreateFallback() As Bitmap
        Dim bitmap As New Bitmap(1100, 520)
        Using drawing = Graphics.FromImage(bitmap), titleFont As New Font("Segoe UI", 24, FontStyle.Bold), bodyFont As New Font("Segoe UI", 16), smallFont As New Font("Segoe UI", 12), white As New SolidBrush(Color.FromArgb(230, 239, 250)), blue As New SolidBrush(Color.FromArgb(22, 42, 67)), gold As New Pen(Color.Gold, 4), arrow As New Pen(Color.FromArgb(95, 205, 255), 5)
            drawing.SmoothingMode = SmoothingMode.AntiAlias
            drawing.Clear(Color.FromArgb(9, 13, 24))
            drawing.DrawString(Localized("SETUP ILLUSTRATION", "ILUSTRACIÓN DE CONFIGURACIÓN", "LARAWAN NG PAG-SETUP"), smallFont, Brushes.LightSkyBlue, 35, 25)
            drawing.DrawString(CurrentStep.Title(_languageCode), titleFont, white, New RectangleF(35, 60, 1030, 90))
            Dim target As New Rectangle(45, 175, 610, 170)
            drawing.FillRectangle(blue, target) : drawing.DrawRectangle(gold, target)
            drawing.DrawString(Localized("1. Open", "1. Abrir", "1. Buksan"), bodyFont, Brushes.Gold, 65, 195)
            drawing.DrawString(If(String.IsNullOrWhiteSpace(CurrentStep.TargetCaption), Localized("Main settings", "Ajustes principales", "Mga setting"), CurrentStep.TargetCaption), titleFont, white, New RectangleF(65, 240, 565, 90))
            drawing.DrawLine(arrow, 680, 260, 745, 260)
            drawing.DrawLine(arrow, 725, 245, 745, 260) : drawing.DrawLine(arrow, 725, 275, 745, 260)
            drawing.FillRectangle(blue, New Rectangle(775, 175, 280, 170))
            drawing.DrawString(Localized("2. Follow the steps", "2. Sigue los pasos", "2. Sundin ang hakbang"), bodyFont, white, New RectangleF(795, 200, 240, 115))
            drawing.DrawString(CurrentStep.NextAction(_languageCode), bodyFont, white, New RectangleF(45, 385, 1010, 105))
        End Using
        Return bitmap
    End Function

    Private Sub OpenCurrentSetting()
        If _navigation Is Nothing Then Return
        Try
            _navigation(CurrentStep)
            NotifyProgress(False)
            WindowState = FormWindowState.Minimized
        Catch
            _imageStatus.Text = Localized("This setting is unavailable. Use Detailed help or continue to the next step.", "Este ajuste no está disponible. Usa Ayuda detallada o continúa.", "Hindi available ang setting. Gamitin ang detalyadong gabay o magpatuloy.")
        End Try
    End Sub

    Private Sub OpenDetailedHelp()
        If _deepHelp Is Nothing Then Return
        Try
            _deepHelp(CurrentStep.TopicKey)
            WindowState = FormWindowState.Minimized
        Catch
            _imageStatus.Text = Localized("Detailed help is unavailable; the instructions remain here.", "La ayuda detallada no está disponible; las instrucciones siguen aquí.", "Hindi available ang detalyadong gabay; narito pa rin ang instructions.")
        End Try
    End Sub

    Private Function NotifyProgress(completed As Boolean) As Boolean
        Try
            _progressChanged?.Invoke(_currentIndex, _languageCode, completed)
            Return True
        Catch
            _imageStatus.Text = Localized("Progress could not be saved. You can keep reading and reopen the walkthrough later.", "No se pudo guardar el progreso. Puedes seguir leyendo y volver a abrir la guía.", "Hindi nai-save ang progress. Puwedeng magpatuloy at buksan muli ang gabay.")
            Return False
        End Try
    End Function

    Private Sub FinishClicked(sender As Object, args As EventArgs)
        If _currentIndex <> _steps.Count - 1 OrElse Not NotifyProgress(True) Then Return
        _completed = True
        Close()
    End Sub

    Private Sub EnlargePicture()
        If _picture.Image Is Nothing Then Return
        If _pictureWindow IsNot Nothing AndAlso Not _pictureWindow.IsDisposed Then _pictureWindow.Close()
        Dim enlargedImage = New Bitmap(_picture.Image)
        Dim viewer As New Form With {.Text = CurrentStep.Title(_languageCode), .Size = New Size(1180, 820), .MinimumSize = New Size(760, 520), .StartPosition = FormStartPosition.CenterScreen, .BackColor = Color.Black, .ShowInTaskbar = True, .KeyPreview = True}
        Dim picture As New PictureBox With {.Dock = DockStyle.Fill, .SizeMode = PictureBoxSizeMode.Zoom, .BackColor = Color.Black, .Image = enlargedImage}
        Dim close As New Button With {.Dock = DockStyle.Bottom, .Height = 36, .Text = Localized("Close picture", "Cerrar imagen", "Isara ang larawan"), .BackColor = Color.FromArgb(30, 42, 62), .ForeColor = Color.White}
        AddHandler close.Click, Sub() viewer.Close()
        AddHandler viewer.KeyDown, Sub(sender, args)
            If args.KeyCode = Keys.Escape Then viewer.Close()
        End Sub
        AddHandler viewer.Shown, Sub()
            Dim working = Screen.GetWorkingArea(viewer)
            viewer.Size = New Size(Math.Min(viewer.Width, Math.Max(viewer.MinimumSize.Width, working.Width - 24)), Math.Min(viewer.Height, Math.Max(viewer.MinimumSize.Height, working.Height - 32)))
            viewer.Location = New DrawingPoint(working.Left + Math.Max(0, (working.Width - viewer.Width) \ 2), working.Top + Math.Max(0, (working.Height - viewer.Height) \ 2))
        End Sub
        viewer.Controls.Add(picture)
        viewer.Controls.Add(close)
        AddHandler viewer.FormClosed, Sub()
            picture.Image = Nothing
            enlargedImage.Dispose()
            If _pictureWindow Is viewer Then _pictureWindow = Nothing
        End Sub
        _pictureWindow = viewer
        viewer.Show(Me)
    End Sub

    Protected Overrides Sub OnFormClosing(args As FormClosingEventArgs)
        If Not _completed Then NotifyProgress(False)
        MyBase.OnFormClosing(args)
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _pictureWindow?.Close()
            If _picture IsNot Nothing Then
                Dim owned = _picture.Image : _picture.Image = Nothing : owned?.Dispose()
            End If
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
