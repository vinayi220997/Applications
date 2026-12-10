using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ledge.App.Platform;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>
/// Ledge's own window for a Launcher item that can't be opened (2.9.0_UI1): what is missing and where it was looked for,
/// the likely reason, and what to do: find it again, search for it (Microsoft Store or the web) to reinstall, change how
/// it opens, or take it out of the group.
/// </summary>
public sealed class MissingItemWindow : Window
{
    /// <summary>The window that is open now (one at a time; read by the self-test).</summary>
    public static MissingItemWindow? Current { get; private set; }

    readonly LaunchItem _item;
    readonly LaunchGroup? _group;
    readonly MissingItem _info;
    readonly StackPanel _settings = new() { Spacing = 8, IsVisible = false };

    public LaunchItem Item => _item;
    public MissingItem Info => _info;

    public static void Show(LaunchItem item, MissingItem info)
    {
        Current?.Close();
        var group = AppHost.Launcher.Groups.FirstOrDefault(g => g.Items.Contains(item));
        var w = new MissingItemWindow(item, group, info);
        Current = w;
        w.Closed += (_, _) => { if (Current == w) Current = null; };
        w.Show();
        w.Activate();
    }

    MissingItemWindow(LaunchItem item, LaunchGroup? group, MissingItem info)
    {
        _item = item; _group = group; _info = info;
        Title = info.Headline;
        Width = 480; SizeToContent = SizeToContent.Height; MaxHeight = 760;
        CanResize = false; Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        this.Res(BackgroundProperty, "LedgeBg");
        AutomationProperties.SetName(this, "Can't open " + item.Name);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Content = new ScrollViewer { Content = new Border { Padding = new Thickness(22, 20), Child = Body() }, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        if (Motion.Enabled) Opened += (_, _) => Motion.In((Control)((ScrollViewer)Content!).Content!, 0, 10);
    }

    Control Body()
    {
        var col = new StackPanel { Spacing = 14 };

        // ---- header: warning tile, headline, kind and group
        var icon = U.Icon(MaterialIconKind.AlertOutline, 24, filled: true).Res(Material.Icons.Avalonia.MaterialIcon.ForegroundProperty, "LedgeWarning");
        icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center;
        var tile = new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(14), Child = icon, VerticalAlignment = VerticalAlignment.Top };
        tile.Background = new SolidColorBrush(Win11.Brush("LedgeWarning") is ISolidColorBrush w ? Color.FromArgb(0x26, w.Color.R, w.Color.G, w.Color.B) : Color.FromArgb(0x26, 0xCA, 0x8A, 0x04));
        var kind = _item.Kind switch { LaunchKind.App => "App", LaunchKind.Folder => "Folder", LaunchKind.File => "File", LaunchKind.Url => "Link", _ => "Item" };
        var titles = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = _info.Headline, FontSize = Ty.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        titles.Children.Add(Kit.Secondary(_group != null ? $"{kind} in the App Group “{_group.Name}”" : kind));
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 14 };
        head.Children.Add(tile); Grid.SetColumn(titles, 1); head.Children.Add(titles);
        col.Children.Add(head);

        // ---- what and why
        var path = new SelectableTextBlock { Text = _info.LookedFor, FontFamily = new FontFamily("Cascadia Mono, Consolas, Menlo, monospace"), FontSize = Ty.Caption, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetName(path, "Looked for");
        var reason = Kit.Body(_info.Reason);
        AutomationProperties.SetName(reason, "Likely reason");
        col.Children.Add(Kit.Group(new StackPanel
        {
            Spacing = 10,
            Children = { new StackPanel { Spacing = 3, Children = { Kit.Secondary("Looked for"), path } }, Kit.Divider(), new StackPanel { Spacing = 3, Children = { Kit.Secondary("Likely reason"), reason } } },
        }, new Thickness(14, 12)));

        // ---- something similar in the same folder
        foreach (var near in _info.Nearby)
        {
            var use = Kit.Tonal("Use this", () => Relink(near), MaterialIconKind.LinkVariant);
            AutomationProperties.SetName(use, "Use " + Path.GetFileName(near));
            col.Children.Add(Kit.Group(Kit.Row(MaterialIconKind.FileFindOutline, "Found something similar", near, use), new Thickness(12, 8)));
        }

        // ---- actions
        col.Children.Add(Kit.Label("What you can do"));
        var actions = new StackPanel { Spacing = 6 };
        var folder = _item.Kind == LaunchKind.Folder;
        actions.Children.Add(Action(MaterialIconKind.FolderSearchOutline, "Find it again", folder ? "Pick the folder where it is now" : "Pick where it is now; the group keeps it in its place", "Find it again", () => _ = FindAgainAsync()));
        if (_item.Kind == LaunchKind.App)
        {
            var q = Uri.EscapeDataString(_item.Name);
            var store = Kit.Tonal("Microsoft Store", () => Open("ms-windows-store://search/?query=" + q), MaterialIconKind.ShoppingOutline);
            AutomationProperties.SetName(store, "Search Microsoft Store");
            var web = Kit.Tonal("Web", () => Open("https://www.bing.com/search?q=" + Uri.EscapeDataString("download " + _item.Name)), MaterialIconKind.Web);
            AutomationProperties.SetName(web, "Search the web");
            var both = U.Row(6, store, web);
            actions.Children.Add(Kit.Group(Kit.Row(MaterialIconKind.Magnify, "Search for the app", "To install it again, then use Find it again", both), new Thickness(12, 8)));
        }
        else
            actions.Children.Add(Action(MaterialIconKind.Magnify, "Search this PC", "Look for it by name in Windows search", "Search this PC", () => Open("search-ms:query=" + Uri.EscapeDataString(_item.Name))));
        actions.Children.Add(Action(MaterialIconKind.TuneVariant, "Change launch settings", "The path, the start options and the name", "Change launch settings", () => { _settings.IsVisible = !_settings.IsVisible; if (_settings.IsVisible && Motion.Enabled) Motion.In(_settings, 0, 6); }));
        _settings.Children.Add(Settings());
        actions.Children.Add(_settings);
        if (_group != null)
            actions.Children.Add(Action(MaterialIconKind.DeleteOutline, $"Remove from {_group.Name}", "Take it out of this group", "Remove from group", Remove, danger: true));
        col.Children.Add(actions);

        // ---- footer
        var tryAgain = Kit.Tonal("Try again", () => { if (LaunchHealth.Check(_item) == null) { Close(); LauncherSill.Launch(_item); } else Toast.Show("Still missing.", true); }, MaterialIconKind.Refresh);
        AutomationProperties.SetName(tryAgain, "Try again");
        var close = Kit.Primary("Close", Close);
        AutomationProperties.SetName(close, "Close");
        col.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0), Children = { tryAgain, close } });
        return col;
    }

    /// <summary>A whole-width action row: icon tile, title and hint, chevron.</summary>
    static Button Action(MaterialIconKind icon, string title, string hint, string name, Action onClick, bool danger = false)
    {
        var b = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(12, 10) };
        b.Classes.Add("tonal-row");
        b.Res(BackgroundProperty, "LedgeFill");
        var ic = U.Icon(icon, 18);
        if (danger) ic.Res(Material.Icons.Avalonia.MaterialIcon.ForegroundProperty, "LedgeDanger");
        var tile = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Child = ic }.Res(Border.BackgroundProperty, danger ? "LedgeDangerSoft" : "LedgeAccentSoftFill");
        ic.HorizontalAlignment = HorizontalAlignment.Center; ic.VerticalAlignment = VerticalAlignment.Center;
        var texts = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { Kit.Body(title, strong: true), Kit.Secondary(hint) } };
        if (danger) ((TextBlock)texts.Children[0]).Res(TextBlock.ForegroundProperty, "LedgeDanger");
        var chev = U.Icon(MaterialIconKind.ChevronRight, 16); chev.VerticalAlignment = VerticalAlignment.Center; chev.Opacity = 0.5;
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        g.Children.Add(tile); Grid.SetColumn(texts, 1); g.Children.Add(texts); Grid.SetColumn(chev, 2); g.Children.Add(chev);
        b.Content = g;
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => U.Safe(onClick);
        return b;
    }

    Control Settings()
    {
        var name = U.Input("Name"); name.Text = _item.Name;
        AutomationProperties.SetName(name, "Item name");
        var target = U.Input(_item.Kind == LaunchKind.Folder ? "Folder path" : "Path"); target.Text = _item.Target;
        AutomationProperties.SetName(target, "Item path");
        var args = U.Input("Start options (optional)"); args.Text = _item.Arguments;
        AutomationProperties.SetName(args, "Item start options");
        args.IsVisible = _item.Kind == LaunchKind.App;
        var save = Kit.Primary("Save", () =>
        {
            var t = (target.Text ?? "").Trim().Trim('"');
            if (t.Length == 0) return;
            if (t != _item.Target) LaunchHealth.Relink(_item, t);
            if (!string.IsNullOrWhiteSpace(name.Text)) _item.Name = name.Text.Trim();
            _item.Arguments = (args.Text ?? "").Trim();
            Saved("Launch settings saved");
        }, MaterialIconKind.ContentSaveOutline);
        AutomationProperties.SetName(save, "Save launch settings");
        var col = new StackPanel { Spacing = 8, Children = { Labeled("Name", name), Labeled(_item.Kind == LaunchKind.Folder ? "Folder" : "Path", target) } };
        if (args.IsVisible) col.Children.Add(Labeled("Start options", args));
        col.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { save } });
        return Kit.Group(col, new Thickness(14, 12));
    }

    static Control Labeled(string label, Control c) => new StackPanel { Spacing = 4, Children = { Kit.Secondary(label), c } };

    async Task FindAgainAsync()
    {
        string? picked = null;
        if (_item.Kind == LaunchKind.Folder)
        {
            var f = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Where is " + _item.Name + " now?" });
            if (f.Count > 0) picked = f[0].TryGetLocalPath();
        }
        else
        {
            var types = _item.Kind == LaunchKind.App
                ? new[] { new FilePickerFileType("Apps and shortcuts") { Patterns = new[] { "*.exe", "*.lnk", "*.bat", "*.cmd", "*.appref-ms", "*.url" } }, FilePickerFileTypes.All }
                : new[] { FilePickerFileTypes.All };
            var start = await StorageProvider.TryGetFolderFromPathAsync(ExistingParent(_item.Target) ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            var f = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Where is " + _item.Name + " now?", FileTypeFilter = types, SuggestedStartLocation = start });
            if (f.Count > 0) picked = f[0].TryGetLocalPath();
        }
        if (picked != null) Relink(picked);
    }

    static string? ExistingParent(string path)
    {
        try
        {
            var d = Path.GetDirectoryName(path);
            while (!string.IsNullOrEmpty(d) && !Directory.Exists(d)) d = Path.GetDirectoryName(d);
            return string.IsNullOrEmpty(d) ? null : d;
        }
        catch { return null; }
    }

    /// <summary>Points the item at <paramref name="path"/>, saves, and closes (public for the self-test).</summary>
    public void Relink(string path)
    {
        LaunchHealth.Relink(_item, path);
        Saved($"{_item.Name} is linked again");
    }

    void Saved(string message)
    {
        try { AppHost.Launcher.Save(); } catch (Exception ex) { Toast.Show("Not saved: " + ex.Message, true); return; }
        Close();
        Toast.Show(message);
    }

    void Remove()
    {
        if (_group == null) return;
        AppHost.Launcher.RemoveItem(_group, _item);
        Close();
        Toast.Show($"Removed {_item.Name} from {_group.Name}");
    }

    static void Open(string target)
    {
        try { AppHost.Platform.Open(target); } catch (Exception ex) { Toast.Show("Couldn't open it: " + ex.Message, true); }
    }
}
