# Extras

Open **EXTRAS** directly from the sidebar. Since 1.0.268 all existing tabs are
visible without an unlock code. Use **Help / Ayuda / Gabay** for English, Spanish
and Tagalog setup and troubleshooting. The presets and bundled
Mosaic executable are embedded in the standalone EXE.

## Vision keyword phone alerts

Version 1.0.267 embeds these enabled defaults for a fresh installation or when
saved keyword settings are missing:

- **Enable keyword phone alerts:** on
- **Trigger:** `Shrine of Shiva`
- **ntfy channel:** `Shivablessing24`
- **Notification message:** `shiva's blessing activated`

These defaults travel inside the standalone EXE and installer build, so a fresh
installation after removing saved settings restores them automatically. Existing
saved choices remain editable and are preserved, including a saved off switch.
The previous enabled factory preset (`rival gods in Kruma` with this same channel
and message) upgrades to `Shrine of Shiva`. Custom destinations/messages and
explicitly disabled settings are preserved.

1. Select your game window in **Full**, then set **Vision > Unreachable Text Rect**
   over the announcement area. The same exact client-pixel rectangle is used.
2. Open **EXTRAS** and enter trigger words or phrases, one per line. Any matching
   entry triggers the alert. Matching ignores case, punctuation and repeated
   whitespace; phrases can wrap across OCR lines. Whole words are required:
   `Shiva` does not match `Shivaji`.
3. Enter your **ntfy channel**, either its name or `https://ntfy.sh/your-channel`.
   Subscribe to that same channel in your phone's ntfy app.
4. Enter your **Notification message**, then use **Test notification** to verify
   delivery and enable **keyword phone alerts**.

For the Shiva announcement, a trigger such as `blessed the Shrine of Shiva`
can send your message `Shiva blessing is available!`. The test sends the message
you entered; it does not need a running game or enabled monitoring.

The local Windows OCR scan runs approximately every 750 ms without overlapping
scans, including with combat stopped or while another tab is open. It watches
the selected **Full** window. Missing, minimized, unreadable windows and invalid
rectangles wait until usable again. Only your configured message is sent to your
chosen ntfy.sh channel, using the same delivery code as Auto-Pot. This alert has
its own channel and always uses ntfy even if other alerts use Discord. Settings
are saved automatically and included in profiles; fresh installs enable the
defaults listed above.

A matching announcement sends once while any trigger remains visible. At least
two successful scans showing no triggers across five seconds, and a minimum
30-second interval since the previous alert, allow a new announcement to alert.
Failed delivery retries at most once per minute while matching text is visible.
Capture/OCR failures do not count as clear samples. Disabling or editing settings
cancels pending scanning and delivery. OCR readability and the configured
rectangle determine detection; the app does not control the ntfy phone app.

## Change zoom

1. Stop bot automation and close all Kathana windows.
2. Open **EXTRAS** and select the installation folder containing
   `KathanaGame.exe`. Browse works for other drives and Steam library locations.
3. Select **x2 zoom** or **x3 POV / zoom**, then click **Apply selected zoom**.
4. Start Kathana again to load the chosen preset.

The target is always `userdata/engine.cfg` relative to the chosen installation,
not a fixed drive or machine path. The original is renamed in that same userdata
folder as `engine.cfg.<UTC timestamp>.<unique ID>.backup`. Existing backups are
never overwritten. Failed installation attempts recover the original where
possible and report the preserved backup if recovery cannot finish. Linked or
redirected target paths are refused to keep writes inside the selected folder.

**Restore previous engine.cfg** restores the most recent backup and preserves
the currently installed config in another unique backup. All older backups stay
available. If Windows denies writes to Program Files, run the app with permission
to write that installation; the app does not change permissions or stop games.

The exact supplied files are embedded unchanged:

| Preset | Supplied file | Bytes | SHA-256 |
| --- | --- | ---: | --- |
| x2 | enginex2.cfg | 1,503 | `1DC74003524758C59A3311EB8BEDF8C08D5A64A4342CA8FDC487B5E4BEE20B46` |
| x3 | engine.cfg | 1,518 | `D27C09A7539D565F0990B5BC0F36798587CECC81AF3B30AB9ECEAD66E63ED562` |

## Remote Desktop Mosaic

**Save bundled Mosaic (1.0.4)** works offline. **Download latest Mosaic** reads
the newest dated Mosaic executable and its matching checksum from
`ArmandoA88/KATHANABOT` on `agent-ai`. Both files are read from the same pinned
revision. The download checks its expected size, executable header and SHA-256
before installation; cancellation or failed checks keep the current copy.
Downloads have a ten-minute deadline, including response-body reads, so a stalled
transfer cannot leave the controls busy indefinitely.

The destination is `Extras/RemoteDesktopMosaic.exe` next to the running standalone
app. A replaced executable is kept as `RemoteDesktopMosaic.exe.previous`.
**Open Mosaic** launches it only on an explicit click and passes an existing
`RemoteDesktopMosaic.settings.json` beside KathanaBot when present. Otherwise,
Mosaic uses its normal first-run setup and settings in its own Extras folder.

## HTRD KAT MOD Browser

Version **1.0.279** adds **Download Mod Browser**, **Open Mod Browser**,
**Mod Browser GitHub source** and **Mod Browser walkthrough**. The approximately
108 MB browser is downloaded separately from a pinned GitHub release; it is not
bundled into the bot EXE. The download is verified before installation, can be
cancelled, and preserves existing files on failure. Open verifies the saved
copy and launches it only on an explicit click. The destination is shown in
the card and belongs to your Windows user under LocalAppData.

See the [English, Spanish and Tagalog Mod Browser instructions](MOD_BROWSER.md)
for exact URLs, hash, storage, backups, cancellation and troubleshooting.

Keep the app's folder writable and move the whole folder when moving its saved
Mosaic files. No downloads or game config changes happen merely by opening the
app or opening EXTRAS.

## Verification

`tests/Extras.Tests` checks exact embedded resources, backup/restore and recovery,
game-closed and path checks, mock GitHub downloads, checksum/size failures,
cancellation, saved-file preservation, public tab visibility and owned UI
layout. Tests use temporary installations and mock network responses; they do
not replace the live game's config or launch Mosaic or Mod Browser. Mod Browser
checks use small owned files and mock HTTPS transports, including GitHub asset
redirects and corruption/cancellation failures. An explicitly requested
`--verify-mod-browser-download <folder>` run verifies the public release using
the real downloader without launching the downloaded program.

Keyword checks cover wrapped/case-insensitive whole-word matching, independent
channels/messages, suppression/rearming, retry limits, cancellation, settings
roundtrips, enabled controls and real local OCR of synthetic announcement crops.
No live ntfy requests are sent by tests.
