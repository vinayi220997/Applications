# Ledge feature spec (clean-room, from public sources)

Sources: getwindowsill.app (public feature list), and the MIT-licensed WindowSill extensions repo
(github.com/WindowSill-app/Extensions, read for behaviour only). The WindowSill app itself was NOT
decompiled or analysed: its terms (section 11) forbid reverse engineering.

| Area | Public behaviour of WindowSill | Ledge v1 plan |
|---|---|---|
| Bar | Dock to any edge of any monitor, horizontal/vertical, small/medium/large | Win32 app bar on chosen edge+monitor, thickness setting, reserve space or float, hotkey toggle, tray icon |
| App launcher | Groups of apps/files/folders/URLs; one item launches, many opens list; run as admin | Same, JSON-persisted, add via file picker/URL, launch all, run as admin |
| Clipboard history | Text/image/files/URL/color; pin; delete; clear; hide passwords (8-128 chars w/ upper+lower+digit+symbol) | Own history via clipboard listener; same types; pin/delete/clear/search; password masking; skip items flagged by password managers; exclude flyout from screen capture |
| Media | GSMTC session: prev/play-pause/next, title/artist/thumbnail; hidden when nothing plays | Same via WinRT GSMTC; media-key fallback |
| Teams | Teams third-party app API over ws://localhost:8124 (token); mute + leave when in meeting | Same API (pairing token stored), plus hotkey fallback |
| Perf | CPU/GPU/RAM %, 1 s sampling, PDH; open Task Manager | Same (CPU GetSystemTimes, RAM GlobalMemoryStatusEx, GPU PDH) |
| Reminders | text + minutes (default 30, 1-180), full-screen alert, dismiss / snooze 5 min / open link | Same |
| Units | temperature, length, mass, area, speed, volume, data, angle; currency via fawazahmed0 exchange-api (daily); favourites usd/eur | Same, free-text parsing ("5 km", "72 F", "100 usd") |
| URL | open in browser(s), shorten, QR (save PNG/JPG/WEBP/SVG, copy) | Same; shortener = is.gd (no account) |
| Images | drag-drop: resize (px or %, aspect), convert, lossless compress, combine to PDF; suffix _resized/_compressed, never overwrite | Same with SkiaSharp (PNG/JPEG/WEBP/BMP/PDF) |
| DevToys | JSON format (min/2/4/tab), sort, to YAML; unescape; Base64 decode; XML format | Same, on clipboard/typed text |
| Browser | zoom in/out/reset for Edge/Chrome/Firefox/Brave/Opera/Vivaldi/Zen in foreground | Same |
| Date | clock, calendar popup, world clocks, (calendar accounts) | Clock + calendar + world clocks; calendar accounts NOT in v1 |
| Commands | user keyboard-shortcut / PowerShell commands | Same |
| Extras on site | color picker, Pomodoro, AI text actions (own key) | Color picker, Pomodoro, text tools; AI with user's own OpenAI-compatible key |

Known differences by design: WindowSill reacts to text selected in other apps (UI Automation); Ledge v1 works on clipboard text
or text typed into the panel. Not planned for v1: calendar accounts, text finder, file/PDF/video helpers, inline terminal.
