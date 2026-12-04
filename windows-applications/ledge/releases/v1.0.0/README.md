# Ledge 1.0.0

Ledge is a dockable command bar for Windows 10 and 11. It is an **original, independent app**
with its own name, code and icon. It was written from WindowSill's *public* feature descriptions
and the behaviour of WindowSill's MIT-licensed extensions. It is not affiliated with WindowSill or
Veler, LLC, and contains none of their code, branding or art. The WindowSill app itself was **not**
decompiled: its terms (section 11) forbid reverse engineering, so REA was not run on it.

## Files

| File | What it is |
|---|---|
| `Ledge-Setup-1.0.0.exe` | Installer (per-user, no admin rights). Installs to `%LOCALAPPDATA%\Programs\Ledge`, adds Start menu entries and an uninstaller. Optional desktop shortcut and "start when I sign in". |
| `Ledge-1.0.0-portable.exe` | The same app without installing. Double-click to run. |
| `SHA256SUMS.txt` | Checksums of both files. |
| `test-results/` | Unit test results and the Linux UI self-test (summary, report, screenshots). |

Both executables are unsigned, so Windows SmartScreen will probably warn on first run ("More info" → "Run anyway").
They are self-contained 64-bit builds: no .NET install needed.

## Features

| Tool | What it does | Comparison with WindowSill's public behaviour |
|---|---|---|
| Bar | Docks to top, bottom, left or right of any screen; reserves screen space like the taskbar (Windows app bar) or floats; 4 sizes; light/dark/system theme; show/hide shortcut (default Ctrl+Alt+Space); tray icon; right-click menu; drag-and-drop | Same idea. WindowSill's exact look and sizes were not compared (not available here). |
| Clipboard history | Text, links, colors, images, files, HTML/RTF; search; pin; delete; clear (keeps pinned); paste back into the app you were using; password-looking items masked; skips items password managers flag; panel hidden from screen capture | WindowSill uses Windows' built-in clipboard history; Ledge keeps its own (default 100 items). |
| App launcher | Groups of apps, files, folders and links; each group gets a bar button (one item opens directly, several show a list); open all; run as administrator | Same. |
| Now playing | Title, artist, cover art; previous / play-pause / next on the bar; hidden when nothing plays | Same Windows media session API. |
| Teams meeting | Mute, camera, raise hand, blur, leave, reactions via Teams' official local API (pairing once); falls back to Teams shortcuts; bar controls only during a meeting | Same API. |
| Performance | CPU, memory, GPU % on the bar; 60-second graphs; open Task Manager | Same data sources. |
| Reminders | Text + minutes (default 30, 1–180, quick buttons); full-screen or popup alert with Dismiss, Snooze 5 min, open links | Same. |
| Focus timer | Pomodoro: focus / short / long break, configurable, countdown on the bar | Listed on WindowSill's site. |
| Units & currency | Length, mass, volume, area, speed, data, angle, time, temperature (C/F/K/Rankine/Delisle); 150+ currencies updated daily; type "5 km", "72 °F", "3.5 lb to kg", "€20 to INR"; copied text fills in automatically | Same rate source (fawazahmed0 exchange-api). WindowSill reacts to *selected* text; Ledge uses copied or typed text. |
| Link tools | Open (default or any installed browser), shorten (is.gd), QR code: copy, or save as PNG/JPG/WEBP/SVG | WindowSill uses its own short.io domain; Ledge uses is.gd. |
| Image tools | Resize (% or pixels, keep aspect), convert (PNG/JPEG/WEBP/BMP), compress (lossless or quality), combine into PDF; never overwrites | WindowSill uses ImageMagick and supports more formats (AVIF, HEIC, PSD, TIFF output). |
| Developer tools | JSON format (2/4/tab/minified), sort keys, JSON→YAML, XML format, Base64, escape/unescape, URL/HTML encode, hashes, GUID, Unix time | Same set, plus extras. |
| Text tools | Case changes, trim/join/sort/dedupe lines, slug, word count; optional AI actions with your own OpenAI-compatible key (encrypted with Windows DPAPI) | WindowSill also offers a paid AI plan; Ledge only uses your key. |
| Color picker | Pick any pixel on screen; HEX/RGB/HSL with copy; recent colors | Listed on WindowSill's site. |
| Browser zoom | Zoom in / reset / out buttons while Edge, Chrome, Firefox, Brave, Opera, Vivaldi or Zen is in front | Same. |
| My commands | Buttons that press a shortcut, run PowerShell, or open something; optionally only for one app | Same idea as WindowSill's custom commands. |
| Clock & calendar | Time and date on the bar, month calendar, week numbers, world clocks | Calendar accounts (Outlook, Google) are **not** included. |

Not included in 1.0.0: calendar account sync and meeting join buttons, text finder, PDF/document/video converters,
inline terminal, and reacting to text selected in other apps.

## Testing results (build 1.0.0, 2026-12-02)

| Test | Where | Result |
|---|---|---|
| Unit tests of all core logic (650 cases) | Linux cloud container | **650 / 650 pass.** They found 3 bugs, all fixed: "5 minutes"/"2 min to s" failed to parse; a settings file with nulls crashed startup. |
| UI self-test (`--selftest`): bar docked on all 4 edges, all 16 panels opened and rendered, reminder alert, settings, toast, performance sample | Linux under a virtual display, light and dark themes | **28 / 28 pass.** It found 2 bugs, both fixed: the image panel crashed on open; calendar day numbers were invisible. |
| Windows build | Cross-compiled on Linux | Builds cleanly for `win-x64`; installer built with NSIS 3.09. |
| **Running on real Windows** | — | **Not done yet.** Wine doesn't run in the cloud container, so the Windows-only parts (app bar docking, global hotkey, clipboard listener and paste, media session, Teams API, GPU counter, pixel picker, DPAPI, autostart, installer/uninstaller) are compiled but **untested**. |
| Side-by-side comparison with WindowSill | — | **Not possible here.** The comparison above is against WindowSill's public descriptions, not the running app. |

To test on Windows, install it and run:
`"%LOCALAPPDATA%\Programs\Ledge\Ledge.exe" --selftest "%TEMP%\ledge-selftest"`.
That checks the Windows-only parts too and writes `summary.txt` and screenshots to `%TEMP%\ledge-selftest`.
It uses its own data folder, but it briefly re-docks the bar and toggles the "start with Windows" setting (then restores it).

## Changes

1.0.0: first build.

## Source and rebuilding

Source: `/mnt/project-files/ledge/source/ledge-src-1.0.0.tar.gz` (C#, .NET 8, Avalonia 11).
Rebuild on Linux with .NET 8 SDK, NSIS and Xvfb: `./build.sh <version> <output folder>`.
