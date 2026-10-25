' Localized, passive instructions only. Navigation and pictures are supplied by the
' walkthrough UI; no step captures a window, sends input or starts a workflow.
Public NotInheritable Class SetupWalkthroughStep
    Public ReadOnly Property Key As String
    Public ReadOnly Property TopicKey As String
    Public ReadOnly Property TargetCaption As String
    Public ReadOnly Property TargetControlName As String
    Public ReadOnly Property WorkflowKind As String
    Private ReadOnly _titles As String()
    Private ReadOnly _bodies As String()
    Private ReadOnly _actions As String()

    Public Sub New(key As String, topicKey As String, targetCaption As String, targetControlName As String, workflowKind As String,
                   englishTitle As String, spanishTitle As String, tagalogTitle As String,
                   englishBody As String, spanishBody As String, tagalogBody As String,
                   englishAction As String, spanishAction As String, tagalogAction As String)
        If String.IsNullOrWhiteSpace(key) OrElse String.IsNullOrWhiteSpace(topicKey) Then Throw New ArgumentException("A walkthrough step needs a key and help topic.")
        If workflowKind <> "" AndAlso workflowKind <> "raffle" AndAlso workflowKind <> "bet" Then Throw New ArgumentException("Unknown walkthrough workflow.")
        Me.Key = key
        Me.TopicKey = topicKey
        Me.TargetCaption = If(targetCaption, "")
        Me.TargetControlName = If(targetControlName, "")
        Me.WorkflowKind = workflowKind
        _titles = {englishTitle, spanishTitle, tagalogTitle}
        _bodies = {englishBody, spanishBody, tagalogBody}
        _actions = {englishAction, spanishAction, tagalogAction}
        If _titles.Concat(_bodies).Concat(_actions).Any(Function(value) String.IsNullOrWhiteSpace(value)) Then Throw New ArgumentException("Every walkthrough step needs all three translations.")
    End Sub

    Public Function Title(languageCode As String) As String
        Return _titles(LanguageIndex(languageCode))
    End Function

    Public Function Body(languageCode As String) As String
        Return _bodies(LanguageIndex(languageCode))
    End Function

    Public Function NextAction(languageCode As String) As String
        Return _actions(LanguageIndex(languageCode))
    End Function

    Private Shared Function LanguageIndex(languageCode As String) As Integer
        Select Case If(languageCode, "").ToLowerInvariant()
            Case "es" : Return 1
            Case "tl", "fil" : Return 2
            Case Else : Return 0
        End Select
    End Function
End Class

Public NotInheritable Class SetupWalkthroughContent
    Public Shared ReadOnly Property Languages As IReadOnlyList(Of UserGuideLanguage) = UserGuideContent.Languages
    Public Shared ReadOnly Property Steps As IReadOnlyList(Of SetupWalkthroughStep) = Array.AsReadOnly(BuildSteps())

    Private Sub New()
    End Sub

    Private Shared Function Item(key As String, topic As String, target As String,
                                 enTitle As String, esTitle As String, tlTitle As String,
                                 enBody As String, esBody As String, tlBody As String,
                                 enAction As String, esAction As String, tlAction As String,
                                 Optional workflow As String = "", Optional controlName As String = "") As SetupWalkthroughStep
        If controlName.Length = 0 Then controlName = TargetField(key)
        Return New SetupWalkthroughStep(key, topic, target, controlName, workflow,
                                        enTitle, esTitle, tlTitle, enBody, esBody, tlBody, enAction, esAction, tlAction)
    End Function

    ' These are actual Form1 Control fields, not method or local-variable names.
    ' Root navigation verifies that the field belongs to the selected topic page.
    Private Shared Function TargetField(key As String) As String
        Select Case key
            Case "select-game" : Return "lstProcessWindows"
            Case "profiles", "final-save" : Return "btnProfiles"
            Case "vision-health", "vision-target", "vision-messages", "vision-special-regions" : Return "dgvRegions"
            Case "combat-actions", "autopot-thresholds", "autopot-maxhp" : Return "dgvCombat"
            Case "save-and-stop" : Return "btnStopBot"
            Case "combat-filters" : Return "lstMonsterFilter"
            Case "combat-chat" : Return "btnPartyAsk"
            Case "direct-kp" : Return "_directKpButton"
            Case "legacy-lite" : Return "_directKpButton"
            Case "notification-provider" : Return "cboNotificationProvider"
            Case "notification-test" : Return "txtNtfyTopic"
            Case "death-resurrect" : Return "btnResurrectAutoAccept"
            Case "auto-relaunch" : Return "chkAutoRelaunchGame"
            Case "support-modes" : Return "chkFullSupportEnabled"
            Case "support-party" : Return "dgvFullSupportMembers"
            Case "support-resurrection" : Return "chkFullSupportPartyResurrectEnabled"
            Case "loot-scanner" : Return "btnLootScanner"
            Case "loot-input" : Return "btnLootGridOverlay"
            Case "loot-after-kill" : Return "btnLootAfterKill"
            Case "leveling-recommended" : Return "btnLevelingRecommendedSetup"
            Case "leveling-pauses" : Return "chkLevelingStopOnLowExp"
            Case "leveling-travel" : Return "chkNavigationEnabled"
            Case "anchor-position" : Return "btnHoldPlaceUseCurrent"
            Case "anchor-tuning" : Return "cboHoldPlaceRestrictiveness"
            Case "buff-icons" : Return "dgvBuffWatch"
            Case "buff-self-target" : Return "chkBuffWatchSelfClickEnabled"
            Case "quiz-database" : Return "chkQuizDatabaseRandomMode"
            Case "quiz-model" : Return "cboQuizModel"
            Case "quiz-phone-notices" : Return "chkQuizNoticesEnabled"
            Case "resu-service" : Return "_resuCastKey"
            Case "resu-payments" : Return "_resuMinimumPayment"
            Case "trade-analysis" : Return "_tradeSource"
            Case "trade-whispers" : Return "_tradeStart"
            Case "extras-keywords" : Return "_keywordAlertsEnabled"
            Case "extras-tools" : Return "_extrasZoomPreset"
            Case "extras-mod-browser-download" : Return "_extrasModBrowserDownload"
            Case "extras-mod-browser-open" : Return "_extrasModBrowserOpen"
            Case "background-recovery" : Return "btnBackgroundMode"
            Case "diagnostics" : Return "txtDiagnostics"
            Case "updates" : Return "chkUpdateCheckAtStartup"
            Case "ready-manual-start" : Return "btnAttack"
            Case Else : Return ""
        End Select
    End Function

    Private Shared Function BuildSteps() As SetupWalkthroughStep()
        Return {
            Item("startup-held", "home", "Home",
                 "Welcome: set up before starting", "Bienvenido: configura antes de iniciar", "Maligayang pagdating: mag-setup muna",
                 "Automatic startup is held for this first-run launch. Pictures identify settings without pressing them. Open setting and Detailed help minimize the guide; return with Setup Walkthrough or its taskbar window to keep your place. Choose English, Español or Tagalog and use Next after checking a step; optional features can stay OFF.",
                 "El inicio automático queda detenido en esta primera sesión. Las imágenes señalan ajustes sin pulsarlos. Open setting y Detailed help minimizan la guía; vuelve con Setup Walkthrough o su ventana de la barra de tareas conservando el lugar. Elige idioma y usa Next tras revisar; lo opcional puede quedar OFF.",
                 "Nakahinto ang automatic startup para sa unang launch na ito. Itinuturo ng pictures ang settings nang hindi pinipindot. Minimize ang guide sa Open setting/Detailed help; bumalik sa Setup Walkthrough o taskbar window nang nasa dating step. Pumili ng wika at Next matapos suriin; puwedeng OFF ang optional features.",
                 "Choose a language, then press Next.", "Elige idioma y pulsa Next.", "Pumili ng wika, saka pindutin ang Next."),
            Item("select-game", "vision", "Process List",
                 "Select the correct game", "Selecciona el juego correcto", "Piliin ang tamang laro",
                 "In Vision's Process List, choose the Full game window for the intended character. Restore the game if minimized. A selected process is not proof of a valid capture; the next steps check the image. If no game appears, open it first and refresh the process list.",
                 "En Process List de Vision elige la ventana Full del personaje correcto. Restaura el juego si está minimizado. Un proceso seleccionado no demuestra captura válida; los próximos pasos revisan la imagen. Si no aparece, abre el juego y actualiza la lista.",
                 "Sa Process List ng Vision, piliin ang Full window ng tamang karakter. I-restore kung minimized. Hindi patunay ng valid capture ang napiling process; susuriin ang larawan sa susunod. Kung wala, buksan muna ang game at i-refresh ang list.",
                 "Select the intended Full game process; do not start combat yet.", "Elige el proceso Full deseado; todavía no inicies combate.", "Piliin ang tamang Full process; huwag munang simulan ang combat."),
            Item("profiles", "combat", "Profiles",
                 "Understand saved profiles", "Comprende los perfiles guardados", "Unawain ang saved profiles",
                 "Profiles stores a named copy of settings for a character or layout. Loading a profile can replace many settings, so inspect its switches and regions afterward. Save a new name before major experiments. Quiz API keys are kept separately and are never shared with a profile.",
                 "Profiles guarda una copia con nombre para un personaje o diseño. Cargar un perfil puede sustituir muchos ajustes; revisa después interruptores y regiones. Guarda un nombre nuevo antes de cambios importantes. Las claves API de Quiz se guardan aparte y nunca se comparten en perfiles.",
                 "Nag-iimbak ang Profiles ng pinangalanang settings para sa karakter o layout. Maraming settings ang puwedeng mapalitan sa pag-load kaya suriin ang toggles at regions pagkatapos. Gumamit ng bagong pangalan bago malalaking pagbabago. Hiwalay ang Quiz API keys at hindi kasama sa shared profile.",
                 "Open Profiles only if you need an existing setup; otherwise continue.", "Abre Profiles solo si necesitas una configuración existente; si no, continúa.", "Buksan lang ang Profiles kung may dati kang setup; kung wala, magpatuloy."),
            Item("vision-snapshot", "vision", "Capture Snapshot",
                 "Check the captured character", "Comprueba el personaje capturado", "Suriin ang nakuhang karakter",
                 "Open Vision and use Capture Snapshot yourself. Check that the image belongs to the selected character and is current. If the game cannot be detected or captured while Background mode is ON, turn it OFF in Combat Full, restore/reselect the game and retry. A blank or stale image must be fixed before setting regions.",
                 "Abre Vision y pulsa tú Capture Snapshot. Comprueba que la imagen sea actual y del personaje elegido. Si no detecta o captura con Background mode ON, ponlo OFF en Combat Full, restaura/selecciona el juego y reintenta. Corrige una imagen vacía o antigua antes de definir regiones.",
                 "Buksan ang Vision at ikaw mismo ang gumamit ng Capture Snapshot. Tiyaking bago at tamang karakter ang larawan. Kung hindi makita o ma-capture habang Background mode ON, gawing OFF sa Combat Full, i-restore/piliin ang game at subukan muli. Ayusin muna ang blanko o lumang larawan bago magtakda ng regions.",
                 "Capture and inspect the game image; continue only when it is correct.", "Captura y revisa el juego; continúa solo si es correcto.", "Kumuha at suriin ang larawan; magpatuloy kapag tama na."),
            Item("vision-health", "vision", "hp_bar",
                 "Fit the HP and MP regions", "Ajusta las regiones HP y MP", "Itugma ang HP at MP regions",
                 "In Vision, fit hp_bar and mp_bar to the actual colored fills. Exclude portraits, labels and neighboring bars. Check the preview reads plausible values. Recalibrate after changing the game client size, resolution, Windows scaling or UI layout.",
                 "En Vision ajusta hp_bar y mp_bar al relleno de color real. Excluye retratos, etiquetas y barras vecinas. Comprueba valores razonables en la vista. Recalibra al cambiar tamaño del cliente, resolución, escala de Windows o diseño del juego.",
                 "Sa Vision, isakto ang hp_bar at mp_bar sa aktuwal na colored fill. Huwag isama ang portrait, labels at katabing bars. Tiyaking kapani-paniwala ang nababasang values. Mag-calibrate muli kapag nagbago ang client size, resolution, Windows scaling o game layout.",
                 "Inspect both bar rectangles and their readings before continuing.", "Revisa ambos rectángulos y sus lecturas antes de continuar.", "Suriin ang parehong rectangles at readings bago magpatuloy."),
            Item("vision-target", "vision", "mob_name_rect",
                 "Fit target recognition", "Ajusta el reconocimiento del objetivo", "Itugma ang target recognition",
                 "Set mob_name_rect around the target name, mob_hp_rect around its HP bar and mob_life_rect around life numbers. Use a visible target to inspect the crops. Wrong text can break filters or retargeting; wrong HP can make the bot wait. Keep chat and unrelated UI out of each crop.",
                 "Ajusta mob_name_rect al nombre, mob_hp_rect a la barra HP y mob_life_rect a los números de vida del objetivo. Revisa con un objetivo visible. Texto erróneo afecta filtros y cambio de objetivo; HP incorrecto puede provocar espera. Excluye chat y controles ajenos.",
                 "Itakda ang mob_name_rect sa pangalan, mob_hp_rect sa HP bar at mob_life_rect sa life numbers ng target. Suriin habang may nakikitang target. Nakakasira ng filters/retarget ang maling text at puwedeng maghintay dahil sa maling HP. Huwag isama ang chat o ibang UI.",
                 "Check target crops with a real visible target; leave combat stopped.", "Revisa con un objetivo visible; deja el combate detenido.", "Suriin gamit ang totoong target; panatilihing stopped ang combat."),
            Item("combat-actions", "combat", "Combat Full",
                 "Enter your actual skill keys", "Introduce tus teclas reales", "Ilagay ang totoong skill keys",
                 "In Combat Full, enable only actions you intend to use. Match each row's key and Role to the actual game binding, then check priority and cooldown. A heal or mana row must have the correct role, not just a familiar name. Leave uncertain rows disabled until tested manually in the game.",
                 "En Combat Full activa solo acciones necesarias. Asigna tecla y Role de cada fila según el juego y revisa prioridad y enfriamiento. Una fila de curación o mana necesita el rol correcto, no solo un nombre. Deja filas dudosas desactivadas hasta probarlas manualmente.",
                 "Sa Combat Full, i-enable lamang ang gustong actions. Itugma ang key at Role sa tunay na game binding at suriin ang priority/cooldown. Dapat tamang role ang heal o mana row, hindi pangalan lang. Iwanang disabled ang hindi tiyak hanggang mano-manong masubukan sa game.",
                 "Set keys and roles, then finish editing the cell; do not press Attack yet.", "Define teclas y roles y termina la celda; aún no pulses Attack.", "Itakda ang keys/roles at tapusin ang cell edit; huwag munang pindutin ang Attack."),
            Item("save-and-stop", "combat", "Stop Bot",
                 "Save and learn the stop controls", "Guarda y aprende a detener", "Mag-save at alamin ang paghinto",
                 "Finish the current grid cell, then use Save Settings. F12 or Stop Bot stops gameplay and cancels pending automatic startup. Changing tabs does not stop the bot, and Ctrl+Shift can pause/resume when the game or panel is focused. This guide will not start combat when you finish.",
                 "Termina la celda actual y usa Save Settings. F12 o Stop Bot detiene acciones y cancela el inicio automático pendiente. Cambiar de pestaña no detiene el bot; Ctrl+Shift pausa/reanuda con juego o panel enfocado. Esta guía no iniciará combate al terminar.",
                 "Tapusin ang current grid cell at gamitin ang Save Settings. F12 o Stop Bot ang panghinto sa gameplay at pending automatic startup. Hindi hihinto sa paglipat ng tab; Ctrl+Shift ang pause/resume kapag focused ang game o panel. Hindi sisimulan ng gabay ang combat kapag natapos.",
                 "Save Settings, locate Stop Bot, and remember F12 before optional features.", "Guarda, localiza Stop Bot y recuerda F12 antes de las funciones opcionales.", "Mag-Save Settings, hanapin ang Stop Bot at tandaan ang F12 bago optional features."),
            Item("combat-filters", "combat", "Monster",
                 "Optional: target filters", "Opcional: filtros de objetivos", "Opsyonal: target filters",
                 "Review monster allow/block lists and minimum target conditions. Names must match Vision's reading; a typo can exclude every target. Leave restrictions off until basic targeting works.",
                 "Revisa listas permitidas/bloqueadas y condiciones mínimas. Los nombres deben coincidir con Vision; un error puede excluir todos los objetivos. Deja restricciones apagadas hasta que funcione lo básico.",
                 "Suriin ang monster allow/block lists at minimum conditions. Dapat tugma sa Vision ang names; puwedeng walang target dahil sa typo. I-OFF muna ang restrictions hanggang gumana ang basic targeting.",
                 "Check intended filters, or leave optional restrictions off.", "Revisa filtros o deja restricciones opcionales apagadas.", "Suriin ang filters o iwanang OFF ang optional restrictions."),
            Item("combat-chat", "combat", "Ask For Party",
                 "Optional: repeated chat", "Opcional: mensajes repetidos", "Opsyonal: paulit-ulit na chat",
                 "Ask For Party has its own text and interval. Multiple phrases are comma-separated and add /all automatically. Enabling sends real game chat; review the message and close unfinished chat before resuming skill keys.",
                 "Ask For Party tiene texto e intervalo propios. Las frases se separan con comas y añaden /all automáticamente. Activarlo envía chat real; revisa el mensaje y cierra borradores antes de reanudar habilidades.",
                 "May sariling text at interval ang Ask For Party. Comma-separated ang phrases at may automatic /all. Totoong game chat ang ipapadala; suriin ang mensahe at isara ang draft bago mag-resume ng skills.",
                 "Inspect messages; keep them OFF unless you want repeated chat.", "Revisa mensajes; deja OFF si no deseas chat repetido.", "Suriin ang messages; i-OFF kung ayaw ng repeated chat."),
            Item("direct-kp", "combat", "LITE Direct KP",
                 "Optional: LITE Direct KP", "Opcional: LITE Direct KP", "Opsyonal: LITE Direct KP",
                 "Use LITE Direct KP inside Combat Full for lightweight key pressing. It bypasses normal target recognition and exclusions. Recovery still requires Full HP/MP regions and correct action rows; keep it OFF for ordinary Full targeting.",
                 "Usa LITE Direct KP en Combat Full para pulsaciones ligeras. Omite reconocimiento y exclusiones normales. La recuperación necesita regiones HP/MP y filas Full correctas; déjalo OFF para objetivos normales.",
                 "Gamitin ang LITE Direct KP sa Combat Full para sa lightweight keys. Nilalampasan nito ang normal target recognition/exclusions. Kailangan pa rin ng Full HP/MP regions at rows; i-OFF para sa normal targeting.",
                 "Choose whether Direct KP suits your setup; leave OFF when unsure.", "Decide si necesitas Direct KP; déjalo OFF si dudas.", "Piliin kung kailangan ang Direct KP; i-OFF kung hindi tiyak."),
            Item("legacy-lite", "lite", "LITE Direct KP",
                 "Check Direct KP recovery and buffs", "Revisa recuperación y buffs en Direct KP", "Suriin ang recovery at buffs sa Direct KP",
                 "LITE Direct KP is configured inside Combat Full. It uses Full's heal/mana action rows and Vision HP/MP regions. Buff Watch also needs its own icons, recast keys and buff_area_rect; verify those settings before starting.",
                 "LITE Direct KP se configura dentro de Combat Full. Usa filas heal/mana de Full y regiones HP/MP de Vision. Buff Watch también necesita iconos, teclas y buff_area_rect propios; revisa estos ajustes antes de iniciar.",
                 "Sa Combat Full kino-configure ang LITE Direct KP. Ginagamit nito ang Full heal/mana rows at Vision HP/MP regions. Kailangan din ng Buff Watch ang sariling icons, recast keys at buff_area_rect; suriin bago magsimula.",
                 "Check Full recovery rows and Buff Watch, or continue with Direct KP OFF.", "Revisa recuperación Full y Buff Watch, o continúa con Direct KP OFF.", "Suriin ang Full recovery at Buff Watch, o magpatuloy na Direct KP OFF."),
            Item("autopot-thresholds", "combat", "heal",
                 "Set recovery thresholds", "Define umbrales de recuperación", "Itakda ang recovery thresholds",
                 "In Combat Full, set the recovery rows' Role to heal or mana and choose their Trigger% and cooldown. Enable only the intended real potion keys. Vision's HP/MP readings must be correct; a threshold cannot fix a bad bar crop.",
                 "En Combat Full asigna Role heal o mana a filas de recuperación y define Trigger% y enfriamiento. Activa solo teclas reales deseadas. Vision debe leer bien HP/MP; un umbral no corrige recortes erróneos.",
                 "Sa Combat Full, itakda ang recovery Role sa heal o mana at piliin ang Trigger%/cooldown. I-enable lang ang tamang potion keys. Dapat tama ang Vision HP/MP; hindi naaayos ng threshold ang maling crop.",
                 "Set thresholds and inspect enabled recovery rows.", "Define umbrales y revisa filas activas.", "Itakda ang thresholds at suriin ang enabled recovery rows."),
            Item("autopot-maxhp", "combat", "high_max_hp",
                 "Optional: extra recovery actions", "Opcional: recuperación adicional", "Opsyonal: dagdag na recovery actions",
                 "Check max-health/high-max-HP separately from ordinary healing and mana. Each needs its actual key, Role, conditions and cooldown. Leave unused or uncertain rows disabled; a threshold cannot fix a wrong binding.",
                 "Revisa max-health/high-max-HP aparte de curación y mana. Necesita tecla real, Role, condiciones y enfriamiento. Deja filas no usadas o dudosas desactivadas; un umbral no corrige teclas erróneas.",
                 "Hiwalay na suriin ang max-health/high-max-HP sa normal heal/mana. Kailangan ng totoong key, Role, conditions at cooldown. I-disable ang hindi gamit o hindi tiyak; hindi inaayos ng threshold ang maling binding.",
                 "Verify extra recovery bindings or keep them disabled.", "Comprueba teclas adicionales o déjalas desactivadas.", "Tiyakin ang dagdag na bindings o iwanang disabled."),
            Item("notification-provider", "autopot", "Notification Provider",
                 "Choose phone notification delivery", "Elige cómo enviar avisos", "Piliin ang notification delivery",
                 "Select ntfy or Discord in Notification Provider. ntfy needs a topic; Discord needs a webhook URL. Global, Items and Stats destinations have different uses; enter your own destinations and keep secrets out of screenshots.",
                 "Elige ntfy o Discord en Notification Provider. ntfy necesita tema; Discord una URL webhook. Global, Items y Stats tienen usos distintos; pon destinos propios y oculta secretos en capturas.",
                 "Piliin ang ntfy o Discord sa Notification Provider. Topic ang ntfy; webhook URL ang Discord. Magkaiba ang Global, Items at Stats; gamitin ang sariling destinations at huwag isama ang secrets sa screenshots.",
                 "Choose a provider and fill only the destinations you need.", "Elige proveedor y completa solo destinos necesarios.", "Pumili ng provider at ilagay lang ang kailangang destinations."),
            Item("notification-test", "autopot", "ntfy Channel (Global)",
                 "Verify phone subscription and intervals", "Verifica suscripción e intervalos", "Tiyakin ang phone subscription at intervals",
                 "Subscribe in ntfy on your phone to the exact Global topic. Items, Stats and On-Demand Request have separate fields, and Stats Interval 0 disables periodic stats. Extras' Test notification sends a REAL message to its separate keyword topic, so it does not verify this Global field.",
                 "Suscríbete en ntfy al tema Global exacto. Items, Stats y On-Demand Request tienen campos separados; Stats Interval 0 desactiva estadísticas. Test notification de Extras envía un mensaje REAL a su tema separado, no verifica este campo Global.",
                 "Mag-subscribe sa eksaktong ntfy Global topic sa phone. Hiwalay ang Items, Stats at On-Demand Request at OFF ang periodic stats sa Stats Interval 0. Totoong message sa sariling topic ang Test notification ng Extras; hindi nito tine-test ang Global field.",
                 "Match the Global topic to your phone; leave unwanted stats at interval 0.", "Iguala el tema Global al teléfono y deja intervalo 0 si no deseas estadísticas.", "Itugma ang Global topic sa phone at interval 0 kung ayaw ng stats."),
            Item("death-resurrect", "autopot", "Auto Resurrect",
                 "Optional: death and resurrection", "Opcional: muerte y resurrección", "Opsyonal: death at resurrection",
                 "The death alarm and Auto Resurrect are separate. Automatic resurrection needs its enabled toggle and a calibrated OK point. Inspect the overlay with the correct dialog; keep it OFF until that click is verified.",
                 "La alarma de muerte y Auto Resurrect son distintos. La resurrección automática necesita su interruptor y punto OK calibrado. Revisa la superposición con el diálogo correcto; déjala OFF hasta verificar el clic.",
                 "Hiwalay ang death alarm at Auto Resurrect. Kailangan ng enabled toggle at calibrated OK point ang automatic resurrection. Suriin ang overlay sa tamang dialog; i-OFF hanggang matiyak ang click.",
                 "Inspect the point, or leave automatic resurrection OFF.", "Revisa el punto o deja resurrección automática OFF.", "Suriin ang point o iwanang OFF ang automatic resurrection."),
            Item("auto-relaunch", "autopot", "Auto Relaunch",
                 "Optional: reopen the game", "Opcional: volver a abrir el juego", "Opsyonal: buksan muli ang game",
                 "Auto Relaunch needs the correct game EXE, delay and login-click sequence. Inspect each enabled point and description. Test Launch REALLY opens the game; skip it unless you want that action, and keep the feature OFF if unused.",
                 "Auto Relaunch necesita EXE correcto, demora y secuencia de acceso. Revisa cada punto activo y descripción. Test Launch abre REALMENTE el juego; omítelo si no deseas esa acción y deja OFF lo no usado.",
                 "Kailangan ng Auto Relaunch ang tamang EXE, delay at login clicks. Suriin ang bawat enabled point at description. Talagang binubuksan ng Test Launch ang game; laktawan kung ayaw nito at i-OFF kung hindi ginagamit.",
                 "Review relaunch steps if wanted; otherwise keep OFF.", "Revisa los pasos si los necesitas; si no, deja OFF.", "Suriin ang relaunch kung kailangan; kung hindi, i-OFF."),
            Item("vision-messages", "vision", "unreachable_text_rect",
                 "Fit game message recognition", "Ajusta la lectura de mensajes", "Itugma ang game message reading",
                 "Unreachable Text Rect reads messages for unreachable/repair detection and Extras keyword alerts. Cover the actual announcements and exclude unrelated player chat where possible. Text outside the crop cannot trigger, even with the right keyword.",
                 "Unreachable Text Rect lee mensajes para inaccesibles/reparación y alertas Extras. Cubre anuncios reales y excluye chat ajeno cuando puedas. Un texto fuera del recorte no activa aunque la palabra sea correcta.",
                 "Binabasa ng Unreachable Text Rect ang unreachable/repair messages at Extras keyword alerts. Isakop ang totoong announcements at iwasang isama ang player chat. Hindi makaka-trigger ang text sa labas ng crop kahit tamang keyword.",
                 "Inspect this crop before configuring keyword alerts later.", "Revisa esta región antes de configurar alertas después.", "Suriin ang crop bago i-setup ang keyword alerts mamaya."),
            Item("vision-special-regions", "vision", "buff_area_rect",
                 "Optional: specialized Vision regions", "Opcional: regiones Vision específicas", "Opsyonal: espesyal na Vision regions",
                 "Buff Watch, party support and map travel use additional regions. Calibrate only the features you need with their actual UI visible. A region name alone does not enable the feature; later chapters check icons, party members and coordinates.",
                 "Buff Watch, soporte y viaje usan regiones adicionales. Calibra solo lo necesario con su interfaz real visible. Un nombre de región no activa una función; los próximos capítulos revisan iconos, miembros y coordenadas.",
                 "May dagdag na regions ang Buff Watch, party support at map travel. I-calibrate lang ang kailangan habang kita ang totoong UI. Hindi sapat ang region name; susunod ang icon, member at coordinate checks.",
                 "Leave unused features OFF and continue to optional chapters.", "Deja OFF lo no usado y continúa a capítulos opcionales.", "I-OFF ang hindi ginagamit at magpatuloy sa optional chapters."),
            Item("support-modes", "support", "Full Support",
                 "Optional: Full Support", "Opcional: Full Support", "Opsyonal: Full Support",
                 "Full Support is labeled Vidya only. Choose the intended tank/member, healing, assist and self-survival modes separately. Each needs real skill keys and cooldowns; leave support OFF if you are not using it.",
                 "Full Support indica Vidya only. Elige por separado tanque/miembro, curación, assist y supervivencia propia. Cada modo necesita teclas y enfriamientos reales; deja soporte OFF si no lo usas.",
                 "May label na Vidya only ang Full Support. Hiwalay na piliin ang tank/member, healing, assist at self survival. Kailangan ng tunay na keys/cooldowns; i-OFF ang support kung hindi gamit.",
                 "Review the modes you need without enabling unconfigured ones.", "Revisa modos necesarios sin activar los no configurados.", "Suriin ang kailangang modes; huwag i-enable ang hindi configured."),
            Item("support-party", "support", "Calibrate party + HP bars",
                 "Map the actual party list", "Calibra la lista real del grupo", "I-map ang totoong party list",
                 "Show the real party list and use Calibrate party + HP bars. Fit each enabled member's HP bar and selection point, then inspect live states. Recalibrate if rows reorder, members change or the list moves.",
                 "Muestra el grupo real y usa Calibrate party + HP bars. Ajusta HP y punto de cada miembro activo y revisa estados. Recalibra si cambia el orden, los miembros o la posición.",
                 "Ipakita ang totoong party list at gamitin ang Calibrate party + HP bars. Itugma ang HP bar at click point ng enabled members at suriin ang live states. Mag-calibrate muli kapag nagbago ang order, members o puwesto.",
                 "Inspect member mapping; keep automated healing OFF until correct.", "Revisa miembros; deja curación automática OFF hasta corregirlos.", "Suriin ang member mapping; i-OFF ang auto healing hanggang tama."),
            Item("support-resurrection", "support", "Party resurrection",
                 "Optional: support resurrection and prompts", "Opcional: resurrección y avisos de grupo", "Opsyonal: party resurrection at prompts",
                 "Party resurrection uses calibrated dead rows, self-HP limits, attempts and backoff. Only while Assist is enabled can block it when Assist is OFF. Invite/ress auto-accept also needs readable prompt regions and correct points; Background mode blocks mouse selection.",
                 "La resurrección usa filas calibradas, HP propio, intentos y espera. Only while Assist is enabled puede bloquearla con Assist OFF. Aceptar invitaciones/resurrección necesita regiones y puntos correctos; Background bloquea selección con ratón.",
                 "Gumagamit ng calibrated dead rows, self HP, attempts at backoff ang party resurrection. Puwedeng hadlangan ng Only while Assist is enabled kapag Assist OFF. Kailangan din ng malinaw na prompts/points ang auto-accept; hinaharangan ng Background ang mouse selection.",
                 "Leave automatic support clicks OFF until all prompt/member points match.", "Deja clics de soporte OFF hasta comprobar puntos y miembros.", "I-OFF ang support clicks hanggang tugma ang prompts at member points."),
            Item("loot-scanner", "autoloot", "Auto Loot",
                 "Optional: scan loot names", "Opcional: detectar nombres de objetos", "Opsyonal: mag-scan ng loot names",
                 "Auto Loot's name scanner needs a readable loot area and the intended allowed item names. Inspect its crop with actual ground loot visible. Unreadable text or a wrong list can cause missed items; keep the scanner OFF until mapped.",
                 "El lector Auto Loot necesita área legible y nombres permitidos correctos. Revisa el recorte con objetos reales en el suelo. Texto ilegible o lista errónea pierde objetos; deja el lector OFF hasta calibrarlo.",
                 "Kailangan ng Auto Loot scanner ang malinaw na loot area at tamang allowed item names. Suriin ang crop habang may totoong loot sa lupa. Puwedeng may malampasan kapag malabo o mali ang list; i-OFF hanggang tama.",
                 "Inspect the loot crop and allow-list, or skip the scanner.", "Revisa región y lista o no uses el lector.", "Suriin ang loot crop/list o laktawan ang scanner."),
            Item("loot-input", "autoloot", "Auto Loot",
                 "Check loot click behavior", "Revisa clics de recogida", "Suriin ang loot click behavior",
                 "Check scan intervals, allowed names and click positions together. Background mode can prevent mouse-based loot, so test foreground behavior first yourself. A detected name is not proof the item was collected; inspect the game's result.",
                 "Revisa intervalos, nombres y posiciones de clic juntos. Background puede impedir recogida con ratón; comprueba primero al frente. Un nombre detectado no demuestra recogida; verifica el resultado del juego.",
                 "Sabay suriin ang scan intervals, allowed names at click positions. Puwedeng harangan ng Background ang mouse loot; ikaw ang mag-check muna sa foreground. Hindi patunay ng pickup ang detected name; tingnan ang aktuwal na resulta.",
                 "Keep mouse-based looting OFF if its positions are uncertain.", "Deja recogida con ratón OFF si los puntos son dudosos.", "I-OFF ang mouse looting kapag hindi tiyak ang points."),
            Item("loot-after-kill", "combat", "Loot After Kill",
                 "Optional: F after a kill", "Opcional: F después de una baja", "Opsyonal: F pagkatapos ng kill",
                 "Loot After Kill is a separate F-key action after a tracked target dies or disappears. It does not use the name scanner's allow-list. Direct KP lacks reliable normal kill tracking, so do not expect identical behavior there.",
                 "Loot After Kill es una acción F separada tras morir o desaparecer un objetivo seguido. No usa la lista del lector de nombres. Direct KP no sigue bajas normales de forma fiable; puede comportarse distinto.",
                 "Hiwalay na F-key action ang Loot After Kill kapag namatay/nawala ang tracked target. Hindi nito gamit ang scanner allow-list. Walang maaasahang normal kill tracking ang Direct KP kaya huwag asahan ang kaparehong behavior.",
                 "Enable only if you want this separate F-key action.", "Activa solo si quieres esta acción F independiente.", "I-enable lang kung gusto ang hiwalay na F-key action."),
            Item("leveling-recommended", "leveling", "Apply Recommended Leveling Setup",
                 "Optional: leveling defaults", "Opcional: ajustes de leveo", "Opsyonal: leveling defaults",
                 "First make ordinary combat and Vision work. Apply Recommended Leveling Setup changes settings rather than just displaying advice. Review the resulting controls and Only Attack These Mobs names before enabling the agent.",
                 "Primero comprueba combate y Vision. Apply Recommended Leveling Setup cambia ajustes, no solo muestra consejos. Revisa el resultado y nombres Only Attack These Mobs antes de activar el agente.",
                 "Unahin ang gumaganang combat at Vision. Binabago ng Apply Recommended Leveling Setup ang settings, hindi payo lang. Suriin ang resulta at Only Attack These Mobs names bago i-enable ang agent.",
                 "Apply recommendations only if wanted; inspect every resulting switch.", "Aplica solo si deseas esos cambios y revisa interruptores.", "I-apply lang kung gusto ang pagbabago at suriin ang toggles."),
            Item("leveling-pauses", "leveling", "Safety Pauses",
                 "Understand intentional leveling waits", "Comprende las esperas de leveo", "Unawain ang leveling waits",
                 "Safety Pauses may wait for low MP, no target, low EXP/hour or repeated unreachable text. EXP/hour needs readable prana_exp_rect and enough samples. Read the runtime reason before reducing limits; bad OCR is not fixed by disabling a pause.",
                 "Safety Pauses espera por MP bajo, sin objetivo, EXP/hora baja o texto inaccesible repetido. EXP/hora necesita prana_exp_rect legible y muestras. Lee el motivo antes de reducir límites; apagar pausas no corrige OCR.",
                 "Maaaring maghintay ang Safety Pauses sa low MP, no target, low EXP/hour o unreachable text. Kailangan ng malinaw na prana_exp_rect at samples ang rate. Basahin ang dahilan bago baguhin ang limits; hindi lunas sa OCR ang pag-off ng pause.",
                 "Review pause reasons and leave Leveling Agent OFF until combat is ready.", "Revisa motivos y deja Leveling Agent OFF hasta preparar combate.", "Suriin ang pause reasons at i-OFF muna ang Leveling Agent."),
            Item("leveling-travel", "leveling", "Map & Travel",
                 "Optional: record a travel route", "Opcional: grabar una ruta", "Opsyonal: mag-record ng ruta",
                 "Map & Travel needs calibrated map/X/Y regions, the map-open key and a route you record. Verify three-digit coordinate reads and inspect a short route first. It is not obstacle-aware navigation; Stop Bot/F12 before changing maps or moving manually.",
                 "Map & Travel necesita regiones mapa/X/Y, tecla del mapa y ruta grabada. Verifica coordenadas de tres dígitos y una ruta corta. No evita obstáculos; Stop Bot/F12 antes de cambiar mapa o moverte manualmente.",
                 "Kailangan ng Map & Travel ang map/X/Y regions, map key at recorded route. Tiyakin ang three-digit coordinates at maikling ruta muna. Hindi ito obstacle-aware; Stop Bot/F12 bago magpalit ng mapa o mano-manong gumalaw.",
                 "Keep route execution OFF until coordinates and route match this map.", "Deja ejecución OFF hasta comprobar coordenadas y ruta de este mapa.", "I-OFF ang route execution hanggang tugma ang coordinates at ruta."),
            Item("anchor-position", "maxrange", "Use Current",
                 "Optional: set a Max Range anchor", "Opcional: fijar ancla Max Range", "Opsyonal: magtakda ng Max Range anchor",
                 "Calibrate X/Y reading, then move the character to the desired anchor. Use Current copies game map coordinates, not screen pixels. Verify the live numbers and Anchor X/Y before enabling Max Range/Hold on Place.",
                 "Calibra X/Y y lleva el personaje al ancla deseada. Use Current copia coordenadas del mapa, no píxeles. Comprueba números y Anchor X/Y antes de activar Max Range/Hold on Place.",
                 "I-calibrate ang X/Y at dalhin ang karakter sa gustong anchor. Game coordinates, hindi screen pixels, ang Use Current. Tiyakin ang live numbers at Anchor X/Y bago i-enable ang Max Range/Hold on Place.",
                 "Set the intended anchor, or leave Max Range OFF.", "Define el ancla o deja Max Range OFF.", "Itakda ang anchor o iwanang OFF ang Max Range."),
            Item("anchor-tuning", "maxrange", "Restrictiveness",
                 "Tune anchor correction carefully", "Ajusta correcciones con cuidado", "Maingat na itakda ang anchor correction",
                 "Restrictiveness, Tolerance, Move Burst and Correction control allowed drift and movement pulses. Long bursts can overshoot; wrong OCR can teach wrong directions. Re-anchor after teleporting and avoid a travel route that intentionally conflicts with the anchor.",
                 "Restrictiveness, Tolerance, Move Burst y Correction controlan desvío y pulsos. Pulsos largos se pasan; OCR erróneo enseña direcciones incorrectas. Reancla tras teletransportarte y evita rutas que contradigan el ancla.",
                 "Kinokontrol ng Restrictiveness, Tolerance, Move Burst at Correction ang layo at pulses. Puwedeng lumampas sa mahabang burst o matuto ng maling direksiyon sa bad OCR. Mag-anchor muli pagkatapos ng teleport at iwasan ang salungat na travel route.",
                 "Inspect Show Overlay/Open OCR Crops before allowing corrections.", "Revisa Show Overlay/Open OCR Crops antes de permitir correcciones.", "Suriin ang Show Overlay/Open OCR Crops bago payagan ang corrections."),
            Item("buff-icons", "buffwatch", "Buff Watch",
                 "Optional: map missing buffs", "Opcional: detectar buffs ausentes", "Opsyonal: i-map ang missing buffs",
                 "Fit Vision's buff_area_rect around the actual buff icons. Give each enabled Buff Watch row the correct icon reference and recast key. A changed icon theme or wrong crop can cause repeated recasts; keep the row OFF until recognition matches.",
                 "Ajusta buff_area_rect de Vision a iconos reales. Cada fila activa necesita referencia de icono y tecla correctas. Otro tema o recorte erróneo puede repetir lanzamientos; deja la fila OFF hasta reconocer bien.",
                 "Isakto ang buff_area_rect ng Vision sa tunay na icons. Kailangan ng enabled row ang tamang icon reference at recast key. Puwedeng paulit-ulit na cast kapag mali ang tema/crop; i-OFF ang row hanggang tugma.",
                 "Inspect icon references and the buff-area preview.", "Revisa iconos y vista del área de buffs.", "Suriin ang icon references at buff-area preview."),
            Item("buff-self-target", "buffwatch", "Enable ` self-target before recast",
                 "Check buff targeting and timing", "Comprueba objetivo y tiempos de buffs", "Suriin ang buff targeting at timing",
                 "Self-targeting needs both the global Enable ` self-target before recast and the row's Self ` checkbox. It sends the backtick key, not a mouse click. Buff Watch works with Full/LITE Direct KP; recovery, chat, capture and cooldown checks can delay a recast.",
                 "El autoobjetivo necesita Enable ` self-target before recast global y Self ` en la fila. Envía la tecla acento grave, no clic. Funciona con Full/LITE Direct KP; recuperación, chat, captura y enfriamiento pueden retrasarlo.",
                 "Kailangan ang global Enable ` self-target before recast at Self ` ng row. Backtick key ito, hindi mouse click. Gumagana sa Full/LITE Direct KP pero maaaring maantala sa recovery, chat, capture at cooldown checks.",
                 "Verify the backtick binding and leave unwanted buff rows disabled.", "Comprueba la tecla y deja buffs no deseados desactivados.", "Tiyakin ang backtick binding at i-disable ang hindi gustong buffs."),
            Item("quiz-calibration", "quiz", "Calibrate Overlay",
                 "Optional: map Quiz answers", "Opcional: calibrar respuestas Quiz", "Opsyonal: i-map ang Quiz answers",
                 "Open a real quiz with Background mode OFF. Calibrate Overlay needs the full question/answer panel and answer area. Preview Mapping must point to every real answer button; recalibrate if size/layout changes and leave Quiz Solver OFF until correct.",
                 "Abre un quiz real con Background OFF. Calibrate Overlay necesita panel completo y área de respuestas. Preview Mapping debe señalar cada botón real; recalibra si cambia tamaño/diseño y deja Quiz Solver OFF hasta corregirlo.",
                 "Buksan ang totoong quiz na Background OFF. Kailangan ng Calibrate Overlay ang buong panel at answer area. Dapat tumuro ang Preview Mapping sa bawat tunay na button; mag-calibrate sa pagbabago at i-OFF ang solver hanggang tama.",
                 "Inspect Quiz calibration and Preview Mapping without answering.", "Revisa calibración y Preview Mapping sin responder.", "Suriin ang Quiz calibration at Preview Mapping nang walang sagot."),
            Item("quiz-database", "quiz", "Database + random (no API)",
                 "Understand local Quiz evidence", "Comprende la evidencia local Quiz", "Unawain ang local Quiz evidence",
                 "Quiz always searches the database first. Turn ON Database + random (no API), then enable Quiz Solver to answer without a key: unresolved questions get a random detected choice that may be wrong. ChatGPT and saved keys are not used in this mode. History labels random choices as guesses with 0% confidence; they never become verified facts. Leave the option OFF to use your own API key for ChatGPT.",
                 "Quiz siempre busca primero en la base. Activa Database + random (no API) y después Quiz Solver para responder sin clave: si no encuentra respuesta elige un botón al azar y puede fallar. No usa ChatGPT ni claves guardadas en este modo. El historial marca las conjeturas con confianza 0%; no se vuelven hechos verificados. Deja la opción OFF para usar ChatGPT con tu propia API key.",
                 "Laging database muna ang Quiz. I-ON ang Database + random (no API), saka Quiz Solver para walang key: random na detected choice ang sagot kapag unresolved at maaaring mali. Walang ChatGPT o saved key na ginagamit. Naka-label na guesses at 0% confidence ang random history; hindi verified facts. I-OFF ang option para sa ChatGPT gamit ang sariling API key.",
                 "Review local evidence and keep automatic solving OFF while learning.", "Revisa evidencia local y deja el solver OFF mientras aprendes.", "Suriin ang local evidence at i-OFF muna ang automatic solver."),
            Item("quiz-own-key", "quiz", "Set API Key",
                 "Optional: enter YOUR OWN Quiz key", "Opcional: introduce TU PROPIA clave", "Opsyonal: ilagay ang SARILI MONG Quiz key",
                 "For AI questions, Set API Key requires YOUR OWN key explicitly entered and saved here. Quiz never imports Windows, environment variables or another app's credentials. It is protected for your Windows user and excluded from profiles/releases; leave unset if you only want local answers.",
                 "Para IA, Set API Key exige TU PROPIA clave introducida y guardada aquí. Quiz nunca importa claves de Windows, variables de entorno u otras aplicaciones. Se protege para tu usuario y no va en perfiles/versiones; déjala vacía para respuestas locales.",
                 "Sa AI questions, kailangan ng Set API Key ang SARILI MONG key na tahasang ilalagay at ise-save dito. Walang import mula Windows, environment variables o ibang app. Protected ito sa Windows user at hindi kasama sa profiles/releases; puwedeng walang key para sa local answers.",
                 "Enter a key only if you own one; never paste secrets into other fields.", "Introduce solo una clave propia; no pegues secretos en otros campos.", "Ilagay lang ang sariling key; huwag mag-paste ng secrets sa ibang fields."),
            Item("quiz-model", "quiz", "Solve Now",
                 "Understand AI and manual Quiz attempts", "Comprende IA e intentos manuales", "Unawain ang AI at manual Quiz attempts",
                 "For ChatGPT, turn Database + random (no API) OFF and configure your own key, then choose a model. Solve Now and Quiz Solver can send quiz images/text and incur API/search charges in this mode. Missing evidence, model availability, timeout or unclear mapping means no answer click. Random mode disables the model selector and bypasses AI. The guide never presses Solve Now.",
                 "Para ChatGPT, pon Database + random (no API) OFF, guarda tu clave y elige modelo. Solve Now y Quiz Solver pueden enviar imágenes/texto y generar cargos API/búsqueda en este modo. Sin evidencia, disponibilidad del modelo o mapa claro no responde; tampoco tras tiempo agotado. El modo aleatorio desactiva el selector y omite IA. La guía nunca pulsa Solve Now.",
                 "Para sa ChatGPT, i-OFF ang Database + random (no API), i-save ang sariling key at pumili ng model. Puwedeng magpadala ng images/text at magkaroon ng API/search charges ang Solve Now at solver sa mode na ito. Walang click kung kulang ang evidence, unavailable model, timeout o maling mapping. Disabled ang model selector at walang AI sa random mode. Hindi pipindutin ng guide ang Solve Now.",
                 "Review model/costs; leave Quiz Solver OFF unless ready for real answers.", "Revisa modelo/costes; deja Quiz Solver OFF si no estás listo.", "Suriin ang model/costs; i-OFF ang solver kung hindi pa handa."),
            Item("quiz-phone-notices", "quiz", "Quiz / raffle notice alerts",
                 "Optional: Quiz and raffle notices", "Opcional: avisos Quiz y sorteos", "Opsyonal: Quiz at raffle notices",
                 "Quiz / raffle notice alerts uses local OCR and Auto-Pot's ntfy Global destination. It can run without combat or an AI key. Raffle notices need prizes are revealed plus a readable character name; these phone notices never place an entry.",
                 "Quiz / raffle notice alerts usa OCR local y ntfy Global de Auto-Pot. Funciona sin combate ni clave IA. Avisos de sorteo necesitan prizes are revealed y nombre legible; nunca participan por ti.",
                 "Local OCR at ntfy Global ng Auto-Pot ang Quiz / raffle notice alerts. Puwede kahit walang combat o AI key. Kailangan ng prizes are revealed at malinaw na character name sa raffle notice; hindi ito nag-e-entry.",
                 "Review its own notification toggle independently from entry automation.", "Revisa su interruptor independiente de las entradas automáticas.", "Suriin ang sariling notification toggle, hiwalay sa auto entry."),
            Item("raffle-settings", "betting", "Enable automatic raffles",
                 "Optional: Raffles page", "Opcional: página Raffles", "Opsyonal: Raffles page",
                 "Open Raffles & Betting, then Raffles. Choose Random or Use my number and the maximum Rupiahs per entry; zero allows only explicitly free money entries. Enabling raffles can spend ONE Vantu on EACH eligible entry, with no cumulative item cap; leave OFF if unwanted.",
                 "Abre Raffles & Betting y Raffles. Elige Random o Use my number y máximo de Rupiahs por entrada; cero permite solo dinero explícitamente gratis. Activar sorteos puede gastar UN Vantu por CADA entrada, sin límite acumulado; deja OFF si no lo deseas.",
                 "Buksan ang Raffles & Betting at Raffles. Piliin ang Random o Use my number at maximum Rupiahs bawat entry; free money entries lang sa zero. Puwedeng gumastos ng ISANG Vantu BAWAT eligible entry nang walang cumulative cap; i-OFF kung ayaw.",
                 "Inspect Raffles settings and its one-Vantu notice without enabling.", "Revisa ajustes Raffles y aviso de un Vantu sin activar.", "Suriin ang Raffles settings at one-Vantu notice nang hindi ini-enable.", "raffle"),
            Item("raffle-calibration", "betting", "Calibrate Overlay",
                 "Choose one broad raffle search area", "Elige una zona amplia de sorteo", "Pumili ng isang malawak na raffle search area",
                 "Calibrate Overlay disarms both types and uses a still image. Choose 1 Set Search Area and draw ONE broad region for every possible event position/size; no event needs to be open. Leave room for the whole panel, fee, all numbers and footer, or use whole-game automatic detection; never draw separate inner controls.",
                 "Calibrate Overlay apaga ambos tipos y usa imagen fija. Elige 1 Área de búsqueda y dibuja UNA región amplia para posiciones/tamaños posibles; no necesitas evento abierto. Incluye panel, coste, números y botón o usa detección completa; no dibujes controles internos separados.",
                 "Parehong OFF at larawan lang ang Calibrate Overlay. Piliin ang 1 Itakda ang Search Area at gumuhit ng ISANG malawak na region para sa lahat ng puwesto/laki; hindi kailangan ng open event. Isama ang buong panel, fee, numbers at footer o gamitin ang whole-game auto; walang hiwalay na inner controls.",
                 "Use Save Calibration, or Use automatic detection to return to full-window mode.", "Usa Save Calibration o Use automatic detection para volver a ventana completa.", "Gamitin ang Save Calibration o Use automatic detection para sa full-window mode.", "raffle"),
            Item("raffle-preview", "betting", "Preview Mapping",
                 "Inspect the Raffles screenshot", "Revisa la captura Raffles", "Suriin ang Raffles screenshot",
                 "Preview Mapping disarms both types and updates only Raffles' read-only image. Actual panel, numbers, fee and submit button are rediscovered about every 1 second while idle, without overlapping scans. A clipped/ambiguous event or missing fixed number skips; Vantu x1 is not free, and outlines are current detections rather than saved click points.",
                 "Preview Mapping apaga ambos y actualiza solo la imagen Raffles. Panel, números, coste y botón se detectan de nuevo cada 1 segundo aproximadamente, sin lecturas simultáneas. Omite evento cortado/ambiguo o número ausente; Vantu x1 no es gratis y los bordes no son clics guardados.",
                 "Parehong OFF at Raffles image lang ang Preview Mapping. Hinahanap muli ang panel, numbers, fee at submit kada humigit-kumulang 1 segundo habang idle, walang sabay na scans. Skip ang putol/ambiguous event o missing fixed number; hindi libre ang Vantu x1 at hindi saved clicks ang outlines.",
                 "Check the Raffles preview; only enable later if the real entry is intended.", "Revisa la vista Raffles; activa después solo si deseas participar realmente.", "Suriin ang Raffles preview; i-enable lang mamaya kung gusto ang totoong entry.", "raffle"),
            Item("bet-settings", "betting", "Enable regular betting",
                 "Optional: Regular Betting page", "Opcional: página Regular Betting", "Opsyonal: Regular Betting page",
                 "Choose Regular Betting inside Raffles & Betting. It has its OWN number, per-entry Rupiah maximum, calibration, status and preview. The maximum is not a total budget; while ON later eligible rounds may spend again, and all item fees are skipped.",
                 "Elige Regular Betting dentro de Raffles & Betting. Tiene número, máximo por entrada, calibración, estado y vista PROPIOS. El máximo no es presupuesto total; ON permite gastar otra vez en rondas posteriores y omite todos los costes en objetos.",
                 "Piliin ang Regular Betting sa Raffles & Betting. SARILI nitong number, per-entry maximum, calibration, status at preview ang gamit. Hindi total budget ang maximum; puwedeng gumastos ulit sa susunod na rounds habang ON at skip lahat ng item fees.",
                 "Set the separate betting maximum and Random/fixed choice; keep OFF for setup.", "Define máximo y número separados; deja OFF durante configuración.", "Itakda ang hiwalay na maximum at Random/fixed choice; i-OFF habang setup.", "bet"),
            Item("bet-calibration-preview", "betting", "Preview Mapping",
                 "Check betting calibration and confirmation", "Comprueba mapa y confirmación de apuesta", "Suriin ang betting mapping at confirmation",
                 "Regular Betting also needs only one broad search area or the whole game. While waiting, moved/resized dialogs are rediscovered inside it and client resizing scales the search area in a working copy. Fresh geometry must stabilize before clicks; movement/resize after selecting a number aborts remaining clicks without automatic retry, Back or Cancel.",
                 "Regular Betting también usa una zona amplia o todo el juego. Mientras espera, redetecta diálogos movidos/redimensionados y escala la zona en copia de trabajo al cambiar cliente. Exige geometría estable antes de pulsar; mover/redimensionar tras elegir número aborta clics restantes sin reintentar ni usar Back/Cancel.",
                 "Isang malawak na area o buong game din ang Regular Betting. Hinahanap muli ang gumalaw/lumaking dialog habang waiting at ina-scale ang search sa working copy sa client resize. Dapat stable ang geometry bago clicks; abort ang susunod na clicks kapag gumalaw/nag-resize pagkatapos piliin ang numero, walang retry o Back/Cancel.",
                 "Inspect this page's own preview; F12/Stop Bot disarms both entry types.", "Revisa la vista propia; F12/Stop Bot apaga ambos tipos.", "Suriin ang sariling preview; F12/Stop Bot ang panghinto sa parehong types.", "bet"),
            Item("resu-service", "resu", "RESU",
                 "Optional: resurrection service", "Opcional: servicio de resurrección", "Opsyonal: resurrection service",
                 "RESU starts only with its Start control; leave it stopped during setup. Set the real resurrection key, target key, timing and optional buffs. Calibrate target name, invitation, chat/messages and trade controls, then inspect Show trade click overlay and Read OCR once.",
                 "RESU inicia solo con Start; déjalo detenido al configurar. Define tecla real de resurrección, objetivo, tiempos y buffs opcionales. Calibra nombre, invitación, chat/mensajes y trade; revisa Show trade click overlay y Read OCR once.",
                 "Sa Start lang nagsisimula ang RESU; panatilihing stopped habang setup. Itakda ang totoong resurrection/target keys, timing at optional buffs. I-calibrate ang name, invitation, chat/messages at trade; suriin ang Show trade click overlay at Read OCR once.",
                 "Review RESU keys and mapping; do not start service just to advance.", "Revisa teclas y mapa RESU; no inicies solo para avanzar.", "Suriin ang RESU keys/mapping; huwag simulan para lang umusad."),
            Item("resu-payments", "resu", "RESU",
                 "Check RESU payments and coexistence", "Comprueba pagos y compatibilidad RESU", "Suriin ang RESU payments at coexistence",
                 "Set payment minimum, deadline and exact server-message patterns with player/amount groups. A closed trade is not proof of payment; names and fresh messages must match. Full can coexist only with Max Range/Hold on Place, while Lite cannot; periodic messages send real chat and Stop RESU/F12 cancels.",
                 "Define mínimo, plazo y patrones exactos con jugador/importe. Cerrar trade no prueba pago; deben coincidir nombres y mensajes nuevos. Full solo comparte con Max Range/Hold on Place; Lite no. Los mensajes periódicos son chat real; Stop RESU/F12 cancela.",
                 "Itakda ang minimum, deadline at server patterns na may player/amount groups. Hindi proof of payment ang closed trade; kailangan ng tugmang names at fresh messages. Full lang na may Max Range ang puwedeng kasabay, hindi Lite; real chat ang periodic messages at Stop RESU/F12 ang cancel.",
                 "Leave RESU stopped unless its payment and character rules are understood.", "Deja RESU detenido hasta comprender pagos y reglas del personaje.", "Panatilihing stopped ang RESU hanggang malinaw ang payment/character rules."),
            Item("trade-analysis", "trade", "Analyze",
                 "Optional: analyze trading posts", "Opcional: analizar publicaciones", "Opsyonal: suriin ang trading posts",
                 "In Trade, paste posts with character names or configure Browser capture. Choose Buy from sellers or Sell to buyers before Analyze. Analysis calls its configured AI service and can incur charges; cancelled/failed analysis can leave an older queue, so never assume it is new.",
                 "En Trade pega publicaciones con nombres o configura Browser capture. Elige Buy from sellers o Sell to buyers antes de Analyze. El análisis usa IA y puede generar cargos; si falla/cancelas puede conservar una cola anterior, no la confundas.",
                 "Sa Trade, mag-paste ng posts na may names o i-setup ang Browser capture. Piliin ang Buy from sellers o Sell to buyers bago Analyze. Gumagamit ng AI na maaaring may charges; maaaring manatili ang lumang queue kapag failed/cancelled kaya suriin ang resulta.",
                 "Review source format/mode; run paid analysis only when you intend it.", "Revisa formato/modo; analiza con costes solo si deseas hacerlo.", "Suriin ang format/mode; tumawag lang sa paid analysis kung gusto."),
            Item("trade-whispers", "trade", "Start whispers (foreground)",
                 "Review every outgoing whisper", "Revisa cada susurro saliente", "Suriin ang bawat outgoing whisper",
                 "Filter/check items and inspect every recipient, price and exact message in the final queue. Select all matches can leave previously checked hidden items selected; Unselect all clears them. Start whispers (foreground) REALLY types/sends to the selected game, so keep it stopped until reviewed; Stop/F12 cancels.",
                 "Filtra/marca objetos y revisa destinatario, precio y mensaje final. Select all matches puede conservar marcas ocultas; Unselect all las borra. Start whispers (foreground) escribe/envía REALMENTE al juego; no lo inicies sin revisar. Stop/F12 cancela.",
                 "I-filter/check ang items at suriin bawat recipient, price at mensahe sa queue. Maaaring may hidden checked items pagkatapos ng Select all matches; nililinis ng Unselect all. Totoong nagta-type/nagpapadala ang Start whispers (foreground); huwag simulan nang hindi reviewed. Stop/F12 ang cancel.",
                 "Inspect the queue without sending; leave unwanted Trade automation stopped.", "Revisa la cola sin enviar; deja Trade detenido si no lo deseas.", "Suriin ang queue nang walang send; panatilihing stopped kung hindi gusto."),
            Item("extras-keywords", "extras", "Enable keyword phone alerts",
                 "Set your keyword phone alerts", "Define alertas por palabras", "Itakda ang keyword phone alerts",
                 "Extras watches Vision's Unreachable Text Rect, even with combat stopped. Enter trigger phrases one per line, your own ntfy channel and desired message; subscribe to that topic on your phone. Fresh defaults use Shrine of Shiva and an enabled toggle; Test notification sends a REAL message, and each visible match alerts once.",
                 "Extras vigila Unreachable Text Rect aunque el combate esté detenido. Escribe frases por línea, canal ntfy propio y mensaje, y suscríbete en el teléfono. Los valores nuevos usan Shrine of Shiva y ON; Test notification envía un mensaje REAL y cada texto visible avisa una vez.",
                 "Binabantayan ng Extras ang Unreachable Text Rect kahit stopped ang combat. Ilagay ang phrases bawat linya, sariling ntfy channel at mensahe at mag-subscribe sa phone. Shrine of Shiva at ON ang fresh defaults; totoong message ang Test notification at isang alert lang habang visible ang match.",
                 "Check your destination and text; turn its own toggle OFF to stop alerts.", "Revisa destino/texto; su interruptor OFF detiene los avisos.", "Suriin ang destination/text; sariling toggle OFF ang panghinto ng alerts."),
            Item("extras-tools", "extras", "Apply selected zoom",
                 "Optional: zoom and Mosaic tools", "Opcional: zoom y Mosaic", "Opsyonal: zoom at Mosaic tools",
                 "Zoom changes userdata/engine.cfg: stop automation, close ALL Kathana windows and select the correct installation before Apply selected zoom. Backups support Restore previous engine.cfg; restart the game afterward. Save bundled Mosaic writes local files and Open Mosaic launches it only on your click; Download latest uses internet.",
                 "Zoom cambia userdata/engine.cfg: detén automatización, cierra TODAS las ventanas Kathana y elige instalación correcta antes de Apply selected zoom. Restore previous engine.cfg usa copias; reinicia después. Save bundled Mosaic guarda archivos, Open Mosaic lo abre con tu clic y Download latest usa internet.",
                 "Binabago ng zoom ang userdata/engine.cfg: stop automation, isara LAHAT ng Kathana at piliin ang tamang installation bago Apply selected zoom. May backups para sa Restore previous engine.cfg; i-restart pagkatapos. Nagsusulat ng files ang Save bundled Mosaic, ikaw ang mag-Open Mosaic at internet ang Download latest.",
                 "Skip file/launch actions unless you want them; keep the installation backups.", "Omite archivos/aperturas si no los deseas y conserva copias.", "Laktawan ang file/launch actions kung hindi gusto at panatilihin ang backups."),
            Item("extras-mod-browser-download", "extras", "Download Mod Browser",
                 "Optional: download Mod Browser", "Opcional: descargar Mod Browser", "Opsyonal: i-download ang Mod Browser",
                 "In Extras, Download Mod Browser gets HTRD KAT MOD Browser 1.2.0 from the published GitHub release (about 108 MB). It checks the exact size and SHA-256 before saving separately for your Windows user. Cancel download leaves the installed copy intact. This guide never starts a download.",
                 "En Extras, Download Mod Browser descarga HTRD KAT MOD Browser 1.2.0 desde GitHub (unos 108 MB). Comprueba tamaño y SHA-256 antes de guardarlo aparte para tu usuario Windows. Cancel download conserva la copia instalada. Esta guía nunca inicia descargas.",
                 "Sa Extras, kinukuha ng Download Mod Browser ang HTRD KAT MOD Browser 1.2.0 mula sa GitHub release (mga 108 MB). Sinusuri ang size at SHA-256 bago i-save nang hiwalay para sa Windows user. Nananatili ang installed copy sa Cancel download. Hindi nagda-download ang guide mismo.",
                 "Use Download Mod Browser if wanted; wait for Ready before opening it.", "Usa Download Mod Browser si lo deseas; espera Ready antes de abrir.", "Gamitin ang Download Mod Browser kung gusto; hintayin ang Ready bago buksan."),
            Item("extras-mod-browser-open", "extras", "Open Mod Browser",
                 "Open the browser and find its source", "Abre el navegador y consulta su origen", "Buksan ang browser at tingnan ang source",
                 "After Ready, Open Mod Browser verifies and launches the saved EXE; it does not download again. Use Stop Bot/F12 before working in it so game focus does not interrupt you. Close Kathana before applying mods and follow the browser's own instructions. Mod Browser GitHub source shows the published file/checksum; Mod Browser walkthrough returns here. Network or checksum errors keep old files; close the browser before repairing a locked copy.",
                 "Tras Ready, Open Mod Browser verifica y abre el EXE guardado sin descargar otra vez. Usa Stop Bot/F12 para trabajar sin que vuelva el foco al juego. Cierra Kathana antes de aplicar mods y sigue las instrucciones del navegador. Mod Browser GitHub source muestra archivo/checksum y Mod Browser walkthrough vuelve aquí. Fallos de red/checksum conservan archivos; cierra el navegador para reparar una copia bloqueada.",
                 "Pagkatapos ng Ready, vine-verify at binubuksan ng Open Mod Browser ang saved EXE nang walang panibagong download. Gamitin muna ang Stop Bot/F12 para hindi bumalik ang focus sa game. Isara ang Kathana bago mag-apply ng mods at sundin ang sariling instructions ng browser. Nasa Mod Browser GitHub source ang file/checksum; bumabalik dito ang Mod Browser walkthrough. Ingat ang lumang files sa errors; isara ang browser bago repair kung locked.",
                 "Open only when ready; the browser's mod catalog may still need internet.", "Ábrelo cuando estés listo; su catálogo de mods puede necesitar internet.", "Buksan kapag handa; maaaring kailangan pa rin ng internet ang mod catalog."),
            Item("background-recovery", "background", "Background mode",
                 "Recover missing-window or capture errors", "Resuelve errores de ventana o captura", "Ayusin ang window o capture errors",
                 "If Game window not found or Unable to capture game client appears while Background mode is ON, turn it OFF in Combat Full. Restore and reselect the game, then inspect a new Vision snapshot. Reopen a crashed game first; background keyboard behavior does not authorize mouse-based Quiz, raffle or betting clicks.",
                 "Si aparece Game window not found o Unable to capture game client con Background ON, ponlo OFF en Combat Full. Restaura/selecciona el juego y revisa una captura nueva. Abre primero un juego caído; el modo de teclado no permite clics Quiz, sorteos o apuestas.",
                 "Kung Game window not found o Unable to capture game client habang Background ON, gawing OFF sa Combat Full. I-restore/piliin ang game at suriin ang bagong Vision snapshot. Buksan muna kung nag-crash; hindi pahintulot sa Quiz/raffle/betting clicks ang background keyboard mode.",
                 "Keep Background OFF for click workflows and fix capture before starting.", "Deja Background OFF para clics y arregla captura antes de iniciar.", "I-OFF ang Background para sa click workflows at ayusin muna ang capture."),
            Item("diagnostics", "diagnostics", "Diagnostics",
                 "Read why the bot is waiting", "Lee por qué espera el bot", "Basahin kung bakit naghihintay",
                 "In Diagnostics, compare running state, selected window, last error/action, capture and HP/MP/target readings. The real-time log reports attempts, while Key Summary counts sent key events rather than confirmed casts/kills. Clear Log and Reset Key Summary do not recalibrate; fix the underlying crop/focus/cooldown reason.",
                 "En Diagnostics compara motor, ventana, último error/acción, captura y HP/MP/objetivo. El registro muestra intentos y Key Summary cuenta teclas, no habilidades/bajas confirmadas. Clear Log y Reset Key Summary no recalibran; corrige recorte, foco o enfriamiento.",
                 "Sa Diagnostics, ihambing ang running state, selected window, error/action, capture at HP/MP/target. Attempts ang log at key events ang Key Summary, hindi confirmed casts/kills. Hindi calibration ang Clear Log/Reset Key Summary; ayusin ang crop, focus o cooldown.",
                 "Inspect the current reason; remove private text/tokens before sharing screenshots.", "Revisa el motivo y quita texto privado/tokens antes de compartir.", "Suriin ang dahilan at alisin ang private text/tokens bago mag-share."),
            Item("updates", "update", "Update",
                 "Check updates and keep a backup", "Revisa actualizaciones y copias", "Suriin ang updates at backups",
                 "The Update tab shows release checks for this standalone/installed app. Downloading an update needs internet and applying it can close/reopen the bot. Keep a known working version and profile backup; run only one copy, then verify game selection and settings after updating.",
                 "Update muestra versiones de la aplicación instalada/standalone. Descargar necesita internet y aplicar puede cerrar/reabrir el bot. Conserva una versión funcional y copia de perfiles; ejecuta solo una y revisa ventana/ajustes después.",
                 "Nasa Update ang release checks ng standalone/installed app. Kailangan ng internet sa download at puwedeng magsara/magbukas ang bot sa apply. Magtabi ng working version at profile backup; isang copy lang at suriin ang window/settings pagkatapos.",
                 "Review update status; do not start an update merely to finish this guide.", "Revisa estado; no actualices solo para terminar esta guía.", "Suriin ang update status; huwag mag-update para lang tapusin ang guide."),
            Item("final-save", "combat", "Profiles",
                 "Save the setup you inspected", "Guarda la configuración revisada", "I-save ang nasuring setup",
                 "Finish any grid edit and save settings, then optionally save a named profile. Recheck enabled notifications and optional workflows; their own switches can run without combat. Your Quiz key stays outside the profile, and settings from another character need their regions checked again.",
                 "Termina celdas y guarda ajustes; si deseas, guarda un perfil con nombre. Revisa avisos y funciones opcionales: sus interruptores pueden funcionar sin combate. La clave Quiz queda fuera del perfil; regiones de otro personaje necesitan revisión.",
                 "Tapusin ang cell edit at mag-save, saka optional na named profile. Suriin ang notifications at optional workflows; sariling switches ang puwedeng tumakbo kahit walang combat. Hindi kasama sa profile ang Quiz key at kailangang suriin ang regions ng ibang karakter.",
                 "Save Settings and an optional profile; leave unwanted features OFF.", "Guarda ajustes/perfil opcional y deja OFF lo no deseado.", "Mag-Save Settings at optional profile; i-OFF ang hindi gusto."),
            Item("ready-manual-start", "combat", "Attack",
                 "Ready: you decide when to start", "Listo: tú decides cuándo iniciar", "Handa: ikaw ang magpapasimula",
                 "Finishing this guide NEVER automatically starts combat or optional workflows. Return to the intended game, verify the character and press Attack/Start yourself in Combat Full only when ready. F12 or Stop Bot stops gameplay; reopen this walkthrough with its visible setup button whenever you need the pictures again.",
                 "Terminar la guía NUNCA inicia combate ni funciones opcionales automáticamente. Vuelve al juego correcto, verifica personaje y pulsa tú Attack/Start en Combat Full cuando estés listo. F12 o Stop Bot detiene acciones; el botón visible de guía permite volver a ver las imágenes.",
                 "HINDI awtomatikong magsisimula ang combat o optional workflows sa pagtapos. Bumalik sa tamang game, tiyakin ang karakter at ikaw mismo ang pumindot ng Attack/Start sa Combat Full kapag handa. F12 o Stop Bot ang panghinto; buksan muli ang guide sa visible setup button para sa mga larawan.",
                 "Finish the guide; manually press Attack only if you intend to start now.", "Finaliza la guía; pulsa Attack tú solo si deseas iniciar ahora.", "Tapusin ang guide; ikaw ang pumindot ng Attack kung gusto nang magsimula.")
        }
    End Function
End Class
