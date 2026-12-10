# Ledge extensions

Every tool in Ledge is an extension. This folder holds the **newest** version of each one (from Ledge 3.0 preview 7): its source, `extension.json`, README, GUIDE, CHANGELOG and the ready-to-install file in `package/`.

| Folder | What's in it | How you get it |
|---|---|---|
| [`built-in/`](built-in) | The 8 core tools | Included in **every** installer (normal and full) |
| [`optional/`](optional) | 22 more tools | Included in the **full** installer; with the normal installer, install the ones you want |
| [`separate/`](separate) | Extensions released on their own, such as **Tasks** | Never in an installer; always install the file |
| [`samples/`](samples) | Tally, a small example extension | For people learning to build extensions |
| [`template/`](template) | Starting point for your own extension | See [`CREATING_EXTENSIONS.md`](CREATING_EXTENSIONS.md) |

**How to install, including when there is no `.ledgeext` file: [`INSTALLING_EXTENSIONS.md`](INSTALLING_EXTENSIONS.md).**

**Which file for which Ledge?** Extensions from 2.9.0 on need the Ledge version they were built with or newer. For an older Ledge, take the files from that version's release folder: `../releases/v<version>/extensions-<version>/`. The browser extension for Chrome and Edge is in [`../browser-extensions`](../browser-extensions).

## All extensions

| Group | Extension | ID | Version | What it does | Ready file |
|---|---|---|---|---|---|
| built-in | [Clock & calendar](built-in/calendar/README.md) | `ledge.calendar` | 1.0.0 | Clock and calendar, with upcoming events | [ledge.calendar.ledgeext](built-in/calendar/package/ledge.calendar.ledgeext) |
| built-in | [Clipboard history](built-in/clipboard/README.md) | `ledge.clipboard` | 1.0.0 | Everything you copied: text, links, colours, pictures and files. Search, pin and paste back | [ledge.clipboard.ledgeext](built-in/clipboard/package/ledge.clipboard.ledgeext) |
| built-in | [Focus timer](built-in/focus-timer/README.md) | `ledge.focustimer` | 1.0.0 | Focus timer with short and long breaks | [ledge.focustimer.ledgeext](built-in/focus-timer/package/ledge.focustimer.ledgeext) |
| built-in | [Launcher](built-in/launcher/README.md) | `ledge.launcher` | 1.0.0 | App Groups open apps, files, links and tools with one click; Tab Groups put up to 5 tools in one tab | [ledge.launcher.ledgeext](built-in/launcher/package/ledge.launcher.ledgeext) |
| built-in | [Now playing](built-in/media/README.md) | `ledge.media` | 1.0.0 | What's playing, with previous, play/pause and next | [ledge.media.ledgeext](built-in/media/package/ledge.media.ledgeext) |
| built-in | [Reminders](built-in/reminders/README.md) | `ledge.reminders` | 1.0.0 | Quick reminders with a countdown on the bar, and full alarms | [ledge.reminders.ledgeext](built-in/reminders/package/ledge.reminders.ledgeext) |
| built-in | [Screen text](built-in/screen-text/README.md) | `ledge.screentext` | 1.0.0 | Read text from any part of the screen; straightens tilted text | [ledge.screentext.ledgeext](built-in/screen-text/package/ledge.screentext.ledgeext) |
| built-in | [Screenshot](built-in/screenshot/README.md) | `ledge.screenshot` | 1.0.0 | Area, window, screen, free-draw and multi-area screenshots, with a gallery | [ledge.screenshot.ledgeext](built-in/screenshot/package/ledge.screenshot.ledgeext) |
| optional | [Browser zoom](optional/browser-zoom/README.md) | `ledge.browserzoom` | 1.0.0 | Zoom buttons while a browser is in front | [ledge.browserzoom.ledgeext](optional/browser-zoom/package/ledge.browserzoom.ledgeext) |
| optional | [Color picker](optional/color-picker/README.md) | `ledge.colorpicker` | 1.0.0 | Pick any colour on screen and copy it as HEX, RGB or HSL | [ledge.colorpicker.ledgeext](optional/color-picker/package/ledge.colorpicker.ledgeext) |
| optional | [My commands](optional/commands/README.md) | `ledge.commands` | 1.0.0 | Run your saved commands and scripts | [ledge.commands.ledgeext](optional/commands/package/ledge.commands.ledgeext) |
| optional | [Copy Deck](optional/copy-deck/README.md) | `ledge.copydeck` | 1.0.0 | Collect several copies and paste them one after another | [ledge.copydeck.ledgeext](optional/copy-deck/package/ledge.copydeck.ledgeext) |
| optional | [Currency converter](optional/currency/README.md) | `ledge.currency` | 1.0.0 | Live and offline currency rates, favourites and history | [ledge.currency.ledgeext](optional/currency/package/ledge.currency.ledgeext) |
| optional | [Developer tools](optional/developer-tools/README.md) | `ledge.devtools` | 1.0.0 | JSON, YAML, XML, Base64, URL/HTML encoding, hashes, GUIDs, Unix time | [ledge.devtools.ledgeext](optional/developer-tools/package/ledge.devtools.ledgeext) |
| optional | [Browser companion](optional/downloads/README.md) | `ledge.downloads` | 1.2.0 | Works with the Ledge Companion extension for Chrome and Edge: your downloads in one place (pause, resume, cancel, retry, open, history) and your Password Wallet logins suggested under sign-in boxes. | [ledge.downloads.ledgeext](optional/downloads/package/ledge.downloads.ledgeext) |
| optional | [File tools](optional/files/README.md) | `ledge.files` | 1.0.0 | Zip, PDF and text-file tools for files you drop | [ledge.files.ledgeext](optional/files/package/ledge.files.ledgeext) |
| optional | [Find in text](optional/finder/README.md) | `ledge.finder` | 1.0.0 | Find words in long text | [ledge.finder.ledgeext](optional/finder/package/ledge.finder.ledgeext) |
| optional | [Image tools](optional/image-tools/README.md) | `ledge.imagetools` | 1.0.0 | Resize, convert and crop pictures; edit with layers, text, shapes and Magic Eraser | [ledge.imagetools.ledgeext](optional/image-tools/package/ledge.imagetools.ledgeext) |
| optional | [Keep Awake](optional/keep-awake/README.md) | `ledge.keepawake` | 1.0.0 | Keep the PC awake for a while, until a time, or while an app runs | [ledge.keepawake.ledgeext](optional/keep-awake/package/ledge.keepawake.ledgeext) |
| optional | [Link tools](optional/link-tools/README.md) | `ledge.links` | 1.0.0 | Open links in any browser, shorten them, make QR codes | [ledge.links.ledgeext](optional/link-tools/package/ledge.links.ledgeext) |
| optional | [Teams meeting](optional/meeting/README.md) | `ledge.meeting` | 1.0.0 | Teams meeting controls: mute, camera, hand, reactions, leave | [ledge.meeting.ledgeext](optional/meeting/package/ledge.meeting.ledgeext) |
| optional | [Upcoming meetings](optional/meetings/README.md) | `ledge.meetings` | 1.0.0 | Upcoming meetings with Join buttons | [ledge.meetings.ledgeext](optional/meetings/package/ledge.meetings.ledgeext) |
| optional | [Password Wallet](optional/password-wallet/README.md) | `ledge.wallet` | 1.1.0 | Passwords kept on this PC, encrypted with your master password (AES-256-GCM). Import from Chrome and Edge, search, copy, organise in folders. Locks itself when you're away. | [ledge.wallet.ledgeext](optional/password-wallet/package/ledge.wallet.ledgeext) |
| optional | [System performance](optional/performance/README.md) | `ledge.performance` | 1.0.0 | CPU, memory and GPU use with one-minute graphs | [ledge.performance.ledgeext](optional/performance/package/ledge.performance.ledgeext) |
| optional | [Screen recording](optional/recording/README.md) | `ledge.recording` | 1.1.0 | Record an area, a window or a screen, with sound, pause and resume | [ledge.recording.ledgeext](optional/recording/package/ledge.recording.ledgeext) |
| optional | [Screen ruler](optional/ruler/README.md) | `ledge.ruler` | 1.0.0 | A ruler on the screen in px, mm, cm or inches, with markers and calibration | [ledge.ruler.ledgeext](optional/ruler/package/ledge.ruler.ledgeext) |
| optional | [Secure Notes](optional/secure-notes/README.md) | `ledge.notes` | 1.0.1 | Private notes with pictures, locked with the Password Wallet's master password. Folders, pins, search, and hidden notes that need the password again. | [ledge.notes.ledgeext](optional/secure-notes/package/ledge.notes.ledgeext) |
| optional | [Selected text](optional/selected-text/README.md) | `ledge.selectedtext` | 1.0.0 | Actions for text you select in any app | [ledge.selectedtext.ledgeext](optional/selected-text/package/ledge.selectedtext.ledgeext) |
| optional | [Text tools](optional/text-tools/README.md) | `ledge.texttools` | 1.0.0 | Change case, clean up lines, count words, optional AI writing | [ledge.texttools.ledgeext](optional/text-tools/package/ledge.texttools.ledgeext) |
| optional | [Unit & currency converter](optional/units/README.md) | `ledge.units` | 1.0.0 | Units and 150+ currencies, from typed or copied text | [ledge.units.ledgeext](optional/units/package/ledge.units.ledgeext) |
| separate | [Tasks](separate/tasks/README.md) | `ledge.tasks` | 1.0.0 | Projects, sections, tasks and subtasks with your own statuses and categories, start and end times, alarms, rich notes, links between tasks, a board view and calendar sync. | [ledge.tasks.ledgeext](separate/tasks/package/ledge.tasks.ledgeext) |

Build them from source with the Ledge source of the same version (`../versions/v3.0.0_preview7/`, script `tools/build-extensions.sh`), or one at a time with `dotnet build` as described in [`CREATING_EXTENSIONS.md`](CREATING_EXTENSIONS.md). In the Ledge source the built-in folder is called `pre-installed/`.
