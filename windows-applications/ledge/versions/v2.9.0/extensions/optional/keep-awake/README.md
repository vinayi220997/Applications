# Keep Awake

Keep the PC awake for a while, until a time, or while an app runs.

| | |
|---|---|
| Extension id | `ledge.keepawake` |
| Version | 1.0.0 |
| Comes with | the full installer; otherwise install it by hand |
| Package | `ledge.keepawake.ledgeext` (a zip; the same file renamed to `.zip` also installs) |
| Kind | Ledge tool (built against Ledge) |
| Permissions | none beyond the tool itself |

## Install
1. Get `ledge.keepawake.ledgeext` (from this folder's `package/`, or the release).
2. Ledge › Settings › Extensions › **Install from file**, pick the file (`.ledgeext` or `.zip`).
3. The tool appears on the bar, in the space that has All tools.

Installing a newer version replaces the old one and keeps your data (`%AppData%\Ledge\extension-data\ledge.keepawake` and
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
| `package/ledge.keepawake.ledgeext` | The ready package |
| `GUIDE.md` | Step-by-step use |
| `CHANGELOG.md` | Versions |
