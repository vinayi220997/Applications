using Avalonia;
using Avalonia.VisualTree;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Sdk;
using Material.Icons;
using Material.Icons.Avalonia;

namespace Ledge.Ext.Downloads;

/// <summary>The Downloads tool: connection state, search and filter, one row per download with its actions, and setup.</summary>
sealed class DownloadsTool : ExtensionTool
{
    readonly DownloadsExtension _x;
    public DownloadsTool(DownloadsExtension x) { _x = x; }
    public override string Id => "downloads";
    public override string Title => "Downloads";
    public override string Icon => "TrayArrowDown";
    public override string Description => "Chrome and Edge downloads: progress, pause, resume, cancel, retry, open, and history";
    public override bool IsLive => _x.Store.Items.Any(i => i.InProgress && !i.Erased && _x.PortFor(i) != null);
    public override string? BarText
    {
        get
        {
            var active = _x.Store.Items.Where(i => i.InProgress && !i.Paused && !i.Erased && _x.PortFor(i) != null).ToList();
            if (active.Count == 0) return null;
            long got = active.Sum(i => i.BytesReceived), total = active.Sum(i => Math.Max(i.TotalBytes, i.BytesReceived));
            return total > 0 && active.All(i => i.TotalBytes > 0) ? $"{100.0 * got / total:0}%" : $"↓{active.Count}";
        }
    }

    static Button IconBtn(MaterialIconKind k, string name, Action a)
    {
        var b = new Button { Content = new MaterialIcon { Kind = k, Width = 16, Height = 16 }, Padding = new Thickness(5), Background = Brushes.Transparent };
        AutomationProperties.SetName(b, name);
        ToolTip.SetTip(b, name.Split(' ')[0] switch { "Show" => "Show in folder", "Copy" => "Copy link", "Remove" => "Remove from list", var w => w });
        b.Click += (_, _) => a();
        return b;
    }

    static TextBlock Caption(string t) => new() { Text = t, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };

    public override Control CreatePanel()
    {
        var status = Caption("");
        AutomationProperties.SetName(status, "Downloads connection");
        var search = new TextBox { Watermark = "Search downloads", MinWidth = 120 };
        AutomationProperties.SetName(search, "Search downloads");
        var filter = new ComboBox { ItemsSource = new[] { "All", "In progress", "Finished", "Failed or cancelled" }, SelectedIndex = 0, MinWidth = 130 };
        AutomationProperties.SetName(filter, "Download filter");
        var list = new StackPanel { Spacing = 4 };
        var shown = "";
        var rows = new Dictionary<string, Action<DownloadRecord>>();

        void Render(bool force = false)
        {
            var ports = _x.Channel.Ports;
            status.Text = ports.Count > 0
                ? "Connected: " + string.Join(", ", ports.Select(p => p.Browser).Distinct())
                : _x.Channel.IsRegistered ? "No browser is connected. Open Chrome or Edge with the Ledge extension added (see Browser setup below)." : "Not set up yet. Open Browser setup below.";
            var q = (search.Text ?? "").Trim();
            var items = _x.Store.Items.Where(i => filter.SelectedIndex switch { 1 => i.InProgress, 2 => i.Done, 3 => i.Failed, _ => true })
                .Where(i => q.Length == 0 || i.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Url.Contains(q, StringComparison.OrdinalIgnoreCase))
                .Take(60).ToList();
            // rows are rebuilt only when their buttons change; progress updates in place so a click never lands on a row being replaced
            var key = string.Join("|", items.Select(i => i.Key + Shape(i))) + ports.Count;
            if (key != shown || force)
            {
                shown = key;
                rows.Clear();
                list.Children.Clear();
                foreach (var r in items) { var (c, update) = Row(r); rows[r.Key] = update; list.Children.Add(c); }
                if (items.Count == 0) list.Children.Add(Caption(_x.Store.Items.Count == 0 ? "No downloads yet." : "Nothing matches."));
            }
            else foreach (var r in items) if (rows.TryGetValue(r.Key, out var update)) update(r);
        }

        string Shape(DownloadRecord r) => $"{r.State}{r.Paused}{r.Exists}{r.Erased}{_x.PortFor(r) != null}";

        (Control, Action<DownloadRecord>) Row(DownloadRecord r)
        {
            var connected = _x.PortFor(r) != null && !r.Erased;
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0 };
            if (r.InProgress && connected)
            {
                actions.Children.Add(r.Paused ? IconBtn(MaterialIconKind.Play, "Resume " + r.Name, () => _x.Command(r, "resume")) : IconBtn(MaterialIconKind.Pause, "Pause " + r.Name, () => _x.Command(r, "pause")));
                actions.Children.Add(IconBtn(MaterialIconKind.Close, "Cancel " + r.Name, () => _x.Command(r, "cancel")));
            }
            if (r.Done && r.Exists)
            {
                actions.Children.Add(IconBtn(MaterialIconKind.OpenInNew, "Open " + r.Name, () => _x.OpenFile(r)));
                actions.Children.Add(IconBtn(MaterialIconKind.FolderOutline, "Show " + r.Name, () => _x.ShowInFolder(r)));
            }
            if (r.Failed || (r.Done && !r.Exists))
                actions.Children.Add(IconBtn(MaterialIconKind.Refresh, "Retry " + r.Name, () =>
                {
                    if (!_x.Command(r, "download") && _x.Channel.Ports.FirstOrDefault() is { } any)
                        any.Send(System.Text.Json.JsonSerializer.Serialize(new { type = "download", url = r.Url }));
                }));
            actions.Children.Add(IconBtn(MaterialIconKind.LinkVariant, "Copy link " + r.Name, () => _ = _x.Ctx.CopyTextAsync(r.Url)));
            actions.Children.Add(IconBtn(MaterialIconKind.DeleteOutline, "Remove " + r.Name, () => { _x.Store.Remove(r); _x.Persist(); Render(true); }));
            var host = ""; try { host = new Uri(r.FinalUrl.Length > 0 ? r.FinalUrl : r.Url).Host; } catch { }
            var title = new TextBlock { Text = r.Name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            ToolTip.SetTip(title, r.Filename.Length > 0 ? r.Filename : r.Url);
            string SubText(DownloadRecord d) => $"{d.Status()} · {host} · {d.Browser}" + (d.Started > DateTime.MinValue ? " · " + (d.Started.Date == DateTime.Today ? d.Started.ToString("t") : d.Started.ToString("d MMM")) : "") + (d.Danger is not ("safe" or "accepted" or "") ? " · ⚠ the browser flagged this file" : "");
            var sub = Caption(SubText(r));
            AutomationProperties.SetName(sub, "Download status " + r.Name);
            var text = new StackPanel { Spacing = 2, Children = { title, sub } };
            ProgressBar? bar = null;
            if (r.InProgress)
                text.Children.Add(bar = new ProgressBar { Minimum = 0, Maximum = 1, Height = 4, MinHeight = 4, IsIndeterminate = r.TotalBytes <= 0 && !r.Paused, Value = r.TotalBytes > 0 ? (double)r.BytesReceived / r.TotalBytes : 0 });
            var row = new DockPanel();
            DockPanel.SetDock(actions, Dock.Right);
            var icon = new MaterialIcon { Kind = r.InProgress ? MaterialIconKind.TrayArrowDown : r.Failed ? MaterialIconKind.AlertCircleOutline : MaterialIconKind.FileOutline, Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(actions); row.Children.Add(icon); row.Children.Add(text);
            var border = new Border { Child = row, Padding = new Thickness(8, 6), CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromArgb(0x14, 0x80, 0x80, 0x80)), Opacity = r.Erased ? 0.75 : 1 };
            return (border, d =>
            {
                sub.Text = SubText(d);
                if (bar != null && d.TotalBytes > 0) bar.Value = (double)d.BytesReceived / d.TotalBytes;
            });
        }

        search.TextChanged += (_, _) => Render();
        filter.SelectionChanged += (_, _) => Render();
        void OnChanged() => Render();
        _x.Changed += OnChanged;

        var clear = new Button { Content = "Clear finished" };
        AutomationProperties.SetName(clear, "Clear finished downloads");
        clear.Click += (_, _) => { _x.Store.ClearFinished(); _x.Persist(); Render(true); };
        var folder = new Button { Content = "Downloads folder" };
        folder.Click += (_, _) => _x.Ctx.Open(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));

        var setupNote = Caption("");
        var register = new Button { Content = _x.Channel.IsRegistered ? "Connect again" : "1. Connect Ledge to Chrome and Edge" };
        AutomationProperties.SetName(register, "Connect browsers");
        register.Click += (_, _) => { try { setupNote.Text = _x.Channel.Register(); } catch (Exception ex) { setupNote.Text = "Couldn't connect: " + ex.Message; } register.Content = "Connect again"; Render(true); };
        var showExt = new Button { Content = "2. Show the browser extension folder" };
        AutomationProperties.SetName(showExt, "Show browser extension folder");
        showExt.Click += (_, _) => { try { var f = _x.BrowserFolder(); _x.Ctx.Open(f); setupNote.Text = "Folder: " + f; } catch (Exception ex) { setupNote.Text = ex.Message; } };
        var setup = new Expander
        {
            Header = "Browser setup", HorizontalAlignment = HorizontalAlignment.Stretch, IsExpanded = !_x.Channel.IsRegistered,
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    register, showExt,
                    Caption("3. In Chrome open chrome://extensions (in Edge: edge://extensions), turn on Developer mode, choose \"Load unpacked\" and pick that folder. " +
                            "Chrome and Edge only add extensions this way or from their stores, so this step is yours. Downloads then appear here within a few seconds."),
                    Caption("Nothing leaves your PC: the browser talks to Ledge directly, and only download details (name, link, size, progress) are sent."),
                    setupNote,
                },
            },
        };
        AutomationProperties.SetName(setup, "Browser setup");

        Render(true);
        // 1.2.0: fits any width (pop-up or side panel) and the list uses the height that is there
        var searchRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        Grid.SetColumn(filter, 1);
        searchRow.Children.Add(search); searchRow.Children.Add(filter);
        var scroll = new ScrollViewer { Content = list, MaxHeight = 380, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        var root = new StackPanel
        {
            Spacing = 8, MinWidth = 260,
            Children =
            {
                status,
                searchRow,
                scroll,
                new WrapPanel { ItemSpacing = 6, LineSpacing = 6, Children = { clear, folder } },
                setup,
            },
        };
        void FitHeight()
        {
            if (TopLevel.GetTopLevel(root) is not { } top || !scroll.IsAttachedToVisualTree()) return;
            var y = scroll.TranslatePoint(new Point(0, 0), top)?.Y ?? 0;
            var want = Math.Max(220, top.ClientSize.Height - Math.Max(0, y) - 130);
            if (Math.Abs(want - scroll.MaxHeight) > 4) scroll.MaxHeight = want;
        }
        root.AttachedToVisualTree += (_, _) =>
        {
            if (TopLevel.GetTopLevel(root) is { } top) top.PropertyChanged += (_, e) => { if (e.Property == TopLevel.ClientSizeProperty) FitHeight(); };
            Avalonia.Threading.Dispatcher.UIThread.Post(FitHeight, Avalonia.Threading.DispatcherPriority.Loaded);
        };
        root.DetachedFromVisualTree += (_, _) => _x.Changed -= OnChanged;
        return root;
    }
}
