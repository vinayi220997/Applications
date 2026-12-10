# Image tools

Resize, convert and crop pictures; edit with layers, text, shapes and Magic Eraser.

| | |
|---|---|
| Extension id | `ledge.imagetools` |
| Version | 1.0.0 |
| Comes with | the full installer; otherwise install it by hand |
| Package | `ledge.imagetools.ledgeext` (a zip; the same file renamed to `.zip` also installs) |
| Kind | Ledge tool (built against Ledge) |
| Permissions | none beyond the tool itself |

## Install
1. Get `ledge.imagetools.ledgeext` (from this folder's `package/`, or the release).
2. Ledge › Settings › Extensions › **Install from file**, pick the file (`.ledgeext` or `.zip`).
3. The tool appears on the bar, in the space that has All tools.

Installing a newer version replaces the old one and keeps your data (`%AppData%\Ledge\extension-data\ledge.imagetools` and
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
| `package/ledge.imagetools.ledgeext` | The ready package |
| `GUIDE.md` | Step-by-step use |
| `CHANGELOG.md` | Versions |
