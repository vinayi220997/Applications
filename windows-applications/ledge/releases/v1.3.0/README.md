# Ledge 1.3.0

Ledge is a dockable command bar for Windows 10 and 11. It is an **original, independent app**
with its own name, code and icon. It was written from WindowSill's *public* feature descriptions
and the behaviour of WindowSill's MIT-licensed extensions. It is not affiliated with WindowSill or
Veler, LLC, and contains none of their code, branding or art. The WindowSill app itself was **not**
decompiled: its terms (section 11) forbid reverse engineering, so REA was not run on it.

## Files

| File | What it is |
|---|---|
| `Ledge-Setup-1.3.0.exe` | Installer (per-user, no admin rights). Installs to `%LOCALAPPDATA%\Programs\Ledge`, adds Start menu entries and an uninstaller. Optional desktop shortcut and "start when I sign in". |
| `Ledge-1.3.0-portable.exe` | The same app without installing. Double-click to run. |
| `SHA256SUMS.txt` | Checksums of both files. |
| `test-results/` | Unit test results and the Linux UI self-test (summary, report, screenshots). |

Both executables are unsigned, so Windows SmartScreen will probably warn on first run ("More info" → "Run anyway").
They are self-contained 64-bit builds: no .NET install needed.

## Features

| Tool | What it does | Comparison with WindowSill's public behaviour |
|---|---|---|
| Bar | Full-width or floating (rounded, centered) style; docks to top, bottom, left or right of any screen; reserves screen space like the taskbar (Windows app bar) or floats; 4 sizes; light/dark/system theme; show/hide shortcut (default Ctrl+Alt+Space); tray icon; right-click menu; drag-and-drop | Same idea. WindowSill's exact look and sizes were not compared (not available here). |
| Clipboard history | Last items as chips right on the bar (0–8, default 3); Ctrl+Alt+V opens the panel from anywhere; text, links, colors, images, files, HTML/RTF; search; pin; delete; clear (keeps pinned); paste back into the app you were using; password-looking items masked; skips items password managers flag; panel hidden from screen capture | WindowSill uses Windows' built-in clipboard history; Ledge keeps its own (default 100 items). |
| App launcher | Groups of apps, files, folders and links; each group gets a bar button (one item opens directly, several show a list); open all; run as administrator | Same. |
| Now playing | Title, artist, cover art; previous / play-pause / next on the bar; hidden when nothing plays | Same Windows media session API. |
| Teams meeting | Mute, camera, raise hand, blur, leave, reactions via Teams' official local API (pairing once); falls back to Teams shortcuts; bar controls only during a meeting | Same API. |
| Performance | CPU, memory, GPU % on the bar; 60-second graphs; open Task Manager | Same data sources. |
| Reminders | Countdown rings on the bar for each running reminder; text + minutes (default 30, 1–180, quick buttons); full-screen or popup alert with Dismiss, Snooze 5 min, open links | Same. |
| Focus timer | Pomodoro: focus / short / long break, configurable, countdown on the bar | Listed on WindowSill's site. |
| Units & currency | Length, mass, volume, area, speed, data, angle, time, temperature (C/F/K/Rankine/Delisle); 150+ currencies updated daily; type "5 km", "72 °F", "3.5 lb to kg", "€20 to INR"; copied text fills in automatically | Same rate source (fawazahmed0 exchange-api). WindowSill reacts to *selected* text; Ledge uses copied or typed text. |
| Link tools | Open (default or any installed browser), shorten (is.gd), QR code: copy, or save as PNG/JPG/WEBP/SVG | WindowSill uses its own short.io domain; Ledge uses is.gd. |
| Image tools | Resize (% or pixels, keep aspect), convert (PNG/JPEG/WEBP/BMP), compress (lossless or quality), combine into PDF; never overwrites | WindowSill uses ImageMagick and supports more formats (AVIF, HEIC, PSD, TIFF output). |
| Developer tools | JSON format (2/4/tab/minified), sort keys, JSON→YAML, XML format, Base64, escape/unescape, URL/HTML encode, hashes, GUID, Unix time | Same set, plus extras. |
| Text tools | Case changes, trim/join/sort/dedupe lines, slug, word count; optional AI actions with your own OpenAI-compatible key (encrypted with Windows DPAPI) | WindowSill also offers a paid AI plan; Ledge only uses your key. |
| Color picker | Pick any pixel on screen; HEX/RGB/HSL with copy; recent colors | Listed on WindowSill's site. |
| Browser zoom | Zoom in / reset / out buttons while Edge, Chrome, Firefox, Brave, Opera, Vivaldi or Zen is in front | Same. |
| My commands | Buttons that press a shortcut, run PowerShell, or open something; optionally only for one app | Same idea as WindowSill's custom commands. |
| Clock & calendar | Time and date on the bar (stacked on side bars), month calendar, week numbers, world clocks | Same idea. |
| **Selected text** (new) | Select text in any app: the bar shows a quick result (unit/currency conversion, color, link, JSON, word count) and action buttons; replace the selection in place (your clipboard is restored afterwards); password fields are ignored | WindowSill's headline feature. Ledge reads the selection with Windows UI Automation, so it works in apps that expose it (most). |
| **Upcoming meetings** (new) | Add Outlook or Google calendars by their private iCal address; next meeting on the bar with a countdown, alert before it starts, one-click Join for Teams, Zoom, Meet and Webex; repeating events supported | WindowSill signs in to accounts; Ledge uses the iCal address instead (no sign-in, nothing leaves your PC except fetching the feed). |
| **Find in text** (new) | Search the selection, clipboard or a dropped .txt/.docx/.pdf: exact words, regex, or similar words; highlights and counts matches | Same idea. |
| **File tools** (new) | Zip: list, extract, create. PDF: merge, split, pick pages, add or remove a password. Text files: detect and change encoding and line endings | Same idea; WindowSill's video converter is not included. |

Still not included in 1.3.0: calendar sign-in to accounts (iCal addresses instead), video conversion, inline terminal.
The exact look of WindowSill (spacing, icons, animations) could not be compared, because the original wasn't run or opened here.

## Testing results (build 1.3.0, 2026-12-02)

| Test | Where | Result |
|---|---|---|
| Unit tests (903 cases) | Linux cloud container | **903 / 903 pass.** New: settings upgrade to the compact bar. |
| UI self-test: bar on 4 edges, 20 panels, the new tools grid, all 14 settings pages, reminder, toast | Linux virtual display | **33 / 33 pass**, screenshots reviewed. |
| Windows build | Cross-compiled | Clean `win-x64` build and installer. |
| Running on real Windows | Your PC | 1.1.0 passed **41 / 41**. **1.3.0 has not run on Windows yet.** |
| Comparison with WindowSill | The real app on your PC, looked at live (settings pages, bar menus) | Bar height, chip style, "…" overflow, sidebar settings with card rows and On/Off switches, keyboard navigation and screenshot protection now follow it. Personalization (backdrop, corner style, bar size, center tools, More button, tool list with Reset order), Clipboard (compact mode, max items, Windows clipboard settings link), Reminders (notification mode), Currency (favourites list), Media and the … menu (What's new / Settings / Exit) now follow it. Not matched: show the bar on every monitor, auto-hide, per-tool monitor choice, extensions store, temperature/dimension/video sills as separate tools. |

## Changes

1.3.0 (after looking at WindowSill on your PC):
- Personalization page like WindowSill's: backdrop style (same as taskbar / acrylic / solid), corner style (flat / rounded), bar position, bar size (small / medium / large), bar content (center tools, all-tools button, More button), and the tool list with Reset order and Enabled switches.
- Clipboard: compact mode (one popup instead of chips on the bar), "Maximum number of items", link to Windows clipboard settings.
- Reminders: "Notification mode" switch. Currency: favourites list with Add and Remove. About: What's new.
- More (…) menu now starts with What's new.

1.2.0 (from the real WindowSill screenshots you sent):
- Bar: compact by default (30 px, was 44), sits flush above the taskbar; text chips for clipboard items (links marked ↗); grid button at the start opens all tools; "…" button at the end opens the menu (all tools, settings, dock, hide, exit). Existing installs on the old default height move to compact once.
- Settings rebuilt: sidebar (General, Personalization, Manage tools, About, then one page per tool); each option is a card with icon, title, description and an On/Off switch or picker; changes apply immediately (no Save button).
- New: keyboard navigation (Win+Ctrl+1…9 opens the tool at that position), screenshot & recording protection for the whole bar and its panels.
- Fixes: clipboard search box no longer runs under the scrollbar; settings no longer clip the last row.

1.1.0 (from your feedback that things were missing and worked differently):
- New: actions on text selected in any app, shown on the bar.
- New: clipboard items on the bar, and a clipboard shortcut (Ctrl+Alt+V).
- New: floating bar style; reminder countdown rings; cover art in Now playing; clock stacked on side bars.
- New tools: upcoming meetings with Join buttons, find in text, zip/PDF/text-file tools.
- Settings: bar style, clipboard shortcut, items on bar, selection actions on/off. Existing settings are upgraded and the new tools are switched on.

1.0.0: first build.

## Source and rebuilding

Source: `/mnt/project-files/ledge/source/ledge-src-1.3.0.tar.gz` (C#, .NET 8, Avalonia 11).
Rebuild on Linux with .NET 8 SDK, NSIS and Xvfb: `./build.sh <version> <output folder>`.
