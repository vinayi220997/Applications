# Password Wallet

Passwords kept on this PC, encrypted with your master password (AES-256-GCM). Import from Chrome and Edge, search, copy, organise in folders. Locks itself when you're away.

| | |
|---|---|
| Extension id | `ledge.wallet` |
| Version | 1.1.0 |
| Comes with | the full installer; otherwise install it by hand |
| Package | `ledge.wallet.ledgeext` (a zip; the same file renamed to `.zip` also installs) |
| Kind | SDK extension (built against Ledge.Sdk) |
| Permissions | secrets, clipboard, files |

## Install
1. Get `ledge.wallet.ledgeext` (from this folder's `package/`, or the release).
2. Ledge › Settings › Extensions › **Install from file**, pick the file (`.ledgeext` or `.zip`).
3. The tool appears on the bar, in the space that has All tools.

Installing a newer version replaces the old one and keeps your data (`%AppData%\Ledge\extension-data\ledge.wallet` and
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
| `package/ledge.wallet.ledgeext` | The ready package |
| `GUIDE.md` | Step-by-step use |
| `CHANGELOG.md` | Versions |

## Security
- AES-256-GCM, key from your master password with PBKDF2-SHA256 (600,000 rounds). A recovery key can open it too.
- Security questions (optional): 3 by default (2 from a list + 1 of your own). You choose how many right answers open it
  (1, 2 or 3) and a waiting time of 3 to 48 hours. Answers are never stored, only keys made from them.
  The waiting time is kept by Ledge itself; someone who copies the wallet file and has the answers could skip it, so
  pick answers that aren't easy to look up.
- When questions are on, an encrypted copy of the master password is kept so it can be shown after a recovery. If you
  use the same password elsewhere, change it there too.
- The window is hidden from screenshots and screen recording.
