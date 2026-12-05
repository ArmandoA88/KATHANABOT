# KATHANABOT — Project Overview and Vision

## What I am trying to build

I am building a Windows assistant for Kathana / Tantra Online that brings the repetitive parts of playing a character into one configurable application. The goal is to observe the game, understand a limited set of visible situations, and carry out the actions I have configured: fighting, healing, restoring mana, collecting selected loot, keeping buffs active, helping a party, and following known routes.

I want the bot to be understandable and adjustable. I should be able to see what it is reading, which action it is taking, why it is waiting, and how to stop it. Different characters and layouts need their own saved profiles, keys, thresholds, filters, and calibration.

The longer-term direction is a more capable leveling agent that combines combat, recovery, travel, and position correction. The existing project already has many of these pieces, including recorded-route travel. Making those pieces work together consistently remains a central objective.

This document consolidates the existing project's purpose and documented capabilities. It introduces no new implementation. The `neoimperio` branch contains this Markdown explanation as its only tracked file.

## The problem the project addresses

Playing a character involves many recurring checks: health and mana, available skills, valid targets, missing buffs, nearby loot, party members, position, and game messages. Handling those checks separately becomes cumbersome, especially when several features must share the same keyboard and game window.

KATHANABOT brings these tasks into a single control panel. The user chooses the game window, defines the actions appropriate for the character, and enables the features they want. A shared view of the game helps coordinate priorities so that an attack, recovery action, support sequence, or chat workflow can take its turn.

The intended users are players who want a configurable assistant for their own character setup and a clear way to monitor what it is doing. The project also includes diagnostic tools for understanding input behavior and improving reliability.

## How the bot understands the game

The main application is a self-contained Windows desktop program built with Visual Basic and Windows Forms. Its normal bot logic runs inside the application. Core combat does not require a separate Python service or an external bot API.

The main observation method is game-window capture, image processing, and optical character recognition, usually called OCR. OCR reads visible words and numbers from an image. The bot uses calibrated areas of the game interface to read information such as:

- Player HP and MP.
- Target name, target HP, and life numbers.
- Buff icons and party rows.
- Loot labels and game messages.
- Character identity, map name, and map coordinates.
- Experience/Prana, Rupiahs, and visible chat.
- Quiz, raffle, betting, death, resurrection, and disconnect dialogs.

These are screen readings and estimates. Their quality depends on a current capture and correctly placed regions. Window size, resolution, Windows scaling, interface layout, and icon changes can affect recognition.

Vision tools provide snapshots, region outlines, previews, and OCR crops so that the user can inspect what the bot is seeing. Calibration is part of the product's normal setup.

## The main gameplay features

### Combat Full

Combat Full is the configurable combat engine. The user assigns skill keys, action roles, priorities, cooldowns, and HP/MP conditions. Recovery actions can take priority over ordinary attacks.

Target handling includes reading the selected monster, applying configured exclusions or preferred-mob rules, retargeting, and responding when a target appears stuck or unreachable. An optional Dadati behavior avoids attacking a detected Dadati, repositions, and requests another target.

Chat-aware pauses help keep gameplay key presses from becoming chat text. The application also coordinates repair, assist behavior, and other enabled actions through its input controls.

### LITE Direct KP

LITE Direct KP provides a simpler, direct key-press workflow from Combat Full. It bypasses the normal target-recognition and exclusion decisions.

This mode serves setups that need a straightforward key sequence. Features that depend on ordinary target or kill tracking can behave differently. Recovery, capture checks, cancellation, and compatible Buff Watch actions still participate in scheduling.

### Auto-Pot, recovery, and game recovery

Auto-Pot uses the configured HP/MP readings and thresholds to decide when to heal or restore mana. The user supplies the actual game bindings and timing.

The wider recovery features include death alarms, optional resurrection acceptance, disconnect handling, and configurable game relaunch steps. Each automated dialog or relaunch action needs its own valid regions and settings.

A death alert and an automatic resurrection action are separate choices. Notifications and sound make a problem visible even when the user has not enabled a recovery action.

### Buff Watch

Buff Watch compares the visible buff area with configured reference icons. When a monitored buff is missing, it can send the assigned recast key.

Rows can include self-targeting before the recast. The current self-target option uses the configured backtick-key behavior. Buff checks work alongside Full and LITE Direct KP, while recovery, chat, capture, and cooldown conditions can delay them.

### Auto-Loot

The project includes several related collection behaviors:

- A loot scanner reads ground labels and uses an allow-list to select desired items.
- The scanner can approach allowed loot using the detected label position.
- Centered pickup permits an F action when a fresh allowed label reaches the center area of the game.
- Loot After Kill performs a separate F action after a tracked target dies or disappears.
- Timed left/right arrow holds provide independently configured movement cycles.

Scanner pickup and Loot After Kill have different triggers. The latter does not use the scanner's item-name filter. A detected label or sent key alone does not establish that the game completed the pickup.

### Full Support and party assistance

Full Support focuses on Vidya party roles. Its settings cover member or tank selection, individual and party healing, assisting, self survival, and party resurrection.

Party recognition uses calibrated names and HP/MP bars. Additional options handle invitations, resurrection acceptance, and recurring party or chat messages.

Party resurrection selects a detected dead member and casts using the configured controls. It does not travel to that member. Thresholds, attempt limits, and timing determine when a support action is eligible.

## Leveling, movement, and navigation

### Leveling agent

The leveling agent coordinates target search, fighting, recovery, and enabled movement features. Preferred-mob settings let the user define the monsters they want it to attack.

A recommended setup applies responsive search and movement values while preserving combat rows, preferred mobs, and saved routes. Runtime explanations show conditions such as low mana, no target, low experience rate, or repeated unreachable messages.

Those conditions can cause an intentional wait even while the engine is running. The project aims to make this distinction visible.

### Recorded routes and Map & Travel

Current source includes map localization, route recording, route preview, guarded travel, waypoint tolerance, position correction, stall recovery, and repathing.

The user calibrates the map and separate three-digit X/Y readings, specifies the map key, and records a route. The bot then uses those known coordinates to work through the route. A waypoint can be considered reached within a configured radius, avoiding the need for an exact OCR coordinate match.

This is navigation along known, recorded points. Obstacle-aware navigation is outside the current feature's documented capabilities. Changing maps, teleporting, or moving manually can invalidate the current route assumptions.

### Max Range / Hold on Place

Max Range, also called Hold on Place, maintains a selected coordinate anchor. The user chooses the desired location and configures allowed drift, correction timing, and movement bursts.

Its purpose is to keep the character near an intended farming or support position. Anchor settings and travel routes need to agree about where the character should be.

### Longer-term navigation direction

The strategy document describes a broader route model connecting roads, intersections, farming areas, towns, portals, ferry points, and recovery locations.

The intended direction is to combine known route connections with combat and recovery: travel to a farming area, fight, recognize a problem, and recover or return to a known location when appropriate. Stronger handling of blocked movement, uncertain position, and travel across maps remains development work.

The older strategy describes some navigation as future work; newer guides and source already contain recorded-route functionality. Both parts of that history matter when explaining the project.

## Other in-game services

### Quiz assistance

Quiz reads a visible question and its answer choices, then checks a bundled Kathana knowledge database first.

In the normal AI-enabled workflow, unresolved questions can use the user's explicitly configured OpenAI key and online evidence. The application checks the answer mapping and available evidence before clicking. Unclear mapping, unavailable models, timeouts, or insufficient evidence can leave a question unanswered.

A separate, optional **Database + random (no API)** mode uses local answers where available and otherwise chooses a detected answer at random. History labels those guesses with zero confidence, and they do not become verified knowledge.

AI requests can incur charges. Quiz model selection is separate from Trade's analysis model.

### Quiz and raffle notices

Independent notice monitoring can recognize visible quiz or raffle announcements and send phone notifications through the configured ntfy destination. It can operate without combat or AI answering.

These notices are separate from event-entry automation. Raffle notices use the relevant announcement wording and a readable character name, with duplicate suppression to limit repeated alerts.

### Raffles & Betting

Raffles and regular betting have separate settings and enable switches. Both entry switches start OFF after reopening the application or loading a profile. The application detects an event's number grid, fee, and submit area within a broad search region or the game window. It supports a chosen number or random selection.

The configured Rupiah maximum applies to each entry. It is not a cumulative session budget. Eligible raffle entries may consume one Vantu each, with no cumulative item allowance; regular betting skips item-fee events.

Ambiguous or incomplete layouts are skipped. Uncertain submission disarms the entry switches, and attempted events are not automatically retried. Random selection provides no prediction of a winning number.

### RESU resurrection service

RESU is an optional service workflow for selecting a named player, casting resurrection, applying enabled buffs, observing trade/payment messages, and managing a nonpayment blacklist.

It verifies the resurrection target through repeated identity readings, and payment/blacklist tracking stays tied to that character. Trade acceptance is broader: the documented service accepts every recognized trade invitation or open trade window, regardless of the displayed name or a pending resurrection transaction.

Advertising messages, payment requirements, and casting settings are configurable. The service is started deliberately rather than automatically at launch. Compatible Full operation is restricted to Hold on Place while RESU runs, with combat and looting paused; Quiz can remain enabled.

Payment observations depend on visible text, so the project includes manual blacklist management when an observation needs correction.

### Trade assistant

Trade helps turn trade-channel posts into a manageable contact list. Current input methods are manual name/message text or browser capture through a separate local Chrome/Edge extension.

AI analysis extracts buy/sell listings and checks them against the original named posts. The user filters items, selects matches, and reviews recipients and whisper messages before starting the queue.

Whisper sending is a separate foreground workflow. It temporarily stops combat, checks the selected game window, and stops when focus is lost or the operation is cancelled. Source-text validation does not establish stock, seller honesty, or a completed purchase.

Older automatic Discord reader controls were retired. The documented browser-capture method depends on the user's signed-in browser and is described in the source as an unsupported Discord integration.

### Chat tools

The main application also includes configurable chat messages and optional translation of visible chat into a chosen language. Translation depends on a readable chat region. These features share the same need to coordinate typing with gameplay actions.

## Monitoring and everyday usability

The control panel and game overlays provide start/stop controls, visible engine state, readings, runtime reasons, logs, and diagnostic information. Session views include input activity, experience/currency observations, and loot history where configured.

Monitoring options include phone and Discord notifications, screenshots, death alerts, game-capture problems, and Windows unresponsive-window detection. A configured Discord bot can receive the text command `shot` and return the latest rolling screenshot through the chosen webhook.

The unresponsive-window monitor checks Windows responsiveness. A game can appear frozen while its window still responds, so that monitor covers a specific failure condition.

Profiles save character/layout settings. Exported profiles exclude saved API keys. The illustrated Setup Walkthrough and searchable Help are available in English, Spanish, and Tagalog. The first-run walkthrough holds automatic startup so the user can finish setup. Opening guide steps does not itself trigger gameplay.

Stop Bot and F12 are the main stop controls. Ctrl+Shift provides pause/resume while the game or panel is focused. Moving to another application tab does not stop an active workflow.

## Foreground and Background mode

The current main application sends game actions through a shared foreground input system. Foreground mode supervises the selected game window and pauses new actions when the required focus or target validity is missing.

Current Background mode continuously captures the selected game window while it is covered by other applications, then briefly borrows keyboard focus for eligible actions after user inactivity. It returns focus after each bounded burst.

The game must remain open and not minimized. Missing or stale captures, expired decisions, user activity, or focus-return failures can pause actions. Background mode supports keyboard workflows; mouse workflows pause in that mode. Trade whispers retain their explicit foreground requirements.

Earlier branches and executables experimented with different background-input methods. Those experiments do not define the current Background mode. The project documentation does not establish reliable long-session game compatibility or undetectable automation.

## Extras and companion tools

Extras collects optional utilities around the main bot:

- OCR keyword alerts for visible messages of interest.
- Bundled x2 zoom and x3 POV configuration presets, with backups and restoration.
- Remote Desktop Mosaic for viewing and controlling multiple remote screens.
- A separately downloaded HTRD KAT MOD Browser.

These are explicit user-selected operations. Opening Extras does not automatically install tools or change game configuration.

The repository also includes gameplay-session, controlled-action, and network observation recorders, along with input probes, logs, and a local control interface. Their role is to help investigate behavior and improve the application. Network recording does not itself establish an accessible game API or provide a gameplay engine.

## The separate Reloaded edition

KATHANA BOT RELOADED is a smaller edition centered on key scheduling, healing/mana thresholds, repair conditions, foreground supervision, a Home dashboard, and adjustable calibration overlays.

It also includes optional staged input stress tests, measured input counts, local result exports, and its own update channel.

The dashboard displays OCR readings and bar estimates, marking unknown or stale values. Its monitor and overlay work does not reproduce all of the main application's party, resurrection, loot navigation, translation, or relaunch engines. It should be understood as a separate edition with a narrower implemented scope.

## Distribution and saved data

The main bot is designed for self-contained 64-bit Windows delivery, either as a standalone executable or an installed application.

GitHub Releases distribute updates. The update flow checks for new versions, verifies downloaded files, stops active automation, applies the update, and restarts the application. The release process preserves uniquely versioned builds so an older working executable remains available.

Settings, profiles, screenshots, and diagnostic records support continuing a setup between sessions. Optional AI, notification, Discord, and companion-tool features require their corresponding user configuration. They are separate from the core local combat engine.

## What success looks like

The project succeeds when I can configure a character once, verify the visual readings, and understand the resulting behavior throughout a session.

The important outcomes are:

- Combat and recovery actions respect their priorities and timing.
- Loot, buffs, party actions, chat, and event workflows coordinate with each other.
- Known routes and position corrections behave consistently within their calibrated map.
- Uncertain readings lead to a visible wait or explanation.
- Stop and pause controls respond promptly.
- Profiles, multilingual guidance, logs, and updates make the application practical to use.
- New releases preserve working setups and make improvements reviewable.

The next development emphasis is dependable integration: better readings, clear state transitions, reliable capture and focus handling, stronger route recovery, and evidence from realistic sessions. The broader vision remains an assistant that combines these systems into a coherent leveling workflow.

## Basis for this explanation

This overview was prepared on December 5, 2026 from the repository's default `agent-ai` branch at commit `c1ebadf87154b4d33aabe2892c82dd27aa92e79b`. The main application identifies itself as version 1.0.280; Reloaded has separate versioning.

The descriptions summarize documented behavior and source structure. They do not claim a new live-game validation.

Key original references are retained on the source branch:

- [Main project README](https://github.com/ArmandoA88/KATHANABOT/blob/c1ebadf87154b4d33aabe2892c82dd27aa92e79b/README.md)
- [Agent and navigation strategy](https://github.com/ArmandoA88/KATHANABOT/blob/c1ebadf87154b4d33aabe2892c82dd27aa92e79b/AGENT_AI_STRATEGY.md)
- [Setup walkthrough](https://github.com/ArmandoA88/KATHANABOT/blob/c1ebadf87154b4d33aabe2892c82dd27aa92e79b/docs/SETUP_WALKTHROUGH.md)
- [Background mode](https://github.com/ArmandoA88/KATHANABOT/blob/c1ebadf87154b4d33aabe2892c82dd27aa92e79b/docs/BACKGROUND_MODE.md)
- [Quiz](https://github.com/ArmandoA88/KATHANABOT/blob/c1ebadf87154b4d33aabe2892c82dd27aa92e79b/docs/QUIZ.md), [Raffles & Betting](https://github.com/ArmandoA88/KATHANABOT/blob/c1ebadf87154b4d33aabe2892c82dd27aa92e79b/docs/RAFFLES_BETTING.md), and [RESU](https://github.com/ArmandoA88/KATHANABOT/blob/c1ebadf87154b4d33aabe2892c82dd27aa92e79b/docs/RESU.md)
- [Trade capture and review](https://github.com/ArmandoA88/KATHANABOT/blob/c1ebadf87154b4d33aabe2892c82dd27aa92e79b/docs/DISCORD_TRADE_IMPORT.md)
- [Extras](https://github.com/ArmandoA88/KATHANABOT/blob/c1ebadf87154b4d33aabe2892c82dd27aa92e79b/docs/EXTRAS.md)
- [Reloaded edition](https://github.com/ArmandoA88/KATHANABOT/blob/c1ebadf87154b4d33aabe2892c82dd27aa92e79b/KathanaBotReloaded/README.md)
