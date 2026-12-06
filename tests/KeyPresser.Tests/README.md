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

Use `--layout` to render standalone pixel control objects to PNGs beside the test executable and check them at widths matching default and minimum window sizes. This uses `DrawToBitmap`, without showing or activating a window or taking a desktop screenshot.

Layout output also includes the modern main-window tabs and compact/rich game widgets. Theme checks cover hex-code validation and persistence, readable text contrast, preserved calibrated colors, and widget information updates that do not change the bot's running state.

Check background delivery with hidden, isolated native receiver windows. This mode never shows or activates a window and never calls `SendInput`:

```powershell
dotnet run --project tests/KeyPresser.Tests -- --background
```

It checks all thirteen key-down/up message pairs and exact key metadata for root, direct child, and minimized windows, validates process IDs and closed-window rejection, and confirms foreground focus stays unchanged. Automatic routing to a previously focused child is covered by source review; these tests do not move keyboard focus to establish that state.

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
