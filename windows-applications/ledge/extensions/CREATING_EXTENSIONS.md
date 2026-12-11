# Creating a Ledge extension

This guide is for anyone who wants to make a tool for Ledge. It covers the files needed and what goes in each.
Start from `template/`, which is a complete extension that builds and installs.

## 1. What an extension is

An extension is **one zip file**. Ledge accepts it named `<id>.ledgeext` (double-clicking it opens Ledge) or `<id>.zip`.
Inside the zip:

```
extension.json        required: the manifest (see 3)
MyName.MyTool.dll     required: your compiled code (the file named in "assembly")
Other.dll             optional: other libraries your code uses (not Ledge, Avalonia or .NET; Ledge has those)
assets/…              optional: pictures, sounds, data files your tool reads
README.md             recommended: what it does and how to use it
```

- `extension.json` must sit at the root of the zip, or inside a single top folder. Zipping a folder works too.
- Ledge refuses a package if any of these are true:
  - it is over 200 MB
  - it has more than 5,000 files
  - a file path inside it leaves the folder
  - `extension.json` is missing or invalid
  - the DLL that `extension.json` names is missing

## 2. Two kinds of extensions

| Kind | Built against | Use it for |
|---|---|---|
| `sdk` (default) | `Ledge.Sdk.dll`, the public, stable API | Anything new: your own tools, third-party tools |
| `tool` | Ledge itself (`Ledge.dll`) | Ledge's own tools (`pre-installed/`, `optional/`). These may use Ledge's internal helpers, so they must be rebuilt with every Ledge version. |

Write `sdk` extensions unless you are working on Ledge itself.

## 3. extension.json

```json
{
  "id": "myname.mytool",
  "name": "My tool",
  "version": "1.0.0",
  "publisher": "Your name",
  "description": "What your tool does, in one sentence.",
  "assembly": "MyName.MyTool.dll",
  "entry": "MyName.MyTool.MyExtension",
  "sdk": "1.0",
  "tools": [ { "id": "mytool", "title": "My tool", "icon": "PuzzleOutline" } ],
  "permissions": [],
  "homepage": ""
}
```

| Field | Required | Meaning |
|---|---|---|
| `id` | yes | Lower case `publisher.name` (letters, digits, `.`, `-`). It names the install folder and the data folder. Never change it after release, because a different id is a different extension. |
| `name` | yes | Shown in Settings › Extensions. |
| `version` | yes | `major.minor.patch`. Raise it with every release. Ledge installs a higher version over a lower one and keeps the data. It refuses to replace a newer version with an older one. |
| `publisher`, `description`, `homepage` | no | Shown to the user. |
| `assembly` | yes | Your DLL, relative to the package root. |
| `entry` | `sdk` kind | Full name of your class that implements `ILedgeExtension`. |
| `sdk` | yes | The Ledge.Sdk version you built against (`"1.0"`). Ledge refuses packages that need a newer SDK. |
| `tools` | yes | Up to 10 tools: `id` (lower case), `title`, `icon`. The icon is a [Material Design icon](https://pictogrammers.com/library/mdi/) name in PascalCase, for example `TimerOutline`. Ledge places them on the bar before the extension starts. |
| `tools[].iconColor`, `icon3d`, `iconFlat` | no | Icons for the Colourful, 3D and Flat icon styles. See [Tool icons](#tool-icons). |
| `permissions` | no | Shown before installing: `clipboard`, `network`, `files`, `browser`, `secrets`. |
| `kind`, `sills`, `preinstalled` | `tool` kind only | For Ledge's own tools: `"kind": "tool"`, the tool classes in `sills`, and whether the normal installer has it. |

## 4. The project

Inside the Ledge source tree, put your folder under `extensions/` and keep the shared `Directory.Build.props` /
`Directory.Build.targets`. Your `.csproj` then only needs:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <AssemblyName>MyName.MyTool</AssemblyName>
    <RootNamespace>MyName.MyTool</RootNamespace>
    <ExtensionId>myname.mytool</ExtensionId>
  </PropertyGroup>
</Project>
```

`dotnet build` compiles your code and packs `extensions/packages/net8.0/<id>.ledgeext`. The template writes to its own
`out/` folder instead.

Outside the Ledge tree, use a normal .NET 8 class library:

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

To make the package yourself, zip the DLL and `extension.json` and name the zip `<id>.ledgeext`.

## 5. The code

```csharp
public sealed class MyExtension : ILedgeExtension
{
    IExtensionContext _ctx = null!;
    internal MyData Data = new();

    public void Start(IExtensionContext context)
    {
        _ctx = context;
        Data = _ctx.LoadData<MyData>("mytool");       // %AppData%\Ledge\extension-data\myname.mytool\mytool.json
        _ctx.AddTool(new MyTool(this));
        _ctx.AddSettingsPage(() => new TextBlock { Text = "Settings go here" });
    }

    public void Stop() => _ctx.SaveData("mytool", Data);
}

sealed class MyTool : ExtensionTool
{
    readonly MyExtension _x;
    public MyTool(MyExtension x) { _x = x; }
    public override string Id => "mytool";            // the same id as in extension.json
    public override string Title => "My tool";
    public override string Icon => "PuzzleOutline";
    public override string? BarText => _x.Data.Count.ToString();
    public override Control CreatePanel() => new Button { Content = "+1" };
}
```

`IExtensionContext` gives you:
- toasts and logging
- file pickers that keep the panel open
- opening links
- a once-a-second `Tick`
- idle time and session-lock events
- DPAPI protection for tokens (`ProtectForUser`)
- secret-safe copying (`CopySecretAsync`)
- hiding a window from screen capture
- native messaging with a Chrome/Edge extension (`OpenBrowserChannel`)
- services shared between extensions (`ProvideService` / `GetService`, e.g. the Wallet's `ISecretVault`)

The XML comments in `src/Ledge.Sdk/Contract.cs` describe each one.

Rules:
- Everything runs on the UI thread. Do slow work with `Task.Run` and come back with `Dispatcher.UIThread.Post`.
- Never write secrets to the log, to plain JSON or to temporary files. Use `ProtectForUser`, or `ISecretVault`.
- If `Start` throws, Ledge turns the extension off and tells the user; Ledge itself keeps running.
- Keep your data in `LoadData`/`SaveData` (the extension's data folder), so it survives updates and reinstalls.

## 6. Versions and updates

- Raise `version` for every release and add a line to your `CHANGELOG.md`.
- Installing a newer package replaces the extension's files and keeps its data folder, so users lose nothing.
- If your data format changes, read the old format in `Start` and convert it. Don't delete the user's data.
- An older package is refused over a newer one.

## 7. Test

1. Build, then Ledge › Settings › Extensions › **Install from file**.
2. Check the tool on the bar, its panel, its settings page, turning it off and on, and uninstalling.
3. Install a higher version over it and check that your data is still there.
4. Ledge's log is `%AppData%\Ledge\ledge.log`. `IExtensionContext.Log` writes there with your extension's id.

## 8. Folders on the user's PC

| Path under `%AppData%\Ledge\` | What |
|---|---|
| `extensions\ledge\<id>\` | Extensions that came with Ledge (unpacked from the `extensions` folder next to Ledge.exe) |
| `extensions\third-party\<id>\` | Extensions the user installed |
| `extensions\extensions.json` | Which extensions are on or off |
| `extension-data\<id>\` | Each extension's data, kept across updates and uninstalls |

## 9. Folder layout for a published extension (as in this repository)

```
my-tool/
  extension.json
  src/                  code
  MyName.MyTool.csproj
  README.md             what it is, install, permissions, data
  GUIDE.md              step-by-step use
  CHANGELOG.md          one section per version
  package/<id>.ledgeext the ready package
```

## Tool icons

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

## Your data: Sync data, export and backups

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

## Refresh

Every tool panel has a **Refresh** button in its header (pop-up and side panel), and a side-panel tab is built again
each time it comes to the front. Both call your `CreatePanel()` again. So build the panel from your current data each time
`CreatePanel()` is called, and don't keep a panel object between calls. If your data changes while the panel is open,
update it yourself (subscribe in `AttachedToVisualTree`, unsubscribe in `DetachedFromVisualTree`), so the person rarely
needs the button.

## Safety

Extensions run inside Ledge with the same rights as Ledge. .NET has no sandbox for code loaded into the same process.
Ledge warns before installing a third-party extension. Only install extensions from people you trust.

## Actions (Ledge 3.0)

A tool can offer named actions that other tools and the Chrome/Edge companion can run, for example `link.clean` or
`reminder.add`. Ids are `area.verb`, lower case.

```csharp
var bus = context.GetService<IActionBus>()!;
bus.Register(new LedgeAction("tally.add", "Add to Tally", Accepts: "text"),
    async input => { Add(input.Text); return ActionResult.Done("Added."); });
var r = await bus.RunAsync("link.clean", new ActionInput { Url = "https://example.com/?utm_source=x" }); // never throws
```

Your actions are removed when your extension stops or is turned off. Actions run on the UI thread. An unknown id gives
a failed result. Ledge's own actions exist only while their tool is on: `clipboard.add`, `link.clean`, `link.shorten`,
`reminder.add`, `launcher.add-group` (Extra `group`, and `urls` one per line).
