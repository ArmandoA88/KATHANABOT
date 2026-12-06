# Neoimperio Key Presser

A small Windows app that repeats the number-row keys **1–0** and **E, R, F**, with an individual interval for each key and automatic health/mana pixel checks.

**Auto-number HTLauncher windows** starts enabled. When NeoBot opens, it preserves existing numbered windows and assigns the lowest free numbers to the others in launch order. It checks every second for new instances, even while the bot is stopped. If window 2 closes while 1 and 3 stay open, the next launcher gets 2 and uses login slot 2. The one after that gets 4. Turn the checkbox off to pause numbering. NeoBot remembers your choice when it restarts.

Each numbered HTLauncher window gets its own tab in NeoBot. Open **1**, **2**, or the matching number to set that game’s keys, health and mana pixels, timing, and floating button. Each tab has its own Start and Stop. Switching tabs keeps running games active. Closing a game removes its tab. A replacement with the same number restores that slot’s settings and starts stopped.

**General** contains launcher logins, numbering, and a manual target selector for other windows. Ctrl+Shift and F8 toggle the foreground game, or the selected tab when you are using NeoBot. F10 stops all running games and cancels pending logins.

On **Launcher login**, confirm the path to your game’s HTLauncher.exe, enter each account beside its window number, and click **Save accounts** before opening the launchers. **Add window** adds another numbered slot. Each new game window waits until it responds to two consecutive readiness checks, then receives Space, its username, Tab, its password, Enter and Enter. NeoBot rechecks responsiveness before typing each field. Existing game sessions and empty slots are skipped. **Sequence sent** reports that Windows queued the input. The launcher must accept background keyboard messages. F10 cancels pending logins.

Windows encrypts saved account details for the current Windows user. Clear both fields in a slot and save to remove the account.

Both usernames and passwords are hidden when NeoBot opens. Toggle **Show usernames and passwords** on the Launcher login tab to reveal or hide them together. Check the window numbers you want and click **Launch selected**, or click **Launch all saved**. Save edited accounts first. NeoBot starts one game instance per available requested slot and skips slots already open or starting. Each new instance uses its selected window number and signs in when responsive, even if a different window finishes loading first.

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

1. Select your game window with its health and mana bars filled.
2. Under Health, enter **X** and **Y**, then select **Sample color** to save the reference color at that exact point. Coordinates start at **(0, 0)** inside the top-left of the game window; the control shows the game client's size. You can also select **Pick pixel...** and click a red pixel in the target preview to fill the coordinates and color together. For a left-to-right bar, a point 30% of the way from the left triggers when health drops below roughly 30%.
3. Do the same for a blue mana pixel. The picker saves the actual color under the chosen point, including the bar's shading.
4. Choose the corresponding potion/skill **Key**, **Tolerance** (allowed difference in each RGB channel, 0–255), and **Cooldown (s)** for each check. Enable the checks and press **Start**. No repeating keys need to be enabled.

The detector checks about five times per second and confirms three consecutive samples outside the saved color tolerance before sending a key. It repeats at the chosen cooldown while the pixel stays changed, and stops when the expected color returns. Keys assigned to enabled health/mana checks are excluded from unconditional repeating. If both checks share a key, one successful send starts both cooldowns.

Newly entered or picked coordinates stay at the exact client pixel you selected as the window moves. Editing X/Y requires **Sample color** again before the detector can start. Coordinates outside the current client area pause that check without sampling a different point. Older saved percentage-based points keep their previous resizing behavior until you edit or pick them again. Pick again if the game's HUD layout changes. A preview shows the selected target.

With **Send keys in the background** enabled, auto heal and mana keep checking while you use another app, even when it fully covers the game. NeoBot reads visible points directly. For covered points it samples the selected window through Windows Graphics Capture. Both bars share one capture session, and the game keeps its focus state. Leave the game open and unminimized. If the game stops providing readable frames, the affected checks wait until frames resume. Background window capture requires Windows 10 version 1903 or later.

For calibration, **Sample color** needs the selected point uncovered. **Pick pixel...** needs the whole game client uncovered for its preview. Existing saved coordinates, colors, tolerances, and cooldowns work with background detection.

**Send keys in the background** is on by default. You can use other windows or minimize the target while its timers keep running. The presser posts key-down/key-up messages directly to the selected target (or its focused child control), without activating or restoring it. The **Sent** count reports pairs accepted by Windows; the target application decides whether to act on them. Closing the target stops the presser. Stop before changing enabled keys or delivery mode; timing edits remain available while running.

Uncheck that option to use foreground `SendInput` mode. Start then brings the selected window forward. Timers pause whenever another window has focus, the target is minimized, or Ctrl/Alt/Shift/Win is held. Returning to the target restarts the intervals without replaying missed presses.

Some games use raw input or DirectInput and ignore background key messages. This mode cannot force those games to accept them and never falls back to sending keys into whichever window you are using. Windows can block messages or input to applications running at a higher privilege level; run both apps at the same privilege level.

From **General** or any numbered game tab, open **Repeat keys** and choose **Match to tabs…**. Pick one key or all 13, check the destination games, and click **Match now**. The dialog title identifies the source. This copies each chosen key’s checkbox and interval once and saves them in the selected profiles. Running games apply the change immediately. Each tab can then be edited independently.

From the source tab, open **Auto heal / mana → Match to tabs…**. The default **All recovery and alert settings** copies health, mana, critical health, EXP and the reconnect alert. It includes enabled states, coordinates, sampled colors, tolerances, keys, cooldowns, marked bar areas, thresholds and mana reserves. To copy those settings and all 13 repeat keys together, select **All repeat keys, recovery and alerts** from either match dialog. Check the destination games and click **Match now**. An out-of-bounds sample skips that destination’s entire update and the status line identifies it. Fixed coordinates work best when the games use the same HUD layout.

Shared settings save to `%LOCALAPPDATA%\NeoimperioKeyPresser\settings.json`. Each numbered game saves its own configuration in `games\<number>.json` under that folder. A new slot starts with repeat keys and recovery rules off. Existing slots reload their own saved rules. In **General**, **Start** starts all open numbered accounts that are ready, and **Stop** stops their bots. Each numbered tab’s buttons control that game individually. With no numbered accounts open, General’s buttons control its selected manual target.

### Account profiles and dashboard

Open a numbered game tab and choose **Profile** to give it a nickname such as `2 · Mage`. **Save profile** stores its current keys, intervals and pixel rules in that numbered slot. NeoBot reloads them when the window reopens. **Export profile** creates a portable JSON file for the selected slot. On another PC, open the destination game tab, stop it, and choose **Restore profile**. Launcher credentials and executable paths stay local.

**General → Dashboard** opens by default. It shows how many games are open, running or need to reconnect. Each row shows the account’s status, health, mana, keys sent, runtime and last successful heal and mana use. Calibrated bars show percentages as readings arrive. Saved accounts appear as closed when their windows are closed. Double-click an open numbered account to visit its tab. **Tile on this monitor** arranges game windows on NeoBot’s monitor. **Tile across monitors** distributes them across available monitors. Both preserve each window’s current size and skip minimized or maximized games. Windows can overlap when space is limited.

Health, Mana and EXP percentages are green above 50%, yellow from 10% through 50%, and red below 10%. A dash means no current reading is available. Use **Mark bar area…** in **Auto heal / mana** to calibrate the corresponding dashboard cell.

In **General → Auto heal / mana**, the **Match to tabs…** button stays at the top while you scroll. Pick the recovery rules and destination tabs, then choose **Match now** to copy those settings once.

### Critical healing and reconnect alerts

**Percentage bars and mana reserve.** In **Auto heal / mana**, choose **Mark bar area…** for Health, Mana or Experience. Drag around the whole bar interior, including the empty portion. Click a pixel in the filled portion on a row clear of text and borders. NeoBot automatically spaces 100 sample points across that row and compares each point with the chosen color using the bar’s tolerance. Five matching points show 5%, and all 100 show 100%. The bar can be partly full during setup. EXP is display-only. Existing two-point calibrations continue to work. Mark a new area after moving or resizing the HUD. Picking a single pixel switches a health or mana rule back to single-pixel mode.

Choose **Thresholds…** for health or **Thresholds / reserve…** for mana. With health set to **start below 40%** and **recover to 65%**, three confirmed low readings start the heal key. It follows its configured cooldown until a reading reaches 65%. Enable the recovery rule to send its key. A calibrated bar can also display its percentage with recovery disabled.

In the mana settings, select which repeat keys spend mana and choose a reserve percentage. A reserve of **30%** pauses those keys below 30% and releases them at 30% or higher. They also wait while the mana reading is unavailable. Healing, mana recovery, and unselected repeat keys keep their usual rules. A reserve of **0** turns the pause off. Profile saves, backups, and **Match to tabs…** carry these settings with the corresponding bar.

In **Auto heal / mana**, sample the normal health threshold on a filled bar. For **Critical health**, sample another point closer to the empty end and choose an emergency key. When both heals are due, the emergency key goes first. A different normal heal key can fire on its own cooldown between emergency attempts. If both use the same key, the critical cooldown governs it while critical health is confirmed. The status shows “queued” when NeoBot sends the key. Each heal gives the game 150 ms before mana or repeating keys are sent.

For **Reconnect alert**, pick a distinctive pixel while the disconnect screen is visible and enable the rule. While that game’s bot is running, three consecutive matching samples sound an alert and identify the account in the dashboard, tab and NeoBot window title. Three readable nonmatching samples clear it.

The original [project overview and vision](docs/project-overview.md) is available for context.

Build on x64 Windows with the .NET 9 SDK, Visual Studio 2022 C++ Build Tools, and a Windows 10/11 SDK with C++/WinRT headers.

```powershell
dotnet build .\TantraBot\TantraBot.vbproj -c Release
dotnet publish .\TantraBot\TantraBot.vbproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o .\artifacts\NeoimperioKeyPresser
```
