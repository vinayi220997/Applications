using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ledge.App.Platform;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Launcher (App Groups + Tab Groups)
public sealed class LauncherSill : Sill
{
    public override string Id => "launcher";
    public override string Title => "Launcher";
    public override MaterialIconKind Icon => MaterialIconKind.ApplicationOutline;

    /// <summary>A Tab Group the next shown Launcher panel should open for editing (set from the Maximum view's tab menu).</summary>
    public static string? EditTabGroupId { get => ToolHooks.PendingEditTabGroup; set => ToolHooks.PendingEditTabGroup = value; }
    static event Action? EditRequested;
    static LauncherSill()
    {
        ToolHooks.EditTabGroupRequested += _ => EditRequested?.Invoke();
        ToolHooks.OpenGroup = OpenAll;
        ToolHooks.LaunchItem = i => Launch(i);
        ToolHooks.MissingWindow = () => MissingItemWindow.Current;
        ToolHooks.RelinkMissing = path => MissingItemWindow.Current?.Relink(path);
    }
    public static void RequestEditTabGroup(string id) => ToolHooks.RequestEditTabGroup(id);
    public override IEnumerable<Control> ExtraBarButtons(BarWindow bar) => AppHost.Launcher.Groups.Select(g => GroupButton(g, bar)).ToList();

    public static readonly string[] GroupIcons =
    {
        "FolderStarOutline", "BriefcaseOutline", "HomeOutline", "RocketLaunchOutline", "CodeBraces", "PaletteOutline", "SchoolOutline", "ChartBox",
        "ClipboardTextMultipleOutline", "Web", "EmailOutline", "CalendarOutline", "MusicNote", "GamepadVariantOutline", "StarOutline", "FolderTableOutline",
    };

    static MaterialIconKind ItemIcon(LaunchItem i) => i.Kind switch
    {
        LaunchKind.Url => MaterialIconKind.Web, LaunchKind.Folder => MaterialIconKind.FolderOutline, LaunchKind.File => MaterialIconKind.FileOutline,
        LaunchKind.Tool => App.Bar?.Sills.FirstOrDefault(s => s.Id == i.Target)?.Icon ?? MaterialIconKind.Tools,
        _ => MaterialIconKind.Application,
    };

    static readonly Dictionary<string, Avalonia.Media.Imaging.Bitmap?> IconCache = new();

    public static Control ItemVisual(LaunchItem i, double size)
    {
        if (i.Kind is LaunchKind.App or LaunchKind.File)
        {
            if (!IconCache.TryGetValue(i.Target, out var bmp)) IconCache[i.Target] = bmp = U.Image(AppHost.Platform.FileIconPng(i.Target));
            if (bmp != null) return new Image { Source = bmp, Width = size, Height = size };
        }
        return U.Icon(ItemIcon(i), size);
    }

    static MaterialIconKind IconOf(string name, MaterialIconKind fallback) => Enum.TryParse<MaterialIconKind>(name, out var k) ? k : fallback;

    /// <summary>Opens one item. Ledge tools open in the Maximum view (inside their tab group when they have one). An app
    /// that's already running is brought to the front instead of starting a second copy (unless <paramref name="newCopy"/>).</summary>
    public static void Launch(LaunchItem i, bool admin = false, bool newCopy = false)
    {
        try
        {
            if (i.Kind == LaunchKind.Tool) { SidePanelWindow.Open(i.Target); return; }
            // missing (uninstalled, moved, drive not connected): Ledge's own window explains and offers fixes (2.9.0_UI1)
            if (LaunchHealth.Check(i) is { } missing) { MissingItemWindow.Show(i, missing); return; }
            if (!newCopy && !admin && i.Kind == LaunchKind.App && AppHost.Platform.FocusRunning(i.Target)) return;
            AppHost.Platform.Open(i.Target, i.Arguments, admin);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { /* the person said No to the admin prompt */ }
        catch (Exception ex) { MissingItemWindow.Show(i, LaunchHealth.Explain(i, i.Target, ex.Message)); }
    }

    /// <summary>The item's picture with a small amber "!" when it can't be found (2.9.0_UI1).</summary>
    public static Control WithWarning(Control visual, LaunchItem i)
    {
        if (!LaunchHealth.IsMissing(i)) return visual;
        return WarningBadge(visual, "Can't be found. Click it to see why and fix it.");
    }

    static Control WarningBadge(Control visual, string tip)
    {
        var dot = new Border
        {
            Width = 11, Height = 11, CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, -3, -3), BorderThickness = new Thickness(1.5),
            Child = new TextBlock { Text = "!", FontSize = 8, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        }.Res(Border.BackgroundProperty, "LedgeWarning").Res(Border.BorderBrushProperty, "LedgeSurface");
        Avalonia.Automation.AutomationProperties.SetName(dot, "Missing item warning");
        var g = new Grid { Children = { visual, dot } };
        ToolTip.SetTip(g, tip);
        return g;
    }

    /// <summary>"Open all": each distinct item once; running apps come to the front; tools open as tabs.</summary>
    public static int OpenAll(LaunchGroup g)
    {
        var items = LauncherStore.ToOpen(g);
        foreach (var i in items) Launch(i);
        return items.Count;
    }

    /// <summary>A bar button per App Group: one item launches directly; several show a list.</summary>
    public static Control GroupButton(LaunchGroup g, BarWindow bar)
    {
        var size = Math.Clamp(AppHost.Settings.Thickness * 0.42, 16, 30);
        Control visual = g.Items.Count > 0 && string.IsNullOrEmpty(g.Icon) ? ItemVisual(g.Items[0], size)
            : U.Icon(IconOf(g.Icon, MaterialIconKind.FolderStarOutline), size);
        if (g.Items.Any(LaunchHealth.IsMissing)) visual = WarningBadge(visual, "Something in this group can't be found");
        var b = new Button { Classes = { "bar" }, Content = visual };
        ToolTip.SetTip(b, g.Items.Count == 1 ? g.Items[0].Name : $"{g.Name} ({g.Items.Count})");
        b.Click += (_, _) =>
        {
            if (g.Items.Count == 1) { Launch(g.Items[0]); return; }
            var list = U.Col(2);
            foreach (var i in g.Items)
            {
                var row = new Button { Classes = { "row" }, Content = U.Row(8, WithWarning(ItemVisual(i, 20), i), U.Text(i.Name)), HorizontalAlignment = HorizontalAlignment.Stretch };
                row.Click += (_, _) => { bar.OpenFlyout?.Hide(); Launch(i); };
                if (i.Kind == LaunchKind.App) row.ContextMenu = new ContextMenu { Items = { MenuItem("Run as administrator", () => Launch(i, true)), MenuItem("Open a new copy", () => Launch(i, newCopy: true)) } };
                list.Children.Add(row);
            }
            if (g.Items.Count == 0) list.Children.Add(U.Caption("This group is empty. Add apps from the Launcher panel."));
            else list.Children.Add(U.Btn("Open all", () => { bar.OpenFlyout?.Hide(); OpenAll(g); }, MaterialIconKind.RocketLaunchOutline));
            var fl = new Flyout { Content = U.Col(8, U.Title(g.Name), list), Placement = PlacementFor() };
            fl.ShowAt(b);
        };
        return b;
    }

    static MenuItem MenuItem(string header, Action a) { var m = new MenuItem { Header = header }; m.Click += (_, _) => U.Safe(a); return m; }

    static PlacementMode PlacementFor() => BarWindow.PopupPlacement;

    static IReadOnlyList<Sill> AllTools => App.Bar?.Sills ?? Array.Empty<Sill>();
    static string ToolTitle(string id) => id == "clipboard" ? "Clipboard History" : AllTools.FirstOrDefault(s => s.Id == id)?.Title ?? id;

    public override Control CreatePanel()
    {
        var store = AppHost.Launcher;
        var body = U.Col(10);
        body.Name = "LauncherBody";
        LaunchGroup? editApp = null;
        TabGroup? editTab = null;

        void Render()
        {
            body.Children.Clear();
            if (EditTabGroupId != null) { editTab = store.TabGroup(EditTabGroupId); editApp = null; EditTabGroupId = null; }
            if (editApp != null && !store.Groups.Contains(editApp)) editApp = null;
            if (editTab != null && !store.TabGroups.Contains(editTab)) editTab = null;
            if (editApp != null) { AppEditor(editApp); return; }
            if (editTab != null) { TabEditor(editTab); return; }
            Main();
        }

        // ------------------------------------------------ main view: create buttons and group cards
        void Main()
        {
            body.Children.Add(U.Wrap(
                Named(U.Btn("Create App Group", () => { editApp = store.AddGroup("App group"); Render(); }, MaterialIconKind.ApplicationCogOutline, accent: true), "Create App Group"),
                Named(U.Btn("Create Tab Group", () => { editTab = store.AddTabGroup("Tab group"); Render(); }, MaterialIconKind.TabPlus), "Create Tab Group")));

            body.Children.Add(Section("App Groups", "Open several apps, files, folders, links and Ledge tools with one click. Each also gets a button on the bar."));
            if (store.Groups.Count == 0) body.Children.Add(U.Caption("No App Groups yet."));
            foreach (var g in store.Groups.ToList())
            {
                var preview = new WrapPanel { ItemSpacing = 4 };
                foreach (var i in g.Items.Take(10)) { var v = WithWarning(ItemVisual(i, 18), i); if (ToolTip.GetTip(v) == null) ToolTip.SetTip(v, i.Name); preview.Children.Add(v); }
                if (g.Items.Count > 10) preview.Children.Add(U.Caption($"+{g.Items.Count - 10}"));
                body.Children.Add(GroupCard(g.Id, IconOf(g.Icon, MaterialIconKind.FolderStarOutline), g.Name, $"{g.Items.Count} item{(g.Items.Count == 1 ? "" : "s")}", preview,
                    open: () => { var n = OpenAll(g); Toast.Show(n == 0 ? $"{g.Name} is empty" : $"Opened {g.Name} ({n})"); },
                    openTip: "Open everything in this group",
                    edit: () => { editApp = g; Render(); },
                    duplicate: () => { store.Duplicate(g); Render(); },
                    up: () => { store.Move(g, -1); Render(); }, down: () => { store.Move(g, 1); Render(); },
                    delete: () => { store.RemoveGroup(g); Render(); }));
            }

            body.Children.Add(Section("Tab Groups", $"Up to {LauncherStore.MaxTabTools} tools in one tab of the Maximum view. Switch between them with the tab's dropdown; each keeps its state."));
            foreach (var t in store.TabGroups.ToList())
            {
                var preview = new WrapPanel { ItemSpacing = 4 };
                foreach (var id in t.Tools) if (AllTools.FirstOrDefault(s => s.Id == id) is { } s) { var v = U.Icon(s.Icon, 18); ToolTip.SetTip(v, ToolTitle(id)); preview.Children.Add(v); }
                body.Children.Add(GroupCard(t.Id, SidePanelWindow.GroupIcon(t), t.Name + (t.IsDefault ? " (default)" : ""), $"{t.Tools.Count} of {LauncherStore.MaxTabTools} tools", preview,
                    open: () => SidePanelWindow.Open(SidePanelWindow.GroupKey(t.Id)),
                    openTip: "Open as a tab in the Maximum view",
                    edit: () => { editTab = t; Render(); },
                    duplicate: () => { store.Duplicate(t); Render(); },
                    up: () => { store.Move(t, -1); Render(); }, down: () => { store.Move(t, 1); Render(); },
                    delete: t.IsDefault ? null : () => { store.RemoveTabGroup(t); Render(); }));
            }
        }

        Control Section(string title, string caption) => U.Col(2, new TextBlock { Text = title, FontSize = Ty.X(14), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) }, U.Caption(caption));

        Control GroupCard(string id, MaterialIconKind icon, string name, string count, Control preview, Action open, string openTip, Action edit, Action duplicate, Action up, Action down, Action? delete)
        {
            var openBtn = U.IconButton(MaterialIconKind.RocketLaunchOutline, openTip, open, 16);
            Avalonia.Automation.AutomationProperties.SetName(openBtn, "Open " + name);
            var del = U.IconButton(MaterialIconKind.DeleteOutline, delete == null ? "The default group can't be deleted" : "Delete group (only the group; the tools' own data is kept)", delete ?? (() => { }), 16);
            del.IsEnabled = delete != null;
            var tools = U.Row(0,
                openBtn,
                U.IconButton(MaterialIconKind.PencilOutline, "Edit", edit, 16),
                U.IconButton(MaterialIconKind.ContentDuplicate, "Duplicate", duplicate, 16),
                U.IconButton(MaterialIconKind.ArrowUp, "Move up", up, 16),
                U.IconButton(MaterialIconKind.ArrowDown, "Move down", down, 16),
                del);
            var head = new DockPanel();
            DockPanel.SetDock(tools, Avalonia.Controls.Dock.Right);
            head.Children.Add(tools);
            head.Children.Add(U.Row(8, U.Icon(icon, 22), U.Col(0, new TextBlock { Text = name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }, U.Caption(count))));
            var card = U.Card(U.Col(6, head, preview));
            card.Tag = "group:" + id;
            return card;
        }

        Control IconPicker(string current, Action<string> set)
        {
            var wrap = new WrapPanel { ItemSpacing = 2, LineSpacing = 2 };
            foreach (var name in GroupIcons)
            {
                var on = name == current;
                var b = new Button { Content = U.Icon(IconOf(name, MaterialIconKind.Folder), 18), Padding = new Thickness(5), Background = on ? new SolidColorBrush(Color.FromArgb(0x55, Win11.Accent.R, Win11.Accent.G, Win11.Accent.B)) : Brushes.Transparent, BorderThickness = new Thickness(on ? 1 : 0), BorderBrush = new SolidColorBrush(Win11.Accent) };
                ToolTip.SetTip(b, name);
                var n = name;
                b.Click += (_, _) => { set(n); Render(); };
                wrap.Children.Add(b);
            }
            return wrap;
        }

        Control EditorHead(string title, Action done)
        {
            var back = U.IconButton(MaterialIconKind.ArrowLeft, "Back to groups", done, 16);
            var doneBtn = U.Btn("Done", done, MaterialIconKind.Check, accent: true);
            Avalonia.Automation.AutomationProperties.SetName(doneBtn, "Done");
            var dp = new DockPanel();
            DockPanel.SetDock(doneBtn, Avalonia.Controls.Dock.Right);
            dp.Children.Add(doneBtn);
            dp.Children.Add(U.Row(6, back, U.Title(title)));
            return dp;
        }

        TextBox NameBox(string current, Action<string> rename)
        {
            var name = U.Input("Group name", current);
            name.Name = "GroupName";
            name.LostFocus += (_, _) => { if (name.Text != current) rename(name.Text ?? ""); };
            name.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter && name.Text != current) rename(name.Text ?? ""); };
            return name;
        }

        // ------------------------------------------------ App Group editor
        void AppEditor(LaunchGroup g)
        {
            body.Children.Add(EditorHead("Edit App Group", () => { editApp = null; Render(); }));
            body.Children.Add(NameBox(g.Name, n => store.Rename(g, n)));
            body.Children.Add(U.Caption("Icon"));
            body.Children.Add(IconPicker(g.Icon, i => store.SetIcon(g, i)));
            body.Children.Add(U.Caption($"Items ({g.Items.Count}). \"Open all\" opens each once; apps that are already running come to the front instead of opening twice."));
            var items = U.Col(2);
            foreach (var i in g.Items.ToList())
            {
                var launch = new Button { Classes = { "row" }, Content = U.Row(8, WithWarning(ItemVisual(i, 18), i), new TextBlock { Text = i.Name + (i.Kind == LaunchKind.Tool ? "  (Ledge tool)" : LaunchHealth.IsMissing(i) ? "  (can't be found)" : ""), VerticalAlignment = VerticalAlignment.Center }), HorizontalAlignment = HorizontalAlignment.Stretch };
                ToolTip.SetTip(launch, i.Kind == LaunchKind.Tool ? "Opens in the Maximum view" : i.Target);
                Avalonia.Automation.AutomationProperties.SetName(launch, "Open " + i.Name);
                launch.Click += (_, _) => Launch(i);
                var grid = new DockPanel();
                var tools = U.Row(0,
                    U.IconButton(MaterialIconKind.ArrowUp, "Move up", () => { store.MoveItem(g, i, -1); Render(); }, 15),
                    U.IconButton(MaterialIconKind.ArrowDown, "Move down", () => { store.MoveItem(g, i, 1); Render(); }, 15));
                if (i.Kind == LaunchKind.App) tools.Children.Add(U.IconButton(MaterialIconKind.ShieldAccountOutline, "Run as administrator", () => Launch(i, true), 15));
                tools.Children.Add(U.IconButton(MaterialIconKind.Close, "Remove from group", () => { store.RemoveItem(g, i); Render(); }, 15));
                DockPanel.SetDock(tools, Avalonia.Controls.Dock.Right);
                grid.Children.Add(tools);
                grid.Children.Add(launch);
                items.Children.Add(grid);
            }
            if (g.Items.Count == 0) items.Children.Add(U.Caption("Empty. Add apps, files, folders, links or Ledge tools below."));
            body.Children.Add(items);
            var url = U.Input("https://… or a path");
            body.Children.Add(U.Wrap(
                U.BtnAsync("Add apps or files", async () => { foreach (var p in await PickFiles()) store.AddItem(g, p); Render(); }, MaterialIconKind.Plus),
                U.BtnAsync("Add folder", async () => { var f = await PickFolder(); if (f != null) { store.AddItem(g, f); Render(); } }, MaterialIconKind.FolderPlusOutline),
                U.Btn("Open all", () => OpenAll(g), MaterialIconKind.RocketLaunchOutline)));
            body.Children.Add(U.Row(6, url, U.Btn("Add", () => { if (!string.IsNullOrWhiteSpace(url.Text)) { store.AddItem(g, url.Text); Render(); } })));
            body.Children.Add(U.Caption("Ledge tools in this group (they open as tabs in the Maximum view):"));
            var wrap = new WrapPanel { ItemSpacing = 6, LineSpacing = 2 };
            foreach (var s in AllTools)
            {
                var has = g.Items.Any(i => i.Kind == LaunchKind.Tool && i.Target == s.Id);
                var cb = new CheckBox { Content = s.Title + (s.OpensWindows ? " (own window)" : ""), IsChecked = has, Tag = s.Id };
                if (s.OpensWindows) ToolTip.SetTip(cb, "Parts of this tool open in their own window");
                var sill = s;
                cb.IsCheckedChanged += (_, _) =>
                {
                    if (cb.IsChecked == true) store.AddItem(g, LaunchItem.ForTool(sill.Id, sill.Title));
                    else if (g.Items.FirstOrDefault(i => i.Kind == LaunchKind.Tool && i.Target == sill.Id) is { } it) store.RemoveItem(g, it);
                    Render();
                };
                wrap.Children.Add(cb);
            }
            body.Children.Add(wrap);
        }

        // ------------------------------------------------ Tab Group editor
        void TabEditor(TabGroup t)
        {
            body.Children.Add(EditorHead(t.IsDefault ? "Edit the Clipboard group" : "Edit Tab Group", () => { editTab = null; Render(); }));
            body.Children.Add(NameBox(t.Name, n => store.Rename(t, n)));
            body.Children.Add(U.Caption("Icon"));
            body.Children.Add(IconPicker(t.Icon, i => store.SetIcon(t, i)));
            var full = t.Tools.Count >= LauncherStore.MaxTabTools;
            var count = U.Caption($"{t.Tools.Count} of {LauncherStore.MaxTabTools} tools" + (full ? " (full)" : ""));
            count.Name = "TabCount";
            body.Children.Add(count);
            var order = U.Col(2);
            foreach (var id in t.Tools.ToList())
            {
                var s = AllTools.FirstOrDefault(x => x.Id == id);
                if (s == null) continue;
                var dp = new DockPanel();
                var tools = U.Row(0,
                    U.IconButton(MaterialIconKind.ArrowUp, "Move up", () => { store.MoveTool(t, id, -1); Render(); }, 15),
                    U.IconButton(MaterialIconKind.ArrowDown, "Move down", () => { store.MoveTool(t, id, 1); Render(); }, 15),
                    U.IconButton(MaterialIconKind.Close, "Remove from group", () => { store.RemoveTool(t, id); Render(); }, 15));
                DockPanel.SetDock(tools, Avalonia.Controls.Dock.Right);
                dp.Children.Add(tools);
                dp.Children.Add(U.Row(8, U.Icon(s.Icon, 18), new TextBlock { Text = ToolTitle(id) + (s.OpensWindows ? "  (own window)" : ""), VerticalAlignment = VerticalAlignment.Center }));
                order.Children.Add(dp);
            }
            if (t.Tools.Count == 0) order.Children.Add(U.Caption("No tools yet. Tick up to 5 below."));
            body.Children.Add(order);
            body.Children.Add(U.Caption("Choose tools:"));
            var wrap = new WrapPanel { ItemSpacing = 6, LineSpacing = 2 };
            wrap.Name = "TabToolChoices";
            foreach (var s in AllTools)
            {
                var has = t.Tools.Contains(s.Id);
                var cb = new CheckBox { Content = ToolTitle(s.Id) + (s.OpensWindows ? " (own window)" : ""), IsChecked = has, Tag = s.Id, IsEnabled = has || !full };
                if (!has && full) ToolTip.SetTip(cb, $"A tab group holds at most {LauncherStore.MaxTabTools} tools. Remove one first.");
                var sill = s;
                cb.IsCheckedChanged += (_, _) =>
                {
                    if (cb.IsChecked == true)
                    {
                        if (!store.AddTool(t, sill.Id)) { Toast.Show($"A tab group holds at most {LauncherStore.MaxTabTools} tools.", true); }
                    }
                    else store.RemoveTool(t, sill.Id);
                    Render();
                };
                wrap.Children.Add(cb);
            }
            body.Children.Add(wrap);
            body.Children.Add(U.Wrap(U.Btn("Open in Maximum view", () => SidePanelWindow.Open(SidePanelWindow.GroupKey(t.Id)), MaterialIconKind.ArrowExpand)));
        }

        void OnEditRequested() => Dispatcher.UIThread.Post(Render);
        body.AttachedToVisualTree += (_, _) => { EditRequested += OnEditRequested; if (EditTabGroupId != null) Render(); };
        body.DetachedFromVisualTree += (_, _) => EditRequested -= OnEditRequested;
        store.Changed += () => { if (body.IsAttachedToVisualTree() && editApp == null && editTab == null) Dispatcher.UIThread.Post(Render); };
        Render();
        return body;
    }

    static Button Named(Button b, string name) { Avalonia.Automation.AutomationProperties.SetName(b, name); return b; }

    public static Task<IReadOnlyList<string>> PickFiles(IReadOnlyList<FilePickerFileType>? types = null, bool multiple = true) => ToolHooks.PickFiles(types, multiple);
    public static Task<string?> PickFolder() => ToolHooks.PickFolder();
}
