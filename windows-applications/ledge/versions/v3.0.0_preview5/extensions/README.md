# Ledge extensions

Every tool in Ledge is an extension. Each one lives in its own folder with its source, `extension.json`, a README,
a GUIDE, a CHANGELOG and the ready package (`package/<id>.ledgeext`).

- **pre-installed/**: come with the normal installer `Ledge-Setup-<version>.exe`.
- **optional/**: install by hand (Settings › Extensions › Install from file), or use the full installer
  `Ledge-Setup-<version>-full.exe`, which has every extension.
- **template/**: a starting point for your own extension. See `CREATING_EXTENSIONS.md`.
- **packages/**: build output (`packages/<target>/<id>.ledgeext`), made by `tools/build-extensions.sh`.
- The browser extensions (Chrome, Edge) are in `../browser-extensions/`.

| Group | Extension | Id | Version | What it does |
|---|---|---|---|---|
| optional | [Browser companion](optional/downloads/README.md) | `ledge.downloads` | 1.1.0 | Works with the Ledge Companion extension for Chrome and Edge: your downloads in one place (pause, resume, cancel, retry, open, history) and your Password Wallet logins suggested under sign-in boxes. |
| optional | [Browser zoom](optional/browser-zoom/README.md) | `ledge.browserzoom` | 1.0.0 | Zoom buttons while a browser is in front |
| optional | [Color picker](optional/color-picker/README.md) | `ledge.colorpicker` | 1.0.0 | Pick any colour on screen and copy it as HEX, RGB or HSL |
| optional | [Copy Deck](optional/copy-deck/README.md) | `ledge.copydeck` | 1.0.0 | Collect several copies and paste them one after another |
| optional | [Currency converter](optional/currency/README.md) | `ledge.currency` | 1.0.0 | Live and offline currency rates, favourites and history |
| optional | [Developer tools](optional/developer-tools/README.md) | `ledge.devtools` | 1.0.0 | JSON, YAML, XML, Base64, URL/HTML encoding, hashes, GUIDs, Unix time |
| optional | [File tools](optional/files/README.md) | `ledge.files` | 1.0.0 | Zip, PDF and text-file tools for files you drop |
| optional | [Find in text](optional/finder/README.md) | `ledge.finder` | 1.0.0 | Find words in long text |
| optional | [Image tools](optional/image-tools/README.md) | `ledge.imagetools` | 1.0.0 | Resize, convert and crop pictures; edit with layers, text, shapes and Magic Eraser |
| optional | [Keep Awake](optional/keep-awake/README.md) | `ledge.keepawake` | 1.0.0 | Keep the PC awake for a while, until a time, or while an app runs |
| optional | [Link tools](optional/link-tools/README.md) | `ledge.links` | 1.0.0 | Open links in any browser, shorten them, make QR codes |
| optional | [My commands](optional/commands/README.md) | `ledge.commands` | 1.0.0 | Run your saved commands and scripts |
| optional | [Password Wallet](optional/password-wallet/README.md) | `ledge.wallet` | 1.1.0 | Passwords kept on this PC, encrypted with your master password (AES-256-GCM). Import from Chrome and Edge, search, copy, organise in folders. Locks itself when you're away. |
| optional | [Screen recording](optional/recording/README.md) | `ledge.recording` | 1.0.0 | Record an area, a window or a screen, with sound, pause and resume |
| optional | [Screen ruler](optional/ruler/README.md) | `ledge.ruler` | 1.0.0 | A ruler on the screen in px, mm, cm or inches, with markers and calibration |
| optional | [Secure Notes](optional/secure-notes/README.md) | `ledge.notes` | 1.0.1 | Private notes with pictures, locked with the Password Wallet's master password. Folders, pins, search, and hidden notes that need the password again. |
| optional | [Selected text](optional/selected-text/README.md) | `ledge.selectedtext` | 1.0.0 | Actions for text you select in any app |
| optional | [System performance](optional/performance/README.md) | `ledge.performance` | 1.0.0 | CPU, memory and GPU use with one-minute graphs |
| optional | [Teams meeting](optional/meeting/README.md) | `ledge.meeting` | 1.0.0 | Teams meeting controls: mute, camera, hand, reactions, leave |
| optional | [Text tools](optional/text-tools/README.md) | `ledge.texttools` | 1.0.0 | Change case, clean up lines, count words, optional AI writing |
| optional | [Unit & currency converter](optional/units/README.md) | `ledge.units` | 1.0.0 | Units and 150+ currencies, from typed or copied text |
| optional | [Upcoming meetings](optional/meetings/README.md) | `ledge.meetings` | 1.0.0 | Upcoming meetings with Join buttons |
| pre-installed | [Clipboard history](pre-installed/clipboard/README.md) | `ledge.clipboard` | 1.0.0 | Everything you copied: text, links, colours, pictures and files. Search, pin and paste back |
| pre-installed | [Clock & calendar](pre-installed/calendar/README.md) | `ledge.calendar` | 1.0.0 | Clock and calendar, with upcoming events |
| pre-installed | [Focus timer](pre-installed/focus-timer/README.md) | `ledge.focustimer` | 1.0.0 | Focus timer with short and long breaks |
| pre-installed | [Launcher](pre-installed/launcher/README.md) | `ledge.launcher` | 1.0.0 | App Groups open apps, files, links and tools with one click; Tab Groups put up to 5 tools in one tab |
| pre-installed | [Now playing](pre-installed/media/README.md) | `ledge.media` | 1.0.0 | What's playing, with previous, play/pause and next |
| pre-installed | [Reminders](pre-installed/reminders/README.md) | `ledge.reminders` | 1.0.0 | Quick reminders with a countdown on the bar, and full alarms |
| pre-installed | [Screen text](pre-installed/screen-text/README.md) | `ledge.screentext` | 1.0.0 | Read text from any part of the screen; straightens tilted text |
| pre-installed | [Screenshot](pre-installed/screenshot/README.md) | `ledge.screenshot` | 1.0.0 | Area, window, screen, free-draw and multi-area screenshots, with a gallery |
| samples | [Tally counter](samples/Tally/README.md) | `sample.tally` | 1.0.0 | Counts things with one click. The example extension from the developer guide. |
