# Installing Ledge extensions

## Rules
1. **Same version family.** Use extension files made for your Ledge version or older. The files for each Ledge version are in `releases/v<version>/extensions-<version>/`. The newest ones are in this folder's `package/` sub-folders. Ledge refuses an extension that needs a newer Ledge (or newer SDK) than yours.
2. **Built-in extensions are already there.** Every installer includes the 8 in `built-in/`. You only need to reinstall one if you removed it: use **Settings › Extensions › Restore extensions that came with Ledge**.
3. **Optional extensions:** the **full** installer (`Ledge-Setup-<version>-full.exe`) and the portable zip include them all. With the **normal** installer, install the ones you want.
4. **Separate extensions** (`separate/`, for example Tasks) are never in an installer. Always install the file.
5. **Updating keeps your data.** Installing a newer version replaces the old one and keeps its data. Ledge refuses an older version.
6. **Only install extensions you trust.** An extension runs inside Ledge with the same rights as Ledge. Ledge warns you before installing one that isn't from Ledge.

## Way 1: you have the `.ledgeext` file (normal case)
1. Download it. On GitHub, open the file and click **Download raw file** (⬇).
2. Double-click it, which opens Ledge. Or in Ledge go to **Settings › Extensions › Install from file** and pick it.
3. Confirm. The tool appears on the bar straight away.

## Way 2: you only have a `.zip`
Ledge accepts a `.zip` exactly like a `.ledgeext`:
- **If the zip has `extension.json` and a `.dll` inside** (at the top, or inside one folder): use **Install from file** and pick the zip.
- **If the zip has a `.ledgeext` inside**, as in `Tasks-1.0.0.zip`: extract the zip first, then install the `.ledgeext` from it (Way 1).
- You can also rename such a zip from `.zip` to `.ledgeext`.

## Way 3: you only have a folder
If you have an extension folder with `extension.json` and its `.dll` (an extracted package):
1. Close Ledge (right-click the bar › Exit).
2. Copy the folder to `%AppData%\Ledge\extensions\third-party\<id>\`. Type `%AppData%\Ledge` in the File Explorer address bar to get there. `<id>` is the `"id"` in `extension.json`, for example `ledge.tasks`.
3. Start Ledge. It finds the extension and leaves it **off**, so nothing runs that you didn't choose.
4. Turn it on in **Settings › Extensions**.

Or zip the folder (`extension.json` at the top) and use Way 2.

## Way 4: you only have the source code
A source folder (`.cs` files and a `.csproj`) can't be installed directly. It has to be built first:
1. Install the free .NET 8 SDK.
2. In the folder, run `dotnet build -c Release`. With the Ledge source this writes `extensions/packages/net8.0/<id>.ledgeext`.
3. Install that file (Way 1).

See [`CREATING_EXTENSIONS.md`](CREATING_EXTENSIONS.md) for details.

## Browser companion (Chrome and Edge)
The **Browser companion** extension (`ledge.downloads`) also needs the **Ledge Companion** browser extension:
1. Download the zip for your browser from [`../browser-extensions`](../browser-extensions) (`chrome/` or `edge/`), or from your version's `browser-extensions-<version>/` folder.
2. Extract it to a folder you will keep.
3. Open `chrome://extensions` or `edge://extensions`, turn on **Developer mode**, click **Load unpacked**, and pick the extracted folder.
4. In Ledge open the Downloads tool and choose **Browser setup › Connect Ledge to Chrome and Edge**.

Full steps are in `INSTALL.md` in each browser folder.

## Uninstall or turn off
**Settings › Extensions**: use the switch to turn one off (its data is kept), or the bin button to uninstall it. Its data stays in `%AppData%\Ledge\extension-data\<id>\` until you delete that folder yourself.

## Where Ledge keeps extensions
| Path under `%AppData%\Ledge\` | What |
|---|---|
| `extensions\ledge\<id>\` | Extensions that came with Ledge |
| `extensions\third-party\<id>\` | Extensions you installed |
| `extensions\extensions.json` | Which extensions are on or off |
| `extension-data\<id>\` | Each extension's data |
