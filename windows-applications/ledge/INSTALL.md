# Installing Ledge

Ledge runs on **Windows 10 and Windows 11 (64-bit)**. Both downloads are self-contained, so you don't need to install .NET.

## 1. Download

Pick a version in [`releases/RELEASES_ALL_VERSIONS.md`](releases/RELEASES_ALL_VERSIONS.md) (the newest is at the top), or go straight to the [GitHub Releases page](https://github.com/vinayi220997/Applications/releases). Each version has two files:

| File | Use it when |
|---|---|
| `Ledge-Setup-X.Y.Z.exe` | You want Ledge installed, in the Start menu, with an uninstaller. Recommended. |
| `Ledge-X.Y.Z-portable.exe` | You want to try it without installing. Double-click to run. |

## 2. Check the download (optional)

Each version folder has a `SHA256SUMS.txt`. In PowerShell:

```powershell
Get-FileHash .\Ledge-Setup-2.6.0.exe -Algorithm SHA256
```

The hash should match the line for that file.

## 3. Install

1. Double-click `Ledge-Setup-X.Y.Z.exe`.
2. The files are not code-signed, so Windows SmartScreen may say *"Windows protected your PC"*. Click **More info → Run anyway**.
3. No admin rights are needed. Ledge installs for your user only, to `%LOCALAPPDATA%\Programs\Ledge`.
4. Optional: tick *Desktop shortcut* and *Start Ledge when I sign in*.
5. Ledge starts and the bar appears on the bottom edge of the screen.

Installing a newer version over an older one keeps your settings and data.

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
