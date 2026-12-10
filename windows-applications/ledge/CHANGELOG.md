# Changelog

All notable changes to Ledge, newest first. Full release notes for each version are in [`releases/`](releases).


## [3.0.0 preview 7](releases/previews/v3.0.0_preview7) - 2026-12-10 (in development)

Not a finished release. Includes previews 1–6 and 3.0.0_UI1. Details: [`releases/previews/v3.0.0_preview7/README.md`](releases/previews/v3.0.0_preview7/README.md).
- Pinned/Smart tools per space, drag tools between spaces, Alt+drag on the bar, hidden and reorderable spaces, tool categories, All tools search, Refresh.
- Tool icon styles (Normal, Colourful, 3D, Flat) with icon rules for extension makers.
- Per-extension Sync data; recording Edit (trim, save frame); Ledge Companion 1.2.0.
- Keyboard shortcuts page, safe mode, Copy diagnostics.
- Windows fixes: recording stopped after the countdown, side panel moved by Windows, browser downloads not reaching Ledge, no device sound in recordings.

## Tasks extension 1.0.0 - 2026-12-10 (separate)

- New separate extension: projects, sections, tasks and subtasks, custom statuses and categories, start/end times, alarms, rich notes, links between tasks, board view, calendar sync. [`extensions/separate/tasks`](extensions/separate/tasks)

## [2.9.0_UI1](releases/v2.9.0_UI1) - 2026-12-09

UI-only release (same tools, data and extensions as 2.9.0). Full list: [`releases/v2.9.0_UI1/UI_UX_CHANGELOG.md`](releases/v2.9.0_UI1/UI_UX_CHANGELOG.md).
- Tool panels stay open until ✕, the tool's button or Esc (setting for close-on-outside-click).
- Settings › Appearance: 8 colour themes (light and dark), accent colour, density, corners, text size, bar glass, animations.
- Modern controls: Fluent icons, − value + steppers, rounded dropdowns, segmented choices, tiles, calm empty states, small animations.
- Every tool panel redesigned (Screen text, Screenshot, Recording, Currency, Reminders/Alarms, Extensions, Wallet/Notes, Profiles & spaces with live bar preview).
- Launcher: a missing app, file or folder opens a window that explains why and offers Find it again, Search/reinstall, launch settings or Remove.

## [2.9.0](releases/v2.9.0) - 2026-12-08

- Every tool is an extension with its own folder, version, README, GUIDE and CHANGELOG. 8 pre-installed, 22 optional; install `.ledgeext` or `.zip` from Settings › Extensions. New **full** installer with all extensions.
- Password Wallet security questions with a waiting period (3–48 h) to recover the master password.
- Backup point: one encrypted `.ledgebackup` file (settings, profiles, tool data, extensions); restore with the backup password or security questions.
- Google Drive: upload, list and restore backups; restore from a share link.
- Ledge Companion 1.1.0 for Chrome and Edge: wallet password suggestions in sign-in boxes, offer to save new passwords, downloads.

## [2.8.1](releases/v2.8.1) - 2026-12-08

- Fix: a Hug space (for example the Date space with seconds on) scrolled when its content grew, even with free room on the bar.

## [2.8.0](releases/v2.8.0) - 2026-12-06

- Profiles & Spaces: spaces are containers on the bar (Hug/Fill, Left/Center/Right), profiles hold their own spaces; profile space pinned first; More always last.
- Only a space that overflows scrolls, with a thin line and ◀ ▶ arrows. Smart bar and floating island follow the spaces. Old layouts are migrated.

## [2.7.0](releases/v2.7.0) - 2026-12-06

- Extension system (Settings › Extensions): install `.ledgeext` files, turn on/off, uninstall, restore; public SDK and a sample (Tally).
- New extensions: Downloads (with a Chrome/Edge browser extension), Password Wallet, Secure Notes.
- Alarms: repeat rules, sounds, full-screen alerts, dismiss challenges, animations.
- Screen text / Screenshot / Recording: several areas, polygon and free-draw selection, straighten tilted text, capture or record a chosen window or screen.
- Currency converter rework (sums, pickers, favourites, history, offline rates).
- Bar sections with position and width; installer 65 MB → 49 MB.
- Fixes: tool pop-ups closing by themselves; alarm editor bugs; release build failure.

## [2.6.0_UI1](releases/v2.6.0_UI1) - 2026-12-04

UI-only release (same app and tools as 2.6.0).
- Windows 11 look on Avalonia: Settings window with Mica backdrop, content in the title bar with Back, NavigationView-style sidebar with an accent pill, WinUI SettingsCard-style cards, "Find a setting" search (Ctrl+F) across every page and setting.
- Accent colour: follows the Windows accent colour live, or pick one of 12 colours or any #RRGGBB in Settings › Personalization.
- WinUI 3 light/dark colour tokens as theme resources; WinUI corner sizes.
- Clipboard history's Earlier list is virtualized (fast with long histories; shows every kept item).
- Versioning: UI-only changes raise the _UI suffix; the installer, Settings and About show the full version.

## [2.6.0](releases/v2.6.0) - 2026-12-04

- Screen recording tool: area or full screen, microphone and device audio (mixed, with volumes), pause/resume, countdown, indicator, MP4 (H.264 + AAC) by Windows' encoder, result window (play, rename, save a copy, share, show, delete), recordings list, settings.

## [2.5.0](releases/v2.5.0) - 2026-12-04

- Screenshot tool: area or full screen, delay, preview (save, save as, copy, edit, extract text, share, show, delete), gallery, settings.
- Screen text (OCR) tool: area, full screen, picture file, clipboard or dropped picture; Windows OCR with automatic language; editable result, extract again, history, settings.
- Settings: Storage & permissions page; General gains notifications, opening page and Reset all; About & support gains help, privacy, terms and updates.

## [2.4.0](releases/v2.4.0) - 2026-12-04

- Keep Awake tool: Off, Indefinite, Timed, Until; presets and your own; countdown on the bar; Extend, Reset; separate display option; battery and plugged-in rules; warning before the end; history; Settings › Keep Awake.
- Screen ruler tool: move, stretch, turn to any angle; px, mm, cm, inches; pointer readout and marker; calibration; colour, opacity, size; Settings › Screen ruler.

## [2.3.0](releases/v2.3.0) - 2026-12-04

- Settings › AI Models (replaces Settings › AI writing; key, endpoint and model moved over, still encrypted): hardware, model per task with Test, cloud API / Ollama / LM Studio connections, search and filters by category and source, on/off per model, details.
- Local models: models folder, import (optionally copied) and folder scan for GGUF, ONNX and Safetensors (headers only, pickles refused), Add to Ollama.
- ONNX Runtime with DirectML inside Ledge: chosen ONNX models are used by Background › Detect subject and the Magic Eraser.

## [2.2.0](releases/v2.2.0) - 2026-12-04

- Image editor free workspace: zoom to cursor, pan (middle button, Space, Hand tool, trackpad), Fit / 100% / Reset, toolbar; several pictures as layers, multi-select (box, Shift/Ctrl + click), move together, align and distribute, copy / cut / paste / duplicate / delete, Picture area or Whole canvas when saving.
- Crop: Add custom ratio (Width × Height, named automatically, no duplicates, × to remove, kept in settings).

## [2.1.0](releases/v2.1.0) - 2026-12-04

- Image editor: one layer system (Layers panel with select, rename, hide, lock, reorder, duplicate, delete, merge down, opacity; saved per picture; one undo history), Drawing & Elements (text, brush/eraser, line/arrow, 11 shapes, colour picker, move/resize/rotate handles), Background (detect subject, select background, selection brush, invert, refine, remove/blur/colour), Magic Eraser (content-aware fill at full resolution, progress, cancel, compare, retry, one layer per removal).
- Manage tools: pinned tools listed together on top, others below in order, turned-off last.
- Fix: Maximum view popup placed from the current screen area after Reserve Screen Window is turned off. Height % disabled while reserved.

## [2.0.0](releases/v2.0.0) - 2026-12-04

- Maximum view tabs: × closes every tab (it sat inside the tab button before), tabs wrap instead of scrolling out of view, empty state.
- Tab Groups (up to 5 tools, dropdown, state kept, last tool remembered); the default Clipboard group replaces the fixed Clipboard History and Copy Deck tabs.
- App launcher renamed Launcher: App Groups (now with Ledge tools, no duplicate app instances) and Tab Groups; create, edit, icon, reorder, duplicate, delete; the data file is versioned and upgraded with a backup.
- Reserve Screen Window setting for Maximum view; pop-ups open beside it.
- Clipboard: Ledge's own Copy buttons (image editor, Image tool, Color picker, QR) recorded; no loops from pastes or restores; retry when a browser holds the clipboard; Explorer files as one item with a preview and size; a pasted picture file also pastes as a picture.
- Crop: 8 handles, ratios Free, Original, 1:1, 4:3, 3:4, 16:9, 9:16, 3:2, 2:3 and Custom; Shift keeps the shape, Alt resizes from the centre. New Perspective crop.

## [1.9.0](releases/v1.9.0) - 2026-12-03

- Maximum view: side panel with Clipboard History, Copy Deck and + tool tabs; left/right, width, height; saved.
- Settings › Home dashboard with every tool, use counts and shortcuts.
- Image tool: thumbnails, batch add, Paste (clipboard and history), preview window with expected and final sizes, editing canvas, Copy on every result.
- Fixed compression (it often did nothing), PDF (one picture, page sizes, smaller files) and smoother resizing.

## [1.8.0](releases/v1.8.0) - 2026-12-03

- Fix: Manage tools switches in the Turned off list work again.
- Minimize / Maximize animate in place (no jump to old saved places).
- Hover reveal and fade timers limited to 2–10 seconds.

## [1.7.0](releases/v1.7.0) - 2026-12-03

- Hide / Unhide toggle on the island, in the right-click menu and in the tray; a hidden island stays clickable; hover timer fixed.
- Minimize shows a square with a 2×2 grid icon (no logo); Maximize button on hover; hovering never expands it.
- Hide and Minimize are fully independent; temporary reveals never change the Hide setting.
- "Circle visibility" setting removed (the square is normal unless hidden). Hidden opacity is at least 5%.

## [1.6.0](releases/v1.6.0) - 2026-12-03

- Floating island: drag anywhere, horizontal or vertical, free / edge / corner snapping, saved position.
- Hide (transparency with hover reveal and fade timers) and Minimize (round button, auto-minimize optional and off by default), independent of each other.
- Settings reworked for floating; reserve-space and alignment are kept for when you dock again.
- Fix: turning a tool back on in Manage tools now puts it back on the bar. Turned-off tools have their own section and right-click Turn on / Turn off.

## [1.5.0](releases/v1.5.0) - 2026-12-03

- Smart bar: recently used and busy tools come to the front for a set time (timer line, reset on use, cap), then go back to All tools. Kept tools are always shown, with keep/unkeep from the right-click menu, the popup header or Settings.
- The clipboard strip on the bar shows only recent copies (time limit, up to 20 items), scrolls sideways, and animates items in and out.
- Fluent popups: compact header with pin, settings and close; screen-based size; hover-only card actions; less-used actions in … menus.
- Clipboard popup: filter chips, a sideways-scrolling row of recent cards, and a compact list of earlier items.
- All tools grid split into In use now, Kept on the bar and More tools.
- New Personalization settings for every timer and limit, plus animations on/off. Nothing removed.

## [1.4.0](releases/v1.4.0) - 2026-12-03

- New Copy Deck: bar chip, popup, multiple decks, sequential Paste Entire Deck with progress, stop and error reporting, Paste next and Copy all as text fallbacks, six shortcuts with conflict checks, and a Settings › Copy Deck page with storage management.
- Shortcuts can now use arrow keys.

## [1.3.0](releases/v1.3.0) - 2026-12-02 (settings matched to WindowSill's public layout)

- Personalization page like WindowSill's: backdrop style (same as taskbar / acrylic / solid), corner style (flat / rounded), bar position, bar size (small / medium / large), bar content (center tools, all-tools button, More button), and the tool list with Reset order and Enabled switches.
- Clipboard: compact mode (one popup instead of chips on the bar), "Maximum number of items", link to Windows clipboard settings.
- Reminders: "Notification mode" switch. Currency: favourites list with Add and Remove. About: What's new.
- More (…) menu now starts with What's new.

## [1.2.0](releases/v1.2.0) - 2026-12-02 (compact bar and card-style settings)

- Bar: compact by default (30 px, was 44), sits flush above the taskbar; text chips for clipboard items (links marked ↗); grid button at the start opens all tools; "…" button at the end opens the menu (all tools, settings, dock, hide, exit). Existing installs on the old default height move to compact once.
- Settings rebuilt: sidebar (General, Personalization, Manage tools, About, then one page per tool); each option is a card with icon, title, description and an On/Off switch or picker; changes apply immediately (no Save button).
- New: keyboard navigation (Win+Ctrl+1…9 opens the tool at that position), screenshot & recording protection for the whole bar and its panels.
- Fixes: clipboard search box no longer runs under the scrollbar; settings no longer clip the last row.

## [1.1.0](releases/v1.1.0) - 2026-12-02 (feature gaps filled)

- New: actions on text selected in any app, shown on the bar.
- New: clipboard items on the bar, and a clipboard shortcut (Ctrl+Alt+V).
- New: floating bar style; reminder countdown rings; cover art in Now playing; clock stacked on side bars.
- New tools: upcoming meetings with Join buttons, find in text, zip/PDF/text-file tools.
- Settings: bar style, clipboard shortcut, items on bar, selection actions on/off. Existing settings are upgraded and the new tools are switched on.

## [1.0.0](releases/v1.0.0) - 2026-12-02

- First build.

