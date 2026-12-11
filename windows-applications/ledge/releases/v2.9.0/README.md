# Ledge 2.9.0: tools as extensions, wallet recovery questions, backups, Chrome/Edge password suggestions

## Files
| File | What it is |
|---|---|
| `Ledge-Setup-2.9.0.exe` | Normal installer: Ledge + the 8 pre-installed extensions |
| `Ledge-Setup-2.9.0-full.exe` | Full installer: Ledge + every extension (30), for testing everything |
| `Ledge-2.9.0-portable.zip` / `-portable-full.zip` | Same without installing: unzip, run `Ledge\Ledge.exe` (the `extensions` folder must stay beside it) |
| `browser-extensions/` | Ledge Companion for Chrome and for Edge (zips) |
| `EXTENSIONS.md` | User and developer guide for extensions |
| `FOLDER_STRUCTURE.md` | The extension and browser-extension folders, for your review |
| `SHA256SUMS.txt` | Checksums |
| `test-results/` | Unit tests, UI self-test (screenshots), restart check |

## What's new
**1. Every tool is an extension.** Each tool has its own folder with `extension.json`, source, README, GUIDE,
CHANGELOG and a ready `package/<id>.ledgeext`, and its own version. Pre-installed: Clipboard, Launcher, Screen text,
Screenshot, Media, Calendar, Reminders, Focus timer. Everything else is optional: Settings › Extensions › Install from
file (`.ledgeext` or `.zip`), or the full installer. A newer version replaces the old one and keeps its data; an
older one is refused. `extensions/CREATING_EXTENSIONS.md` and `extensions/template/` show how to make one.

**2. Password Wallet security questions** (Settings › Password Wallet). 3 questions: 2 from a list + 1 of your own.
You choose whether all 3, any 2 or any 1 right answer opens it, and a waiting period of 3 to 48 hours. On the unlock
screen choose "Forgot it? Answer your security questions": right answers start the waiting period; after it you
answer again, the wallet opens and shows your master password (you can copy it or set a new one).

**3. Backup point** (Settings › Backup & sync). One encrypted `.ledgebackup` file with settings, profiles, tool data
and extensions (wallet and notes stay encrypted inside). Restore it on any PC with the backup password, or with its
own security questions after a waiting period. Ledge restarts to finish; your old data is kept in a
`before-restore-<time>` folder.

**4. Google Drive.** Upload backups to a "Ledge backups" folder, list and restore them, and restore from a share link.
Setting "Sign in before exporting a backup". Uploading needs a one-time setup of your own Google OAuth client ID
(steps are on the page, about 5 minutes); restoring from a share link needs no sign-in.

**5. Ledge Companion for Chrome and Edge** (Browser companion extension 1.1.0). Click a sign-in box: your wallet
logins for that site are listed under it; pick one to fill it. After signing in with a new password it offers to save
it. Downloads work as before. Install steps: `browser-extensions/chrome/INSTALL.md` and `edge/INSTALL.md` in the source.

## Upgrading from 2.8.1
- The normal installer only brings the 8 pre-installed tools. Tools you used that are now optional (for example
  Image tools, Screen recording, Currency, Ruler) disappear from the bar until you install them; their settings and
  data are kept. Use the **full** installer to keep everything.
- Browser extension: in the Downloads tool press **Show the browser extension folder** once (it writes the new Ledge Companion files), then press the reload arrow on its card in chrome://extensions or edge://extensions.

## Tests
- Unit tests: 1,318 passed (16 new: security questions, backup file, Google Drive with a fake server).
- UI self-test on Linux: 131/131 passed, with every tool loaded from its package. New steps:
  - security questions: wrong master password refused, only 1 right answer refused, 2 right start the 3-hour wait,
    1 hour later still refused, after 3 hours it opens and shows the master password;
  - backup: short password refused, contents encrypted, wrong password refused, questions need the wait, restore
    staged, the restart step replaces the data and keeps the old copy;
  - companion: a real Chromium with Ledge Companion suggests the login under the box, fills it, suggests nothing on
    another site, offers to save a new login and the wallet gets it.
- Restart check passed (extensions, profiles and spaces come back after a real restart).

## Not tested
- **Not run on Windows.** Loading tool packages inside the single-file Windows exe, the installers and the
  Windows-only parts were built but never started on Windows.
- **Google Drive was not tried against Google** (no client ID here); only against a fake server in the unit tests.
- Chrome and Edge themselves were not tried; the test used Chromium on Linux.
- The questions' waiting period is kept by Ledge. Someone who copies the wallet or backup file and knows the
  answers could skip it, so answers should be hard to look up (the settings page warns about this).
