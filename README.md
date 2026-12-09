# Neoimperio Key Presser

A small Windows app that repeats the number-row keys **1–0** and **E, R, F**, with an individual interval for each key and automatic health/mana pixel checks.

**Auto-number HTLauncher windows** starts enabled. When NeoBot opens, it preserves existing numbered windows and assigns the lowest free numbers to the others in launch order. It checks every second for new instances, even while the bot is stopped. If window 2 closes while 1 and 3 stay open, the next launcher gets 2 and uses login slot 2. The one after that gets 4. Turn the checkbox off to pause numbering. NeoBot remembers your choice when it restarts.

Each numbered HTLauncher window gets its own tab in NeoBot. Open **1**, **2**, or the matching number to set that game’s keys, health and mana pixels, timing, and floating button. Each tab has its own Start and Stop. Switching tabs keeps running games active. Closing a game removes its tab. A replacement with the same number restores that slot’s settings. For saved accounts, NeoBot starts the configured keys once it verifies the expected character in the game.

**General** contains launcher logins, numbering, and a manual target selector for other windows. Ctrl+Shift and F8 toggle the foreground game, or the selected tab when you are using NeoBot. F10 stops all running games and cancels pending logins.

On **Launcher login**, confirm the path to your game’s HTLauncher.exe, enter each account beside its window number, and click **Save accounts** before opening the launchers. **Add window** adds another numbered slot. Each new game window waits until it responds to two consecutive readiness checks, then receives Space, its username, Tab, its password and Enter to submit. For a slot with a saved character name, the next Enter follows confirmation of the online server on screen. A slot still learning its character keeps the 10-second follow-up Enter. NeoBot rechecks responsiveness before typing each field. Already-open saved games continue from their current screen. NeoBot checks the selected server, matches the full character name in the picker, and clicks **Aceptar** when the character details show that same name. Two matching in-game HUD readings start the saved key rotation for that window. The launcher must accept background keyboard messages. F10 cancels pending logins.

Under the numbered tab’s **Profile → Character to select on launch**, enter the exact name and click **Save profile**. An empty field can learn the name from two consecutive in-game HUD readings. If entry needs attention, check the launcher row, correct the game or profile, and use **Launch selected** to retry. **Stop** cancels entry for that slot. **F10** cancels all pending entries.

Windows encrypts saved account details for the current Windows user. Clear both fields in a slot and save to remove the account.

Both usernames and passwords are hidden when NeoBot opens. Toggle **Show usernames and passwords** on the Launcher login tab to reveal or hide them together. Check the window numbers you want and click **Launch selected**, or click **Launch all saved**. The same button appears immediately after **Stop** in the fixed bottom bar on General and every numbered game tab. Save edited accounts first. NeoBot opens each missing requested slot and checks existing stopped slots for their expected characters. Starting NeoBot with `--launch-saved` launches all saved slots. Each new instance uses its selected window number and signs in when responsive, even if a different window finishes loading first.

**Process name** on each launcher login row controls the executable listed in Task Manager’s **Details → Name** column. Leave it blank for `HTLauncher-1.exe`, `HTLauncher-2.exe`, and so on, or enter a name such as `Mage`. Save the account and launch it from NeoBot. NeoBot creates a copy beside the selected launcher and verifies it against the original before each launch. If another file or an older launcher copy already occupies the name, choose a new name. For games that require the original filename, enter `HTLauncher`. The game window and NeoBot tab still use the account number.

1. Open the application you want to control.
2. Run `NeoBot.exe` from the repository root. Open the matching game tab (or select a manual target on **General**) and enable the keys you want.
3. Set each key's interval in seconds (0.1–86400), then select **Start**.
4. Press **Ctrl+Shift** together and release both keys to start or stop, even with the game focused. Either side of the keyboard works. **F8** also toggles the bot and **F10** stops it. Each key waits its interval before its first press.

A small **BOT OFF - Start** / **BOT ON - Stop** button appears inside the selected game while that game is in the foreground. It hides when you switch to another app, minimize/close the game, or pick a pixel. It follows the game's position and stays within its client area, including when NeoBot's main window is minimized. Configure the target and keys first, then click the button's main area to toggle the entire bot. Its state follows the Start/Stop buttons, hotkeys, and automatic stops.

Drag the header to move the button inside the game. Drag its **bottom-right resize grip** to change its width and height. Size and position within the game save automatically. Clicking, dragging, and resizing keep the game focused. Use **Show on/off button on the game** in the main window to enable or hide it. Closing NeoBot also closes the button.

The modern game widget shows a running/paused/off badge, the selected process and PID, delivery mode, sent-key count, enabled-key count, elapsed session time, and health/mana color-check states. Its default size is 300 × 160; existing saved sizes are preserved. Compact sizes keep the toggle and basic statistics, while larger sizes reveal the target and health/mana details. These are color-check states, not estimated HP/MP percentages.

Keep the floating button away from your watched health/mana pixels so it does not cover them.

You can edit active repeating-key intervals and health/mana cooldowns while the bot runs. Press Enter or leave a numeric field to commit typed values; arrow-button changes apply immediately. A changed repeating interval starts a full new delay for that key, while unchanged keys keep their schedules. A health/mana cooldown change keeps the last successful send time and current color confirmation.

Open **Profile** to change the floating widget’s stopped and running labels. Changes apply immediately and save automatically. Blank labels use the defaults. Stop the bot to change the target, enabled keys, input mode, or pixel calibration.

For automatic healing and mana, select **Auto heal / mana**:

1. Select your game window and uncover it for calibration. A partly filled bar works.
2. Under **Health**, click **Mark bar area…**, drag around the entire bar interior and click a filled pixel on a row clear of text. Repeat under **Mana**. Each selection saves both the area and the fill color.
3. Open **Thresholds…** for Health or **Thresholds / reserve…** for Mana. Choose the percentage at which recovery starts and the percentage at which it ends.
4. Choose a **Key**, **Tolerance** (allowed difference in each RGB channel, 0–255), and **Cooldown (s)**. Enable the recovery rules you want and press **Start**.

The detector checks about five times per second. Three readings below the start threshold trigger recovery. The key repeats at its cooldown until the bar reaches the recovery target. Keys assigned to enabled recovery rules are excluded from unconditional repeating. If both checks share a key, one successful send starts both cooldowns.

With **Send keys in the background** enabled, auto heal and mana keep checking while you use another app, even when it fully covers the game. NeoBot reads visible points directly. For covered points it samples the selected window through Windows Graphics Capture. Both bars share one capture session, and the game keeps its focus state. Leave the game open and unminimized. If the game stops providing readable frames, the affected checks wait until frames resume. Background window capture requires Windows 10 version 1903 or later.

Saved single-pixel recovery rules keep working until you mark an area for that rule. The reconnect alert still uses a single pixel from the disconnect screen.

**Send keys in the background** is on by default. You can use other windows or minimize the target while its timers keep running. The presser posts key-down/key-up messages directly to the selected target (or its focused child control), without activating or restoring it. The **Sent** count reports pairs accepted by Windows; the target application decides whether to act on them. Closing the target stops the presser. Stop before changing enabled keys or delivery mode; timing edits remain available while running.

Uncheck that option to use foreground `SendInput` mode. Start then brings the selected window forward. Timers pause whenever another window has focus, the target is minimized, or Ctrl/Alt/Shift/Win is held. Returning to the target restarts the intervals without replaying missed presses.

Some games use raw input or DirectInput and ignore background key messages. This mode cannot force those games to accept them and never falls back to sending keys into whichever window you are using. Windows can block messages or input to applications running at a higher privilege level; run both apps at the same privilege level.

From **General** or any numbered game tab, open **Repeat keys** and choose **Match to tabs…**. Pick one key or all 13, check the destination games, and click **Match now**. The dialog title identifies the source. This copies each chosen key’s checkbox and interval once and saves them in the selected profiles. Running games apply the change immediately. Each tab can then be edited independently.

From the source tab, open **Auto heal / mana → Match to tabs…**. The default **All recovery and alert settings** copies health, mana, critical health, EXP and the reconnect alert. It includes enabled states, coordinates, sampled colors, tolerances, keys, cooldowns, marked bar areas, thresholds and mana reserves. To copy those settings and all 13 repeat keys together, select **All repeat keys, recovery and alerts** from either match dialog. Check the destination games and click **Match now**. An out-of-bounds sample skips that destination’s entire update and the status line identifies it. Fixed coordinates work best when the games use the same HUD layout.

Shared settings save to `%LOCALAPPDATA%\NeoimperioKeyPresser\settings.json`. Each numbered game saves its own configuration in `games\<number>.json` under that folder. A new slot starts with repeat keys and recovery rules off. Existing slots reload their own saved rules. In **General**, **Start** starts all open numbered accounts that are ready, and **Stop** stops their bots. Each numbered tab’s buttons control that game individually. With no numbered accounts open, General’s buttons control its selected manual target.

### Map navigation in window 6

Open **6 → Map** in NeoBot and open the game map on the right at 1024 × 768 with the X/Y readout visible. Mandara is recognized automatically. For another map, choose **Learn map…**, enter its name, and mark a fixed label unique to that map on the frozen preview. Keep the label and coordinate readout visible during navigation. Pause combat for manual walks. Ground-click navigation uses the calibrated camera angle and zoom.

- **Save this spot** copies the current X/Y into the destination fields and saves it for the next session. **Go to X/Y** walks toward the displayed coordinates.
- **Record route** starts at the current position. Walk the route yourself, taking turns around obstacles. **Finish and save** keeps the waypoints. **Follow route** visits them in order. Start near the first point.
- Keep the Map tab selected during a walk. **Stop navigation** or **F10** cancels it. NeoBot checks the coordinates after each short ground click and stops if the map disappears, movement stalls or a waypoint is more than 30 world units away. Arrival allows 1.5 units of rounding in the game's coordinate readout.
- Select **Use WASD (window 6 in front)** before **Go to X/Y** or **Follow route** for keyboard steering. Keep the game focused. NeoBot measures the direction of a short W step, turns with A or D toward the waypoint, then measures the next forward step. Switching to another window stops the walk. Ground-click mode remains the default for background use.

### Return to farming after death in window 6

1. With the bot stopped, stand in the safe zone where the character respawns on this map. In **6 → Map**, check the recognized map name, choose **Record route**, and walk a clear path to the farming area on that same map. Include waypoints on both sides of obstacles. Choose **Finish and save**, then **Use recorded return route**. Repeat for each map. Each map keeps its own return route.
2. The first waypoint marks the center of that map’s safe zone and the last marks its farming area. Select the map in the dropdown to inspect or adjust its **Spawn radius** and **Farm radius**. Use **Test this map's route** from that safe zone to try the saved ground-click path. **Resume HP %** applies across maps.
3. When the actual death dialog is visible, stop the bot and choose **Learn death prompt…**. On the frozen preview, drag a tight box around the distinctive death message, then a separate box around the respawn button label. The center of the second box is the click point. Complete that first respawn manually so the bot can observe the living character on its next run.
4. Turn on **Return after death** and start window 6 normally. Keep the game unminimized with its native character HUD visible and the game map open. After accepting the learned respawn prompt, NeoBot verifies the map and safe-zone coordinates twice, then picks that map’s route automatically. The dropdown is for setup. Recovery uses background ground clicks and continues when another NeoBot tab is selected. It suspends NeoBot's own combat inputs. Turn off any separate in-game auto-attack that could move the character independently.

NeoBot clicks once after two matching death-prompt readings, verifies the same living character at a stationary known spawn, follows the route, then requires two healthy readings inside the farming area. The dashboard shows the recovery stage or pause reason. Unknown locations, a blocked path or another death require attention. **Stop** or **F10** cancels recovery. Stop and start the account after correcting a problem to arm a fresh run.

### Text triggers

In a game tab, open **Text triggers**, select **Loot / messages**, **System warnings**, or **Combat log**, and choose **Mark text area…**. Each area has independent filters and rules. Existing text triggers appear under **Loot / messages**. Drag tightly around a message line or a few lines of chat. Select **Green text filter** for green warnings such as `Nakhara esta apunto de romperse.` and **Gold text filter** for gold rewards such as `Gano 37 oro`. Enable both to watch both colors in the same area, or clear both for grayscale OCR. **Freeze / read once** captures the marked area while the bot is stopped. Edit a phrase, filter or action, then click **Test frozen rules** to see the recognized line and the proposed action on those same pixels. The tester sends no input. A phrase such as `de romperse` matches the warning even when the item name changes.

In the blank row, enter a phrase, choose an action, and check **Use**. Actions can send a key, play a sound, flag the account on the dashboard, pause repeat keys or buffs, or stop the account. **Clear alert / resume** clears the text flag and resumes features paused by text. A stopped account needs **Start**. For example, **Gano # oro** matches both **Gano 37 oro** and **Gano 42 oro**. You can add different phrases with different keys. Matching ignores case, accents and punctuation and stays within one recognized line. Two consecutive readings of the same matching line queue its key once. A changed amount can trigger again. An identical line can trigger again after it disappears for two readings. Keys assigned to enabled **Send key** actions are excluded from unconditional timed repeats.

The latest reading is shown on the tab. Background mode reads from the selected game even if covered. Keep the game unminimized. **Match to tabs…** copies the area, filter and rules to your selected accounts. Profile backups also include them.

Select **Inventory count** and drag **Mark text area…** around just the stack digits. Enable **Warn below** and set a limit. Two consecutive low readings sound a warning and flag the account. A readable count at or above the limit clears it. Missing or ambiguous digits show **Stack unknown**. Each account supports one inventory slot.

### Automatic respawn

Each numbered game has an **Auto-respawn on death** checkbox under **Profile**. It starts enabled and saves changes immediately for that slot. While the bot is running, it looks for the Spanish death warning about returning to the last saved location. After two matching readings it clicks the warning’s **Aceptar** button once. The next death can trigger another click after the warning clears. **Stop** pauses that game’s respawn monitoring. **F10** stops all games.

If window 6 has a configured **Return after death** route, that route handles its own respawn and return to the farming area. Turning off **Auto-respawn on death** also pauses that automatic route.

### Account profiles and dashboard

Open a numbered game tab and choose **Profile** to give it a nickname such as `2 · Mage`. **Save profile** stores its current keys, intervals and pixel rules in that numbered slot. NeoBot reloads them when the window reopens. **Export profile** creates a portable JSON file for the selected slot. On another PC, open the destination game tab, stop it, and choose **Restore profile**. Launcher credentials and executable paths stay local.

**General → Dashboard** opens by default. It shows how many games are open, running or need to reconnect. Each row shows the account’s status, health, mana, EXP, EXP per hour, level ETA, runtime and alerts. Level ETA and runtime use hours:minutes, including total hours beyond one day. Calibrated bars show percentages as readings arrive. Saved accounts appear as closed when their windows are closed. **Tile on this monitor** arranges game windows on NeoBot’s monitor. **Tile across monitors** distributes them across available monitors. Both preserve each window’s current size and skip minimized or maximized games. Windows can overlap when space is limited.

Each account’s Health, Mana and EXP gauges fill in the colors sampled from its game window. Each percentage is centered inside its gauge and reads green above 50%, yellow from 10% through 50%, and red below 10%. An empty gauge with **0%** is a measured empty bar. A dash means a calibrated bar has no current reading.

The dashboard holds the last readable HP and MP independently through brief capture gaps (four seconds while running, twelve seconds between stopped-account HUD scans). Healing and mana actions still use fresh samples. If every calibrated HP, MP and EXP bar on a running account stays unchanged for five minutes, its **Alerts** column shows the duration and its row flashes amber. A change in any tracked bar clears the alert. A prolonged loss of readings starts a new observation period.

On **General → Dashboard**, double-click an open account or select it and click **Go to game** to bring its game window to the foreground. A minimized game is restored. Select the numbered NeoBot tab to open its settings.

Drag a dashboard column header left or right to change its position. Drag the divider at its right edge to change its width. NeoBot remembers both when you reopen it.

After ten seconds of readable EXP, **EXP / hour** shows percentage points gained per hour during this run. **Level ETA** uses that average and the remaining percentage. A rollover near the ends of the bar counts as a new level, so 98% to 2% adds four points. Unreadable periods contribute neither time nor estimated gains. In **Auto heal / mana → Experience**, set **No EXP alert** in minutes to flag the dashboard row when repeat keys are active and EXP stops advancing. Zero disables the alert. A confirmed gain clears it.

In **General → Auto heal / mana**, the **Match to tabs…** button stays at the top while you scroll. Pick the recovery rules and destination tabs, then choose **Match now** to copy those settings once.

### Critical healing and reconnect alerts

Numbered accounts automatically locate the character name, HP and MP wherever the native status panel is visible in the game window. **Follow moving HP/MP panel** is on by default under **Auto heal / mana**. After you drag the panel, the dashboard and recovery rules follow it on the next scan. While its location is unknown, recovery waits for a verified reading. The panel frame can be recognized even with an empty bar. Turn the option off to use fixed bar areas. **Find HP and MP bars…** previews both areas for manual calibration.

**General → Dashboard → Oro** shows each character’s inventory balance in gold between **Level ETA** and **Runtime**. Leave the inventory open to see the amount update. A dash means no recent readable balance. **Total Oro** at the bottom sums the visible balances and shows how many it includes when some are unavailable. Moving the inventory panel does not require recalibration.

**Oro/hora** shows the net change in each character’s wallet per hour after 30 seconds of readable balances. Purchases reduce the rate. Hidden inventories and capture gaps contribute neither time nor gold. Tracking continues when you switch NeoBot tabs and starts over for a different character in the same slot. The footer sums the available character rates.

Enable **Press I after 3 min without Oro** on the General dashboard to open inventory automatically. Each running numbered account waits independently. Any readable balance, including zero, restarts its timer. If Oro stays unreadable, NeoBot waits another three minutes before trying again.

**Percentage bars and mana reserve.** NeoBot spaces 100 sample points across the selected row and compares each with the chosen color using the bar’s tolerance. Five matching points show 5%, and all 100 show 100%. In **Auto heal / mana**, choose **Preview** beside a marked Health, Mana or EXP bar to open a live magnified view. Green dots match the reference color and pink dots miss. The preview displays the match count and estimated percentage from that frame. EXP is display-only. Existing two-point calibrations continue to work. Mark a new area if the HUD moves or changes size inside the game window.

Choose **Thresholds…** for health or **Thresholds / reserve…** for mana. With health set to **start below 40%** and **recover to 65%**, three confirmed low readings start the heal key. It follows its configured cooldown until a reading reaches 65%. Enable the recovery rule to send its key. A calibrated bar can also display its percentage with recovery disabled.

In the mana settings, select which repeat keys spend mana and choose a reserve percentage. A reserve of **30%** pauses those keys below 30% and releases them at 30% or higher. They also wait while the mana reading is unavailable. Healing, mana recovery, and unselected repeat keys keep their usual rules. A reserve of **0** turns the pause off. Profile saves, backups, and **Match to tabs…** carry these settings with the corresponding bar.

Mark the bar once under **Health**. **Critical health** automatically uses that same reading and tolerance. Choose its own **Thresholds…**, emergency key and cooldown. New critical thresholds start at 15% and recover to 30%. Existing critical keys, cooldowns and percentage thresholds carry over. Older separate calibrations remain usable until there is a marked Health area. When both heals are due, the emergency key goes first. A different normal heal key can fire on its own cooldown between emergency attempts. If both use the same key, the critical cooldown governs it while critical health is confirmed. Each heal gives the game 150 ms before mana or repeating keys are sent.

**Buff renewal** supports one to seven icons per account. With all the desired buffs visible, open **Auto heal / mana**, set **Icons** to the number in the row, and click **Learn row…**. Drag across the full width of the row, covering the artwork above the countdown digits. The preview divides the selection into equal slots. Buff 1 is the leftmost icon. Use **Edit** to select each buff, choose a distinct key, set its tolerance and retry cooldown, and enable it. **Mark buff icon…** lets you recalibrate an individual slot. Learning a shorter row clears and disables the unused slots while keeping their key assignments.

NeoBot looks for each enabled icon across all learned positions, so an icon can shift left when another expires. Seven of nine color samples must match. A continuous second of readable absence allows a recast. Simultaneous renewals are spaced at least 300 ms apart and each buff keeps its own cooldown. Enabled buff keys are excluded from timed repeats. Existing single-buff profiles load into Buff 1. Profile backups and **Match to tabs…** include all seven slots.

**Party invitations.** Under **Launcher login**, **Accept party invitations in numbered games** starts enabled. When a game shows “lo ha invitado a su party” above **Aceptar**, NeoBot confirms the dialog twice and clicks the detected button in that game. It continues watching for more invitations from any player, including while the game is covered. Leave the game unminimized. The party option works independently of disconnect recovery. F10 pauses both.

**Automatic disconnect recovery** is enabled under **Launcher login** for saved, numbered accounts. NeoBot reads the middle of each open, unminimized game window, including covered windows. It looks for the Spanish server connection failure (“conexión al servidor” and “Favor de intentar de nuevo”) above a single **Aceptar** button. Two matching readings trigger a background click on that button. NeoBot also recognizes the game’s play-time-expired notice and clicks its sole **OK** button. NeoBot waits for the original game process to exit before reopening its saved slot and running the normal login sequence. If it is still open after 30 seconds, the launcher row shows **Game still open · check Aceptar**. The replacement resumes its saved keys after the expected character is verified in the game. F10 cancels pending recovery and pauses monitoring until you start a bot, launch an account, or re-enable the checkbox.

Under **General → Launcher login**, **Reopen saved games that stop responding for over 1 minute** is enabled by default. NeoBot checks each saved game window separately. A reply resets its timer. After more than a minute of continuous timeouts, NeoBot asks that window to close. If the same game process is still frozen after three seconds, NeoBot ends it. Once the original process exits, NeoBot reopens the saved slot, verifies its usual character, and resumes its combat profile. F10 also pauses freeze recovery.

For **Reconnect alert**, pick a distinctive pixel while the disconnect screen is visible and enable the rule. While that game’s bot is running, three consecutive matching samples sound an alert and identify the account in the dashboard, tab and NeoBot window title. Three readable nonmatching samples clear it.

The original [project overview and vision](docs/project-overview.md) is available for context.

Build on x64 Windows with the .NET 9 SDK, Visual Studio 2022 C++ Build Tools, and a Windows 10/11 SDK with C++/WinRT headers.

```powershell
dotnet build .\TantraBot\TantraBot.vbproj -c Release
dotnet publish .\TantraBot\TantraBot.vbproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o .\artifacts\NeoimperioKeyPresser
```
