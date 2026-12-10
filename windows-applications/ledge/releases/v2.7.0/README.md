# Ledge 2.7.0

Ledge is a dockable command bar for Windows 10 and 11. It is an original, independent app with its own name, code
and icon. It is not affiliated with WindowSill or Veler, LLC, and WindowSill was not reverse engineered.

2.7.0 is a development release: new features and fixes. The look of the app was not redesigned here (that work is
in a separate thread).

## Files

| File | What it is |
|---|---|
| `Ledge-Setup-2.7.0.exe` | Installer (per user, no admin rights) into `%LOCALAPPDATA%\Programs\Ledge`. **49.3 MB** (2.6.0_UI1: 65.0 MB) |
| `Ledge-2.7.0-portable.exe` | The same app without installing (71.1 MB) |
| `SHA256SUMS.txt` | Checksums of both files |
| `EXTENSIONS.md` | Extension guide: installing, turning on/off, uninstalling, and writing your own |
| `sample.tally.ledgeext` | The sample third-party extension from the guide, to try Install from file |
| `DEVELOPMENT_LOG.md` | What was changed, in order, with the bugs found on the way |
| `test-results/` | Unit tests, the UI self-test (summary, report, screenshots) and the restart check |

Both executables are unsigned, so SmartScreen may warn on first run ("More info" › "Run anyway"). They are
self-contained 64-bit builds: no .NET install needed.

## Install
1. Run `Ledge-Setup-2.7.0.exe`. Installing over 2.6 keeps your settings and data (`%AppData%\Ledge`).
2. Ledge starts on the bar. The three extensions that come with it are unpacked on first start and turned on.
3. For browser downloads, follow "Downloads: connect Chrome or Edge" in `EXTENSIONS.md` (one-time Load unpacked).

To uninstall: Windows Settings › Apps › Ledge › Uninstall. Your data folder `%AppData%\Ledge` is kept; delete it to
remove everything (including the encrypted wallet).

## New in 2.7.0

### Extensions (Settings › Extensions)
- Install a `.ledgeext` file without rebuilding Ledge; a warning explains that third-party extensions run with
  Ledge's rights. Unsafe packages are refused (paths leaving the folder, missing DLL, oversized, bad manifest, newer SDK).
- Turn each extension on or off (its data is kept), open its folder, its own settings, uninstall, and restore the
  ones that came with Ledge. Folders copied in by hand are found but start off.
- Public SDK (`Ledge.Sdk`) and a sample extension (Tally). See `EXTENSIONS.md`.

### Downloads (extension) + Chrome/Edge browser extension
- Live list of the browser's downloads: progress, speed, pause, resume, cancel, retry, open, show in folder, copy
  link, remove, clear finished; search and filter. Works with Chrome and Edge through native messaging (no admin).

### Password Wallet (extension)
- Master password (checked for strength) and a one-time recovery key; AES-256-GCM with a key from PBKDF2-SHA256
  (600,000 rounds). Nothing is ever sent anywhere.
- Add, edit, delete, search, folders, password generator, copy username or password.
- Import Chrome and Edge password CSV exports, with an offer to overwrite and delete the exported file.
- Copies kept out of Ledge's and Windows' clipboard history and the cloud clipboard, cleared after 30 s.
- Locks after 5 idle minutes, when Windows locks or sleeps, or on Lock; growing wait after 5 wrong passwords.
- Change master password, new recovery key, encrypted backup and restore, delete wallet. Window hidden from capture.

### Secure Notes (extension)
- Several notes with pictures, folders, pins, search; encrypted with the Wallet's key. Hidden notes need the
  master password again each time they're shown, and can be shown quickly from the toolbar.

### Spaces and bar sections (Settings › Spaces, Personalization › Bar content)
- **Spaces**: named sets of tools. Switch with the new layers button on the bar (or right-click › Spaces); the bar
  then keeps only that space's tools plus the date. Right-click a tool to add it to or take it out of a space.
- **Bar sections**: the tools section and the date + More section each get **Position** (Left, Center, Right; Top/
  Center/Bottom on side bars) and **Width** (Hug, Fill). They never overlap or leave the bar; a section with more
  buttons than room scrolls (mouse wheel sideways on a horizontal bar, up/down on a side bar). The old "Center tools"
  switch moves into this automatically.

### Alarms
- Alarm editor: several times a day; once, daily, weekdays, chosen days, every N days, every N minutes between two
  times, or monthly; sound (built in or your file), volume, ring time; popup, full-screen or quiet; snooze with a
  limit; dismiss by holding, typing a word or solving a sum; message, emoji, picture, colours and an animation (built
  in or a Lottie file, with a built-in fallback); test buttons. Alarms on/off/edit/delete from the Reminders panel.

### Screen text, Screenshot and Recording
- Selection tools: several areas with Shift (add) / Alt (subtract), handles, undo; one picture with the rest
  transparent, or separate pictures. Screen text through a 4-point polygon or free draw straightens tilted text.
- Capture a chosen window (from the window itself, even when covered) or a chosen screen; record a window.

### Currency converter
- Typed amounts with k and sums, searchable currency pickers, swap, rate both ways, favourites, history, works
  offline with the last rates and says how old they are.

### Smaller installer
- 65.0 MB › 49.3 MB. See "Size" below.

## Fixes
- Tool pop-ups closed by themselves when the bar rebuilt (launcher change, a setting saved from a panel) or when a
  file picker opened from the pop-up. Rebuilds now wait for the pop-up to close; pickers no longer dismiss it.
- Alarm editor added an extra 08:00 time; alarm dates showed "A" instead of the time; alarm alert buttons were
  unreadable (dark text on dark); alarms that fired before a restart rang again at start; saving an invalid alarm
  changed it before refusing.
- `dotnet publish` failed (duplicate extension.json from the extension projects), which would have stopped any
  release build.
- Test screenshots of extension panels failed on their file names and left a pop-up open (test code only).

## Size
| | 2.6.0_UI1 | 2.7.0 |
|---|---|---|
| Installer | 65.0 MB | **49.3 MB** (−24 %) |
| Portable exe | 71.6 MB | 71.1 MB |
| Installed Ledge.exe | 71.6 MB | 167 MB |

Major changes:
1. **The installer carries an uncompressed single-file Ledge.exe.** The .NET single-file bundle compresses each file
   on its own; NSIS's solid LZMA compresses the whole app together and does much better (−15.7 MB). The installed exe
   is bigger on disk (167 MB) but starts faster because nothing is decompressed at launch. The portable exe keeps
   the bundle's compression so it stays one 71 MB file.
2. **Debug-only files are left out**: the runtime's debugger and dump helpers, DirectML's debug layer and symbol
   files, ONNX's import library (−0.7 MB).
3. **Extensions add almost nothing**: the three built-in extensions are small packages (85 KB together)
   embedded in Ledge.exe; they share Ledge's Avalonia, icons and .NET instead of carrying copies.
4. Checked and kept: Microsoft.Windows.SDK.NET (25 MB; Windows APIs for OCR, media keys, recording), ONNX Runtime +
   DirectML (36 MB; local AI models on CPU/GPU), SkiaSharp, ANGLE, Material icons. Trimming the Windows API
   projection would save 3.4 MB more (`-p:LedgeTrimWinSdk=true` is in the project) but couldn't be tested on Windows,
   so it is off. Making DirectML a download would save about 8 MB but needs a download step at run time.

## Tests
- **Unit tests: 1,300 passed** (new: wallet crypto 19, bar sections and spaces 8).
- **UI self-test: 127/127 passed** on Linux (Xvfb, real mouse and keyboard through xdotool). New 2.7 steps: selection
  tools, screen text, window/screen capture, currency, alarms, extensions (install, warning, use, off/on, unsafe
  packages refused, uninstall), browser downloads with a real Chromium and the browser extension, password wallet
  and secure notes, spaces and bar sections (72 position/width combinations on bottom and side bars), pop-ups staying open.
- **Restart check: passed.** Ledge was closed and started again on the same data: the installed sample extension was
  running with its tool on the bar, Downloads was still off, the Wallet running, the space and section layout kept.
- **Windows build:** the Windows version compiles and was published as these files. It was **not run on Windows**
  in this round, so Windows-only parts (clipboard history exclusion, lock/sleep events, idle time, the Chrome/Edge
  registry registration, DPAPI) are compiled but untested on a real PC.

## Known issues and limits
- Not run on Windows yet (see Tests). Please try: Downloads with your Chrome/Edge, Wallet import and auto-lock on
  Windows lock, and spaces/sections on your screen.
- Extensions run inside Ledge with Ledge's rights (.NET has no in-process sandbox). Ledge warns before installing a
  third-party one.
- The Downloads browser extension is loaded with "Load unpacked" (developer mode); it isn't in the Chrome Web Store or
  Edge Add-ons. Chrome may show a "developer mode extensions" notice at start.
- Bar sections don't apply to the floating island (it is exactly as long as its buttons). A docked "floating" style bar
  scrolls when it is longer than the screen.
- Unsigned executables: SmartScreen warns on first run.

## Not implemented (and why)
| Item | Why |
|---|---|
| Cinema 4D | Excluded by the request. The extension system leaves room for it as an extension later. |
| UI/UX redesign | Done in a separate thread, as asked. |
| Reading Chrome/Edge passwords straight from the browser's database | Chrome and Edge now protect saved passwords with app-bound encryption that only the browser can unlock; getting around it would mean defeating a security feature. The browsers' own CSV export is the supported, safe route. |
| Argon2id for the master password | No established Argon2 library in .NET itself, and the rule was "established methods, no custom crypto". PBKDF2-SHA256 with 600,000 rounds (OWASP's figure) is used. |
| Firefox downloads | The browser extension is Chromium (Chrome/Edge) only, as asked. |
| Store-published browser extension | Needs Chrome Web Store / Edge Add-ons developer accounts; loaded unpacked instead. |
| Extension sandbox / permission enforcement | Not possible in-process in .NET; permissions are shown, not enforced. |
| Windows API trimming, optional DirectML download | Small extra savings with untestable or online-only risks (see Size). |
| Code signing | No certificate available. |
