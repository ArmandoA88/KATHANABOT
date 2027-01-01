# MANCO-BOT

MANCO-BOT repeats the number-row keys **1–0**, the skill keys **F1–F10**, and **E, R, F**. Each key has its own interval.

**Name game windows by character** starts enabled under **General**. A new game window shows its slot number until MANCO-BOT confirms the character’s name in the game. The Windows title bar, taskbar preview, and Alt+Tab then show the character’s exact name. Switching characters updates that title once MANCO-BOT confirms the new name, even when combat is stopped.

MANCO-BOT keeps each game’s numbered slot for its login, keys, and recovery settings. It checks for new windows every second. Saved accounts reopen in their own slots, and other launchers get the lowest free number in launch order. Turn off the checkbox to pause automatic naming. MANCO-BOT remembers your choice when it restarts.

Each numbered HTLauncher window gets its own tab in MANCO-BOT. Open **1**, **2**, or the matching number to set that game’s keys, health and mana pixels, timing, and floating button. Each tab has its own Start and Stop. Switching tabs keeps running games active. Closing a game removes its tab. A replacement with the same number restores that slot’s settings. For saved accounts, MANCO-BOT starts the configured keys once it verifies the expected character in the game.

**General** contains launcher logins, numbering, and a manual target selector for other windows. Ctrl+Shift and F8 toggle the foreground game, or the selected tab when you are using MANCO-BOT. F10 stops automation and cancels pending logins while leaving the games open.

**Force close all games** is beside **Launch all saved** in the bottom bar. Check the numbered tabs in the prompt before choosing **Yes, force close**. This immediately ends those games, including paused and stopped ones. Unsaved progress may be lost. MANCO-BOT stays open and pauses automatic recovery until you start a bot or launch an account. **No, keep open** is the default. Pressing Esc or closing the prompt also cancels.

On **Launcher login**, confirm the path to your game’s HTLauncher.exe, enter each account beside its window number, and click **Save accounts** before opening the launchers. **Add window** adds another numbered slot. The launcher must accept background keyboard messages. F10 cancels pending logins.

MANCO-BOT waits for two consecutive readiness checks. In Imperio Online and ImperioV2.0 it waits for the login form, clears any remembered ID and checks the cursor in each empty field before typing. Once both entries appear, it clicks **Aceptar**. When several games open together, it spaces out these clicks by two seconds. Leave **Guardar ID** off when sharing a game folder between accounts. **Launch all saved** can retry an open game with this empty login form. Other launchers use Space, username, Tab, password and Enter.

On the Imperio server list, MANCO-BOT looks for **Latinoamerica** with **Online** on the same row. It waits for the gold highlight before confirming, even if **Global** is also online. If Latinoamerica is missing, offline, or duplicated, selection pauses. A slot without a saved character name joins the server and waits at the character picker. Older launchers retain the 10-second follow-up Enter for these slots.

Already-open saved games continue from their current screen. MANCO-BOT matches the full character name in the picker and clicks **Aceptar** when the character details show that same name. Two matching in-game HUD readings start the saved key rotation for that window.

**Imperio Online** installs the game client at `%USERPROFILE%\Desktop\Imperio Online\HTLauncher.exe`. Run `Imperio.exe` to finish installing any game patches. Close older clients before launching the same accounts from the new folder.

On startup, MANCO-BOT checks the installed game files and the SHA-256 hash of the new client. It selects the verified Desktop build for new profiles and upgrades the old Downloads defaults once, including the previously confirmed `ImperioV2.0\ImperioV2.0\HTLauncher.exe` path. Custom locations and saved account data stay intact. To select a different build or go back to V2, use **Choose HTLauncher.exe** and **Save accounts**. MANCO-BOT remembers that choice and ignores game windows from other folders.

MANCO-BOT starts each client directly in its game folder, including automatic reconnects. Imperio Online needs no batch file. Older installations with `IniciarJuego.bat` still supply their two version numbers. Keep the client in **1024 × 768 windowed mode** at **100% UI scale** for login, route tracking and potion refills.

In V2 the expanded map can cover part of the character’s name and health bar. If they overlap, drag the nameplate about 130 pixels left from its default position. MANCO-BOT pauses the return walk when it cannot confirm the character.

Under the numbered tab’s **Profile → Character to select on launch**, enter the exact name and click **Save profile**. An empty field can learn the name from two consecutive in-game HUD readings. If entry needs attention, check the launcher row, correct the game or profile, and use **Launch selected** to retry. **Stop** cancels entry for that slot. **F10** cancels all pending entries.

Windows encrypts saved account details for the current Windows user. Clear both fields in a slot and save to remove the account.

Both usernames and passwords are hidden when MANCO-BOT opens. Toggle **Show usernames and passwords** on the Launcher login tab to reveal or hide them together. Check the window numbers you want and click **Launch selected**, or click **Launch all saved**. The same button appears immediately after **Stop** in the fixed bottom bar on General and every numbered game tab. Save edited accounts first. MANCO-BOT opens each missing requested slot and checks existing stopped slots for their expected characters. Starting MANCO-BOT with `--launch-saved` launches all saved slots. Each new instance uses its selected window number and signs in when responsive, even if a different window finishes loading first.

**Process name** on each launcher login row controls the executable listed in Task Manager’s **Details → Name** column. Leave it blank for `HTLauncher-1.exe`, `HTLauncher-2.exe`, and so on, or enter a name such as `Mage`. Save the account and launch it from MANCO-BOT. MANCO-BOT creates a copy beside the selected launcher and verifies it against the original before each launch. For games that require the original filename, enter `HTLauncher`. The game window and MANCO-BOT tab still use the account number.

After a game patch, MANCO-BOT can replace an older default numbered copy of the same product when that game has exited. It keeps the old file as a unique `.bak` beside the launcher and checks the replacement against `HTLauncher.exe` before starting it. A previous version found running at startup keeps its slot until it exits. If a custom process name or an unrelated file conflicts, choose a different name.

1. Open the application you want to control.
2. Run `MANCO-BOT.exe` from the repository root. Open the character’s numbered tab and choose **Repeat keys**. Enable the function keys your game uses in the **Skill** column. Each starts unchecked. For a manual target, use **General → Repeat keys**.
3. Set each key's interval in seconds (0.1–86400), then select **Start**.
4. Press **Ctrl+Shift** together and release both keys to start or stop, even with the game focused. Either side of the keyboard works. **F8** also toggles the bot and **F10** stops it. Each key waits its interval before its first press.

A small **BOT OFF - Start** / **BOT ON - Stop** button appears inside the selected game while that game is in the foreground. It hides when you switch to another app, minimize/close the game, or pick a pixel. It follows the game's position and stays within its client area, including when MANCO-BOT's main window is minimized. Configure the target and keys first, then click the button's main area to toggle the entire bot. Its state follows the Start/Stop buttons, hotkeys, and automatic stops.

Drag the header to move the button inside the game. Drag its **bottom-right resize grip** to change its width and height. Size and position within the game save automatically. Clicking, dragging, and resizing keep the game focused. Use **Show on/off button on the game** in the main window to enable or hide it. Closing MANCO-BOT also closes the button.

The modern game widget shows a running/paused/off badge, the selected process and PID, delivery mode, sent-key count, enabled-key count, elapsed session time, and health/mana color-check states. Its default size is 300 × 160; existing saved sizes are preserved. Compact sizes keep the toggle and basic statistics, while larger sizes reveal the target and health/mana details. These are color-check states, not estimated HP/MP percentages.

Keep the floating button away from your watched health/mana pixels so it does not cover them.

You can edit active repeating-key intervals and health/mana cooldowns while the bot runs. Press Enter or leave a numeric field to commit typed values; arrow-button changes apply immediately. A changed repeating interval starts a full new delay for that key, while unchanged keys keep their schedules. A health/mana cooldown change keeps the last successful send time and current color confirmation.

Open **Profile** to change the floating widget’s stopped and running labels. Changes apply immediately and save automatically. Blank labels use the defaults. Stop the bot to change the target, enabled keys, input mode, or pixel calibration.

For automatic healing and mana, select **Auto heal / mana**:

1. Select your game window and uncover it for calibration. A partly filled bar works.
2. Under **Health**, click **Mark bar area…**, drag around the entire bar interior and click a filled pixel on a row clear of text. Repeat under **Mana**. Each selection saves both the area and the fill color.
3. Open **Thresholds…** for Health or **Thresholds / reserve…** for Mana. Choose the percentage at which recovery starts and the percentage at which it ends.
4. Choose a **Key**, **Tolerance** (allowed difference in each RGB channel, 0–255), and **Cooldown (s)**. Enable the recovery rules you want and press **Start**.

The detector checks about five times per second. Automatic HUD detection recognizes both fill shades of the Imperio V2 health and mana bars. Manually marked areas use the color you picked. Three readings below the start threshold trigger recovery. The key repeats at its cooldown until the bar reaches the recovery target. Keys assigned to enabled recovery rules are excluded from unconditional repeating. If both checks share a key, one successful send starts both cooldowns.

**Automatic potion refill** is optional. Stop the numbered tab and open **Auto heal / mana**. Configure either or both refills, save and start the tab again.

- **HP refill…** recognizes red HP potions. Select the enabled rule that uses your potion, **Critical health** by default or **Health**, then check **Auto refill the selected slot with red HP potions**. The dialog shows the key for each rule. Choose the potion shortcut even if the other rule uses a healing skill. HP refill supports number-row keys **1–9**.
- **Mana refill…** recognizes blue potions, including **400 and 800 mana**. Enable **Mana / blue bar** with key **0**, then check **Auto refill mana slot 10**.

Each refill checks every 10 seconds by default and checks sooner after repeated potion presses without a detected increase. Keep the 1024×768 game unminimized with the numbered skill bar on the left. Leave the character name, shortcut and inventory grids unobstructed and close other in-game panels.

The bot requires three empty shortcut readings and two matching readings of the same bottle shape in the same inventory cell. It recognizes dimmed red and blue bottles, verifies the drop and leaves occupied shortcuts alone. HP and mana take turns using the inventory. They have separate intervals, inventory options and retry limits.

With automatic inventory opening enabled, the bot can press **I** and take the first matching potion by row. If the main grid has no match, it can open the verified **II** tab in Imperio V2. It checks the expanded grid and the shortcut again before dragging. The close option restores panels the bot opened and leaves previously open panels alone. With automatic opening disabled, open the grids you want the bot to check yourself.

The Dashboard warns about occupied shortcuts, missing potions and failed refills. After three failed drags by default, replace the potion manually or stop and start that tab to retry. **Match to tabs…** copies HP refill with its selected health rule and mana refill with **Mana**.

With **Send keys in the background** enabled, auto heal and mana keep checking while you use another app, even when it fully covers the game. MANCO-BOT reads visible points directly. For covered points it samples the selected window through Windows Graphics Capture. Both bars share one capture session, and the game keeps its focus state. Leave the game open and unminimized. If the game stops providing readable frames, the affected checks wait until frames resume. Background window capture requires Windows 10 version 1903 or later.

Saved single-pixel recovery rules keep working until you mark an area for that rule. The reconnect alert still uses a single pixel from the disconnect screen.

**Send keys in the background** is on by default. You can use other windows or minimize the target while its timers keep running. The presser posts key-down/key-up messages directly to the selected target (or its focused child control), without activating or restoring it. The **Sent** count reports pairs accepted by Windows; the target application decides whether to act on them. Closing the target stops the presser. Stop before changing enabled keys or delivery mode; timing edits remain available while running.

Uncheck that option to use foreground mode. Start brings the selected window forward. Timers pause whenever another window has focus, the target is minimized, or Ctrl/Alt/Shift/Win is held. Returning to the target restarts the intervals. MANCO-BOT sends scheduled **F8** and **F10** directly to the game window in both modes. Pressing those keys on your keyboard still toggles the bot or stops all games. Other foreground keys use `SendInput`.

Some games use raw input or DirectInput and ignore background key messages. This mode cannot force those games to accept them and never falls back to sending keys into whichever window you are using. Windows can block messages or input to applications running at a higher privilege level; run both apps at the same privilege level.

From **General** or any numbered game tab, open **Repeat keys** and choose **Match to tabs…**. Pick one key or all 23, check the destination games, and click **Match now**. The dialog title identifies the source. This copies each chosen key’s checkbox and interval once and saves them in the selected profiles. Running games apply the change immediately. Each tab can then be edited independently.

From the source tab, open **Auto heal / mana → Match to tabs…**. The default **All recovery and alert settings** copies health, mana, critical health, EXP and the reconnect alert. It includes enabled states, coordinates, sampled colors, tolerances, keys, cooldowns, marked bar areas, thresholds and mana reserves. To copy those settings, all repeat keys and both mob lists together, select **All repeat keys, recovery, alerts and mob targets** from either match dialog. Check the destination games and click **Match now**. An out-of-bounds sample skips that destination’s entire update and the status line identifies it. Fixed coordinates work best when the games use the same HUD layout.

Shared settings save to `%LOCALAPPDATA%\NeoimperioKeyPresser\settings.json`. Each numbered game saves its own configuration in `games\<number>.json` under that folder. A new slot starts with repeat keys and recovery rules off. Existing slots reload their own saved rules. In **General**, **Start** starts all open numbered accounts that are ready, and **Stop** stops their bots. Each numbered tab’s buttons control that game individually. With no numbered accounts open, General’s buttons control its selected manual target.

### Choose which mobs to attack

MANCO-BOT recognizes both the original target panel and the gold-edged Imperio V2 panel below mana. The V2 panel has a black background, including the empty part of a damaged mob’s HP bar. With a name filter active, the bot checks the frame, centered name and red strip before sending attacks. If only E and F are firing, check the current target and status in **Mob targets**.

Open the character’s numbered tab and choose **Mob targets**. **Use block list** starts on with **Avara Kara** in the list. Clear the checkbox to ignore blocked names immediately. In **Normal targeting**, the character then uses its configured targeting and attack keys even when the name below mana is unreadable. Checking the box again restores blocking with the same names. Add one full name per line, or use **Block current target** while the name is visible.

Choose **Only attack allowed mobs** to use the whitelist. Type names under **Allowed names** or use **Add current to allowed**. An empty whitelist holds all attacks. A name on both lists stays blocked while **Use block list** is checked. Matching ignores capitalization and extra spaces.

Enable **E** under **Repeat keys**. When an attack is due against a confirmed blocked mob, MANCO-BOT presses E immediately and restarts E’s timer. If the same blocked mob stays selected, it retries after a short delay. Scheduled attacks stay pending until two fresh readings confirm an allowed target. The block list recognizes both **Avara Kara** and **Avarakara**.

**Lock E retargeting** is on by default. Outside a blocked-target switch or a pickup, E keeps running at its configured interval, including during a mana reserve and when the target is blank or unreadable. Clear the lock to keep an allowed target selected and let the filter decide when to press E. Both modes skip blocked mobs. Disabling E holds attacks against blocked mobs until you change targets.

The tab shows the current target and what MANCO-BOT is doing. While a name filter is active, it holds attack keys when a target is blocked or unreadable and verifies the target again after selecting another. Each character keeps its own lists and toggle setting.

### Pick up loot when a mob dies

In the character’s **Mob targets** tab, turn on **Hold F for 1.5 seconds when a mob dies (overrides timed F)**. This option starts off and works with either targeting mode, even with both lists disabled. It overrides the timed **F** repeat and restores the saved interval and short press when turned off. You can leave F unchecked under **Repeat keys**.

MANCO-BOT watches the red strip below the mob’s name, under your mana bar. A scheduled E waits for a pending HP reading. When an allowed mob reaches half HP or less, the bot gives it up to 1.2 seconds to die before switching targets. A visible empty strip after a living target triggers pickup. If the name also disappears, the bot requires a recent HP drop or two readings at half HP or less. A covered panel, stale reading or target switch clears the previous evidence.

**Holding F (1.5 s)** shows the mob’s name while pickup is active. The bot repeats F-down during the hold so it can reach items that appear a moment later. E and scheduled attacks wait for F-up, even with **Lock E retargeting** on. Recovery keys and other games keep running. Another confirmed kill extends the hold to 1.5 seconds after the latest kill. Stopping, pausing or switching the option off releases F early. **Sent F** reports the key action. Check the game’s pickup messages to confirm which items you received.

### Record the walk from respawn to the farming area

Open the character’s numbered tab and select **Farm route**. From **General → Dashboard**, you can also select the character’s row and click **Farm route**. Every character already has the same Mandara, Jina, and Shambala routes. Record a walk only to add or replace a path.

1. Leave **Record my walk after each respawn** checked. For a character already at spawn, click **Record from here** once. Stand still until the first breadcrumb appears. MANCO-BOT finds the map’s X/Y readout automatically in the 1024 × 768 game window, including after you drag the map.
2. Keep the game unminimized. MANCO-BOT reads X/Y on the small or large map anywhere inside the game window. Starting a recording or following a route opens the large map to identify Mandara, Jina, Shambala, or a learned map. After that, you can move the map or switch to the small view while walking. Opening the **Farm route** tab alone leaves the map as you set it.

   For an unlabeled map such as **Exilio**, stop the bot for that character, show the large map and choose **Learn map…**. Type a name, choose **Mark landmark…** and drag around a distinctive road junction, shoreline or fixed label. Avoid the player arrow and moving icons. If **Record from here** was already waiting, stand still until the bot confirms the same character, map and position twice. Otherwise, choose **Record from here** at spawn.

3. Walk to the farming site with the map visible. Each new sampled position adds a dot to the **Farm route** trail. Standing still keeps one dot, and walking back through an earlier spot records the return leg. Recording continues when you switch MANCO-BOT tabs. The floating widget’s statistics line shows your latest X/Y and breadcrumb count.
4. If the map landmark or X/Y disappears, keep walking. MANCO-BOT skips unreadable or inconsistent readings. If it loses track of the character or detects an unexpected jump on the small map, it uses the large map to confirm the location again. A gap longer than 30 coordinate units appears as a break in the trail.
5. At the farming site, stop walking and click **Save farming route** once the endpoint is verified. Saving replaces that map’s path for **all characters**. **Cancel recording** keeps the previous save.

### Follow a saved route after death

The status bar at the top of **Farm route** stays visible while you scroll. On manual and automatic walks it shows the current action, the next waypoint and how far away it is. A wait shows what has to change before movement resumes. For example, **1/2** means one reading passed and the bot needs a second confirmation. **No movement** means X/Y stayed the same after a step. The retry count and next action show whether the bot is still trying to get around an obstacle. At the farm, the bar shows current HP and arrival confirmation progress, then reports when combat resumes.

Turn on **Return after death** at the top of each character’s **Farm route** tab. All characters have access to the same paths, even with this switch off. **Profile → Auto-respawn on death** controls who clicks **Aceptar**. Whether you click it or MANCO-BOT does, MANCO-BOT opens the map if needed, verifies the living character and position, then joins the closest part of that map’s route. A saved return takes priority over recording a new route. To record a replacement walk, disable **Return after death** before the next death.

During an automatic return, targeting, attack skills and loot stay paused until arrival is confirmed. Enabled HP and mana shortcuts can still fire at their configured thresholds when fresh readings verify the character, map, position and bars. Dialogs, inventory, camera drags and portal transitions suspend those shortcuts. A second death requires two matching readings of zero HP and the death dialog. MANCO-BOT checks the spawn again before starting over and allows up to two retries per return.

If **Inventario** is open at respawn, MANCO-BOT confirms the same character and inventory twice, then presses **I** once in that game window. This also works with the second bag expanded and the map hidden. After two clear images, the bot checks the map again and uses **M** if needed. If the inventory stays open for four seconds, the return pauses and reports the problem.

- For a manual return, stop that character’s bot and click **Follow saved farm route**. MANCO-BOT reads the character’s current map and selects its route automatically, even when the editor shows another map. Both manual and automatic returns recognize the alternate Mandara spawn near 494/190.
- You can join partway along a route. MANCO-BOT checks all the saved breadcrumbs and generated waypoints within **60 units** on the verified map. It walks to the closest point and follows the remaining route toward the farm. A smaller **Spawn radius** setting still applies when the first point is closest. If you are outside the route, move near any breadcrumb and stand still for two matching position readings.
- You can open the game map to inspect your position while viewing the idle **Farm route** tab or while a return is paused. MANCO-BOT leaves the map open during inspection.
- For a custom death dialog, use **Learn death prompt…** while the bot is stopped. Mark the death message and then the respawn button on the frozen preview.
- The cyan line shows the saved route. A yellow line traces the character's actual X/Y as it walks. A break in the yellow line marks a stretch where MANCO-BOT could not verify the coordinates.
- If the large map puts X/Y over chat, MANCO-BOT uses **M** to switch to the small map. It waits for each map change and resumes the same waypoint only after reading fresh coordinates. If it needs the large map again and chat still covers X/Y, it tries moving the map to the right. The large map verifies spawn, the Shambala portal and landing, and arrival at the farm.
- Manual and automatic farm walks stop inside **Farm radius**, a circle centered on the final saved X/Y. The default radius is **7 coordinate units**, including the boundary. For example, Jina’s 193/819 farm includes both 196/819 and 200/819. After a respawn, two fresh readings must show the same living character inside the circle on the correct map with no death prompt. MANCO-BOT then hides the map and resumes hunting even at 1% HP. If the display is unreadable, confirmation restarts when the readings return. **Stop** or **F10** cancels recovery.
- On the included Jina, Mandara and Shambala roads, a nearby detour triggers short steps back toward the current section of the saved road. The status bar shows the return coordinates, distance and retry count. If a step leads farther away, the bot tries to reverse it. If blocked, it tries alternate angles and keeps the pending waypoint until the character rejoins the route.
- On a recorded walk, MANCO-BOT tries **at least 10 ground clicks** while clear ground is available before giving up on a direction. It can then rejoin at the nearest breadcrumb after two matching readings. Attacks stay paused until the bot confirms arrival.
- A **short step** of up to three map units counts as movement. At close zoom, even a one-unit change helps aim the next click toward the route. Two consistent short steps covering at least three units in total can confirm the camera direction. A single slide cannot change an established heading. If the first two clicks produce no movement, the bot tries the opposite side. It tracks up to 15 recent positions to detect loops and measures movement speed and the time between map readings.
- On a straight recorded stretch, a forward step up to six units beside the road can confirm that the character passed an intermediate waypoint. If the character ran parallel to the road for several waypoints, a verified return to that straight section can clear the earlier markers together. Bends, gaps, portals and the final farm circle keep their own arrival checks.
- After one missed click, the bot tries nearby ground along the measured heading. If the large map covers the next click and the health panel leaves no room to move it, the bot checks the map twice before switching to the small view. When needed it can hide the map with **M**, verify clear ground twice for one click and then reacquire X/Y. Repeated stops off the road trigger attempts at different points on the same recorded stretch. Near a blocked waypoint the bot can try a short step parallel to the road if the next section continues straight.

**If a farm walk gets stuck**, the status bar shows how long the character has gone without confirmed progress. Two fresh readings must show the character at least half a map unit closer than its previous best distance to the waypoint. This allows a one-unit step toward a diagonal target to count. Repeatedly walking between the same two spots cannot keep extending the timer.

| Time without progress | Recovery when the ground and map can be verified |
| --- | --- |
| 3 seconds | Try another forward angle after repeated stops or a loop. If the expanded map loses X/Y, verify its position twice before resizing it with M. |
| 6 seconds | Try a diagonal step around the obstruction. |
| 10 seconds | Back up once where there is room and try the other side. Another retreat on this leg requires a new best distance. |
| 15 seconds | Save a stall report and measure the camera again. |
| 25 seconds | Look for a reachable point on the same stretch. On a straight recording, aim a few units past a blocked waypoint and verify the crossing before advancing. |
| 40 seconds | Save another report. A custom walk can switch to a recorded alternative or try a previously successful detour. |
| 60 seconds | Recheck X/Y twice and restart a recorded walk from the nearest reachable breadcrumb on this section. Included roads can step back toward the last safe point. |
| 120 seconds | Stop movement and report the map and pending waypoint. An automatic return stays paused on the dashboard. |

Switching paths or rejoining does not reset the timer. The bot checks the character, window and map before moving. Portals and unrecorded gaps need separate confirmation. An explicit wait for a manual waypoint stays in place until verified.

**Route camera.** Before the first step of each manual walk, automatic return or restored route, MANCO-BOT holds the right mouse button and drags straight down in that character’s game window. On farm routes it then scrolls in toward the closest view and backs out eight wheel notches to expose more ground around the character. It waits for fresh coordinates before moving. Two matching images of NPC chat or the V2 skill book can authorize Escape. If the map closes first, the same uncovered skill book needs two new images before another Escape. Move unidentified panels aside manually. Recording a route leaves the camera alone.

**Restart or reconnect.** Each automatic return saves its pending waypoint under `%LOCALAPPDATA%\NeoimperioKeyPresser\games\return-checkpoint-<slot>.json`. A checkpoint lasts 15 minutes. Resuming requires the same character, map and route version, plus two fresh position checks. A held walk can rejoin at a nearby breadcrumb on the same section. A pending portal or unrecorded gap still requires a verified crossing. Stopping the account manually, arriving at the farm or reaching the two-minute limit clears the checkpoint.

After a verified saved-account login without a checkpoint, an account with automatic return enabled has up to 15 seconds to confirm a saved spawn. If two readings confirm an open inventory, the bot can press **I** once and waits for two clear frames. Two fresh, matching full-map readings must show the expected living character inside the spawn and outside the farm. The bot then follows the usual route. Otherwise it resumes normal monitoring. Attaching to an already open game or recording a route skips this check.

**Route movement uses background mouse clicks only.** This applies to automatic returns, saved farm routes, navigation paths and **Go to X/Y**, including older recordings with WASD enabled. MANCO-BOT checks X/Y after each click and can try another exposed spot if movement stalls. It can restore a minimized game without activating it to read coordinates. Map (M), inventory (I), dialog and combat controls remain separate.

For other walks, **Save this spot** saves a destination, **Go to X/Y** walks there, and **Record navigation path** and **Follow navigation path** let you record and replay a general path while combat is stopped. Both recorders keep collecting good points if you switch tabs or a coordinate reading fails. During replay, if a long stretch was never recorded, walk to the first displayed waypoint beyond the gap and MANCO-BOT continues there.

### Shared farm routes

Every game tab uses the same primary farm route for each map. After death, the verified map selects the route, even if the editor shows another map. Changing a path, landmark, **Spawn radius**, or **Farm radius** updates that map in all tabs. Each game slot keeps its own **Return after death** and recording settings.

**Backup paths.** For a continuous custom route, choose **Record from here** inside the same spawn area, walk a different way to the same farm circle, select **Alternative 2** or **Alternative 3**, then choose **Save alternative**. The ordinary **Save farming route** button replaces the primary. Use **Follow alternative** to test a path or **Remove alternative** to delete it for all characters. Switching requires two matching readings near a valid path. The bot tries each later slot at most once per walk, with at least 40 seconds between switches. Changing the primary path or landmark invalidates its backups. Included roads, portal crossings and manual gaps use their own recovery rules.

**Review a walk.** In **Farm route**, choose the map and open **Route report** for the primary or **Report** beside the selected alternative. Check recurring trouble spots and the reason for each stop. Use **Replay** or drag the slider to inspect positions, targets, mouse clicks and predicted landings without sending inputs. **Screenshot** is available when a stall or failure had a fresh, verified game image. Chat and lower controls are masked. Reports stay on this PC and include the character name.

MANCO-BOT stores these files under `%LOCALAPPDATA%\NeoimperioKeyPresser\games\routes\`.

| File | Contents |
| --- | --- |
| `shared\route-Mandara.json`, `shared\route-Jina.json`, `shared\route-Shambala.json` | Separate paths, landmarks, steering mode, and radii. New maps get their own shared file. |
| `shared\alternative-<slot>-<map>.json` | Optional backup paths for the current primary recording. |
| `camera\*.json` | Movement scales from completed walks, checked against the character, map, path and a fresh measurement. |
| `diagnostics\` | Up to 48 reports, keeping each character’s latest failed walk and sharing remaining space across characters. Each report holds up to 256 observations and may include a game screenshot. |
| `shared\detours-<map>-<path hash>.json` | Up to 32 short detours per road, shared after a successful return to the road and confirmed farm arrival. They expire in seven days. A failed detour is discarded. Changing the path selects a separate file. |
| `<slot>\preferences-<map>.json` | Legacy movement and HP fields, retained for compatibility |
| `<slot>\manual-<map>.json` | This game’s general navigation recording and saved spot |
| `<slot>\settings.json` | This game’s return and recording switches, death prompt, and defaults for new maps |

MANCO-BOT preserves earlier per-slot farm files. Old WASD preferences are ignored. The old **Resume HP %** field is retained for compatibility and no longer delays combat. Shared paths take precedence over older recordings for the same map. Each replacement keeps the previous file with a `.bak` suffix. An unreadable route is skipped and reported on the Farm route tab. To restore it, close MANCO-BOT, keep a copy of the damaged file, and copy the matching backup back to its original filename. Restart MANCO-BOT to reload external file changes.

The included roads use background clicks and separate obstacle recovery. Mandara follows 51 points from 507/175 to 331/166. Jina follows 49 points from 335/821 to 193/819. Shambala follows 85 points from 122/512 to 132/325 via the portal. Replacing one of these walks with different coordinates switches that map to ordinary navigation, which requires manual help across gaps such as teleports.

The **Spawn radius** defaults to 60 units for included roads and recorded farm routes, including existing shared routes when first upgraded. Stand still within that distance of the first saved point for two fresh, matching readings. Exactly 60 units counts. Short routes use a smaller limit to keep the spawn and farm areas separate. You can lower the radius for any map. **Farm radius** controls arrival separately.

Every farm walk starts by measuring the current camera direction with a short ground click. That first step can go sideways or backward when the view has rotated. A previous walk can refine the movement scale only after a matching fresh measurement. MANCO-BOT compares the predicted landing with actual X/Y, aims farther along straight stretches and shortens steps near turns or after a camera change. Farm clicks stay at least 80 pixels from the character’s feet and clear of chat and hotkeys.

The Shambala return starts after two matching readings inside the saved spawn radius around 122/512. From a nearby spawn such as 129/512, MANCO-BOT joins the road toward 115/512. If an NPC or building blocks the way, it tries other directions, backs up when needed, and follows the side of the obstruction until it can rejoin the road.

On the approach to Ciudad Anu, MANCO-BOT moves the map left so the portal menu leaves X/Y visible. The portal can open early at 82/511 or 82/512. If the map obscures the menu, MANCO-BOT verifies the character’s position twice and briefly hides the map with a background M. It checks the complete free **Entrada a Shambala** row twice before clicking once. It then restores the map and confirms two matching readings within 20 units of 171/369. The river walk starts from the actual landing and ends at 132/325. Other routes never search for or select that portal.


### Text triggers

#### Auto text

In a numbered character tab, open **Text triggers** and enter your local chat messages in the field beside **Auto text**. Separate messages with commas. Set **Every** to the number of seconds between messages (1 to 86,400, initially 60). Start the character and check **Auto text**. The first message waits one interval. With `Hello, How are you, I'm fine` and 30 seconds selected, the character sends `Hello` at 30 seconds, `How are you` at 60, `I'm fine` at 90, then `Hello` again at 120. Extra spaces around commas and empty entries are ignored.

Uncheck **Auto text** to edit the list or use **Send once** for a single real message while the timer is off. Each character saves its own list, interval and switch. **Match to tabs…** and profile imports leave outgoing messages alone. You can use this feature without marking a text area.

Keep the game unminimized with its normal 1024 × 768 chat bar visible. MANCO-BOT checks the character, local chat and empty input, presses Enter, types directly into that game, checks for a visible draft and presses Enter again. It leaves your clipboard alone. It skips an occupied chat box and waits during recovery, item drops and pauses. If typing starts but the draft cannot be verified, check that character’s chat before restarting it. A submission tells you the bot sent Enter. The game controls delivery.

#### Incoming text rules

In a game tab, open **Text triggers**, select **Loot / messages**, **System warnings**, or **Combat log**, and choose **Mark text area…**. Each area has independent filters and rules. Existing text triggers appear under **Loot / messages**. Drag tightly around a message line or a few lines of chat. Select **Green text filter** for green warnings such as `Nakhara esta apunto de romperse.` and **Gold text filter** for gold rewards such as `Gano 37 oro`. Enable both to watch both colors in the same area, or clear both for grayscale OCR. **Freeze / read once** captures the marked area while the bot is stopped. Edit a phrase, filter or action, then click **Test frozen rules** to see the recognized line and the proposed action on those same pixels. The tester sends no input. A phrase such as `de romperse` matches the warning even when the item name changes.

In the blank row, enter a phrase, choose an action, and check **Use**. Actions can send a key, play a sound, flag the account on the dashboard, pause repeat keys or buffs, or stop the account. **Clear alert / resume** clears the text flag and resumes features paused by text. A stopped account needs **Start**. For example, **Gano # oro** matches both **Gano 37 oro** and **Gano 42 oro**. You can add different phrases with different keys. Matching ignores case, accents and punctuation and stays within one recognized line. Two consecutive readings of the same matching line queue its key once. A changed amount can trigger again. An identical line can trigger again after it disappears for two readings. Keys assigned to enabled **Send key** actions are excluded from unconditional timed repeats.

The latest reading is shown on the tab. Background mode reads from the selected game even if covered. Keep the game unminimized. **Match to tabs…** copies the area, filter and rules to your selected accounts. Profile backups also include them.

Select **Inventory count** and drag **Mark text area…** around just the stack digits. Enable **Warn below** and set a limit. Two consecutive low readings sound a warning and flag the account. A readable count at or above the limit clears it. Missing or ambiguous digits show **Stack unknown**. Each account supports one inventory slot.

### Valuable Loot

Under **General → Valuable Loot → Shared watchlist**, choose **Add item…**, enter the full item name as it appears after `Adquirió`, and save. Sound is optional. The list applies to every running numbered game with a confirmed character. **Track pickups** pauses or resumes all loot monitoring. **Show alerts** controls the banner.

**All upgrades from** defaults to **+4**. Select a minimum from **+1** through **+15** to include upgrades on any item, even when the named list is empty. A threshold of +4 includes Katar+4 and Katar+5 and skips Katar+3. A plain item still needs a watchlist entry. A disabled base name excludes that item's upgrades too. **Off** limits pickup messages to exact names on the list.

MANCO-BOT reads gold pickup lines in each game's **Text triggers → Loot / messages** area, using the standard 1024 × 768 message area when none is marked. It leaves your existing filters, actions and key timings alone. Matching ignores accents and case. The first reading establishes what is already on screen. A pickup can be missed if the text is covered, misread or scrolls away between readings.

For an optional inventory check, open **Inventario** in an unminimized 1024 × 768 game. Select an item on the watchlist, choose **Mark item…**, select the game and click its icon on the frozen image. Save after checking the preview. To track a stack, enable **Mark stack digits too** before marking the icon, drag over the digits with room for more digits, and check the number shown. An icon without marked digits counts as one unit per matching slot. Identical artwork can be ambiguous.

**Verify visible bags** reads the first grid and the expanded second grid. **Auto-hover items** checks visible items in background games by reading the upgrade in the tooltip title. Hovering leaves the desktop pointer in place and sends no clicks. The game must be unminimized at 1024 × 768. Checks pause while the game has focus, during potion handling and during an F pickup. With auto-drop enabled, watching **Live preview** lets cleanup continue in the background. Moving the pointer over a tile or taking control pauses cleanup for that game. With auto-drop off, Live preview pauses all automatic hovers. Keep the inventory visible long enough to scan it.

**Auto-drop gear from bag II (all games)** is a separate, shared option. It starts off and asks for confirmation before enabling automatic drops. Dropped items may be lost permanently. Enable **Track pickups**, **Verify visible bags** and **Auto-hover items** and leave the inventory open in background games. MANCO-BOT can expand the verified **II** tab. Only the 24 cells in the lower grid are eligible for cleanup. The first bag and equipped slots are never used as a drop source.

- Only positively identified clothing, earrings, necklaces, rings, bracelets and weapons qualify. Required character level is ignored. Potions, materials, other categories and unreadable cards stay in the bag.
- A **Valioso** or **Valiosa** label protects any item, even below the upgrade threshold. MANCO-BOT looks for the label on both tooltip readings and in the confirmation window. If the warning appears in the confirmation window, cleanup pauses without accepting the drop.
- All named watchlist entries, including disabled entries, and marked icons are protected. **All upgrades from** also protects that upgrade and higher. For example, with +5 selected an unlisted +4 weapon can be dropped and a +5 weapon stays. **Off** protects all upgraded items from automatic drops.
- MANCO-BOT checks the owner, grid, icon and complete equipment card twice, drags to the center and checks the Spanish drop question and both buttons twice. The game omits the upgrade in that question. Both earlier readings must agree on the full name, upgrade and type. The counter only advances after the item leaves its cell.
- When the drop prompt brings the top-right minimap in front of the last part of **Inventario**, MANCO-BOT verifies the map border and toolbar, the visible title, both inventory grids and the original bag II icon. It allows up to six seconds for two consecutive matches and clicks **Aceptar** once. If it detects a mouse button held elsewhere during confirmation, it waits for release and requires two fresh matches within that time.
- If only the item name is readable, MANCO-BOT checks the full equipment card again. Missed bag II readings become eligible for a retry after six seconds, increasing to 30 seconds after repeated misses. Fresh items get priority and retries rotate through the bag. A busy game can take longer to reach a particular cell.
- If a drop question stays open after a verified drag, MANCO-BOT can press **Cancelar** once within 45 seconds of that drag. It requires two fresh matches for the same character, original bag II icon, item name and buttons with the same protection settings. It never retries **Aceptar** on the old question. Two clear inventory readings release the hold. Any new attempt begins with a fresh inspection.
- **Check game** pauses cleanup for the affected character. Questions already open when MANCO-BOT starts, different questions and valuable-item warnings require your attention. Choose **Cancelar** to keep the item and leave the inventory visible. Turning off tracking, bag verification or hovering also disables cleanup.

**Detected** means a pickup message was seen. **Verified** means an inventory reading matched it. **Inventory** can indicate an upgraded item discovered in an existing bag or a confirmed increase in a marked item. Regular marked items start with a baseline and require two readings for an increase. The two sources are paired for 30 seconds for regular items and four minutes for upgrades to allow the initial inventory scan. Moving or trading items can also change the counts.

**Dashboard** and **Session** show the valuable item count and last pickup by character. In **General → Valuable Loot → Daily history**, switch between **Valiosos** for valuable pickups and **Dropped items** for confirmed automatic drops from bag II. Switching views leaves the automatic drop setting unchanged. Each confirmed drop records local time, game, character, item and upgrade. Manual drops, unconfirmed attempts and drops before this update have no records.

Both views let you filter by local day, character or item, sort by upgrade and export the filtered rows across all pages as CSV. **Clear day…** removes the selected date for all characters in the selected history. **Clear all…** removes all dates in that history. Both ask for confirmation, include rows hidden by filters and preserve the other history, watchlist and session counters. The watchlist and valuables history live in `%LOCALAPPDATA%\NeoimperioKeyPresser\ValuableLoot`. The `Dropped` subfolder holds the drop history. All survive a session reset or restart.

The **Total Oro** and **Oro/hora** bar below **Shared watchlist** and **Daily history** shows the same live totals as **Dashboard** and **Live preview**. It includes all open numbered games regardless of the selected history date, character or item filter.

### Automatic respawn

When a running character dies, MANCO-BOT sounds a warning, shows a Windows notification with the character’s name, and highlights that account under **General → Dashboard**. Death warnings also work with **Auto-respawn on death** turned off. Once the death prompt clears and MANCO-BOT sees the same character alive again, the reminder tells you to move them back to the farming site.

The affected game’s taskbar button flashes in the Windows attention color on a confirmed death, a detected disconnect or an unresponsive game. Open that game or click its dashboard row to stop the flash. The flash also stops when the alert clears, including when a return route reaches the farm. If a monitored game exits with an error, its button disappears and MANCO-BOT sends a Windows notification identifying the game.

Click the character’s dashboard row once to dismiss its death or respawn reminder. You can do this while the character is still dead or while recording the walk back to the farm. The next death raises a fresh warning. A configured return route also clears the reminder when it confirms arrival at the farming site.

Each numbered game has an **Auto-respawn on death** checkbox under **Profile**. It starts enabled and saves changes immediately for that slot. MANCO-BOT checks the full Spanish warning about returning to the last saved location, including the V2 layout with “guardado” on the second line. After two matching readings it clicks the warning’s **Aceptar** button once. The next death can trigger another click after the warning clears. **Stop** pauses that game’s respawn monitoring. **F10** stops all games.

With **Auto-respawn on death** off, you click **Aceptar** yourself. **Return after death** controls whether the bot follows the saved path once it verifies the spawn.

### Account profiles and dashboard

Open a numbered game tab and choose **Profile** to give it a nickname such as `2 · Mage`. **Save profile** stores its current keys, intervals and pixel rules in that numbered slot. MANCO-BOT reloads them when the window reopens. **Export profile** creates a portable JSON file for the selected slot. On another PC, open the destination game tab, stop it, and choose **Restore profile**. Launcher credentials and executable paths stay local.

**General → Dashboard** opens by default. It shows how many games are open, running or need to reconnect. Each row shows the account’s status, health, mana, EXP, EXP per hour, level ETA, runtime and alerts. Level ETA and runtime use hours:minutes, including total hours beyond one day. Calibrated bars show percentages as readings arrive. Saved accounts appear as closed when their windows are closed. **Tile on this monitor** arranges game windows on MANCO-BOT’s monitor. **Tile across monitors** distributes them across available monitors. Both preserve each window’s current size and skip minimized or maximized games. Windows can overlap when space is limited.

Each account’s Health, Mana and EXP gauges fill in the colors sampled from its game window. Each percentage is centered inside its gauge and reads green above 50%, yellow from 10% through 50%, and red below 10%. An empty gauge with **0%** is a measured empty bar. A dash means a calibrated bar has no current reading.

The dashboard holds the last readable HP and MP independently through brief capture gaps (four seconds while running, twelve seconds between stopped-account HUD scans). Healing and mana actions still use fresh samples. If every calibrated HP, MP and EXP bar on a running account stays unchanged for five minutes, its **Alerts** column shows the duration and its row flashes amber. A change in any tracked bar clears the alert. A prolonged loss of readings starts a new observation period.

On **General → Dashboard**, one left-click anywhere on an account’s row clears its current alerts, including when the row is already selected. New alerts appear normally. Route recording, reconnect handling, and any pauses set by text triggers continue. Double-click an open account or use **Go to game** to bring its game window to the foreground. A minimized game is restored.

Drag a dashboard column header left or right to change its position. Drag the divider at its right edge to change its width. MANCO-BOT remembers both when you reopen it.

After ten seconds of readable EXP, **EXP / hour** shows percentage points gained per hour during this run. **Level ETA** uses that average and the remaining percentage. A rollover near the ends of the bar counts as a new level, so 98% to 2% adds four points. Unreadable periods contribute neither time nor estimated gains. In **Auto heal / mana → Experience**, set **No EXP alert** in minutes to flag the dashboard row when repeat keys are active and EXP stops advancing. Zero disables the alert. A confirmed gain clears it.

In **General → Auto heal / mana**, the **Match to tabs…** button stays at the top while you scroll. Pick the recovery rules and destination tabs, then choose **Match now** to copy those settings once.

### Controlling several characters

On **General → Dashboard**, **Game FPS cap** defaults to **60**. Choose a whole number from **30 to 60** or clear the checkbox to turn it off. The setting applies when each game starts, including automatic reconnects. To change the limit for an open game, relaunch that game after the dashboard updates. The count shows how many saved games the driver matched. It does not measure live FPS.

MANCO-BOT uses NVIDIA's [per-application driver settings](https://developer.download.nvidia.com/NVAPI/NVIDIA_Driver_Settings_PG-12072-001_v01.pdf) for the numbered `HTLauncher-N.exe` copies in the selected Imperio Online or V2 folder. The cap works before Imperio Online creates `HTVisualSettings.ini`. The original launcher, custom executable names, other NVIDIA profiles, monitor refresh rate and preview refresh interval stay unchanged. MANCO-BOT removes its profile on normal exit or when the cap is turned off. If NVIDIA is unavailable, games can still launch without this cap.

**General → Live preview** shows open numbered games. Choose 2, 4, 6, 9 or 12 games per page and a refresh interval of 0.5, 1, 2 or 5 seconds. MANCO-BOT remembers these settings. The game you interact with refreshes faster while you control it. Captures stop when the page is hidden or MANCO-BOT is minimized.

The footer shows **Total Oro** and **Oro/hora** across all open numbered games, including those on other preview pages. When some balances are unavailable, it shows how many are visible. **Start**, **Stop**, **Launch all saved**, **Force close all games** and the running account count stay below the totals, just as on Dashboard.

The grid adapts to the window size and the number of open games on each page. For example, seven games on a wide display can use a row of four and a centered row of three. Each preview keeps the entire game image in its original proportions. The name, map, HP and status sit below it on one or two lines.

- **Click the game image** to send that click immediately and direct keyboard input to that game. A white outline and the game number above the grid show which game has keyboard control. Left, right and middle buttons support holding and dragging. Scroll over an image to send the wheel to that game without changing keyboard control.
- **Double-click** to restore and open the game. On the image, the first click goes to the game. Double-click the name, status area or dark margin to open it without sending a game click. Minimized games show a placeholder until restored.
- **Switching tiles, leaving Live preview, switching applications or pressing F10** releases held buttons and keys. F8 and Ctrl+Shift toggle the controlled game. F10 still stops all games.

Preview input uses background window messages. A game that requires foreground input may ignore some controls. MANCO-BOT suspends input during automatic login and recovery from a frozen or disconnected window. After a game resizes, wait for an updated image before clicking.

The border shows each character’s state. Green indicates farming, blue indicates recovery or login, amber indicates a pause or warning, red indicates a death, low HP or connection problem, and gray indicates an idle game. The caption shows the last map recognized for that character. A dash means no reading is available. The preview never opens the map.

On **General → Dashboard**, select **Mini panel** to keep the controls visible above the games. The online count shows verified characters in responsive, connected windows out of all open and saved slots. Drag the panel by its title bar and resize it from the edges. MANCO-BOT remembers its position, size and visibility. Click an open character to switch to that window, use **Problems** to filter the list, or click **Dashboard** to return to MANCO-BOT.

The mini panel shows **Total Oro** and **Oro/hour** across all open numbered games, even when **Problems** filters the list. A count such as **(5/7)** means five of seven open games contributed to that figure. A dash means no readings are available yet. Each game needs 30 seconds of readable balances before it contributes an hourly rate.

- **Start all** starts the open numbered games with their own profiles.
- **Pause all** suspends combat, buffs and text-trigger actions. Automatic healing, mana and recovery continue. **Resume all** leaves stopped games alone. The same pause control is on the dashboard.
- **Stop all** works like F10. It stops keys and navigation, cancels pending login attempts and suspends automatic game recovery.

**General → Session** keeps separate totals by slot and character until you reset the session or exit MANCO-BOT. Select a character to filter the totals and the 500 most recent history entries. Reopening a game in its slot preserves its totals. Repeated potion presses and gains are grouped for readability.

Double-click a row in the character totals or activity history to bring that character’s game to the front. This also restores minimized windows. If the game has closed or its slot now belongs to another character, MANCO-BOT leaves the other windows in place.

Below the activity history, **Total Oro** and **Oro/hora** show the same combined balance and hourly rate as **Live preview**. The footer includes all open numbered games even when you filter the tables to one character.

Click any column heading to sort the table. Click again to reverse the arrow. **Character** sorts by name, and numeric columns show the largest values first. **Returns** sorts by completed returns, then by attempts. Missing EXP and Oro readings stay at the bottom. The totals and activity history keep separate sort orders as the session updates or you change the character filter.

Farming time counts active, ready play. Recovery time covers the death and automatic return sequence, including holds. Automatic returns succeed when MANCO-BOT confirms the living character is inside the farm radius. Clearing a warning or recording a route never credits a return. The history also records disconnects, abnormal process exits and frozen games that MANCO-BOT closes.

Mark the EXP bar under **Auto heal / mana** to count confirmed gains in percentage points (pp), including level rollover. Oro earned sums increases between readable balances during a connection. The first reading after reconnect sets a new baseline. Potions count successful **Critical health** key sends. Regular healing is separate. The game may reject a key during a cooldown, so this count can differ from actual inventory use.

### Critical healing and reconnect alerts

Numbered accounts automatically locate the character name, HP and MP wherever the native status panel is visible in the game window. **Follow moving HP/MP panel** is on by default under **Auto heal / mana**. After you drag the panel, the dashboard and recovery rules follow it on the next scan. While its location is unknown, recovery waits for a verified reading. The panel frame can be recognized even with an empty bar. Turn the option off to use fixed bar areas. **Find HP and MP bars…** previews both areas for manual calibration.

**General → Dashboard → Oro** shows each character’s inventory balance in gold between **Level ETA** and **Runtime**. Leave the inventory open to see the amount update. A dash means no recent readable balance. **Total Oro** at the bottom sums the visible balances and shows how many it includes when some are unavailable. Moving the inventory panel does not require recalibration.

**Oro/hora** shows the net change in each character’s wallet per hour after 30 seconds of readable balances. Purchases reduce the rate. Hidden inventories and capture gaps contribute neither time nor gold. Tracking continues when you switch MANCO-BOT tabs and starts over for a different character in the same slot. The footer sums the available character rates.

Enable **Press I after 3 min without Oro** on the General dashboard to open inventory automatically. Each running numbered account waits independently. Any readable balance, including zero, restarts its timer. If Oro stays unreadable, MANCO-BOT waits another three minutes before trying again.

**Percentage bars and mana reserve.** MANCO-BOT spaces 100 sample points across the selected row and compares each with the chosen color using the bar’s tolerance. Five matching points show 5%, and all 100 show 100%. In **Auto heal / mana**, choose **Preview** beside a marked Health, Mana or EXP bar to open a live magnified view. Green dots match the reference color and pink dots miss. The preview displays the match count and estimated percentage from that frame. EXP is display-only. Existing two-point calibrations continue to work. Mark a new area if the HUD moves or changes size inside the game window.

Choose **Thresholds…** for health or **Thresholds / reserve…** for mana. With health set to **start below 40%** and **recover to 65%**, three confirmed low readings start the heal key. It follows its configured cooldown until a reading reaches 65%. Enable the recovery rule to send its key. A calibrated bar can also display its percentage with recovery disabled.

In the mana settings, select which repeat keys spend mana and choose a reserve percentage. A reserve of **30%** pauses those keys below 30% and releases them at 30% or higher. They also wait while the mana reading is unavailable. Healing, mana recovery, and unselected repeat keys keep their usual rules. A reserve of **0** turns the pause off. Profile saves, backups, and **Match to tabs…** carry these settings with the corresponding bar.

Mark the bar once under **Health**. **Critical health** automatically uses that same reading and tolerance. Choose its own **Thresholds…**, emergency key and cooldown. New critical thresholds start at 15% and recover to 30%. Existing critical keys, cooldowns and percentage thresholds carry over. Older separate calibrations remain usable until there is a marked Health area.

Assign the potion to **Critical health** and the healing skill to **Health**. When both are due on the same reading, MANCO-BOT presses the potion key first and the skill key immediately afterward. Each follows its own cooldown and recovery target. If both use the same key, MANCO-BOT presses it once and follows the critical cooldown while critical health is confirmed. Mana and repeating keys wait 150 ms after the last heal.

**Buff renewal** supports one to seven icons per account. With all the desired buffs visible, open **Auto heal / mana**, set **Icons** to the number in the row, and click **Learn row…**. Drag across the full width of the row, covering the artwork above the countdown digits. The preview divides the selection into equal slots. Buff 1 is the leftmost icon. Use **Edit** to select each buff, choose a distinct key, set its tolerance and retry cooldown, and enable it. **Mark buff icon…** lets you recalibrate an individual slot. Learning a shorter row clears and disables the unused slots while keeping their key assignments.

MANCO-BOT looks for each enabled icon across all learned positions, so an icon can shift left when another expires. Seven of nine color samples must match. A continuous second of readable absence allows a recast. Simultaneous renewals are spaced at least 300 ms apart and each buff keeps its own cooldown. Enabled buff keys are excluded from timed repeats. Existing single-buff profiles load into Buff 1. Profile backups and **Match to tabs…** include all seven slots.

**GM notices.** Under **General → Launcher login**, **Click Aceptar on GM notices in numbered games** starts enabled. MANCO-BOT looks for the framed `[GM Noticia]` announcement and its **Aceptar** button anywhere in each 1024 × 768 game window. Two matching readings trigger a background click in that game. If the notice stays open or appears again, MANCO-BOT checks it again before clicking. This works even when another application covers the game. Keep the game unminimized. **F10** pauses monitoring.

**Party invitations.** Under **Launcher login**, **Accept party invitations in numbered games** starts enabled. When a game shows “lo ha invitado a su party” above **Aceptar**, MANCO-BOT confirms the dialog twice and clicks the detected button in that game. It continues watching for more invitations from any player, including while the game is covered. Leave the game unminimized. The party option works independently of disconnect recovery. F10 pauses both.

**Automatic disconnect recovery** is enabled under **Launcher login** for saved, numbered accounts. MANCO-BOT reads the middle of each open, unminimized game window, including covered windows. It looks for the Spanish server connection failure (“conexión al servidor” and “Favor de intentar de nuevo”) above a single **Aceptar** button. Two matching readings trigger a background click on that button. MANCO-BOT also recognizes the game’s play-time-expired notice and clicks its sole **OK** button. MANCO-BOT waits for the original game process to exit before reopening its saved slot and running the normal login sequence. If it is still open after 30 seconds, the launcher row shows **Game still open · check Aceptar**. The replacement resumes its saved keys after the expected character is verified in the game. F10 cancels pending recovery and pauses monitoring until you start a bot, launch an account, or re-enable the checkbox.

Under **General → Launcher login**, **Reopen saved games that stop responding for over 1 minute** is enabled by default. MANCO-BOT checks whether each window replies and separately asks Windows whether the window is hung. Either signal must persist for over a minute, including a fresh minute if the game hangs after accepting a disconnect. MANCO-BOT requests a background close for that window alone. After three seconds it verifies the game and checks the same signal again before forcing the process to exit. Once the original process exits, MANCO-BOT reopens the saved slot and runs the usual login and character checks. A still image alone will never trigger a close.

**Reopen closed or crashed games from this session and recheck every 5 minutes** is on by default. MANCO-BOT checks the process on the next scan after a game tab disappears and reopens the saved slot once the old process exits. A five-minute check also covers all expected games. Failed launches retry after 5, 10, 20, then 40 seconds, with later retries one minute apart. The dashboard's **Alerts** column shows the failure and retry countdown. A missed server click can retry while the intended server is still visible and online.

MANCO-BOT watches saved slots it saw open or that you asked it to launch during this session. Open or starting games keep their slots, and unused saved accounts stay closed. To close a game intentionally, stop its bot first or turn off this option. **F10** pauses recovery for all games.

For **Reconnect alert**, pick a distinctive pixel while the disconnect screen is visible and enable the rule. While that game’s bot is running, three consecutive matching samples sound an alert and identify the account in the dashboard, tab and MANCO-BOT window title. Three readable nonmatching samples clear it.

The original [project overview and vision](docs/project-overview.md) is available for context.

Build on x64 Windows with the .NET 9 SDK, Visual Studio 2022 C++ Build Tools, and a Windows 10/11 SDK with C++/WinRT headers.

```powershell
dotnet build .\TantraBot\TantraBot.vbproj -c Release
dotnet publish .\TantraBot\TantraBot.vbproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o .\artifacts\MANCO-BOT
```
