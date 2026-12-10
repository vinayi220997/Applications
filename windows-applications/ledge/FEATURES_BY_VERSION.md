# Features by version

Which Ledge version **first** has each feature, so you know which exe you need. Every later version keeps it, unless noted.
Download any version from [`releases/RELEASES_ALL_VERSIONS.md`](releases/RELEASES_ALL_VERSIONS.md).

## Main features

| Feature | Available from | Notes |
|---|---|---|
| Bar on any screen edge, clipboard history, launcher, media, Teams, performance, reminders, units & currency, link tools, image tools, developer & text tools, colour picker, browser zoom, my commands, clock & calendar | **1.0.0** | |
| Selected-text actions, clipboard chips on the bar, upcoming meetings (iCal), find in text, zip/PDF/text-file tools, floating bar style | **1.1.0** | |
| Compact bar, card-style Settings, Win+Ctrl+number shortcuts, capture protection | **1.2.0** | |
| Personalization page (backdrop, corners, size), clipboard compact mode, currency favourites | **1.3.0** | |
| Copy Deck (collect several copies, paste them in order) | **1.4.0** | Extension `ledge.copydeck` from 2.9.0 |
| Smart minimal bar, Fluent popups | **1.5.0** | |
| Floating island (drag, snap, hide, minimize) | **1.6.0** | Fixes in 1.7.0 and 1.8.0 |
| Maximum view side panel, Settings Home, new Image tool | **1.9.0** | |
| Tab Groups, Launcher with App Groups, Reserve Screen Window, crop with 8 handles, perspective crop | **2.0.0** | |
| Image editor layers, drawing, shapes, background tools, Magic Eraser | **2.1.0** | |
| Image editor free workspace, saved custom crop ratios | **2.2.0** | |
| Settings › AI Models, local models (GGUF/ONNX/Safetensors), Ollama, LM Studio | **2.3.0** | |
| Keep Awake, Screen ruler | **2.4.0** | |
| Screenshot, Screen text (OCR), Storage & permissions | **2.5.0** | |
| Screen recording (area or full screen, microphone and device sound) | **2.6.0** | |
| Windows 11 look: Mica Settings, accent colour, Find a setting | **2.6.0_UI1** | UI only |
| Extension system (install `.ledgeext`), Downloads + Chrome/Edge companion, Password Wallet, Secure Notes, Alarms, window/screen capture modes, multi-area selection, currency rework, bar sections | **2.7.0** | |
| Profiles & Spaces | **2.8.0** | Hug-space fix in 2.8.1 |
| Every tool as an extension (normal + full installers), Wallet security questions, encrypted backups (`.ledgebackup`), Google Drive backups, password suggestions in Chrome/Edge | **2.9.0** | |
| New look: 8 colour themes, panels that stay open, modern controls, redesigned tool panels, Launcher "can't open" window | **2.9.0_UI1** | UI only |
| Pinned/Smart tools per space, drag tools between spaces, Alt+drag on the bar, hide/reorder spaces, tool categories, All tools search, Refresh button, Keyboard shortcuts page, safe mode, per-extension Sync data, recording Edit (trim, save frame), tool icon styles (Normal/Colourful/3D/Flat) | **3.0.0 preview 7** | In development: [`releases/previews`](releases/previews) |

## Extensions

Extensions exist from **2.7.0** (first: Downloads, Password Wallet, Secure Notes, and the Tally sample). From **2.9.0** every tool is an extension. Each extension needs at least the Ledge version below.

| Extension | ID | Needs Ledge | In the normal installer? |
|---|---|---|---|
| Clipboard history | `ledge.clipboard` | 2.9.0 | Yes (built-in) |
| Launcher | `ledge.launcher` | 2.9.0 | Yes (built-in) |
| Screen text | `ledge.screentext` | 2.9.0 | Yes (built-in) |
| Screenshot | `ledge.screenshot` | 2.9.0 | Yes (built-in) |
| Now playing | `ledge.media` | 2.9.0 | Yes (built-in) |
| Clock & calendar | `ledge.calendar` | 2.9.0 | Yes (built-in) |
| Reminders (and alarms) | `ledge.reminders` | 2.9.0 | Yes (built-in) |
| Focus timer | `ledge.focustimer` | 2.9.0 | Yes (built-in) |
| Browser companion (Downloads) | `ledge.downloads` | 2.7.0 (1.1.0 needs 2.9.0; 1.2.0 needs 3.0) | No, install it |
| Password Wallet | `ledge.wallet` | 2.7.0 (1.1.0 needs 2.9.0) | No, install it |
| Secure Notes | `ledge.notes` | 2.7.0 (1.0.1 needs 2.9.0) | No, install it |
| Screen recording 1.1.0 (Edit: trim, save frame) | `ledge.recording` | 3.0 preview 7 | No, install it |
| **Tasks** (separate) | `ledge.tasks` | 3.0 previews | Never in an installer: [`extensions/separate/tasks`](extensions/separate/tasks) |
| All other tools (Copy Deck, Image tools, Recording, Ruler, Keep Awake, Currency, Units, Developer tools, Text tools, Colour picker, Browser zoom, My commands, Files, Find in text, Link tools, Teams meeting, Upcoming meetings, Performance, Selected text) | `ledge.*` | 2.9.0 | No, install it |

Before 2.9.0 these tools were built into Ledge, so 2.8.1 and older don't need (or accept) them as separate extensions.

**How to install** (also from a zip, a folder or source): [`extensions/INSTALLING_EXTENSIONS.md`](extensions/INSTALLING_EXTENSIONS.md).

**Where to get them:** `releases/v<version>/extensions-<version>/` has one ready file per extension for that version. Use the extension files from the same version as your Ledge.

## Browser extension

| Ledge Companion | Works with | Needs Ledge |
|---|---|---|
| 1.0.0 (downloads) | Chrome, Edge | 2.7.0 |
| 1.1.0 (downloads + password suggestions) | Chrome, Edge | 2.9.0 |
| 1.2.0 (right-click menu, shortcuts, strong passwords) | Chrome, Edge | 3.0 previews |
