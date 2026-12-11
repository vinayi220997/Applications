# Ledge 2.9.0 development log

Request 2026-12-09 00:04 IST, answers 01:43–01:48 IST. Built on ledge-src-2.8.1.

## Tools as extensions
- 27 tool classes (plus the ruler window) moved from Ledge.App into `extensions/pre-installed|optional/<folder>/src/`
  as `Ledge.Tool.<Name>` projects (net8.0 and net8.0-windows). Manifest `"kind": "tool"` with `"sills"` (the tool
  classes) and `"preinstalled"`. Tool ids are unchanged, so profiles, spaces and settings keep working.
- Packages are files beside the exe (`extensions/*.ledgeext`), not embedded in it: an extension references
  Ledge.App, so embedding would be a build loop. `LEDGE_PACKAGES` overrides the folder (self-test).
- The app reaches tools only through `ToolHooks` (pickers, tab groups, screenshots changed, ruler) and
  `Sill.ExtraBarButtons`; shared services (capture, image editor, alarms, recording) stay in the app.
- Install accepts `.ledgeext` and `.zip` (one top folder inside is fine), updates to newer versions keep data,
  older versions are refused. SDK 1.1.
- Docs per extension generated from the manifests; `CREATING_EXTENSIONS.md` and `template/` written by hand.

## Wallet security questions (SDK `SecurityQuestions`)
- The wallet key is sealed once per allowed set of answers (all 3, any 2 or any 1), each with PBKDF2 of the
  normalised answers (case, extra spaces and end punctuation ignored). Answers are never stored.
- An encrypted copy of the master password is kept (sealed with the wallet key) so it can be shown after recovery.
- Recovery: right answers start `QuestionRequest` (3–48 h); answers after it open the vault; a request expires 7 days
  after it's ready. Wrong answers count toward the same lock-out as wrong passwords.

## Backup (`Ledge.Core/Backup.cs`)
- `LEDGEBACKUP1` + header JSON + AES-256-GCM of a zip of the data folder (logs, caches, old restores skipped; 1 GB max).
  Key wrapped by PBKDF2-SHA256 600k of the password and, optionally, by security questions.
- Restore unpacks to `.restore-pending`, marked `.ready`; Ledge restarts (`--wait-for <pid>`) and swaps it in before
  anything loads, moving the old data to `before-restore-<time>`.

## Google Drive (`Ledge.Core/GoogleDrive.cs`)
- OAuth desktop loopback + PKCE, scope `drive.file` (Ledge only sees files it made). Secret and refresh token kept
  with DPAPI. Share-link restore downloads the file without signing in.

## Ledge Companion (browser)
- `browser-extensions/companion` (MV3, same key and id as 1.0). `autofill.js` shows a closed-shadow-DOM list under
  sign-in boxes; `background.js` relays to Ledge over native messaging with the tab's origin from the browser.
- Ledge side: Browser companion extension routes `autofill-*` messages to the wallet's `IPasswordProvider`
  (same host, parent domain or subdomain; never another site).

## Build
- `tools/build-extensions.sh` builds every package for both targets, fills each folder's `package/`, and zips the
  companion for Chrome and Edge. `build.sh` makes two installers (normal, full) and two portable zips.
- Unit 1,318; self-test 131/131 (3 new steps); restart check 2/2. Not run on Windows.
