using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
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
        // UI1: filter tabs + search, each extension a card with its icon, badges (where it came from, on/off, problems),
        // the switch and actions on the right, and its own settings in an expandable section
        var list = U.Col(8);
        var status = U.Caption("");
        AutomationProperties.SetName(status, "Extensions status");
        var filter = 0;
        var query = "";

        static MaterialIconKind IconOf(InstalledExtension e)
        {
            var name = e.Manifest.Tools.FirstOrDefault()?.Icon;
            if (name != null && Enum.TryParse<MaterialIconKind>(name, out var k)) return k;
            var sill = e.NativeSills.FirstOrDefault();
            return sill?.Icon ?? MaterialIconKind.PuzzleOutline;
        }

        void Render()
        {
            list.Children.Clear();
            var all = ExtensionManager.All.ToList();
            var shown = all.Where(e => filter switch
            {
                1 => e.Enabled,
                2 => !e.Enabled,
                3 => e.Origin != ExtensionOrigin.BuiltIn,
                _ => true,
            }).Where(e => query.Length == 0 || e.Manifest.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || e.Manifest.Description.Contains(query, StringComparison.OrdinalIgnoreCase))
              .OrderBy(e => e.Origin).ThenBy(e => e.Manifest.Name).ToList();
            foreach (var group in shown.GroupBy(e => e.Origin))
            {
                list.Children.Add(Header(group.Key == ExtensionOrigin.BuiltIn ? "Come with Ledge" : "Third-party"));
                foreach (var e in group)
                {
                    var ext = e;
                    var sw = new ToggleSwitch { IsChecked = e.Enabled, OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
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
                    _collect?.Add(new SettingsSearchEntry(_collectPage.Id, _collectPage.Title, e.Manifest.Name, e.Manifest.Description, _collectPage.Section));

                    var glyph = U.Icon(IconOf(e), 20).Also(i => { i.HorizontalAlignment = HorizontalAlignment.Center; i.Res(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty, e.Enabled ? "LedgeAccent" : "LedgeText2"); });
                    var icon = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(11), Child = glyph, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 14, 0) }
                        .Res(Border.BackgroundProperty, e.Enabled ? "LedgeAccentSoftFill" : "LedgeFill");
                    var badges = new WrapPanel { ItemSpacing = 6, LineSpacing = 4, Margin = new Thickness(0, 2, 0, 0) };
                    badges.Children.Add(Kit.Badge("v" + e.Manifest.Version));
                    badges.Children.Add(e.Origin != ExtensionOrigin.BuiltIn ? Kit.Badge("Third-party", "warning") : e.Manifest.Preinstalled ? Kit.Badge("Pre-installed", "accent") : Kit.Badge("Optional"));
                    if (e.Error != null) badges.Children.Add(Kit.Badge("Problem", "danger"));
                    else if (e.NewlyFound) badges.Children.Add(Kit.Badge("New, off", "warning"));
                    else if (e.Enabled && !e.Running) badges.Children.Add(Kit.Badge("Not running", "warning"));
                    var title = new TextBlock { Text = e.Manifest.Name, FontSize = Ty.X(14), FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
                    var text = U.Col(3, title, badges);
                    if (e.Manifest.Description.Length > 0) text.Children.Add(U.Caption(e.Manifest.Description));
                    var more = (e.Manifest.Publisher.Length > 0 ? "By " + e.Manifest.Publisher : "")
                               + (e.Manifest.Tools.Count > 0 ? (e.Manifest.Publisher.Length > 0 ? " · " : "") + "Adds " + string.Join(", ", e.Manifest.Tools.Select(t => t.Title)) : "");
                    if (more.Length > 0) text.Children.Add(U.Caption(more));
                    if (e.Manifest.Permissions.Count > 0) text.Children.Add(U.Caption("Uses " + string.Join(", ", e.Manifest.Permissions.Select(PermissionText))));
                    if (e.Error != null) text.Children.Add(new TextBlock { Text = e.Error, FontSize = Ty.Caption, TextWrapping = TextWrapping.Wrap }.Res(TextBlock.ForegroundProperty, "LedgeDanger"));
                    else if (e.NewlyFound) text.Children.Add(U.Caption("Found in the third-party folder. It stays off until you turn it on."));
                    var actions = U.Row(2, folder, remove, sw);
                    actions.VerticalAlignment = VerticalAlignment.Top;
                    var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
                    Grid.SetColumn(text, 1); Grid.SetColumn(actions, 2);
                    text.Margin = new Thickness(0, 0, 10, 0);
                    g.Children.Add(icon); g.Children.Add(text); g.Children.Add(actions);
                    var cardBody = U.Col(8, g, ExtensionSyncUi.Row(e));
                    if (e.Running && e.SettingsPages.Count > 0)
                    {
                        var body = U.Col(6);
                        foreach (var page in e.SettingsPages)
                        {
                            try { body.Children.Add(page()); }
                            catch (Exception ex) { body.Children.Add(U.Caption("This settings page failed to open: " + ex.Message)); }
                        }
                        var exp = new Expander { Header = "Settings", Content = body, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(56, 0, 0, 0) };
                        AutomationProperties.SetName(exp, e.Manifest.Name + " settings");
                        cardBody.Children.Add(exp);
                    }
                    list.Children.Add(new Border { Classes = { "settingscard" }, Child = cardBody, Tag = e.Manifest.Name });
                }
            }
            if (all.Count == 0) list.Children.Add(Kit.Empty(MaterialIconKind.PuzzleOutline, "No extensions are installed", "Install one from a file, or restore the ones that came with Ledge."));
            else if (shown.Count == 0) list.Children.Add(Kit.Empty(MaterialIconKind.Magnify, "Nothing matches", "Try another filter or search."));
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
        var openRoot = U.Btn("Open folder", () => AppHost.Platform.Open(ExtensionCatalog.Root), MaterialIconKind.FolderOutline);
        var guide = U.Btn("Developer guide", () => AppHost.Platform.Open(ExtensionDocs.GuidePath()), MaterialIconKind.BookOpenPageVariantOutline);
        var restore = U.Btn("Restore Ledge's own", () => { ExtensionManager.RestoreBuiltIns(); Render(); }, MaterialIconKind.Restore);
        ToolTip.SetTip(restore, "Restore extensions that came with Ledge");
        AutomationProperties.SetName(restore, "Restore built-in extensions");
        var counts = ExtensionManager.All.Count;
        var tabs = Kit.Segments(new[] { $"All ({counts})", "On", "Off", "Third-party" }, 0, i => { filter = i; Render(); });
        tabs.MinWidth = 340; tabs.HorizontalAlignment = HorizontalAlignment.Left;
        var search = U.Input("Search extensions");
        search.Width = 220;
        search.InnerLeftContent = U.Icon(MaterialIconKind.Magnify, 15).Also(i => { i.Margin = new Thickness(10, 0, 0, 0); i.Opacity = 0.7; });
        AutomationProperties.SetName(search, "Search extensions");
        search.TextChanged += (_, _) => { query = (search.Text ?? "").Trim(); Render(); };
        var toolbar = new DockPanel { Children = { search.Also(x => { DockPanel.SetDock(x, Avalonia.Controls.Dock.Right); x.Margin = new Thickness(10, 0, 0, 0); }), tabs } };
        return U.Col(10,
            U.Caption("Extensions add tools to Ledge without updating Ledge itself. Ledge's own extensions live in " + ExtensionCatalog.BuiltInFolder +
                      " and the ones you add in " + ExtensionCatalog.ThirdPartyFolder + ". A folder copied there by hand shows up here, turned off, the next time Ledge starts."),
            U.Wrap(install, openRoot, guide, restore).Also(w => { foreach (var c in w.Children) c.Margin = new Thickness(0, 0, 4, 4); }),
            toolbar, status, list);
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

/// <summary>3.0: the "Sync data" switch of one extension (exports and backups).</summary>
public static class ExtensionSyncUi
{
    public static Control Row(Extensions.InstalledExtension e)
    {
        var size = ExtensionData.Size(AppPaths.DataDir, e.Id);
        var sw = new ToggleSwitch { IsChecked = e.SyncData, OnContent = "", OffContent = "", MinWidth = 0 };
        AutomationProperties.SetName(sw, "Sync data for " + e.Manifest.Name);
        var cap = U.Caption("");
        void Say() => cap.Text = (sw.IsChecked == true ? "Its data goes into exports and backups" : "Its data stays only on this PC") + (size > 0 ? $" · {Math.Max(1, size / 1024)} KB now" : " · no data yet");
        Say();
        sw.IsCheckedChanged += (_, _) => U.Safe(() => { Extensions.ExtensionManager.SetSyncData(e, sw.IsChecked == true); Say(); });
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(56, 0, 0, 0) };
        var text = U.Col(0, new TextBlock { Text = "Sync data", FontSize = Ty.X(13) }, cap);
        Grid.SetColumn(sw, 1);
        g.Children.Add(text); g.Children.Add(sw);
        return g;
    }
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
