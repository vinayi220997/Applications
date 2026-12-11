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

    Control HomePage()
    {
        var sills = App.Bar?.Sills ?? Sill.CreateAll();
        var shortcuts = ToolShortcuts();
        var grid = new WrapPanel();
        var search = U.Input("Search tools");
        search.Width = 280;
        var sort = new ComboBox { ItemsSource = new[] { "Bar order", "Most used", "Recently used", "A to Z" }, SelectedIndex = 0, MinWidth = 150 };

        Control Tile(Sill s)
        {
            var on = S.EnabledSills.Contains(s.Id);
            var kept = S.PinnedSills.Contains(s.Id);
            var uses = S.ToolUses.TryGetValue(s.Id, out var n) ? n : 0;
            var last = S.ToolLastUsed.TryGetValue(s.Id, out var t) ? $" · last {Ago(t)}" : "";
            var status = new TextBlock { Text = !on ? "Off" : kept ? "On · kept on the bar" : "On", FontSize = Ty.X(11), Opacity = 0.75 };
            var keys = shortcuts.TryGetValue(s.Id, out var k) ? k : new List<string>();
            var body = U.Col(4,
                U.Row(10, U.Icon(s.Icon, 22), U.Col(0, new TextBlock { Text = s.Title, FontSize = Ty.X(14), FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 200 }, status)),
                new TextBlock { Text = string.IsNullOrEmpty(s.Description) ? " " : s.Description, FontSize = Ty.X(12), Opacity = 0.75, TextWrapping = TextWrapping.Wrap, MaxHeight = 34, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = uses == 0 ? "Not used yet" : $"Used {uses} time{(uses == 1 ? "" : "s")}{last}", FontSize = Ty.X(11), Opacity = 0.7 });
            foreach (var line in keys.Take(2)) body.Children.Add(new TextBlock { Text = line, FontSize = Ty.X(11), Opacity = 0.8, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 230 });
            if (keys.Count > 2) body.Children.Add(new TextBlock { Text = $"+{keys.Count - 2} more shortcuts below", FontSize = Ty.X(11), Opacity = 0.6 });
            var actions = U.Row(2,
                U.Btn("Open", () => { Close(); App.Bar?.ShowPanel(s.Id); }, MaterialIconKind.OpenInNew).Also(b => b.IsEnabled = on),
                U.IconButton(MaterialIconKind.ArrowExpand, "Open in Maximum view (a tab in the side panel)", () => SidePanelWindow.Open(s.Id), 16),
                U.IconButton(MaterialIconKind.CogOutline, "Settings for this tool", () => Navigate(BarWindow.SettingsPageFor(s.Id)), 16),
                new ToggleSwitch { IsChecked = on, OnContent = "", OffContent = "", MinWidth = 0 }.Also(sw =>
                {
                    ToolTip.SetTip(sw, on ? "Turn this tool off" : "Turn this tool on");
                    sw.IsCheckedChanged += (_, _) => U.Safe(() => { BarWindow.SetToolEnabled(s.Id, sw.IsChecked == true); Render(); });
                }));
            body.Children.Add(actions);
            return new Border { Classes = { "settingscard" }, CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Margin = new Thickness(0, 0, 8, 8), Width = 262, Child = body, Opacity = on ? 1 : 0.8, Tag = s.Id };
        }

        void Render()
        {
            grid.Children.Clear();
            var q = (search.Text ?? "").Trim();
            IEnumerable<Sill> list = sills.Where(s => q.Length == 0 || s.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || s.Description.Contains(q, StringComparison.OrdinalIgnoreCase));
            int Uses(Sill s) => S.ToolUses.TryGetValue(s.Id, out var n) ? n : 0;
            DateTime Last(Sill s) => S.ToolLastUsed.TryGetValue(s.Id, out var t) ? t : DateTime.MinValue;
            list = sort.SelectedIndex switch
            {
                1 => list.OrderByDescending(Uses),
                2 => list.OrderByDescending(Last),
                3 => list.OrderBy(s => s.Title),
                _ => list.OrderBy(s => S.EnabledSills.Contains(s.Id) ? S.EnabledSills.IndexOf(s.Id) : 1000 + Array.IndexOf(LedgeSettings.AllSills, s.Id)),
            };
            foreach (var s in list) grid.Children.Add(Tile(s));
            if (grid.Children.Count == 0) grid.Children.Add(U.Caption("No tool matches that search."));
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
            Stat(MaterialIconKind.Pin, S.PinnedSills.Count.ToString(), "kept on the bar"),
            Stat(MaterialIconKind.LightningBoltOutline, inFront.ToString(), "in front now"),
            Stat(MaterialIconKind.StarOutline, most?.Title ?? "–", most == null ? "most used" : $"most used ({S.ToolUses[most.Id]}×)"));

        var quick = U.Wrap(
            U.Btn("Maximum view", () => SidePanelWindow.Open(), MaterialIconKind.ArrowExpand),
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
        KeyRow("Esc", "Close a pop-up, the Maximum view or a crop");

        return U.Col(6,
            new TextBlock { Text = "Welcome to Ledge", FontSize = Ty.X(20), FontWeight = FontWeight.SemiBold },
            U.Caption("Every tool in one place: open it, open it in Maximum view, change its settings or turn it on and off."),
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
