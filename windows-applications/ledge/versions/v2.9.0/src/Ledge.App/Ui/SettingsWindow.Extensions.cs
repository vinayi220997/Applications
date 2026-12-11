using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Ledge.App.Extensions;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>Settings › Extensions: what's installed, on/off, install from a file, uninstall, each extension's own settings.</summary>
public sealed partial class SettingsWindow
{
    Control ExtensionsPage()
    {
        var list = U.Col(6);
        var status = U.Caption("");
        AutomationProperties.SetName(status, "Extensions status");

        void Render()
        {
            list.Children.Clear();
            foreach (var group in ExtensionManager.All.GroupBy(e => e.Origin).OrderBy(g => g.Key))
            {
                list.Children.Add(Header(group.Key == ExtensionOrigin.BuiltIn ? "Come with Ledge" : "Third-party"));
                foreach (var e in group.OrderBy(x => x.Manifest.Name))
                {
                    var ext = e;
                    var sw = new ToggleSwitch { IsChecked = e.Enabled, OnContent = "On", OffContent = "Off", MinWidth = 0 };
                    AutomationProperties.SetName(sw, "Extension on " + e.Manifest.Name);
                    sw.IsCheckedChanged += (_, _) => U.Safe(() =>
                    {
                        if (sw.IsChecked == e.Enabled) return;
                        try { ExtensionManager.SetEnabled(ext, sw.IsChecked == true); }
                        catch (Exception ex) { sw.IsChecked = false; status.Text = ex.Message; }
                        Render();
                    });
                    var folder = U.IconButton(MaterialIconKind.FolderOutline, "Open folder of " + e.Manifest.Name, () => AppHost.Platform.Open(ext.Folder), 16);
                    var remove = U.IconButton(MaterialIconKind.DeleteOutline, "Uninstall " + e.Manifest.Name, () => _ = UninstallAsync(ext), 16);
                    var info = new List<string>();
                    if (e.Manifest.Description.Length > 0) info.Add(e.Manifest.Description);
                    info.Add((e.Manifest.Publisher.Length > 0 ? "By " + e.Manifest.Publisher + " · " : "") + "Version " + e.Manifest.Version
                        + (e.Manifest.Tools.Count > 0 ? " · Adds " + string.Join(", ", e.Manifest.Tools.Select(t => t.Title)) : ""));
                    if (e.Manifest.Permissions.Count > 0) info.Add("Uses: " + string.Join(", ", e.Manifest.Permissions.Select(PermissionText)));
                    if (e.Error != null) info.Add("⚠ " + e.Error);
                    else if (e.NewlyFound) info.Add("Found in the third-party folder. It stays off until you turn it on.");
                    else if (e.Enabled && !e.Running) info.Add("Not running.");
                    var card = Card(MaterialIconKind.PuzzleOutline, e.Manifest.Name, string.Join("\n", info), U.Row(4, sw, folder, remove));
                    list.Children.Add(card);
                    if (e.Running && e.SettingsPages.Count > 0)
                    {
                        var body = U.Col(6);
                        foreach (var page in e.SettingsPages)
                        {
                            try { body.Children.Add(page()); }
                            catch (Exception ex) { body.Children.Add(U.Caption("This settings page failed to open: " + ex.Message)); }
                        }
                        var exp = new Expander { Header = e.Manifest.Name + " settings", Content = body, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 0, 6) };
                        AutomationProperties.SetName(exp, e.Manifest.Name + " settings");
                        list.Children.Add(exp);
                    }
                }
            }
            if (ExtensionManager.All.Count == 0) list.Children.Add(U.Caption("No extensions are installed."));
        }

        async Task UninstallAsync(InstalledExtension e)
        {
            var dataText = Directory.Exists(ExtensionCatalog.DataFolderFor(e.Id)) ? "\n\nIts saved data (for example a wallet or notes) is kept, so reinstalling brings it back. Delete it from the extension's data folder if you no longer need it." : "";
            if (!await Dialogs.ConfirmAsync(this, $"Uninstall {e.Manifest.Name}?", $"Its tools leave the bar and its files are removed.{dataText}" + (e.Origin == ExtensionOrigin.BuiltIn ? "\n\nIt came with Ledge: \"Restore extensions that came with Ledge\" puts it back." : ""), "Uninstall", danger: true)) return;
            try { ExtensionManager.Uninstall(e, removeData: false); status.Text = e.Manifest.Name + " was uninstalled."; }
            catch (Exception ex) { status.Text = "Couldn't uninstall: " + ex.Message; }
            Render();
        }

        async Task InstallAsync()
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Install a Ledge extension", AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("Ledge extension") { Patterns = new[] { "*" + ExtensionCatalog.PackageExtension } } },
            });
            if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
            await InstallFileAsync(path);
        }

        async Task InstallFileAsync(string path)
        {
            try
            {
                var m = ExtensionCatalog.ReadPackage(path);
                var existing = ExtensionManager.All.FirstOrDefault(x => x.Id == m.Id);
                var perms = m.Permissions.Count > 0 ? "\n\nIt says it uses: " + string.Join(", ", m.Permissions.Select(PermissionText)) + "." : "";
                var what = existing != null ? $"This replaces version {existing.Manifest.Version} with {m.Version}." : $"Version {m.Version}" + (m.Publisher.Length > 0 ? " by " + m.Publisher : "") + ".";
                var ok = await Dialogs.ConfirmAsync(this, $"Install {m.Name}?",
                    what + perms + "\n\nExtensions are programs: they run inside Ledge with the same access to your files and accounts as Ledge itself. Ledge can't check what an extension does. Only install extensions from people you trust.",
                    existing != null ? "Update" : "Install");
                if (!ok) return;
                var e = ExtensionManager.Install(path);
                status.Text = e.Error == null ? $"{e.Manifest.Name} {e.Manifest.Version} is installed and on." : $"{e.Manifest.Name} was installed but {e.Error}";
            }
            catch (Exception ex) { status.Text = "Not installed: " + ex.Message; }
            Render();
        }
        _installFile = InstallFileAsync;

        Render();
        var install = U.BtnAsync("Install from file…", InstallAsync, MaterialIconKind.PackageVariantPlus, accent: true);
        AutomationProperties.SetName(install, "Install extension from file");
        var openRoot = U.Btn("Open extensions folder", () => AppHost.Platform.Open(ExtensionCatalog.Root), MaterialIconKind.FolderOutline);
        var guide = U.Btn("Developer guide", () => AppHost.Platform.Open(ExtensionDocs.GuidePath()), MaterialIconKind.BookOpenPageVariantOutline);
        var restore = U.Btn("Restore extensions that came with Ledge", () => { ExtensionManager.RestoreBuiltIns(); Render(); }, MaterialIconKind.Restore);
        AutomationProperties.SetName(restore, "Restore built-in extensions");
        return U.Col(6,
            U.Caption("Extensions add tools to Ledge without updating Ledge itself. Ledge's own extensions live in " + ExtensionCatalog.BuiltInFolder +
                      " and the ones you add in " + ExtensionCatalog.ThirdPartyFolder + ". A folder copied there by hand shows up here, turned off, the next time Ledge starts."),
            U.Wrap(install, openRoot, guide, restore).Also(w => { foreach (var c in w.Children) c.Margin = new Thickness(0, 0, 8, 8); }),
            status, list);
    }

    Func<string, Task>? _installFile;
    /// <summary>Installs a package as the "Install from file" button would, after the same question (for tests).</summary>
    public Task InstallExtensionFileAsync(string path) => _installFile?.Invoke(path) ?? Task.CompletedTask;

    static string PermissionText(string p) => p switch
    {
        "clipboard" => "the clipboard", "network" => "the internet", "files" => "your files", "browser" => "your web browsers",
        "secrets" => "passwords or other secrets", "screen" => "what's on screen", _ => p,
    };
}

/// <summary>The extension developer guide, written out next to the extensions so it can be opened.</summary>
public static class ExtensionDocs
{
    public static string GuidePath()
    {
        var path = Path.Combine(ExtensionCatalog.Root, "DEVELOPER-GUIDE.md");
        try
        {
            using var s = typeof(ExtensionDocs).Assembly.GetManifestResourceStream("docs:EXTENSIONS.md");
            if (s != null) { Directory.CreateDirectory(ExtensionCatalog.Root); using var f = File.Create(path); s.CopyTo(f); }
        }
        catch (Exception ex) { Log.Error("extension guide", ex); }
        return path;
    }
}
