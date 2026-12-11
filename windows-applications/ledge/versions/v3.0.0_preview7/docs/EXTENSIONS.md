# Ledge extensions

Since Ledge 2.9 every tool on the bar is an extension. Each one has its own version and can be turned off,
uninstalled, updated or installed again from a `.ledgeext` file (a `.zip` with the same contents works too) without
rebuilding Ledge.

- **Pre-installed** (the normal installer): Clipboard history, Launcher, Screen text, Screenshot, Media, Calendar,
  Reminders, Focus timer.
- **Optional**: every other tool (Image tools, Screen recording, Currency, Ruler, Keep Awake, Developer tools and the
  rest), plus Password Wallet, Secure Notes and Browser companion. Install them from Settings › Extensions › Install
  from file, or use the **full** installer (`Ledge-Setup-<version>-full.exe`), which brings every extension.
- Installing a newer version of an extension replaces the old one and keeps its data. An older version is refused.

The source of every extension, with its README, GUIDE and CHANGELOG, is in the `extensions/` folder of the source;
how to write one is in `extensions/CREATING_EXTENSIONS.md`.

| Extension | Tool | What it does |
|---|---|---|
| Browser companion (`ledge.downloads`) | Downloads | Chrome and Edge downloads live (pause, resume, cancel, retry, open) and Password Wallet logins suggested under sign-in boxes |
| Password Wallet (`ledge.wallet`) | Wallet | Encrypted password store with a master password, recovery key, optional security questions, Chrome/Edge CSV import, auto-lock |
| Secure Notes (`ledge.notes`) | Notes | Encrypted notes with pictures and hidden notes, locked by the Password Wallet |

---

## For users

### Install an extension
1. Open **Settings › Extensions**.
2. Click **Install from file** and choose the `.ledgeext` (or `.zip`) file.
3. Read the warning. A third-party extension runs inside Ledge with the same rights as Ledge itself, so install only
   files you trust. Click **Install** to go on.
4. The extension starts at once and its tool appears on the bar. If the bar is a smart bar, the tool is kept on it.

You can also copy an extension folder (the folder with `extension.json` in it) into
`%AppData%\Ledge\extensions\third-party\`. Ledge finds it on the next start, leaves it **off**, and tells you, so
nothing you didn't choose ever runs.

### Turn an extension on or off
Settings › Extensions › the switch next to the extension. Turning it off stops it and takes its tools off the bar.
Its data stays in `%AppData%\Ledge\extension-data\<id>\` and is there again when you turn it back on.

### Change an extension's settings
Settings › Extensions › open **<name> settings** under the extension.

### Uninstall an extension
Settings › Extensions › **Uninstall** (the bin button). Ledge stops the extension and deletes its folder. Its data
folder is kept, so reinstalling brings your data back. Delete `%AppData%\Ledge\extension-data\<id>\` yourself to
remove it for good (for the Wallet that means the encrypted wallet and its backups).

The extensions that come with Ledge can be uninstalled the same way. **Restore extensions that came with Ledge** on the same page
puts them back.

### Browser companion: connect Chrome or Edge
The Downloads tool and the password suggestions need the **Ledge Companion** browser extension:
1. Open the Downloads tool on the bar, then **Browser setup › Connect Ledge to Chrome and Edge**. This registers Ledge with Chrome and
   Edge for your Windows user (no admin rights needed).
2. Click **Show browser extension folder**.
3. In the browser, open `chrome://extensions` (Chrome) or `edge://extensions` (Edge), switch on **Developer mode**,
   click **Load unpacked** and pick that folder.
4. The Downloads tool shows "Connected to Chrome" (or Edge) within a few seconds.
5. With the Password Wallet unlocked, click a sign-in box on a site you have a login for: your logins for that site
   are listed under it. Pick one to fill the user name and password. After you sign in with a new password the
   browser offers to save it to the wallet. Both can be turned off in Settings › Browser companion.

To disconnect a browser, remove the Ledge Companion extension from it (`chrome://extensions` or `edge://extensions`).

### Password Wallet and Secure Notes
* The first time you open the Wallet you choose a master password (at least 10 characters, not a common one) and are
  shown a **recovery key** once. Write it down: with it you can get in if you forget the master password.
* Security questions (optional, Settings › Password Wallet): 3 questions, 2 from a list and 1 of your own. Choose
  whether all 3, any 2 or any 1 right answer is enough, and a waiting period of 3 to 48 hours. If you forget the master
  password, answer them on the unlock screen; right answers start the waiting period, and when it's over you answer
  again. The wallet then opens and shows your master password.
* Import: in Chrome open Settings › Autofill and passwords › Google Password Manager › Settings › Export passwords;
  in Edge open Settings › Profiles › Passwords › ⋯ › Export passwords. Then choose **Import** in the Wallet and pick
  the file. The Wallet offers to overwrite and
  delete the CSV afterwards, because it holds every password in plain text.
* Copied passwords are kept out of clipboard history and the cloud clipboard and are cleared after 30 seconds.
* The Wallet locks after 5 idle minutes, when Windows locks or sleeps, and when you click Lock.
* Secure Notes uses the Wallet's lock: turn the Wallet on and unlock it to read notes. Hidden notes need the master
  password again each time you show them.

---

## For developers

An extension is a .NET 8 class library that references `Ledge.Sdk.dll`, plus an `extension.json`, zipped into a
`.ledgeext` file. The sample in `extensions/samples/Tally` is a complete working example.

### 1. Project
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <EnableDynamicLoading>true</EnableDynamicLoading>
  </PropertyGroup>
  <ItemGroup>
    <!-- Ledge provides these at run time: compile against them but don't ship them -->
    <Reference Include="Ledge.Sdk" HintPath="path\to\Ledge.Sdk.dll" Private="false" />
    <PackageReference Include="Avalonia" Version="11.3.23" ExcludeAssets="runtime" PrivateAssets="all" />
    <PackageReference Include="Material.Icons.Avalonia" Version="2.4.1" ExcludeAssets="runtime" PrivateAssets="all" />
  </ItemGroup>
</Project>
```
Inside the Ledge source tree, put the project under `extensions/` and the shared `Directory.Build.props` and
`Directory.Build.targets` do all of this, and pack the `.ledgeext` after every build (set `<ExtensionId>`).

Ledge shares its own copies of Ledge.Sdk, Avalonia, Material.Icons, SkiaSharp and the .NET libraries with every
extension. Anything else your extension uses (other NuGet packages) goes in the package next to your DLL.

### 2. extension.json
```json
{
  "id": "sample.tally",
  "name": "Tally counter",
  "version": "1.0.0",
  "publisher": "Ledge samples",
  "description": "Counts things with one click.",
  "assembly": "Sample.Tally.dll",
  "entry": "Sample.Tally.TallyExtension",
  "sdk": "1.0",
  "tools": [ { "id": "tally", "title": "Tally", "icon": "Counter" } ],
  "permissions": []
}
```
* `id`: lower case `publisher.name`. It names the install and data folders.
* `tools`: up to 10. Ledge uses them to place the tools on the bar before the extension starts. `icon` is a
  [Material Design icon](https://pictogrammers.com/library/mdi/) name in PascalCase.
  Optional per tool: `iconColor`, `icon3d`, `iconFlat` for the Colourful, 3D and Flat icon styles (below).

#### Tool icons (optional)

People choose how tool icons look in **Settings › Appearance › Tool icons**: Normal, Colourful, 3D or Flat (Ledge 3.0.0_UI1).
Your `icon` (the Material name) is always required: it is the Normal icon, and Ledge falls back to it whenever your
extension has nothing for the chosen style. Everything below is optional.

```json
"tools": [
  {
    "id": "tally", "title": "Tally", "icon": "Counter",
    "iconColor": "#8764B8",
    "icon3d": "icons/tally-3d.png",
    "iconFlat": "icons/tally-flat.png"
  }
]
```

| Style | Field | Rules |
|---|---|---|
| Colourful | `iconColor` | `#RRGGBB`. Ledge draws your normal icon in this colour on a soft tile of the same colour, lighter in dark mode. Pick a mid-tone colour that reads on white and on dark grey (not pure black, white or neon). |
| 3D | `icon3d` | A picture inside your package. |
| Flat | `iconFlat` | A picture inside your package. |

**Picture rules (3D and Flat)**

- PNG with a transparent background, square.
- 64 × 64 px recommended (sharp up to 200 % display scaling). Accepted: 32 to 256 px. At most 200 KB.
- The subject fills the square with about 2 px of empty edge. No drop shadow outside the square, no text.
- The path is relative to the package root and must stay inside it (`icons/x.png`, not `../x.png` or `C:\...`).
- Shown at the bar's icon size (14 to 30 px, depending on the bar thickness) and in panels and Settings at 18 to 20 px.
- Ledge checks every picture. One that breaks a rule is not shown: the normal icon is used and the reason is written
  to Ledge's log (`ledge.log`, "icon … not used").

**Putting the pictures in your package.** Add them to your project as extension content:

```xml
<ItemGroup>
  <ExtensionContent Include="icons/*.png" PackagePath="icons/%(Filename)%(Extension)" />
</ItemGroup>
```

**Where to get pictures.** Draw your own, or use a set whose licence allows it. Ledge's own tools use
[Microsoft Fluent Emoji](https://github.com/microsoft/fluentui-emoji) (MIT): the "3D" folder for 3D and the "Color"
folder (SVG, export to 64 px PNG) for Flat. Keep the licence notice with your extension. The sample extension
`extensions/samples/Tally` shows all three.

* `permissions`: shown to the user before installing: `clipboard`, `network`, `files`, `browser`, `secrets`.
* `sdk`: the Ledge.Sdk version you built against. Ledge refuses packages that need a newer SDK.

#### Your data: Sync data, export and backups

Ledge 3.0 gives every extension a **Sync data** switch (Settings › Extensions, and the extension's own page under
Third-party). On: the extension's data goes into exports and backups (backup file and Google Drive). Off: it stays only
on this PC, and a restore keeps this PC's copy. The export page (Settings › Backup & sync) lists every extension, whether
it is on or off, whether its data is included, and its size.

What counts as your data: everything you save with `ctx.SaveData(...)`, which is your own folder
`extension-data/<your id>/`. There is nothing extra to do for it to be exported. Optional:

```json
"data": { "sync": true, "description": "Your projects and tasks" }
```

- `sync`: where the switch starts. Use `false` for caches or big files that can be made again. The person can always change it.
- `description`: a few words shown in the export list.

```csharp
if (!ctx.SyncData) { /* for example keep a shorter history */ }
ctx.SyncDataChanged += on => { /* the person turned it on or off */ };
```

Rules:
- Keep all of your data in your own folder (`SaveData`, or files under `ctx.DataFolder`), not anywhere else on the PC.
  Only that folder is exported and restored.
- Never put passwords, tokens or keys in `SaveData` as plain text. Protect them with the Password Wallet's vault
  (`ctx.GetService<ISecretVault>()`): what it protects stays encrypted inside every export.
- Write data so an older copy can be loaded (a restore can bring back last week's file): add new fields with defaults,
  don't rename old ones.

#### Refresh

Every tool panel has a **Refresh** button in its header (pop-up and side panel), and a side-panel tab is built again
each time it comes to the front. Both call your `CreatePanel()` again. So build the panel from your current data each time
`CreatePanel()` is called, and don't keep a panel object between calls. If your data changes while the panel is open,
update it yourself (subscribe in `AttachedToVisualTree`, unsubscribe in `DetachedFromVisualTree`), so the person rarely
needs the button.

### 3. Code
```csharp
public sealed class TallyExtension : ILedgeExtension
{
    IExtensionContext _ctx = null!;
    internal TallyData Data = new();

    public void Start(IExtensionContext context)
    {
        _ctx = context;
        Data = _ctx.LoadData<TallyData>("tally");   // extension-data\sample.tally\tally.json
        _ctx.AddTool(new TallyTool(this));
        _ctx.AddSettingsPage(() => new TextBlock { Text = "Settings go here" });
    }

    public void Stop() => _ctx.SaveData("tally", Data);
}

sealed class TallyTool : ExtensionTool
{
    readonly TallyExtension _x;
    public TallyTool(TallyExtension x) { _x = x; }
    public override string Id => "tally";
    public override string Title => "Tally";
    public override string Icon => "Counter";
    public override string? BarText => _x.Data.Count.ToString();
    public override Control CreatePanel() => new Button { Content = "+1" };
}
```
`IExtensionContext` also gives you: toasts, logging, file pickers that keep the panel open, opening links, a once a
second `Tick`, idle time and session-lock events, DPAPI protection for tokens (`ProtectForUser`), secret-safe
copying (`CopySecretAsync`), hiding a window from screen capture, native messaging with a Chrome/Edge extension
(`OpenBrowserChannel`) and services shared between extensions (`ProvideService` / `GetService`, e.g. the Wallet's
`ISecretVault`). See the XML comments in `Ledge.Sdk` (Contract.cs).

Rules:
* Everything runs on the UI thread. Do slow work with `Task.Run` and come back with `Dispatcher.UIThread.Post`.
* Never write secrets to the log, to plain JSON or to temporary files. Use `ProtectForUser`, or `ISecretVault` for
  data that should be locked with the Wallet.
* An exception in `Start` turns the extension off with a message to the user; it does not stop Ledge.

### 4. Package
Zip the DLL (plus any extra DLLs and files) and `extension.json`, with `extension.json` at the root of the zip, and
rename it to `<id>.ledgeext`. In the Ledge tree, `dotnet build` does it for you.

Ledge refuses a package that: is over 200 MB, has more than 5,000 files, has a file path that leaves the folder,
has no valid `extension.json`, or is missing the DLL it names.

### 5. Test
Install the `.ledgeext` from Settings › Extensions, or build into
`%AppData%\Ledge\extensions\third-party\<id>\` and restart Ledge (then turn it on). Ledge's log is
`%AppData%\Ledge\ledge.log`; `IExtensionContext.Log` writes there with your extension's id.

### Folders
| Path under `%AppData%\Ledge\` | What |
|---|---|
| `extensions\ledge\<id>\` | Extensions that come with Ledge (unpacked from the `extensions` folder next to Ledge.exe; updated when Ledge is) |
| `extensions\third-party\<id>\` | Extensions you install |
| `extensions\extensions.json` | Which extensions are on or off |
| `extension-data\<id>\` | Each extension's own data, kept across updates and uninstalls |
