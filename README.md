# Neoimperio Key Presser

A small Windows app that repeats the number-row keys **1–0** and **E, R, F**, with an individual interval for each key and automatic health/mana pixel checks.

**Auto-number HTLauncher windows** starts enabled. When NeoBot opens, it preserves existing numbered windows and assigns the lowest free numbers to the others in launch order. It checks every second for new instances, even while the bot is stopped. If window 2 closes while 1 and 3 stay open, the next launcher gets 2 and uses login slot 2. The one after that gets 4. Turn the checkbox off to pause numbering. NeoBot remembers your choice when it restarts.

Each numbered HTLauncher window gets its own tab in NeoBot. Open **1**, **2**, or the matching number to set that game’s keys, health and mana pixels, timing, and floating button. Each tab has its own Start and Stop. Switching tabs keeps running games active. Closing a game removes its tab. A replacement with the same number restores that slot’s settings and starts stopped.

**General** contains launcher logins, numbering, appearance, and a manual target selector for other windows. Ctrl+Shift and F8 toggle the foreground game, or the selected tab when you are using NeoBot. F10 stops all running games and cancels pending logins.

On **Launcher login**, confirm the path to your game’s HTLauncher.exe, enter each account beside its window number, and click **Save accounts** before opening the launchers. **Add window** adds another numbered slot. Each new game window waits until it responds to two consecutive readiness checks, then receives Space, its username, Tab, its password, Enter and Enter. NeoBot rechecks responsiveness before typing each field. Existing game sessions and empty slots are skipped. **Sequence sent** reports that Windows queued the input. The launcher must accept background keyboard messages. F10 cancels pending logins.

Windows encrypts saved account details for the current Windows user. Clear both fields in a slot and save to remove the account.

Both usernames and passwords are hidden when NeoBot opens. Toggle **Show usernames and passwords** on the Launcher login tab to reveal or hide them together. Check the window numbers you want and click **Launch selected**, or click **Launch all saved**. Save edited accounts first. NeoBot starts one game instance per available requested slot and skips slots already open or starting. Each new instance uses its selected window number and signs in when responsive, even if a different window finishes loading first.

The interface uses dark navy cards, cyan controls, rose health indicators, blue mana indicators, green running/matching states, and amber waiting states. Open **Appearance** to change the accent with a `#RRGGBB` code or the color picker; the choice saves automatically. Calibrated pixels show both their hex code and RGB values.

1. Open the application you want to control.
2. Run `NeoBot.exe` from the repository root. Open the matching game tab (or select a manual target on **General**) and enable the keys you want.
3. Set each key's interval in seconds (0.1–86400), then select **Start**.
4. Press **Ctrl+Shift** together and release both keys to start or stop, even with the game focused. Either side of the keyboard works. **F8** also toggles the bot and **F10** stops it. Each key waits its interval before its first press.

A small **BOT OFF - Start** / **BOT ON - Stop** button appears inside the selected game while that game is in the foreground. It hides when you switch to another app, minimize/close the game, or pick a pixel. It follows the game's position and stays within its client area, including when NeoBot's main window is minimized. Configure the target and keys first, then click the button's main area to toggle the entire bot. Its state follows the Start/Stop buttons, hotkeys, and automatic stops.

Drag the header to move the button inside the game. Drag its **bottom-right resize grip** to change its width and height. Size and position within the game save automatically. Clicking, dragging, and resizing keep the game focused. Use **Show on/off button on the game** in the main window to enable or hide it. Closing NeoBot also closes the button.

The modern game widget shows a running/paused/off badge, the selected process and PID, delivery mode, sent-key count, enabled-key count, elapsed session time, and health/mana color-check states. Its default size is 300 × 160; existing saved sizes are preserved. Compact sizes keep the toggle and basic statistics, while larger sizes reveal the target and health/mana details. These are color-check states, not estimated HP/MP percentages.

Keep the floating button away from your watched health/mana pixels so it does not cover them.

You can edit active repeating-key intervals and health/mana cooldowns while the bot runs. Press Enter or leave a numeric field to commit typed values; arrow-button changes apply immediately. A changed repeating interval starts a full new delay for that key, while unchanged keys keep their schedules. A health/mana cooldown change keeps the last successful send time and current color confirmation.

Open **Button text** to change the **Stopped / OFF** and **Running / ON** labels at any time. The selected state's label updates immediately, fits the resizable button, and saves automatically. Blank labels use the defaults. Live edits preserve the running state and sent counts. Stop the bot to change the target, enabled keys, input mode, or pixel calibration.

Use **Rename process** for the executable names shown in Task Manager's **Details > Name** column. Select **Use selected process**, **Browse EXE...**, or **Use NeoBot**, enter a new name, then choose **Create renamed copy** or **Rename original EXE**. Both prepare the new EXE in the same folder, with no overwriting. Renaming the original requires the source app to be closed; copying also works for NeoBot's own executable. Select **Launch prepared EXE** when ready, then refresh the target list to select the new process.

Existing running instances keep their current name until restarted. The Processes tab's friendly description may remain unchanged, and some game launchers require their original EXE filename. The tool never closes or renames a running process in memory.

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

Shared settings save to `%LOCALAPPDATA%\NeoimperioKeyPresser\settings.json`. Each numbered game saves its own configuration in `games\<number>.json` under that folder. A new slot starts with the saved general automation settings. Press Start on each game you want to run.

The original [project overview and vision](docs/project-overview.md) is available for context.

Build on x64 Windows with the .NET 9 SDK, Visual Studio 2022 C++ Build Tools, and a Windows 10/11 SDK with C++/WinRT headers.

```powershell
dotnet build .\TantraBot\TantraBot.vbproj -c Release
dotnet publish .\TantraBot\TantraBot.vbproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o .\artifacts\NeoimperioKeyPresser
```
