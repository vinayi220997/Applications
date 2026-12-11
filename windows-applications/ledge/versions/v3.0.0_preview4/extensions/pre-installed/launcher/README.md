# Launcher

App Groups open apps, files, links and tools with one click; Tab Groups put up to 5 tools in one tab.

| | |
|---|---|
| Extension id | `ledge.launcher` |
| Version | 1.0.0 |
| Comes with | the normal and the full installer (pre-installed) |
| Package | `ledge.launcher.ledgeext` (a zip; the same file renamed to `.zip` also installs) |
| Kind | Ledge tool (built against Ledge) |
| Permissions | none beyond the tool itself |

## Install
1. Get `ledge.launcher.ledgeext` (from this folder's `package/`, or the release).
2. Ledge › Settings › Extensions › **Install from file**, pick the file (`.ledgeext` or `.zip`).
3. The tool appears on the bar, in the space that has All tools.

Installing a newer version replaces the old one and keeps your data (`%AppData%\Ledge\extension-data\ledge.launcher` and
the tool's own settings). Installing an older version over a newer one is refused.

## Turn off, uninstall, restore
- Settings › Extensions › the switch: turns it off (data kept).
- Uninstall: removes it; tick "also delete its data" to remove that too.
- Pre-installed extensions come back with **Restore the extensions that came with Ledge**.

## Files in this folder
| Path | What |
|---|---|
| `extension.json` | The manifest Ledge reads (id, name, version, tools, permissions) |
| `src/` | The source code |
| `*.csproj` | Build file; `dotnet build` makes the package |
| `package/ledge.launcher.ledgeext` | The ready package |
| `GUIDE.md` | Step-by-step use |
| `CHANGELOG.md` | Versions |
