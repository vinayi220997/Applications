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

// =========================================================================== Clipboard history
public sealed class ClipboardSill : Sill
{
    public override string Id => "clipboard";
    public override string Title => "Clipboard history";
    public override MaterialIconKind Icon => MaterialIconKind.ClipboardTextClockOutline;
    public override bool SensitivePanel => true;

    static MaterialIconKind KindIcon(ClipKind k) => k switch
    {
        ClipKind.Url => MaterialIconKind.Link,
        ClipKind.Color => MaterialIconKind.Palette,
        ClipKind.Image => MaterialIconKind.ImageOutline,
        ClipKind.Files => MaterialIconKind.FileMultipleOutline,
        ClipKind.Html => MaterialIconKind.LanguageHtml5,
        ClipKind.Rtf => MaterialIconKind.FormatText,
        _ => MaterialIconKind.TextShort,
    };

    /// <summary>
    /// Recently copied items as chips on the bar: only items copied in the last few minutes (configurable), newest first,
    /// in a strip that scrolls sideways with the mouse wheel. New copies slide in; expired ones fade out.
    /// </summary>
    public override Control? CreateInline(bool vertical)
    {
        if (AppHost.Settings.ClipboardItemsOnBar <= 0 || AppHost.Settings.ClipboardCompact) return null;
        var p = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal, Spacing = 2 };
        var scroll = new ScrollViewer
        {
            Content = p,
            HorizontalScrollBarVisibility = vertical ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = vertical ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Disabled,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // mouse wheel scrolls the strip sideways on a horizontal bar
        scroll.AddHandler(InputElement.PointerWheelChangedEvent, (_, e) =>
        {
            if (vertical) return;
            scroll.Offset = new Vector(Math.Clamp(scroll.Offset.X - e.Delta.Y * 60, 0, Math.Max(0, scroll.Extent.Width - scroll.Viewport.Width)), 0);
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        var chips = new Dictionary<string, Control>();

        Control Chip(ClipItem item)
        {
            Control content;
            if (item.Kind == ClipKind.Image && item.ImageFile != null)
                content = new Image { Source = U.ImageFile(System.IO.Path.Combine(AppHost.Clipboard.ImageDir, item.ImageFile)), Height = 20, MaxWidth = 40 };
            else if (item.Kind == ClipKind.Color && Rgba.TryParse(item.Text ?? "", out var c))
                content = U.Row(4, new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B)) },
                    new TextBlock { Text = item.Text, FontSize = Ty.X(12), VerticalAlignment = VerticalAlignment.Center });
            else
            {
                var text = item.Preview(AppHost.Settings.HideSensitiveClips, vertical ? 4 : 28);
                var row = U.Row(4, U.Icon(KindIcon(item.Kind), 13), new TextBlock { Text = text, FontSize = Ty.X(12), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 160 });
                if (item.Pinned) row.Children.Add(U.Icon(MaterialIconKind.Pin, 11));
                content = vertical ? U.Icon(KindIcon(item.Kind), 16) : row;
            }
            var b = new Button { Classes = { "bar", "chip" }, Content = content };
            ToolTip.SetTip(b, $"Click to paste · copied {Ago(item.Copied)}\n{item.Preview(AppHost.Settings.HideSensitiveClips, 200)}");
            b.Click += (_, _) => { AppHost.Activity.Touch("clipboard"); _ = Paste(item); };
            b.ContextMenu = new ContextMenu
            {
                Items =
                {
                    Menu("Paste", () => _ = Paste(item)),
                    Menu("Copy", () => _ = CopyItem(item)),
                    Menu(item.Pinned ? "Unpin" : "Pin (stays on the bar)", () => AppHost.Clipboard.TogglePin(item.Id)),
                    Menu("Remove", () => AppHost.Clipboard.Remove(item.Id)),
                    new Separator(),
                    Menu("Open clipboard history", () => App.Bar?.ShowPanel("clipboard")),
                },
            };
            return b;
        }

        void Rebuild()
        {
            var want = SmartLayout.RecentClips(AppHost.Clipboard.Items, DateTime.Now, AppHost.Settings.ClipboardVisibleMinutes, AppHost.Settings.ClipboardItemsOnBar);
            var ids = want.Select(i => i.Id + (i.Pinned ? "p" : "")).ToList();
            foreach (var gone in chips.Keys.Except(ids).ToList())
            {
                var c = chips[gone];
                chips.Remove(gone);
                Motion.Out(c, () => p.Children.Remove(c), 0, vertical ? 0 : 6);
            }
            for (var i = 0; i < want.Count; i++)
            {
                if (!chips.TryGetValue(ids[i], out var c))
                {
                    c = Chip(want[i]);
                    chips[ids[i]] = c;
                    p.Children.Insert(Math.Min(i, p.Children.Count), Motion.In(c, vertical ? 0 : -14, 0));
                }
                else if (p.Children.IndexOf(c) != i && p.Children.IndexOf(c) >= 0) p.Children.Move(p.Children.IndexOf(c), Math.Min(i, p.Children.Count - 1));
            }
            scroll.IsVisible = want.Count > 0;
            // never let the strip take more than ~40% of the bar
            if (AppHost.Settings.Floating && App.Bar is { } fb && (fb.Screens.ScreenFromWindow(fb) ?? fb.Screens.Primary) is { } sc)
            {
                // the island sizes itself to its content, so limit the strip by the screen instead of the bar
                var wa = sc.WorkingArea.Size.ToSize(sc.Scaling);
                if (vertical) scroll.MaxHeight = Math.Max(120, wa.Height * 0.3); else scroll.MaxWidth = Math.Max(200, wa.Width * 0.3);
            }
            else if (App.Bar is { } bar && bar.Bounds.Width > 0)
            {
                if (vertical) scroll.MaxHeight = Math.Max(120, bar.Bounds.Height * 0.4);
                else scroll.MaxWidth = Math.Max(200, bar.Bounds.Width * 0.4);
            }
        }
        void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(Rebuild);
        Rebuild();
        var ticks = 0;
        U.Live(scroll, () => { if (++ticks % 15 == 0) Rebuild(); }); // expire old items about every 15 s
        return U.WhileAttached(scroll, () => AppHost.Clipboard.Changed += OnChanged, () => AppHost.Clipboard.Changed -= OnChanged);
    }

    static string Ago(DateTime t)
    {
        var d = DateTime.Now - t;
        return d.TotalSeconds < 60 ? "just now" : d.TotalMinutes < 60 ? $"{(int)d.TotalMinutes} min ago" : d.TotalHours < 24 ? $"{(int)d.TotalHours} h ago" : t.ToString("g");
    }

    static MenuItem Menu(string header, Action a) { var m = new MenuItem { Header = header }; m.Click += (_, _) => U.Safe(a); return m; }

    static readonly string[] Filters = { "All", "Text", "Links", "Images", "Files", "Pinned" };

    static bool Matches(ClipItem i, string filter) => filter switch
    {
        "Text" => i.Kind is ClipKind.Text or ClipKind.Html or ClipKind.Rtf or ClipKind.Color,
        "Links" => i.Kind == ClipKind.Url,
        "Images" => i.Kind == ClipKind.Image,
        "Files" => i.Kind == ClipKind.Files,
        "Pinned" => i.Pinned,
        _ => true,
    };

    /// <summary>
    /// Clipboard popup: search and type filters on one line, a sideways-scrolling row of recent cards, then a compact list
    /// of everything older. Card actions appear on hover; less-used actions live in the "…" menu or on right-click.
    /// </summary>
    public override Control CreatePanel()
    {
        var h = AppHost.Clipboard;
        var search = U.Input("Search history");
        var filter = "All";
        var recentRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var recentScroll = new ScrollViewer { Content = recentRow, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 0, 10) };
        recentScroll.AddHandler(InputElement.PointerWheelChangedEvent, (_, e) =>
        {
            recentScroll.Offset = new Vector(Math.Clamp(recentScroll.Offset.X - e.Delta.Y * 80, 0, Math.Max(0, recentScroll.Extent.Width - recentScroll.Viewport.Width)), 0);
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        var recentTitle = new TextBlock { FontSize = Ty.X(12), FontWeight = FontWeight.SemiBold, Opacity = 0.75 };
        var olderTitle = new TextBlock { Text = "Earlier", FontSize = Ty.X(12), FontWeight = FontWeight.SemiBold, Opacity = 0.75 };
        // UI1: the "Earlier" list is virtualized: only the rows on screen are built, so long histories (up to 1000) open fast
        var list = new ItemsControl { ItemsPanel = new Avalonia.Controls.Templates.FuncTemplate<Panel?>(() => new VirtualizingStackPanel()) };
        var listScroll = new ScrollViewer { Content = list, MaxHeight = 380, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 10, 0) };
        var revealed = new HashSet<string>();
        var count = U.Caption("");
        var chipsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };

        Control Preview(ClipItem item, bool mask, double imgH, int lines, int chars)
        {
            if (item.Kind == ClipKind.Image && item.ImageFile != null)
                return new Image { Source = U.ImageFile(System.IO.Path.Combine(h.ImageDir, item.ImageFile)), MaxHeight = imgH, HorizontalAlignment = HorizontalAlignment.Left };
            if (item.Kind == ClipKind.Files && item.Files is { Count: > 0 } files)
            {
                // one item per Explorer copy: preview (picture or file icon), names, count and size
                Control thumb = item.ThumbFile != null && U.ImageFile(System.IO.Path.Combine(h.ImageDir, item.ThumbFile)) is { } tbmp
                    ? new Image { Source = tbmp, MaxHeight = Math.Min(imgH, 64), MaxWidth = 96 }
                    : U.Icon(files.Count > 1 ? MaterialIconKind.FileMultipleOutline : MaterialIconKind.FileOutline, 28);
                var names = files.Count == 1 ? System.IO.Path.GetFileName(files[0].TrimEnd('\\', '/')) : $"{files.Count} files: " + string.Join(", ", files.Take(4).Select(f => System.IO.Path.GetFileName(f.TrimEnd('\\', '/')))) + (files.Count > 4 ? "…" : "");
                var info = new TextBlock { Text = (item.FileBytes > 0 ? ClipFiles.Size(item.FileBytes) + " · " : "") + (files.Count == 1 ? files[0] : System.IO.Path.GetDirectoryName(files[0]) ?? ""), FontSize = Ty.X(11), Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis };
                var col = U.Col(1, new TextBlock { Text = names, FontSize = Ty.X(13), TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 }, info);
                col.VerticalAlignment = VerticalAlignment.Center;
                var r = U.Row(8, thumb, col);
                r.Name = "FilesPreview";
                return r;
            }
            if (item.Kind == ClipKind.Color && Rgba.TryParse(item.Text ?? "", out var c))
                return U.Row(6, new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B)) }, U.Text(item.Text!));
            var tb = new TextBlock
            {
                Text = item.Preview(mask, chars), TextWrapping = lines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap, MaxLines = lines, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = Ty.X(13),
            };
            if (item.Kind == ClipKind.Url) tb.Res(TextBlock.ForegroundProperty, "LedgeAccent");
            return tb;
        }

        ContextMenu ItemMenu(ClipItem item, Action render) => new()
        {
            Items =
            {
                Menu("Paste", () => _ = Paste(item)),
                Menu("Copy", () => _ = CopyItem(item)),
                Menu(item.Pinned ? "Unpin" : "Pin", () => { h.TogglePin(item.Id); render(); }),
                Menu("Add to Copy Deck", () => { var r = CopyDeckService.Store.AddTo(CopyDeckService.Store.Current.Id, item, item.ImageFile != null ? TryRead(System.IO.Path.Combine(h.ImageDir, item.ImageFile)) : null); Toast.Show(r == CollectResult.Added ? $"Added to {CopyDeckService.Store.Current.Name}" : "Not added: " + r); }),
                Menu("Delete", () => { h.Remove(item.Id); render(); }),
            },
        };

        Control Actions(ClipItem item, bool mask, Action render)
        {
            var row = U.Row(0,
                U.IconButton(MaterialIconKind.ContentCopy, "Copy", () => _ = CopyItem(item), 14),
                U.IconButton(item.Pinned ? MaterialIconKind.Pin : MaterialIconKind.PinOutline, item.Pinned ? "Unpin" : "Pin", () => { h.TogglePin(item.Id); render(); }, 14),
                U.IconButton(MaterialIconKind.DeleteOutline, "Delete", () => { h.Remove(item.Id); render(); }, 14));
            if (item.Sensitive && AppHost.Settings.HideSensitiveClips)
                row.Children.Insert(0, U.IconButton(mask ? MaterialIconKind.EyeOutline : MaterialIconKind.EyeOffOutline, mask ? "Show" : "Hide", () => { if (!revealed.Add(item.Id)) revealed.Remove(item.Id); render(); }, 14));
            return row;
        }

        Control OlderRow(ClipItem item)
        {
            var mask = AppHost.Settings.HideSensitiveClips && !revealed.Contains(item.Id);
            var acts = Actions(item, mask, Render);
            var row = new DockPanel();
            DockPanel.SetDock(acts, Avalonia.Controls.Dock.Right);
            row.Children.Add(acts);
            var icon = U.Icon(KindIcon(item.Kind), 14);
            icon.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(icon, Avalonia.Controls.Dock.Left);
            row.Children.Add(icon);
            row.Children.Add(Preview(item, mask, 36, 1, 120));
            var line = new Border { Child = row, Padding = new Thickness(8, 4), Margin = new Thickness(0, 0, 0, 2), CornerRadius = new CornerRadius(6), Classes = { "card" }, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) };
            ToolTip.SetTip(line, $"Copied {Ago(item.Copied)}. Click to paste, right-click for more.");
            line.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == Avalonia.Input.MouseButton.Left && !(e.Source is Visual v && v.FindAncestorOfType<Button>() != null)) _ = Paste(item); };
            line.ContextMenu = ItemMenu(item, Render);
            Motion.RevealOnHover(line, acts);
            return line;
        }

        void Render()
        {
            var items = h.Search(search.Text).Where(i => Matches(i, filter)).ToList();
            count.Text = $"{h.Items.Count} items, {h.Items.Count(i => i.Pinned)} pinned. Keeps the last {h.Limit} unpinned items.";
            var mins = AppHost.Settings.ClipboardVisibleMinutes;
            var recent = string.IsNullOrEmpty(search.Text) && filter == "All"
                ? SmartLayout.RecentClips(items, DateTime.Now, mins, 12)
                : items.Take(12).ToList();
            var older = items.Except(recent).ToList();

            recentRow.Children.Clear();
            recentTitle.Text = string.IsNullOrEmpty(search.Text) && filter == "All" ? (mins > 0 ? $"Recent · last {mins} min" : "Recent") : "Matches";
            foreach (var item in recent)
            {
                var mask = AppHost.Settings.HideSensitiveClips && !revealed.Contains(item.Id);
                var acts = Actions(item, mask, Render);
                var header = new DockPanel();
                DockPanel.SetDock(acts, Avalonia.Controls.Dock.Right);
                header.Children.Add(acts);
                header.Children.Add(U.Row(4, U.Icon(KindIcon(item.Kind), 13), new TextBlock { Text = Ago(item.Copied), FontSize = Ty.X(11), Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center }));
                var card = U.Card(U.Col(4, header, Preview(item, mask, 70, 3, 160)));
                card.Width = 172; card.MinHeight = 64; card.MaxHeight = 112; card.VerticalAlignment = VerticalAlignment.Top; card.Padding = new Thickness(8, 6);
                card.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
                ToolTip.SetTip(card, "Click to paste. Right-click for more.");
                card.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == Avalonia.Input.MouseButton.Left && !(e.Source is Visual v && v.FindAncestorOfType<Button>() != null)) _ = Paste(item); };
                card.ContextMenu = ItemMenu(item, Render);
                Motion.RevealOnHover(card, acts);
                recentRow.Children.Add(Motion.In(card, -10, 0));
            }
            if (recent.Count == 0)
                recentRow.Children.Add(U.Caption(h.Items.Count == 0 ? "Nothing copied yet. Copy something in any app and it shows up here." : mins > 0 && filter == "All" && string.IsNullOrEmpty(search.Text) ? $"Nothing copied in the last {mins} minutes." : "No matches."));

            olderTitle.IsVisible = older.Count > 0;
            listScroll.IsVisible = older.Count > 0;
            list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<ClipItem>((item, _) => item == null ? new Panel() : OlderRow(item), supportsRecycling: false);
            list.ItemsSource = older;

            chipsRow.Children.Clear();
            foreach (var f in Filters)
            {
                var n = f == "All" ? h.Items.Count : h.Items.Count(i => Matches(i, f));
                if (n == 0 && f != "All") continue;
                var b = new ToggleButton { Content = f, IsChecked = f == filter, Padding = new Thickness(10, 3), FontSize = Ty.X(12), CornerRadius = new CornerRadius(12) };
                b.Click += (_, _) => { filter = f; Render(); };
                chipsRow.Children.Add(b);
            }
        }

        search.TextChanged += (_, _) => Render();
        Render();
        var more = U.IconButton(MaterialIconKind.DotsHorizontal, "More", () => { }, 16);
        more.Click += (_, _) =>
        {
            var m = new ContextMenu
            {
                Items =
                {
                    Menu("Clear history (keeps pinned)", () => { h.Clear(); Render(); }),
                    Menu("Clipboard settings…", () => { App.Bar?.OpenFlyout?.Hide(); SettingsWindow.ShowPage("clipboard"); }),
                },
            };
            m.Open(more);
        };
        var top = new DockPanel();
        DockPanel.SetDock(more, Avalonia.Controls.Dock.Right);
        top.Children.Add(more);
        top.Children.Add(search);
        var chipsScroll = new ScrollViewer { Content = chipsRow, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        return U.WhileAttached(U.Col(8, top, chipsScroll, recentTitle, recentScroll, olderTitle, listScroll, count),
            () => h.Changed += OnChanged, () => h.Changed -= OnChanged);
        void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(Render);
    }

    static byte[]? TryRead(string path) { try { return File.ReadAllBytes(path); } catch { return null; } }

    static async Task Paste(ClipItem item)
    {
        try
        {
            App.Bar?.OpenFlyout?.Hide();
            await AppHost.Platform.PasteAsync(item, AppHost.Clipboard.ImageDir);
        }
        catch (Exception ex) { Toast.Show(ex.Message, true); }
    }

    static async Task CopyItem(ClipItem item)
    {
        try { await AppHost.Platform.SetClipboardAsync(item, AppHost.Clipboard.ImageDir); Toast.Show("Copied"); }
        catch (Exception ex) { Toast.Show(ex.Message, true); }
    }
}
