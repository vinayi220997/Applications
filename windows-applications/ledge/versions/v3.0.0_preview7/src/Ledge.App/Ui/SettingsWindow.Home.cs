using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>Settings › Home: a dashboard of every tool (status, use, shortcut, open buttons) and all keyboard shortcuts.</summary>
public sealed partial class SettingsWindow
{
    static string Ago(DateTime t)
    {
        var d = DateTime.Now - t;
        return d.TotalMinutes < 1 ? "just now" : d.TotalHours < 1 ? $"{(int)d.TotalMinutes} min ago" : d.TotalDays < 1 ? $"{(int)d.TotalHours} h ago" : d.TotalDays < 7 ? $"{(int)d.TotalDays} days ago" : t.ToString("d MMM");
    }

    /// <summary>Global shortcuts that open or act on each tool.</summary>
    static Dictionary<string, List<string>> ToolShortcuts()
    {
        var map = new Dictionary<string, List<string>>();
        void Add(string id, string keys, string what) { if (string.IsNullOrWhiteSpace(keys)) return; (map.TryGetValue(id, out var l) ? l : map[id] = new()).Add($"{keys} · {what}"); }
        Add("clipboard", S.ClipboardHotkey, "open");
        Add("deck", S.DeckOpenHotkey, "open");
        Add("deck", S.DeckToggleHotkey, "collect on/off");
        Add("deck", S.DeckPasteAllHotkey, "paste entire deck");
        Add("deck", S.DeckPasteNextHotkey, "paste next");
        Add("deck", S.DeckNewHotkey, "new deck");
        Add("deck", S.DeckSwitchHotkey, "next deck");
        if (S.KeyboardNavigation && App.Bar is { } bar)
        {
            var order = bar.BarOrderIds;
            for (var i = 0; i < Math.Min(9, order.Count); i++) Add(order[i], $"Win+Ctrl+{i + 1}", "open (position on the bar)");
        }
        return map;
    }

    /// <summary>For tests: the rows of the last Space popup shown.</summary>
    internal static StackPanel? LastSpaceFlyout;

    /// <summary>3.0: puts a tool in a space of a profile as Pinned (0) or Smart (1), or takes it out (2). With one tool per
    /// profile it leaves that profile's other spaces.</summary>
    public static void PinTo(string toolId, BarProfile profile, BarSpaceDef space, int mode)
    {
        if (mode is 0 or 1)
        {
            if (S.OneToolPerProfile) foreach (var other in profile.Spaces) if (other != space) other.Remove(toolId);
            space.Set(toolId, pinned: mode == 0);
        }
        else space.Remove(toolId);
        AppHost.SaveSettings();
        Toast.Show(mode switch { 0 => $"Pinned in {profile.Name} › {space.Name}", 1 => $"Smart in {profile.Name} › {space.Name}", _ => $"Taken out of {profile.Name} › {space.Name}" }, seconds: 2);
    }

    /// <summary>Older call: on = Pinned, off = Not here.</summary>
    public static void PinTo(string toolId, BarProfile profile, BarSpaceDef space, bool on) => PinTo(toolId, profile, space, on ? 0 : 2);

    Control HomePage()
    {
        var sills = App.Bar?.Sills ?? Sill.CreateAll();
        var shortcuts = ToolShortcuts();
        var grid = new StackPanel { Spacing = 4 };
        var search = U.Input("Search tools");
        search.Width = 280;
        var sort = new ComboBox { ItemsSource = new[] { "Categories", "Bar order", "Most used", "Recently used", "A to Z" }, SelectedIndex = 0, MinWidth = 150 };

        Control Tile(Sill s)
        {
            var on = S.EnabledSills.Contains(s.Id);
            var kept = S.IsKept(s.Id);
            var uses = S.ToolUses.TryGetValue(s.Id, out var n) ? n : 0;
            var last = S.ToolLastUsed.TryGetValue(s.Id, out var t) ? $" · last {Ago(t)}" : "";
            var status = new TextBlock { Text = !on ? "Off" : kept ? "On · pinned" : "On", FontSize = Ty.X(11), Opacity = 0.75 };
            var keys = shortcuts.TryGetValue(s.Id, out var k) ? k : new List<string>();
            var body = U.Col(4,
                U.Row(10, U.ToolIcon(s, 22), U.Col(0, new TextBlock { Text = s.Title, FontSize = Ty.X(14), FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 200 }, status)),
                new TextBlock { Text = string.IsNullOrEmpty(s.Description) ? " " : s.Description, FontSize = Ty.X(12), Opacity = 0.75, TextWrapping = TextWrapping.Wrap, MaxHeight = 34, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = uses == 0 ? "Not used yet" : $"Used {uses} time{(uses == 1 ? "" : "s")}{last}", FontSize = Ty.X(11), Opacity = 0.7 });
            foreach (var line in keys.Take(2)) body.Children.Add(new TextBlock { Text = line, FontSize = Ty.X(11), Opacity = 0.8, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 230 });
            if (keys.Count > 2) body.Children.Add(new TextBlock { Text = $"+{keys.Count - 2} more shortcuts below", FontSize = Ty.X(11), Opacity = 0.6 });
            var actions = U.Row(2,
                U.Btn("Open", () => { Close(); App.Bar?.ShowPanel(s.Id); }, MaterialIconKind.OpenInNew).Also(b => b.IsEnabled = on),
                U.IconButton(MaterialIconKind.ArrowExpand, "Open in the side panel (as a tab)", () => SidePanelWindow.Open(s.Id), 16),
                PinToButton(s),
                U.IconButton(MaterialIconKind.CogOutline, "Settings for this tool", () => Navigate(BarWindow.SettingsPageFor(s.Id)), 16),
                new ToggleSwitch { IsChecked = on, OnContent = "", OffContent = "", MinWidth = 0 }.Also(sw =>
                {
                    ToolTip.SetTip(sw, on ? "Turn this tool off" : "Turn this tool on");
                    sw.IsCheckedChanged += (_, _) => U.Safe(() => { BarWindow.SetToolEnabled(s.Id, sw.IsChecked == true); Render(); });
                }));
            body.Children.Add(actions);
            return new Border { Classes = { "settingscard" }, CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Margin = new Thickness(0, 0, 8, 8), Width = 262, Child = body, Opacity = on ? 1 : 0.8, Tag = s.Id };
        }

        // 3.0: the Space button: for every space of every profile choose Pinned, Smart or Not here
        Control PinToButton(Sill s)
        {
            var b = U.IconButton(MaterialIconKind.ViewGridPlusOutline, "Space: choose where this tool is (Pinned, Smart or Not here)", () => { }, 16);
            Avalonia.Automation.AutomationProperties.SetName(b, "Spaces for " + s.Title);
            b.Click += (_, _) =>
            {
                var rows = U.Col(6, new TextBlock { Text = s.Title + " in your spaces", FontWeight = FontWeight.SemiBold, FontSize = Ty.X(13) },
                    new TextBlock { Text = "Pinned: always on the bar. Smart: only while you use it.", FontSize = Ty.X(11), Opacity = 0.7 });
                foreach (var prof in S.Profiles)
                    foreach (var sp in prof.Spaces)
                    {
                        var (pr, space) = (prof, sp);
                        var mode = space.IsPinned(s.Id) ? 0 : space.IsSmart(s.Id) ? 1 : 2;
                        var seg = Kit.Segments(new[] { "Pinned", "Smart", "Not here" }, mode, i => U.Safe(() => { PinTo(s.Id, pr, space, i); }));
                        Avalonia.Automation.AutomationProperties.SetName(seg, $"{s.Title} in {pr.Name} {space.Name}");
                        seg.MinWidth = 230;
                        var label = new TextBlock { Text = $"{pr.Name} › {space.Name}", VerticalAlignment = VerticalAlignment.Center, FontSize = Ty.X(12), Width = 170, TextTrimming = TextTrimming.CharacterEllipsis };
                        rows.Children.Add(U.Row(10, label, seg));
                    }
                var fl = new Flyout { Content = new Border { Padding = new Thickness(6), Child = rows }, Placement = PlacementMode.BottomEdgeAlignedRight };
                fl.Closed += (_, _) => Render();
                LastSpaceFlyout = rows;
                fl.ShowAt(b);
            };
            return b;
        }

        Control CategoryHeader(ToolCategory cat, List<Sill> members)
        {
            var installed = cat.Tools.Where(id => Extensions.ExtensionManager.OwnerOf(id) != null).ToList();
            var anyOn = installed.Any(Extensions.ExtensionManager.IsToolOn);
            var icon = Enum.TryParse<MaterialIconKind>(cat.Icon, out var k) ? k : MaterialIconKind.Apps;
            var sw = new ToggleSwitch { IsChecked = anyOn, OnContent = "", OffContent = "", MinWidth = 0 };
            ToolTip.SetTip(sw, anyOn ? $"Turn off every {cat.Title} widget" : $"Turn on every {cat.Title} widget");
            Avalonia.Automation.AutomationProperties.SetName(sw, cat.Title + " on or off");
            sw.IsCheckedChanged += (_, _) => U.Safe(() =>
            {
                var on = sw.IsChecked == true;
                foreach (var id in installed)
                    if (Extensions.ExtensionManager.OwnerOf(id) is { } e && e.Enabled != on) Extensions.ExtensionManager.SetEnabled(e, on);
                AppHost.SaveSettings();
                Toast.Show(on ? $"{cat.Title} is on" : $"{cat.Title} is off", seconds: 3);
                Render();
            });
            var names = members.Count == 0 ? "Turned off" : string.Join(" · ", members.Select(m => ToolCategories.TabTitle(m.Id, m.Title)));
            var dp = new DockPanel { Margin = new Thickness(0, 10, 8, 4) };
            DockPanel.SetDock(sw, Avalonia.Controls.Dock.Right);
            dp.Children.Add(sw);
            dp.Children.Add(U.Row(10, U.Icon(icon, 20), U.Col(0,
                new TextBlock { Text = cat.Title, FontSize = Ty.X(14), FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = names + " · one panel with tabs; pin any of them to any space", FontSize = Ty.X(11), Opacity = 0.7 })));
            return dp;
        }

        void Render()
        {
            grid.Children.Clear();
            var q = (search.Text ?? "").Trim();
            IEnumerable<Sill> list = sills.Where(s => q.Length == 0 || BarWindow.ToolSearchText(s).Contains(q, StringComparison.OrdinalIgnoreCase));
            int Uses(Sill s) => S.ToolUses.TryGetValue(s.Id, out var n) ? n : 0;
            DateTime Last(Sill s) => S.ToolLastUsed.TryGetValue(s.Id, out var t) ? t : DateTime.MinValue;
            list = sort.SelectedIndex switch
            {
                2 => list.OrderByDescending(Uses),
                3 => list.OrderByDescending(Last),
                4 => list.OrderBy(s => s.Title),
                _ => list.OrderBy(s => S.EnabledSills.Contains(s.Id) ? S.EnabledSills.IndexOf(s.Id) : 1000 + Array.IndexOf(LedgeSettings.AllSills, s.Id)),
            };
            var shown = list.ToList();
            if (sort.SelectedIndex == 0)
            {
                // 3.0 (widgets): each category with one switch, then its widgets; tools on their own at the end
                foreach (var cat in ToolCategories.All)
                {
                    var members = cat.Tools.Select(id => shown.FirstOrDefault(x => x.Id == id)).OfType<Sill>().ToList();
                    // a category that is turned off still shows its header, so it can be turned on again here
                    if (members.Count == 0 && (q.Length > 0 || !cat.Tools.Any(id => Extensions.ExtensionManager.OwnerOf(id) != null))) continue;
                    grid.Children.Add(CategoryHeader(cat, members));
                    var wrap = new WrapPanel();
                    foreach (var m in members) wrap.Children.Add(Tile(m));
                    grid.Children.Add(wrap);
                }
                // 3.0: tools from other makers in their own section (only when one is installed)
                static bool Third(Sill x) => x is Extensions.ExtensionSill es && es.Extension.Origin == ExtensionOrigin.ThirdParty;
                var third = shown.Where(x => ToolCategories.Of(x.Id) == null && Third(x)).ToList();
                if (third.Count > 0)
                {
                    grid.Children.Add(new TextBlock { Text = "Third-party", FontSize = Ty.X(14), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 4) });
                    var wrap = new WrapPanel();
                    foreach (var m in third) wrap.Children.Add(Tile(m));
                    grid.Children.Add(wrap);
                }
                var rest = shown.Where(x => ToolCategories.Of(x.Id) == null && !Third(x)).ToList();
                if (rest.Count > 0)
                {
                    grid.Children.Add(new TextBlock { Text = "Other tools", FontSize = Ty.X(14), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 4) });
                    var wrap = new WrapPanel();
                    foreach (var m in rest) wrap.Children.Add(Tile(m));
                    grid.Children.Add(wrap);
                }
            }
            else
            {
                var wrap = new WrapPanel();
                foreach (var m in shown) wrap.Children.Add(Tile(m));
                grid.Children.Add(wrap);
            }
            if (shown.Count == 0) grid.Children.Add(U.Caption("No tool matches that search."));
        }
        search.TextChanged += (_, _) => Render();
        sort.SelectionChanged += (_, _) => Render();
        Render();

        // summary cards
        var onCount = sills.Count(s => S.EnabledSills.Contains(s.Id));
        var most = sills.Where(s => S.ToolUses.ContainsKey(s.Id)).OrderByDescending(s => S.ToolUses[s.Id]).FirstOrDefault();
        var inFront = sills.Count(s => AppHost.Activity.IsActive(s.Id));
        Control Stat(MaterialIconKind icon, string value, string label) => new Border
        {
            Classes = { "settingscard" }, CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10), Margin = new Thickness(0, 0, 8, 8), MinWidth = 150,
            Child = U.Row(10, U.Icon(icon, 22), U.Col(0, new TextBlock { Text = value, FontSize = Ty.X(18), FontWeight = FontWeight.SemiBold }, new TextBlock { Text = label, FontSize = Ty.X(12), Opacity = 0.7 })),
        };
        var stats = U.Wrap(
            Stat(MaterialIconKind.ToggleSwitchOutline, $"{onCount} of {sills.Count}", "tools on"),
            Stat(MaterialIconKind.Pin, sills.Count(x => S.IsKept(x.Id)).ToString(), "pinned to the bar"),
            Stat(MaterialIconKind.LightningBoltOutline, inFront.ToString(), "recently used now"),
            Stat(MaterialIconKind.StarOutline, most?.Title ?? "–", most == null ? "most used" : $"most used ({S.ToolUses[most.Id]}×)"));

        var quick = U.Wrap(
            U.Btn("Side panel", () => SidePanelWindow.Open(), MaterialIconKind.ArrowExpand),
            U.Btn("Clipboard history", () => { Close(); App.Bar?.ShowPanel("clipboard"); }, MaterialIconKind.ClipboardTextClockOutline),
            U.Btn("Copy Deck", () => { Close(); App.Bar?.ShowPanel("deck"); }, MaterialIconKind.CardsOutline),
            U.Btn("Image tools", () => { Close(); App.Bar?.ShowPanel("image"); }, MaterialIconKind.ImageEditOutline),
            U.Btn("Manage tools", () => Navigate("personalization"), MaterialIconKind.TuneVariant));
        foreach (var c in quick.Children) c.Margin = new Thickness(0, 0, 8, 8);

        // all shortcuts
        var keys = U.Col(4);
        void KeyRow(string keysText, string what)
        {
            if (string.IsNullOrWhiteSpace(keysText)) return;
            keys.Children.Add(U.Row(12, new Border { Background = CardBackground(0x22), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 2), MinWidth = 170, Child = new TextBlock { Text = keysText, FontSize = Ty.X(12), FontFamily = new FontFamily("Consolas, Menlo, monospace") } }, U.Text(what, 13)));
        }
        KeyRow(S.ToggleHotkey, "Show or hide the bar");
        KeyRow(S.ClipboardHotkey, "Clipboard history");
        KeyRow(S.DeckOpenHotkey, "Copy Deck: open");
        KeyRow(S.DeckToggleHotkey, "Copy Deck: collecting on/off");
        KeyRow(S.DeckPasteAllHotkey, "Copy Deck: paste entire deck");
        KeyRow(S.DeckPasteNextHotkey, "Copy Deck: paste next item");
        KeyRow(S.DeckNewHotkey, "Copy Deck: new deck");
        KeyRow(S.DeckSwitchHotkey, "Copy Deck: switch to next deck");
        if (S.KeyboardNavigation) KeyRow("Win+Ctrl+1 … 9", "Open the tool at that position on the bar");
        KeyRow("Ctrl+Z / Ctrl+Y", "Editing canvas: undo / redo");
        KeyRow("Esc", "Close a pop-up, the side panel or a crop");

        return U.Col(6,
            new TextBlock { Text = "Welcome to Ledge", FontSize = Ty.X(20), FontWeight = FontWeight.SemiBold },
            U.Caption("Every tool in one place: open it, open it in the side panel, change its settings or turn it on and off."),
            stats,
            Header("Quick open"), quick,
            Header("All tools"),
            U.Row(10, search, sort),
            grid,
            Header("Keyboard shortcuts"),
            U.Caption("Change these in General and Copy Deck settings."),
            keys);
    }
}
