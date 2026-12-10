# Ledge 2.7.0 development log

Request: "Development Prompt – Existing Application Improvements and New Features" (2026-12-06 09:55 IST).
Development only: no UI/UX redesign (separate thread), no Cinema 4D. Base: 2.6.0_UI1.
Order followed: inspect › fix bugs › test existing › Screen Text › Screenshot/Recording › Currency › Alarms ›
Extension system (+ browser downloads) › Password Wallet + Secure Notes › Spaces and panel sections › size › testing › build.

## 1. Inspection and existing bugs
- **Pop-ups closing by themselves.** Two causes. (a) `BarWindow.Build()` rebuilt the bar, replacing the button a
  pop-up hangs from, whenever the launcher or settings changed while the pop-up was open. Rebuilds now wait until
  the pop-up closes. (b) File pickers opened from a pop-up took the focus and light-dismissed it.
  `BarWindow.HoldPopup()` turns off light dismiss while the dialog is up and gives the focus back afterwards.
- Self-test step "2.7 popups stay open" covers both (another window takes focus, launcher adds an app, settings saved).

## 2. Screen Text and selection tools
- Several areas with Shift (add) and Alt (subtract), handles to move, undo; result as one picture with the rest
  transparent, or separate pictures.
- 4-point polygon and free-draw selections: the text is straightened (perspective for the polygon, levelling for free
  draw); upside-down text is turned before reading.

## 3. Screenshot and recording
- Pick another app's window (captured from the window itself, so it works when covered) or a screen; record a window.

## 4. Currency converter
- Typed amounts with "k" and sums, searchable pickers, swap, rate both ways, favourites, history, offline refresh with
  the age of the rates, clear error messages.

## 5. Alarms
- `AlarmSchedule` (Once, Daily, Weekdays, Weekly, EveryNDays, Interval, Monthly; several times a day), alert style,
  sounds, snooze limit, repeat if missed, dismiss challenge (hold, type a word, sum), animations and Lottie files.
- Bugs fixed: the editor added an extra 08:00 time (a collection initializer appended to the default list); dates
  showed "A" ("t" inside a custom format is the AM/PM letter); alarm buttons had dark text on dark backgrounds;
  alarms that had fired before a restart rang again at start (now moved to their next time or removed); Save changed
  the alarm before validating it.

## 6. Extension system
- New `Ledge.Sdk` assembly (the contract) and `ExtensionCatalog` / `ExtensionManager`: built-in packages embedded in
  Ledge.exe and unpacked to `%AppData%\Ledge\extensions\ledge`, third-party ones in `extensions\third-party`, state in
  `extensions.json`, data in `extension-data\<id>`. Assemblies load from bytes into their own load context that
  shares Ledge, Avalonia, Material.Icons and SkiaSharp. Bar ids `ext:<extension>/<tool>`.
- Package checks: zip-slip, 200 MB, 5,000 entries, DLL present, manifest valid, SDK version.
- Settings › Extensions page; install warning; on/off keeps data; uninstall keeps data; restore built-ins.
- Bug found: MSBuild metadata self-reference (MSB4120) meant packages weren't embedded: fixed with an intermediate item.

## 7. Downloads extension + Chrome/Edge extension
- MV3 browser extension (fixed id via its public key) talks to Ledge.exe as a native messaging host; Ledge.exe
  started by the browser relays to the running Ledge over a per-user named pipe.
- Bugs found with a real Chromium: Chrome for Testing looks for hosts in `<profile>/NativeMessagingHosts`; rows were
  rebuilt every second (now updated in place); the pause click missed because the browser window covered the panel.

## 8. Password Wallet and Secure Notes
- AES-256-GCM, PBKDF2-HMAC-SHA256 600k, random data key wrapped by the password key and by a recovery key; HKDF
  per-purpose keys; additional data binds each block to its file and purpose; atomic writes with a .bak copy.
- Idle and session-lock auto-lock, unlock back-off, secret clipboard (excluded from history/cloud, cleared), capture
  exclusion, CSV import with shredding, backups. Notes encrypt with the wallet's "notes" key through `ISecretVault`.
- Bugs found: the import view was replaced when saving fired Changed; panels clipped on the left (fixed widths
  became MinWidth/MaxWidth); the clipboard-clear check failed on X11 (empty read).

## 9. Spaces and panel sections
- Settings: `ToolsSection` / `InfoSection` (Position Left/Center/Right, Width Hug/Fill), `Spaces`, `ActiveSpace`,
  `ShowSpacesButton`. `CenterTools` migrates once into ToolsSection = Center.
- `BarSectionMath.Layout` places the two sections: everyone gets their length when it fits (Fill shares the free
  room); otherwise short sections keep their length and long ones share the rest, never below 40 px; Left packs
  from the start, Right from the end, Center is centred and pushed aside instead of overlapping.
- `BarSectionsPanel` puts each section in a ScrollViewer along the bar; the mouse wheel scrolls a horizontal bar
  sideways. The floating style also scrolls when it is longer than the screen.
- Spaces: layers button on the bar (when a space exists), right-click › Spaces, Settings › Spaces (add, rename,
  tick tools, use, delete). Smart bar: in a space the space's tools are the kept tools; used tools still come to
  the front. The date always stays. Uninstalling an extension removes its tools from spaces.
- Tests: unit tests for every position/width pair at six lengths (overflow, tiny bar, empty section); self-test of
  72 real combinations on bottom and left bars, overflow scrolling with a real mouse wheel, spaces end to end.

## 10. Size
- Found while measuring: `dotnet publish` had broken (NETSDK1152) because every extension project copied its
  extension.json into Ledge's output. Fixed (packing reads it from the source folder).
- The installer now carries an uncompressed single-file Ledge.exe; NSIS's solid LZMA compresses it much better than
  the single-file bundle's own compression. Debug-only files are left out of the publish.
- Measured but not used: trimming the Windows API projection (`-p:LedgeTrimWinSdk=true`) saves another 3.4 MB but
  could not be tested on Windows (OCR, media keys, alarm sounds and recording use it).

## 11. Testing
- See README › Tests and `test-results/`.
