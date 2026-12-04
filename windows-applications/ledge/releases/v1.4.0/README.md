# Ledge 1.4.0

Ledge is a dockable command bar for Windows 10 and 11. It is an **original, independent app**
with its own name, code and icon. It was written from WindowSill's *public* feature descriptions
and the behaviour of WindowSill's MIT-licensed extensions. It is not affiliated with WindowSill or
Veler, LLC, and contains none of their code, branding or art. The WindowSill app itself was **not**
decompiled: its terms (section 11) forbid reverse engineering, so REA was not run on it.

## Files

| File | What it is |
|---|---|
| `Ledge-Setup-1.4.0.exe` | Installer (per-user, no admin rights). Installs to `%LOCALAPPDATA%\Programs\Ledge`, adds Start menu entries and an uninstaller. Optional desktop shortcut and "start when I sign in". |
| `Ledge-1.4.0-portable.exe` | The same app without installing. Double-click to run. |
| `SHA256SUMS.txt` | Checksums of both files. |
| `test-results/` | Unit test results and the Linux UI self-test (summary, report, screenshots). |

Both executables are unsigned, so Windows SmartScreen will probably warn on first run ("More info" → "Run anyway").
They are self-contained 64-bit builds: no .NET install needed.

## Features

| Tool | What it does | Comparison with WindowSill's public behaviour |
|---|---|---|
| Bar | Full-width or floating (rounded, centered) style; docks to top, bottom, left or right of any screen; reserves screen space like the taskbar (Windows app bar) or floats; 4 sizes; light/dark/system theme; show/hide shortcut (default Ctrl+Alt+Space); tray icon; right-click menu; drag-and-drop | Same idea. WindowSill's exact look and sizes were not compared (not available here). |
| **Copy Deck** (new) | Collect several copies into named decks while collection is on, reorder them, and paste them all in order (details below) | Not a WindowSill feature; added at your request. |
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

Still not included in 1.4.0: calendar sign-in to accounts (iCal addresses instead), video conversion, inline terminal.
The exact look of WindowSill (spacing, icons, animations) could not be compared, because the original wasn't run or opened here.


## Copy Deck (new in 1.4.0)

Copy Deck is a multi-item clipboard. While **collection is ON**, every normal copy (Ctrl+C, right-click Copy, screenshots) is also added to the current deck. Your clipboard, Ctrl+V and clipboard history work exactly as before. While it is OFF, nothing is collected.

**On the bar** (styled like the Now playing chip): deck icon, a red dot while collecting, the item count, a record/stop button to turn collection on or off, and a paste button for Paste Entire Deck. Click the deck icon for the popup.

**Popup:**
- Deck picker with item counts (★ marks the default deck), plus New, Rename, Set default and Delete buttons.
- Collecting switch with a one-line status.
- Paste Entire Deck (becomes "Stop pasting" while running), Paste next (n), Copy all as text, Clear deck.
- Numbered item cards with previews: text (3 lines), formatted text, links (blue, with a link icon), image thumbnails with their size, and files and folders (name, plus "+n more").
- Each card has a drag handle (drag onto another card to move it there), up and down buttons, Paste this item, and Remove. Double-click a card to paste it.
- Delete and Clear ask for a confirmation inside the popup. You can turn that off.
- Light and dark themes follow the app theme.

**Paste Entire Deck:** click where the items should go, then press Ctrl+Alt+Shift+V, or click the button (it pastes into the app you were using before the popup). For each item, in order, Ledge:
1. puts the item on the clipboard (it retries up to 4 times if another app holds the clipboard);
2. presses Ctrl+V and waits 350 ms (adjustable) so the app can read it;
3. presses Enter between items (can be turned off).

Progress shows as "Pasting 3 of 8…". Press the shortcut again to stop. If the target app loses focus, or the clipboard stays busy, pasting **stops at that item and says which one**. Nothing is skipped or removed. Paste next then continues from there. Afterwards your latest normal copy is put back on the clipboard.

**Fallbacks** for apps that miss items:
- **Paste next** (Ctrl+Alt+Shift+P) pastes one item per press and moves on. The next item is marked on its card.
- **Copy all as text** puts every text, link and file path on the clipboard as one block, one per line. It says how many images were left out.

**Shortcuts** (all changeable or removable in Settings › Copy Deck):

| Action | Default |
|---|---|
| Start/stop collecting | Ctrl+Alt+Shift+C |
| Open Copy Deck | Ctrl+Alt+Shift+D |
| Paste entire deck (press again to stop) | Ctrl+Alt+Shift+V |
| Paste next item | Ctrl+Alt+Shift+P |
| New deck | Ctrl+Alt+Shift+N |
| Switch to next deck | Ctrl+Alt+Shift+Right |

The suggested Ctrl+Shift+C / D / V were **not** used. A global shortcut takes the key away from every app, and those keys are already used:
- Ctrl+Shift+C opens developer tools in browsers and copies in terminals.
- Ctrl+Shift+V pastes as plain text in browsers, Office and terminals.
- Ctrl+Shift+D bookmarks all tabs.

Settings checks new shortcuts in three ways:
- It refuses a shortcut that another Ledge shortcut already uses.
- It warns about one that common apps use (Ctrl+Shift+C/V/D/N/T/S/Z/P/I/J, Win+V, Win+Shift+S and others).
- At startup it reports any shortcut Windows says another app has already registered.

**Settings › Copy Deck:**
- General:
  - Turn the feature on or off. Off hides the chip and its shortcuts.
  - Collection when Ledge starts: off (default), on, or remember last state.
  - Default deck, auto-save, and maximum items per deck (100, range 5–1000).
- What to collect: text, images, links and files, each on or off.
- Pasting: new line between items, delay between items, clear deck after a fully successful paste, and confirm before delete/clear.
- Shortcuts: all six.
- Storage:
  - Limit (500 MB), with a warning at 80%.
  - Usage line, Clean up (removes unused image files), Open folder, and Delete all decks (asks twice).

**Storage:** decks are kept only on this PC, in Ledge's data folder (`%APPDATA%\Ledge`):
- `decks.json` holds deck names, item order and text.
- Each image is a separate PNG in the `decks` folder, named by its content hash, so identical images share one file.
- Deck images are separate from clipboard history images, so trimming or clearing the history never touches a deck.
- Duplicates are kept as separate items.
- Images over 25 MB, and images that would pass the storage limit, are refused with a notice.
- File items store the paths, not copies of the files.
- Saving uses a temporary file and then replaces the old one, so a crash can't leave half a file. A damaged file is set aside and you start with an empty deck instead of a crash.
- Nothing is sent anywhere.

**Windows limits (honest):**
- Windows has one clipboard and no way to "paste a list". Paste Entire Deck works by putting items on the clipboard one at a time and pressing Ctrl+V for you.
- Ledge can check that the target window is still in front, but **Windows can't tell Ledge whether the app actually accepted each paste**. A slow app may miss an item if the delay is too short. Raise the delay, or use Paste next.
- Apps running as administrator don't accept keys sent from a normal app, unless Ledge also runs as administrator.
- Some games, remote desktops and secure fields ignore sent keys.
- Rich formatting and images paste only where the target app supports them.
## Testing results (build 1.4.0, 2026-12-03)

| Test | Where | Result |
|---|---|---|
| Unit tests (951 cases, 48 new for Copy Deck) | Linux cloud container | **951 / 951 pass.** See "Copy Deck tests" below. |
| UI self-test (41 steps, 8 new for Copy Deck) | Linux virtual display | **41 / 41 pass.** New steps: collection off/on, five content types, order saved and reloaded, second deck, popup in light and dark, bar chip on and off, paste with no target (stops, nothing lost), copy all as text. Screenshots reviewed: `panel-deck-light.png`, `panel-deck-dark.png`, `bar-deck-*.png`, `settings-deck.png`. |
| Windows build | Cross-compiled | Clean `win-x64` build and installer. |
| Running on real Windows | Your PC | **1.4.0 has not run on Windows yet.** The Windows-only pieces are untested: sending Ctrl+V/Enter, focusing the target app, the six shortcuts, image and file pasting. The Windows self-test adds a "copy deck shortcuts" step. It doesn't paste into your apps, to avoid typing into whatever is open. |

**Copy Deck tests, against your 15 scenarios:**

| # | Scenario | How it was tested | Result |
|---|---|---|---|
| 1 | Collect only while on | Unit test and Linux self-test | Pass |
| 2 | Normal clipboard unaffected | Code path: history is added first, the deck keeps its own copy, and Ledge's own writes are ignored by the clipboard reader | Pass (Windows run pending) |
| 3 | Text, HTML, links, images and files | Unit tests and self-test | Pass |
| 4 | Duplicates kept | Unit test and self-test | Pass |
| 5 | Several decks: create, rename, delete, switch, default | Unit tests | Pass |
| 6 | Reorder persists after restart | Unit test and self-test reload | Pass |
| 7 | Delete item, clear deck | Unit tests, including image clean-up | Pass |
| 8 | Paste Entire Deck order, with Enter between items | Unit test with a fake target | Pass |
| 9 | Busy clipboard retried | Unit test | Pass |
| 10 | Failure stops at the item and loses nothing | Unit tests and self-test | Pass |
| 11 | Target app loses focus mid-paste | Unit test | Pass |
| 12 | Limits: item cap, image size, storage, 80% warning | Unit tests | Pass |
| 13 | Damaged file starts fresh | Unit test | Pass |
| 14 | Shortcut conflicts: duplicates and common shortcuts; defaults are free | Unit tests | Pass |
| 15 | Light and dark themes | Self-test screenshots | Pass |

## Changes

1.4.0:
- New Copy Deck: bar chip, popup, multiple decks, sequential Paste Entire Deck with progress, stop and error reporting, Paste next and Copy all as text fallbacks, six shortcuts with conflict checks, and a Settings › Copy Deck page with storage management.
- Shortcuts can now use arrow keys (Left, Up, Right, Down).
- Everything else is unchanged from 1.3.0. Existing settings files get Copy Deck added once, with collection off.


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

Source: `/mnt/project-files/ledge/source/ledge-src-1.4.0.tar.gz` (C#, .NET 8, Avalonia 11).
Rebuild on Linux with .NET 8 SDK, NSIS and Xvfb: `./build.sh <version> <output folder>`.
