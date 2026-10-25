Imports System.Drawing
Imports System.Windows.Forms

Partial Public Class Form1
    Private _userGuideTab As TabPage
    Private _userGuidesView As UserGuidesView

    Private Function BuildUserGuidesTab() As TabPage
        _userGuideTab = New TabPage("Help / Ayuda / Gabay") With {.BackColor = ThemeBg, .Padding = New Padding(10)}
        _userGuidesView = New UserGuidesView With {.Dock = DockStyle.Fill}
        _userGuideTab.Controls.Add(_userGuidesView)
        AttachContextHelp(_userGuideTab, "home")
        Return _userGuideTab
    End Function

    Private Sub OpenUserGuide(topicKey As String)
        If _userGuideTab Is Nothing OrElse _userGuideTab.IsDisposed OrElse _userGuidesView Is Nothing Then Return
        _userGuidesView.SelectTopic(topicKey)
        If _mainTabs IsNot Nothing AndAlso _mainTabs.TabPages.Contains(_userGuideTab) Then
            _mainTabs.SelectedTab = _userGuideTab
        End If
    End Sub

    Private Sub AttachContextHelp(tab As TabPage, topicKey As String)
        If tab Is Nothing OrElse UserGuideContent.GetTopic(topicKey) Is Nothing Then Return
        If tab.Controls.ContainsKey("ContextUserGuideHost") Then Return
        Dim host As New Panel With {.Name = "ContextUserGuideHost", .Dock = DockStyle.Top, .Height = 32,
                                    .Padding = New Padding(5, 2, 5, 2), .BackColor = ThemeSurface}
        Dim link As New Button With {.Name = "ContextUserGuide", .Text = "Help / Ayuda / Gabay", .Dock = DockStyle.Right,
                                     .Width = 170, .FlatStyle = FlatStyle.Flat, .BackColor = ThemeCard,
                                     .ForeColor = ThemeTextPrimary, .AccessibleDescription = topicKey,
                                     .AccessibleName = "Open instructions: " & UserGuideContent.GetTopic(topicKey).Title("en")}
        link.FlatAppearance.BorderColor = ThemeCardBorder
        AddHandler link.Click, Sub() OpenUserGuide(topicKey)
        host.Controls.Add(link)
        host.Controls.Add(BuildSetupWalkthroughButton(topicKey))
        tab.Controls.Add(host)
        ' Docking is processed in reverse z-order: reserve the top strip before
        ' the existing Fill content so the link does not cover feature controls.
        host.SendToBack()
    End Sub
End Class

' Does not construct Form1, capture windows, send input or use a network service.
' It can also be exercised as an owned control in the offline feature tests.
Public NotInheritable Class UserGuidesView
    Inherits UserControl

    Private ReadOnly _language As ComboBox
    Private ReadOnly _topic As ComboBox
    Private ReadOnly _body As RichTextBox
    Private ReadOnly _search As TextBox
    Private ReadOnly _findStatus As Label
    Private _populating As Boolean

    Private NotInheritable Class TopicChoice
        Public ReadOnly Property Topic As UserGuideTopic
        Private ReadOnly _languageCode As String
        Public Sub New(topic As UserGuideTopic, languageCode As String)
            Me.Topic = topic
            _languageCode = languageCode
        End Sub
        Public Overrides Function ToString() As String
            Return Topic.Title(_languageCode)
        End Function
    End Class

    Public Sub New()
        BackColor = Color.FromArgb(9, 13, 24)
        ForeColor = Color.FromArgb(222, 233, 250)
        Font = New Font("Segoe UI", 10.0F)
        Dim layout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 5, .Padding = New Padding(6)}
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 145))
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 39))
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 39))
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 39))
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 30))
        Controls.Add(layout)
        layout.Controls.Add(New Label With {.Text = "Language / Idioma / Wika", .Dock = DockStyle.Fill,
                                            .TextAlign = ContentAlignment.MiddleLeft}, 0, 0)
        _language = New ComboBox With {.Name = "GuideLanguage", .Dock = DockStyle.Fill, .DropDownStyle = ComboBoxStyle.DropDownList}
        For Each language In UserGuideContent.Languages
            _language.Items.Add(language)
        Next
        layout.Controls.Add(_language, 1, 0)
        layout.Controls.Add(New Label With {.Text = "Topic / Tema / Paksa", .Dock = DockStyle.Fill,
                                            .TextAlign = ContentAlignment.MiddleLeft}, 0, 1)
        _topic = New ComboBox With {.Name = "GuideTopic", .Dock = DockStyle.Fill, .DropDownStyle = ComboBoxStyle.DropDownList,
                                   .DropDownWidth = 600, .IntegralHeight = False, .MaxDropDownItems = 18}
        layout.Controls.Add(_topic, 1, 1)
        layout.Controls.Add(New Label With {.Text = "Find / Buscar / Hanapin", .Dock = DockStyle.Fill,
                                            .TextAlign = ContentAlignment.MiddleLeft}, 0, 2)
        Dim searchRow As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .Margin = New Padding(0)}
        searchRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        searchRow.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 130))
        _search = New TextBox With {.Name = "GuideSearch", .Dock = DockStyle.Fill}
        Dim find As New Button With {.Name = "GuideFindNext", .Text = "Find next / Buscar", .Dock = DockStyle.Fill,
                                     .BackColor = Color.FromArgb(20, 29, 52), .ForeColor = ForeColor}
        searchRow.Controls.Add(_search, 0, 0)
        searchRow.Controls.Add(find, 1, 0)
        layout.Controls.Add(searchRow, 1, 2)
        _body = New RichTextBox With {.Name = "GuideBody", .Dock = DockStyle.Fill, .ReadOnly = True,
                                      .WordWrap = True, .DetectUrls = False, .ScrollBars = RichTextBoxScrollBars.Vertical,
                                      .BackColor = Color.FromArgb(15, 21, 38), .ForeColor = ForeColor,
                                      .Font = New Font("Segoe UI", 11.0F), .BorderStyle = BorderStyle.FixedSingle,
                                      .AccessibleName = "Feature instructions", .HideSelection = False}
        layout.Controls.Add(_body, 0, 3)
        layout.SetColumnSpan(_body, 2)
        _findStatus = New Label With {.Name = "GuideFindStatus", .Dock = DockStyle.Fill, .AutoEllipsis = True,
                                      .TextAlign = ContentAlignment.MiddleLeft}
        layout.Controls.Add(_findStatus, 0, 4)
        layout.SetColumnSpan(_findStatus, 2)
        AddHandler _language.SelectedIndexChanged, Sub() RefreshTopicChoices()
        AddHandler _topic.SelectedIndexChanged, Sub() RefreshText()
        AddHandler find.Click, Sub() FindNext()
        AddHandler _search.KeyDown, Sub(sender, args)
                                       If args.KeyCode <> Keys.Enter Then Return
                                       args.SuppressKeyPress = True
                                       FindNext()
                                   End Sub
        _language.SelectedIndex = 0
    End Sub

    Public ReadOnly Property SelectedTopicKey As String
        Get
            Return If(TryCast(_topic.SelectedItem, TopicChoice)?.Topic.Key, "home")
        End Get
    End Property

    <System.ComponentModel.Browsable(False), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property SelectedLanguageCode As String
        Get
            Return If(TryCast(_language.SelectedItem, UserGuideLanguage)?.Code, "en")
        End Get
        Set(value As String)
            Dim code = If(value, "en").ToLowerInvariant()
            If code = "fil" Then code = "tl"
            For index = 0 To _language.Items.Count - 1
                If DirectCast(_language.Items(index), UserGuideLanguage).Code = code Then
                    _language.SelectedIndex = index
                    Return
                End If
            Next
            _language.SelectedIndex = 0
        End Set
    End Property

    Public ReadOnly Property GuideText As String
        Get
            Return _body.Text
        End Get
    End Property

    Public Sub SelectTopic(topicKey As String)
        For index = 0 To _topic.Items.Count - 1
            If String.Equals(DirectCast(_topic.Items(index), TopicChoice).Topic.Key, topicKey, StringComparison.OrdinalIgnoreCase) Then
                _topic.SelectedIndex = index
                Return
            End If
        Next
        If _topic.Items.Count > 0 Then _topic.SelectedIndex = 0
    End Sub

    Private Sub RefreshTopicChoices()
        Dim key = SelectedTopicKey
        _populating = True
        Try
            _topic.Items.Clear()
            For Each topic In UserGuideContent.Topics
                _topic.Items.Add(New TopicChoice(topic, SelectedLanguageCode))
            Next
            SelectTopic(key)
        Finally
            _populating = False
        End Try
        RefreshText()
    End Sub

    Private Sub RefreshText()
        If _populating Then Return
        _body.Text = UserGuideContent.GetText(SelectedTopicKey, SelectedLanguageCode)
        _body.SelectionStart = 0
        _body.SelectionLength = 0
        _body.ScrollToCaret()
        _findStatus.Text = If(SelectedLanguageCode = "es", "Los nombres de controles permanecen como aparecen en la aplicación.",
                             If(SelectedLanguageCode = "tl", "Pareho sa app ang mga pangalan ng controls para madaling sundan.",
                                "Control names match the application so you can follow each step."))
    End Sub

    Private Sub FindNext()
        Dim term = _search.Text.Trim()
        If term.Length = 0 Then Return
        Dim start = Math.Min(_body.TextLength, _body.SelectionStart + _body.SelectionLength)
        Dim match = _body.Find(term, start, RichTextBoxFinds.None)
        If match < 0 AndAlso start > 0 Then match = _body.Find(term, 0, RichTextBoxFinds.None)
        If match >= 0 Then
            _body.Select(match, term.Length)
            _body.ScrollToCaret()
            _body.Focus()
            _findStatus.Text = If(SelectedLanguageCode = "es", "Coincidencia en esta guía.", If(SelectedLanguageCode = "tl", "May tugma sa gabay na ito.", "Match in this guide."))
        Else
            _findStatus.Text = If(SelectedLanguageCode = "es", "No aparece en esta guía. Elige otro tema.", If(SelectedLanguageCode = "tl", "Walang tugma sa gabay na ito. Pumili ng ibang paksa.", "Not found in this guide. Choose another topic."))
        End If
    End Sub
End Class
