# Secure Notes

Private notes with pictures, locked with the Password Wallet's master password. Folders, pins, search, and hidden notes that need the password again.

| | |
|---|---|
| Extension id | `ledge.notes` |
| Version | 1.0.1 |
| Comes with | the full installer; otherwise install it by hand |
| Package | `ledge.notes.ledgeext` (a zip; the same file renamed to `.zip` also installs) |
| Kind | SDK extension (built against Ledge.Sdk) |
| Permissions | secrets, files |

## Install
1. Get `ledge.notes.ledgeext` (from this folder's `package/`, or the release).
2. Ledge › Settings › Extensions › **Install from file**, pick the file (`.ledgeext` or `.zip`).
3. The tool appears on the bar, in the space that has All tools.

Installing a newer version replaces the old one and keeps your data (`%AppData%\Ledge\extension-data\ledge.notes` and
the tool's own settings). Installing an older version over a newer one is refused.

## Turn off, uninstall, restore
- Settings › Extensions › the switch: turns it off (data kept).
- Uninstall: removes it; tick "also delete its data" to remove that too.
- Pre-installed extensions come back with **Restore the extensions that came with Ledge**.

## Files in this folder
| Path | What |
|---|---|
| `extension.json` | The manifest Ledge reads (id, name, version, tools, permissions) |
| `*.cs` | The source code |
| `*.csproj` | Build file; `dotnet build` makes the package |
| `package/ledge.notes.ledgeext` | The ready package |
| `GUIDE.md` | Step-by-step use |
| `CHANGELOG.md` | Versions |
