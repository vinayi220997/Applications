# Browser companion

Works with the Ledge Companion extension for Chrome and Edge: your downloads in one place (pause, resume, cancel, retry, open, history) and your Password Wallet logins suggested under sign-in boxes.

| | |
|---|---|
| Extension id | `ledge.downloads` |
| Version | 1.1.0 |
| Comes with | the full installer; otherwise install it by hand |
| Package | `ledge.downloads.ledgeext` (a zip; the same file renamed to `.zip` also installs) |
| Kind | SDK extension (built against Ledge.Sdk) |
| Permissions | browser, files, secrets |

## Install
1. Get `ledge.downloads.ledgeext` (from this folder's `package/`, or the release).
2. Ledge › Settings › Extensions › **Install from file**, pick the file (`.ledgeext` or `.zip`).
3. The tool appears on the bar, in the space that has All tools.

Installing a newer version replaces the old one and keeps your data (`%AppData%\Ledge\extension-data\ledge.downloads` and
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
| `package/ledge.downloads.ledgeext` | The ready package |
| `GUIDE.md` | Step-by-step use |
| `CHANGELOG.md` | Versions |

## Browser extension
The Chrome and Edge side is the **Ledge Companion** browser extension in `../../../browser-extensions/`
(source in `companion/`, ready zips in `chrome/` and `edge/`). This package also carries a copy of it in `browser/`,
which the Downloads tool's **Show the browser extension folder** button writes out for "Load unpacked".

## Password suggestions: how it stays safe
- The browser tells Ledge which site the tab is on; the page itself can't choose the site.
- Only logins saved for the same site (or its parent domain or a subdomain) are listed, and only user names until you pick one.
- When the wallet is locked the list shows "Unlock Ledge wallet" and you type the master password in Ledge, not in the page.
