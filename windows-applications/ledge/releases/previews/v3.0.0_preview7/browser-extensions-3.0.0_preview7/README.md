# Browser extensions

Ledge has one browser extension, **Ledge Companion**. The same code runs in Google Chrome and Microsoft Edge
(both are Chromium browsers using Manifest V3), so there is one source folder and one ready package per browser.

| Folder | What |
|---|---|
| `companion/` | The source: `manifest.json`, `background.js`, `autofill.js`, `popup.html`, `popup.js`, `icons/` |
| `chrome/` | `ledge-companion-chrome-<version>.zip` plus install steps for Chrome |
| `edge/` | `ledge-companion-edge-<version>.zip` plus install steps for Edge |

## What it does
- **Downloads**: sends each download's name, link, size and progress to Ledge's Downloads tool, and carries out
  pause, resume, cancel, retry and open when you press them in Ledge.
- **Password suggestions**: when you click a sign-in box, it asks Ledge's Password Wallet for logins saved for that
  site and lists them under the box (user names only). Picking one fills the user name and password. After you sign in
  with a new or changed password, it offers to save it to the wallet.

## Needs on the Ledge side
- The **Browser companion** extension (`ledge.downloads`, version 1.1.0 or newer) installed and turned on in Ledge.
- For password suggestions, also the **Password Wallet** extension (`ledge.wallet` 1.1.0 or newer).
- the Downloads tool on the Ledge bar › Browser setup › **1. Connect Ledge to Chrome and Edge** (registers the native-messaging host
  `com.ledge.downloads` for the current Windows user).

## Privacy and safety
- The extension talks only to Ledge on the same PC, through the browser's native messaging. No server, no network calls.
- The site address used to look up logins comes from the browser itself (the tab's origin), not from the page, so a
  page can't ask for another site's passwords.
- Passwords are only sent to a page when you pick a suggestion, and only for logins whose site matches the page
  (same host, a parent domain or a subdomain; `www.` ignored).
- When the wallet is locked, the list shows "Unlock Ledge wallet"; the password is typed in Ledge, never in the page.
- Suggestions are drawn in a closed shadow DOM, so the page's scripts can't read the list.

## Version
The extension's version is in `companion/manifest.json`. Its changes are listed in `CHANGELOG.md` in this folder.
The extension id is fixed by the `key` in the manifest: `dekcamgfhdopngiacaajljpeibjlonhg`. Ledge only accepts
connections from that id, so keep the key if you rebuild it.

## Rebuilding the zips
`tools/build-extensions.sh` writes the two zips (it zips `companion/` as it is).

## Versions
| Zip | For |
|---|---|
| `ledge-companion-<browser>-1.2.0.zip` | Ledge 3.0 previews and newer |
| `ledge-companion-<browser>-1.1.0.zip` | Ledge 2.9.0 and 2.9.0_UI1 |
