# Installing Ledge

Ledge runs on **Windows 10 and Windows 11 (64-bit)**. Both downloads are self-contained, so you don't need to install .NET.

## 1. Download

Pick a version in [`releases/RELEASES_ALL_VERSIONS.md`](releases/RELEASES_ALL_VERSIONS.md) (the newest is at the top). Each version has two files:

| File | Use it when |
|---|---|
| `Ledge-Setup-X.Y.Z.exe` | You want Ledge installed, in the Start menu, with an uninstaller. Recommended. |
| `Ledge-X.Y.Z-portable.exe` | You want to try it without installing. Double-click to run. |

## 2. Check the download (optional)

Each version folder has a `SHA256SUMS.txt`. In PowerShell:

```powershell
Get-FileHash .\Ledge-Setup-2.6.0_UI1.exe -Algorithm SHA256
```

The hash should match the line for that file.

## 3. Install

1. Double-click `Ledge-Setup-X.Y.Z.exe`.
2. The files are not code-signed, so Windows SmartScreen may say *"Windows protected your PC"*. Click **More info → Run anyway**.
3. No admin rights are needed. Ledge installs for your user only, to `%LOCALAPPDATA%\Programs\Ledge`.
4. Optional: tick *Desktop shortcut* and *Start Ledge when I sign in*.
5. Ledge starts and the bar appears on the bottom edge of the screen.

Installing a newer version over an older one keeps your settings and data, including installed extensions, the Password Wallet and notes.

## 3b. Extensions (2.9.0 and newer)

The **normal** installer (`Ledge-Setup-X.Y.Z.exe`) includes the 8 built-in extensions. To add another one:
1. Open that version's folder in [`releases/`](releases), then `extensions-X.Y.Z/`, and download the `.ledgeext` file you want.
2. In Ledge: **Settings › Extensions › Install from file**, pick the file, confirm.

Or use the **full** installer (`Ledge-Setup-X.Y.Z-full.exe`), which includes all of them. The **portable zip** also includes all of them: extract it anywhere and run `Ledge\Ledge.exe`, keeping the `extensions` folder beside it.

The Downloads tool and password suggestions also need the Chrome or Edge companion from `browser-extensions-X.Y.Z/` (install steps inside).

No `.ledgeext` file, only a zip, a folder or source code? See [`extensions/INSTALLING_EXTENSIONS.md`](extensions/INSTALLING_EXTENSIONS.md). Separate extensions such as Tasks are in [`extensions/separate`](extensions/separate).

## 4. First steps

- Click the Ledge logo (left end of the bar) for **Settings**: dock edge, screen, size, which tools show.
- **Ctrl+Alt+Space** shows or hides the bar. **Ctrl+Alt+V** opens clipboard history.
- Right-click the bar for quick docking and **Exit**. Ledge also has a tray icon.

## Where Ledge keeps things

| What | Where |
|---|---|
| Program | `%LOCALAPPDATA%\Programs\Ledge` |
| Settings, clipboard history, launcher groups, reminders | `%APPDATA%\Ledge` |
| Log file | `%APPDATA%\Ledge\ledge.log` |
| API keys (optional AI features) | Encrypted with Windows DPAPI, never stored in plain text |

## Self-test

To check every tool on your PC:

```bat
"%LOCALAPPDATA%\Programs\Ledge\Ledge.exe" --selftest "%TEMP%\ledge-selftest"
```

It opens every panel, docks the bar on each edge and writes `summary.txt`, `report.json` and screenshots to that folder, then exits. It uses its own data folder and doesn't touch your history or settings.

## Uninstall

**Settings → Apps → Installed apps → Ledge → Uninstall**, or run `Uninstall.exe` in the install folder. To also remove your data, delete `%APPDATA%\Ledge`. The portable version leaves only `%APPDATA%\Ledge`.
