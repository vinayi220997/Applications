using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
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

    /// <summary>The most recent clips as small buttons on the bar: click pastes, right-click for more.</summary>
    public override Control? CreateInline(bool vertical)
    {
        if (AppHost.Settings.ClipboardItemsOnBar <= 0 || AppHost.Settings.ClipboardCompact) return null;
        var p = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal, Spacing = 2 };
        void Rebuild()
        {
            p.Children.Clear();
            foreach (var item in AppHost.Clipboard.Items.Take(AppHost.Settings.ClipboardItemsOnBar))
            {
                Control content;
                if (item.Kind == ClipKind.Image && item.ImageFile != null)
                    content = new Image { Source = U.ImageFile(System.IO.Path.Combine(AppHost.Clipboard.ImageDir, item.ImageFile)), Height = 22, MaxWidth = 40 };
                else if (item.Kind == ClipKind.Color && Rgba.TryParse(item.Text ?? "", out var c))
                    content = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B)) };
                else
                {
                    var text = item.Preview(AppHost.Settings.HideSensitiveClips, vertical ? 4 : 24);
                    var row = U.Row(4, U.Icon(KindIcon(item.Kind), 13), new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 150 });
                    if (item.Kind == ClipKind.Url) row.Children.Add(U.Icon(MaterialIconKind.OpenInNew, 11));
                    content = vertical ? U.Icon(KindIcon(item.Kind), 16) : row;
                }
                var b = new Button { Classes = { "bar", "chip" }, Content = content };
                ToolTip.SetTip(b, "Paste: " + item.Preview(AppHost.Settings.HideSensitiveClips, 200));
                b.Click += (_, _) => _ = Paste(item);
                b.ContextMenu = new ContextMenu
                {
                    Items =
                    {
                        Menu("Copy", () => _ = CopyItem(item)),
                        Menu(item.Pinned ? "Unpin" : "Pin", () => AppHost.Clipboard.TogglePin(item.Id)),
                        Menu("Delete", () => AppHost.Clipboard.Remove(item.Id)),
                        Menu("Clear history", () => AppHost.Clipboard.Clear()),
                    },
                };
                p.Children.Add(b);
            }
        }
        void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(Rebuild);
        Rebuild();
        return U.WhileAttached(p, () => AppHost.Clipboard.Changed += OnChanged, () => AppHost.Clipboard.Changed -= OnChanged);
    }

    static MenuItem Menu(string header, Action a) { var m = new MenuItem { Header = header }; m.Click += (_, _) => U.Safe(a); return m; }

    public override Control CreatePanel()
    {
        var h = AppHost.Clipboard;
        var search = U.Input("Search history");
        var list = new StackPanel { Spacing = 6 };
        var revealed = new HashSet<string>();
        var count = U.Caption("");

        void Render()
        {
            list.Children.Clear();
            var items = h.Search(search.Text);
            count.Text = $"{h.Items.Count} items, {h.Items.Count(i => i.Pinned)} pinned. Keeps the last {h.Limit} unpinned items.";
            if (items.Count == 0) list.Children.Add(U.Caption(string.IsNullOrEmpty(search.Text) ? "Nothing copied yet. Copy something in any app and it shows up here." : "No matches."));
            foreach (var item in items.Take(200))
            {
                var mask = AppHost.Settings.HideSensitiveClips && !revealed.Contains(item.Id);
                Control preview;
                if (item.Kind == ClipKind.Image && item.ImageFile != null)
                    preview = new Image { Source = U.ImageFile(System.IO.Path.Combine(h.ImageDir, item.ImageFile)), MaxHeight = 90, MaxWidth = 300, HorizontalAlignment = HorizontalAlignment.Left };
                else if (item.Kind == ClipKind.Color && Rgba.TryParse(item.Text ?? "", out var c))
                    preview = U.Row(6, new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B)) }, U.Text(item.Text!));
                else
                    preview = new TextBlock { Text = item.Preview(mask, 300), TextWrapping = TextWrapping.Wrap, MaxLines = 4, TextTrimming = TextTrimming.CharacterEllipsis };

                var actions = U.Row(0,
                    U.IconButton(MaterialIconKind.ContentPaste, "Paste into the app you were using", () => _ = Paste(item)),
                    U.IconButton(MaterialIconKind.ContentCopy, "Copy", () => _ = CopyItem(item)),
                    U.IconButton(item.Pinned ? MaterialIconKind.Pin : MaterialIconKind.PinOutline, item.Pinned ? "Unpin" : "Pin", () => { h.TogglePin(item.Id); Render(); }),
                    U.IconButton(MaterialIconKind.DeleteOutline, "Delete", () => { h.Remove(item.Id); Render(); }));
                if (item.Sensitive && AppHost.Settings.HideSensitiveClips)
                    actions.Children.Insert(0, U.IconButton(mask ? MaterialIconKind.EyeOutline : MaterialIconKind.EyeOffOutline, mask ? "Show" : "Hide", () => { if (!revealed.Add(item.Id)) revealed.Remove(item.Id); Render(); }));

                var header = U.Row(6, U.Icon(KindIcon(item.Kind), 14), U.Caption(item.Copied.ToString("g") + (item.Pinned ? " · pinned" : "") + (item.Sensitive ? " · looks like a password" : "")));
                var card = U.Card(U.Col(4, header, preview, actions));
                card.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
                card.DoubleTapped += (_, _) => _ = Paste(item);
                list.Children.Add(card);
            }
        }

        search.TextChanged += (_, _) => Render();
        Render();
        var clear = U.Btn("Clear history", () => { h.Clear(); Render(); }, MaterialIconKind.DeleteSweepOutline);
        return U.Col(8, search, U.Row(8, clear), count, list);
    }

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

// =========================================================================== App launcher
public sealed class LauncherSill : Sill
{
    public override string Id => "launcher";
    public override string Title => "App launcher";
    public override MaterialIconKind Icon => MaterialIconKind.ApplicationOutline;

    static MaterialIconKind ItemIcon(LaunchItem i) => i.Kind switch
    {
        LaunchKind.Url => MaterialIconKind.Web, LaunchKind.Folder => MaterialIconKind.FolderOutline, LaunchKind.File => MaterialIconKind.FileOutline, _ => MaterialIconKind.Application,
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

    public static void Launch(LaunchItem i, bool admin = false)
    {
        try { AppHost.Platform.Open(i.Target, i.Arguments, admin); }
        catch (Exception ex) { Toast.Show($"Couldn't open {i.Name}: {ex.Message}", true); }
    }

    /// <summary>A bar button per group: one item launches directly; several show a list.</summary>
    public static Control GroupButton(LaunchGroup g, BarWindow bar)
    {
        var size = Math.Clamp(AppHost.Settings.Thickness * 0.42, 16, 30);
        Control visual = g.Items.Count > 0 && string.IsNullOrEmpty(g.Icon) ? ItemVisual(g.Items[0], size)
            : U.Icon(Enum.TryParse<MaterialIconKind>(g.Icon, out var k) ? k : MaterialIconKind.FolderStarOutline, size);
        var b = new Button { Classes = { "bar" }, Content = visual };
        ToolTip.SetTip(b, g.Items.Count == 1 ? g.Items[0].Name : $"{g.Name} ({g.Items.Count})");
        b.Click += (_, _) =>
        {
            if (g.Items.Count == 1) { Launch(g.Items[0]); return; }
            var list = U.Col(2);
            foreach (var i in g.Items)
            {
                var row = new Button { Classes = { "row" }, Content = U.Row(8, ItemVisual(i, 20), U.Text(i.Name)), HorizontalAlignment = HorizontalAlignment.Stretch };
                row.Click += (_, _) => { bar.OpenFlyout?.Hide(); Launch(i); };
                row.ContextMenu = new ContextMenu { Items = { MenuItem("Run as administrator", () => Launch(i, true)) } };
                list.Children.Add(row);
            }
            if (g.Items.Count == 0) list.Children.Add(U.Caption("This group is empty. Add apps from the launcher panel."));
            else list.Children.Add(U.Btn("Open all", () => { bar.OpenFlyout?.Hide(); foreach (var i in g.Items) Launch(i); }, MaterialIconKind.RocketLaunchOutline));
            var fl = new Flyout { Content = U.Col(8, U.Title(g.Name), list), Placement = PlacementFor() };
            fl.ShowAt(b);
        };
        return b;
    }

    static MenuItem MenuItem(string header, Action a) { var m = new MenuItem { Header = header }; m.Click += (_, _) => U.Safe(a); return m; }

    static PlacementMode PlacementFor() => AppHost.Settings.Edge switch
    {
        DockEdge.Top => PlacementMode.Bottom, DockEdge.Left => PlacementMode.Right, DockEdge.Right => PlacementMode.Left, _ => PlacementMode.Top,
    };

    public override Control CreatePanel()
    {
        var store = AppHost.Launcher;
        var body = U.Col(10);

        void Render()
        {
            body.Children.Clear();
            if (store.Groups.Count == 0)
                body.Children.Add(U.Caption("Make a group, then add apps, files, folders or web links. Each group gets its own button on the bar: one item opens straight away, several show a list."));
            foreach (var g in store.Groups.ToList())
            {
                var items = U.Col(2);
                foreach (var i in g.Items.ToList())
                {
                    var launch = new Button { Classes = { "row" }, Content = U.Row(8, ItemVisual(i, 18), new TextBlock { Text = i.Name, VerticalAlignment = VerticalAlignment.Center }), HorizontalAlignment = HorizontalAlignment.Stretch };
                    ToolTip.SetTip(launch, i.Target);
                    launch.Click += (_, _) => Launch(i);
                    var grid = new DockPanel();
                    var tools = U.Row(0,
                        U.IconButton(MaterialIconKind.ShieldAccountOutline, "Run as administrator", () => Launch(i, true), 16),
                        U.IconButton(MaterialIconKind.Close, "Remove from group", () => { store.RemoveItem(g, i); Render(); }, 16));
                    DockPanel.SetDock(tools, Avalonia.Controls.Dock.Right);
                    grid.Children.Add(tools);
                    grid.Children.Add(launch);
                    items.Children.Add(grid);
                }
                var name = U.Input("Group name", g.Name);
                name.LostFocus += (_, _) => { if (name.Text != g.Name) store.Rename(g, name.Text ?? ""); };
                var url = U.Input("https://… or a path");
                var head = new DockPanel();
                var headTools = U.Row(0,
                    U.IconButton(MaterialIconKind.ArrowUp, "Move up", () => { store.Move(g, -1); Render(); }, 16),
                    U.IconButton(MaterialIconKind.ArrowDown, "Move down", () => { store.Move(g, 1); Render(); }, 16),
                    U.IconButton(MaterialIconKind.DeleteOutline, "Delete group", () => { store.RemoveGroup(g); Render(); }, 16));
                DockPanel.SetDock(headTools, Avalonia.Controls.Dock.Right);
                head.Children.Add(headTools);
                head.Children.Add(name);
                body.Children.Add(U.Card(U.Col(6,
                    head,
                    items,
                    U.Wrap(
                        U.BtnAsync("Add apps or files", async () => { foreach (var p in await PickFiles()) store.AddItem(g, p); Render(); }, MaterialIconKind.Plus),
                        U.BtnAsync("Add folder", async () => { var f = await PickFolder(); if (f != null) { store.AddItem(g, f); Render(); } }, MaterialIconKind.FolderPlusOutline),
                        U.Btn("Open all", () => { foreach (var i in g.Items) Launch(i); }, MaterialIconKind.RocketLaunchOutline)),
                    U.Row(6, url, U.Btn("Add", () => { if (!string.IsNullOrWhiteSpace(url.Text)) { store.AddItem(g, url.Text); Render(); } })))));
            }
            var newName = U.Input("New group name");
            body.Children.Add(U.Row(6, newName, U.Btn("Create group", () => { store.AddGroup(newName.Text ?? ""); Render(); }, MaterialIconKind.FolderPlus, accent: true)));
        }

        Render();
        return body;
    }

    public static async Task<IReadOnlyList<string>> PickFiles(IReadOnlyList<FilePickerFileType>? types = null, bool multiple = true)
    {
        var sp = App.Bar?.StorageProvider;
        if (sp == null) return Array.Empty<string>();
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = multiple, FileTypeFilter = types });
        return files.Select(f => f.TryGetLocalPath()).Where(p => p != null).Cast<string>().ToList();
    }

    public static async Task<string?> PickFolder()
    {
        var sp = App.Bar?.StorageProvider;
        if (sp == null) return null;
        var r = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
        return r.FirstOrDefault()?.TryGetLocalPath();
    }
}

// =========================================================================== Media
public sealed class MediaSill : Sill
{
    public override string Id => "media";
    public override string Title => "Now playing";
    public override MaterialIconKind Icon => MaterialIconKind.MusicNoteOutline;
    public override bool IsRelevant => AppHost.Media != null;
    public override string? BarText => AppHost.Settings.ShowMediaTitle && AppHost.Media is { } m ? Trim(m.Title + (m.Artist.Length > 0 ? " · " + m.Artist : ""), 32) : null;

    static string Trim(string s, int n) => s.Length > n ? s[..(n - 1)] + "…" : s;

    public override Control CreateInline(bool vertical)
    {
        var play = U.IconButton(MaterialIconKind.Play, "Play / pause", () => _ = AppHost.Platform.MediaAsync(MediaAction.PlayPause));
        var panel = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal };
        var cover = new Image { Width = 26, Height = 26, Margin = new Thickness(2, 0), VerticalAlignment = VerticalAlignment.Center };
        var coverHost = new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, Child = cover, VerticalAlignment = VerticalAlignment.Center };
        byte[]? shownCover = null;
        panel.Children.Add(coverHost);
        panel.Children.Add(U.IconButton(MaterialIconKind.SkipPrevious, "Previous", () => _ = AppHost.Platform.MediaAsync(MediaAction.Previous)));
        panel.Children.Add(play);
        panel.Children.Add(U.IconButton(MaterialIconKind.SkipNext, "Next", () => _ = AppHost.Platform.MediaAsync(MediaAction.Next)));
        foreach (var b in panel.Children.OfType<Button>()) b.Classes.Add("bar");
        return U.Live(panel, () =>
        {
            ((Material.Icons.Avalonia.MaterialIcon)play.Content!).Kind = AppHost.Media?.IsPlaying == true ? MaterialIconKind.Pause : MaterialIconKind.Play;
            var t = AppHost.Media?.Thumbnail;
            if (!ReferenceEquals(t, shownCover)) { shownCover = t; cover.Source = U.Image(t); }
            coverHost.IsVisible = cover.Source != null && AppHost.Settings.ShowMediaTitle;
        });
    }

    public override Control CreatePanel()
    {
        var art = new Image { Width = 200, Height = 200, HorizontalAlignment = HorizontalAlignment.Center };
        var title = U.Title("");
        var artist = U.Caption("");
        var app = U.Caption("");
        var play = U.IconButton(MaterialIconKind.PlayCircleOutline, "Play / pause", () => _ = AppHost.Platform.MediaAsync(MediaAction.PlayPause), 36);
        byte[]? shown = null;
        void Refresh()
        {
            var m = AppHost.Media;
            title.Text = m?.Title ?? "Nothing is playing";
            artist.Text = m?.Artist ?? "Start music or a video in any app that supports Windows media controls.";
            app.Text = m == null ? "" : "From " + m.AppId;
            ((Material.Icons.Avalonia.MaterialIcon)play.Content!).Kind = m?.IsPlaying == true ? MaterialIconKind.PauseCircleOutline : MaterialIconKind.PlayCircleOutline;
            if (!ReferenceEquals(shown, m?.Thumbnail)) { shown = m?.Thumbnail; art.Source = U.Image(shown); }
            art.IsVisible = art.Source != null;
        }
        Refresh();
        var controls = U.Row(8,
            U.IconButton(MaterialIconKind.SkipPreviousCircleOutline, "Previous", () => _ = AppHost.Platform.MediaAsync(MediaAction.Previous), 36),
            play,
            U.IconButton(MaterialIconKind.SkipNextCircleOutline, "Next", () => _ = AppHost.Platform.MediaAsync(MediaAction.Next), 36));
        controls.HorizontalAlignment = HorizontalAlignment.Center;
        return U.Live(U.Col(8, art, title, artist, app, controls), Refresh);
    }
}

// =========================================================================== Teams meeting
public sealed class MeetingSill : Sill
{
    public override string Id => "meeting";
    public override string Title => "Teams meeting";
    public override MaterialIconKind Icon => MaterialIconKind.AccountGroupOutline;
    public override bool IsRelevant => AppHost.Teams.State.IsInMeeting;
    public override string? BarText => AppHost.Teams.State.IsInMeeting ? (AppHost.Teams.State.IsMuted ? "Muted" : "Live") : null;

    static void Send(string action, object? p = null) => _ = SendAsync(action, p);

    static async Task SendAsync(string action, object? p)
    {
        if (!await AppHost.Teams.SendAsync(action, p))
        {
            // Not paired or Teams' API is off: fall back to Teams' own keyboard shortcuts.
            var chord = action switch
            {
                "toggle-mute" => "Ctrl+Shift+M", "toggle-video" => "Ctrl+Shift+O", "toggle-hand" => "Ctrl+Shift+K", "leave-call" => "Ctrl+Shift+H", _ => null,
            };
            if (chord != null && KeyChord.Parse(chord) is { } k) AppHost.Platform.SendKeysToLastApp(k);
            else Toast.Show("Teams isn't connected. See the setup steps in the Teams panel.", true);
        }
    }

    public override Control CreateInline(bool vertical)
    {
        var mute = U.IconButton(MaterialIconKind.Microphone, "Mute / unmute", () => Send("toggle-mute"));
        var leave = U.IconButton(MaterialIconKind.PhoneHangup, "Leave meeting", () => Send("leave-call"));
        mute.Classes.Add("bar"); leave.Classes.Add("bar");
        leave.Foreground = Brushes.IndianRed;
        var p = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal };
        p.Children.Add(mute); p.Children.Add(leave);
        return U.Live(p, () =>
        {
            var s = AppHost.Teams.State;
            ((Material.Icons.Avalonia.MaterialIcon)mute.Content!).Kind = s.IsMuted ? MaterialIconKind.MicrophoneOff : MaterialIconKind.Microphone;
            mute.IsVisible = s.IsInMeeting && s.CanToggleMute;
            leave.IsVisible = s.IsInMeeting && s.CanLeave;
        });
    }

    public override Control CreatePanel()
    {
        var status = U.Text("");
        var buttons = U.Wrap(
            U.Btn("Mute / unmute", () => Send("toggle-mute"), MaterialIconKind.Microphone),
            U.Btn("Camera", () => Send("toggle-video"), MaterialIconKind.Video),
            U.Btn("Raise hand", () => Send("toggle-hand"), MaterialIconKind.HandBackRight),
            U.Btn("Blur background", () => Send("toggle-background-blur"), MaterialIconKind.Blur),
            U.Btn("Leave", () => Send("leave-call"), MaterialIconKind.PhoneHangup));
        var reactions = U.Wrap(new[] { ("like", "👍"), ("love", "❤️"), ("applause", "👏"), ("laugh", "😂"), ("wow", "😮") }
            .Select(r => (Control)U.Btn(r.Item2, () => Send("send-reaction", new { type = r.Item1 }))).ToArray());
        void Refresh()
        {
            var s = AppHost.Teams.State;
            status.Text = !AppHost.Teams.Connected ? "Not connected to Teams. Ledge retries every 5 seconds."
                : s.IsInMeeting ? $"In a meeting. Mic {(s.IsMuted ? "muted" : "on")}, camera {(s.IsVideoOn ? "on" : "off")}{(s.IsHandRaised ? ", hand raised" : "")}{(s.IsRecordingOn ? ", recording" : "")}."
                : "Connected. Join a meeting to use the controls.";
        }
        Refresh();
        var help = U.Caption("Setup (once): in new Teams open Settings → Privacy → Manage API, turn on \"Enable API\". Join a meeting and press a button here; Teams asks you to allow Ledge. Without pairing, buttons send Teams' keyboard shortcuts to the Teams window you used last.");
        return U.Live(U.Col(10, status, buttons, U.Caption("Reactions"), reactions, U.Separator(), help,
            U.Btn("Forget pairing", () => { AppHost.Settings.TeamsToken = ""; AppHost.SaveSettings(); Toast.Show("Pairing removed. Teams asks again next time."); }, MaterialIconKind.LinkOff)), Refresh);
    }
}

// =========================================================================== Performance
public sealed class PerfSill : Sill
{
    public override string Id => "perf";
    public override string Title => "System performance";
    public override MaterialIconKind Icon => MaterialIconKind.Speedometer;

    public override string? BarText
    {
        get
        {
            var p = AppHost.LastPerf;
            if (p == null) return null;
            var parts = new List<string>();
            if (AppHost.Settings.ShowCpu && p.Cpu is { } c) parts.Add($"CPU {c:0}%");
            if (AppHost.Settings.ShowRam) parts.Add($"RAM {p.RamPercent:0}%");
            if (AppHost.Settings.ShowGpu && p.Gpu is { } g) parts.Add($"GPU {g:0}%");
            return string.Join("  ", parts);
        }
    }

    public override Control CreatePanel()
    {
        Control Metric(string name, Func<PerfSample, double?> get, Func<PerfSample, string> detail, Color color)
        {
            var value = U.Title("—");
            var cap = U.Caption("");
            var line = new Polyline { Stroke = new SolidColorBrush(color), StrokeThickness = 2 };
            var canvas = new Canvas { Height = 48, Width = 350, Children = { line } };
            return U.Live(U.Card(U.Col(4, U.Row(8, U.Text(name, 14), value), cap, canvas)), () =>
            {
                var p = AppHost.LastPerf;
                if (p == null) return;
                var v = get(p);
                value.Text = v is { } d ? $"{d:0}%" : "n/a";
                cap.Text = detail(p);
                var pts = AppHost.PerfHistory.Select((s, i) => new Point(i * 350.0 / 59, 48 - (get(s) ?? 0) * 48 / 100)).ToList();
                line.Points = pts;
            });
        }
        return U.Col(8,
            Metric("CPU", p => p.Cpu, _ => $"{Environment.ProcessorCount} logical processors", Color.Parse("#3B82F6")),
            Metric("Memory", p => p.RamPercent, p => $"{Bytes.Format(p.RamUsed)} of {Bytes.Format(p.RamTotal)} in use", Color.Parse("#A855F7")),
            Metric("GPU", p => p.Gpu, p => p.Gpu == null ? "GPU counters aren't available on this PC" : "Busiest GPU engine", Color.Parse("#10B981")),
            U.Btn("Open Task Manager", () => AppHost.Platform.Open("taskmgr.exe"), MaterialIconKind.OpenInNew));
    }
}
