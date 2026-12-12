Run the dependency-free checks from the repository root:

```powershell
dotnet run --project tests/KeyPresser.Tests
```

Executable-renaming checks copy and rename temporary files and launch a hidden, renamed copy of the test harness. That child reports its actual Windows process name and exits; it shows no windows and does not control any existing user process. The tests verify that active executables cannot be renamed through the original-file mode and that destination files are never overwritten. `--layout` also renders the rename-tool controls without showing them.

The default checks cover pixel-color tolerance, three-sample confirmation, successful-send cooldowns, recovery, unavailable samples, rule validation, settings persistence, exact manual X/Y bounds, legacy coordinate migration, and control edits that require fresh color sampling. They use synthetic colors and send no input.

Compiled IL call-graph checks keep `PrintWindow` out of preview and runtime capture paths and require runtime polling to use the direct point reader instead of complete frames. These prevent the redraw regression structurally; they do not establish behavior in a running game.

Floating-toggle checks cover negative and disconnected monitors, work-area constraints, settings migration, nonactivation styles, stopped/running/disabled state, and guarded accessible actions using hidden form objects. They never display or click the floating window.

Game-overlay checks additionally verify game-relative anchoring as the game moves or shrinks, minimum/maximum sizes, client-edge containment, size/offset persistence, and rejection of missing, hidden, minimized, closed, or wrong-process game targets. No game window is shown or activated.

Live-edit checks verify atomic schedule updates, unchanged deadlines, full delays for changed or newly enabled intervals, disabling keys, preserved heal/mana confirmation and last-send cooldowns, label normalization and state/accessibility updates, and cooldown-only editing while running. Layout mode also renders custom labels at minimum, default, and maximum overlay sizes.

Verify unavailable pixel-capture states using hidden test-only window handles:

```powershell
dotnet run --project tests/KeyPresser.Tests -- --capture
```

This mode never captures user windows, reads desktop pixels, displays a window, or moves focus. It checks full-preview and direct-pixel rejection for missing, wrong-process, hidden, minimized, and destroyed targets. Successful game-window capture and point picking require manual testing on the actual target.

Run `--covered-game` on an interactive Windows desktop to test both recovery actions. It opens two small test windows without activation. One fully covers the other while the actual bot timer watches health and mana colors on the lower window. It checks the healthy state, separate drops, recovery, and the destination of each key message.

Use `--health-recovery` for the recovery portion alone. This checks simultaneous potion and skill presses, different and equal cooldowns, separate recovery targets, shared keys and the delay before mana and repeat keys.

Use `--layout` to render standalone pixel control objects to PNGs beside the test executable and check them at widths matching default and minimum window sizes. This uses `DrawToBitmap`, without showing or activating a window or taking a desktop screenshot.

Layout output also includes the modern main-window tabs and compact/rich game widgets. Theme checks cover hex-code validation and persistence, readable text contrast, preserved calibrated colors, and widget information updates that do not change the bot's running state.

Check background delivery with hidden, isolated native receiver windows. This mode never shows or activates a window and never calls `SendInput`:

```powershell
dotnet run --project tests/KeyPresser.Tests -- --background
```

It checks key-down and key-up messages for every configured key, including F1–F10, on root, child, and minimized receiver windows. It verifies the virtual key and scan code, rejects invalid and closed targets, and checks that background delivery preserves foreground focus.

Run `dotnet run --project tests/KeyPresser.Tests -- --mob-filter` to check the target bar below mana, per-character blocklists and whitelists, and the attack keys delivered to an isolated window. The checks include Avara Kara, target changes, and recovery keys while attacks are held.

Run `dotnet run --project tests/KeyPresser.Tests -- --map-visibility` to exercise the game's hidden, compact and expanded map states in an isolated window. It checks which M presses reach the window during a recording, a saved return, and ordinary farming.

Use `--skill-input` to run just the foreground and background keyboard checks. The foreground receiver also checks that sending F8 and F10 as skills leaves the registered global shortcuts idle.

Use `--background-movement` to check concurrent WASD holds, key release on cancellation, focus changes, stale coordinates and child text fields. Two game receivers and an unrelated foreground window verify message delivery and unchanged system key state.

Use `--taskbar-alerts` to check taskbar requests for two isolated game processes, overlapping alerts, cleanup and detection of abnormal exits.

The native input check opens two isolated receiver windows, temporarily uses foreground focus, and confirms actual Windows key-down/key-up delivery plus background and stale-target rejection. Release modifier keys and leave the desktop idle while it runs:

```powershell
dotnet run --project tests/KeyPresser.Tests -- --native
```

The native check sends keys only after verifying the isolated receiver is foreground. It never sends input to an existing user window.

If Windows blocks initial foreground activation, use `--native-manual` instead of `--native`, then click **Run isolated input checks** in the receiver window.

For manual app verification, launch a passive receiver. This mode sends no input:

```powershell
dotnet run --project tests/KeyPresser.Tests -- --receiver-only
```
