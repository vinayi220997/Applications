using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ledge.App.Platform;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>The bar docked on a screen edge.</summary>
public sealed partial class BarWindow : Window
{
    public IReadOnlyList<Sill> Sills { get; private set; } = Sill.CreateAll();

    /// <summary>Extensions were turned on, off, installed or removed: re-reads the tool list and rebuilds the bar.</summary>
    public void ReloadSills() { Sills = Sill.CreateAll(); Build(); }
    readonly Dictionary<Sill, (Control Container, TextBlock? Text, Button Button)> _items = new();
    readonly Border _root = new();
    /// <summary>The space that holds All tools (where tools in use appear); pop-ups fall back to it as their anchor.</summary>
    StackPanel _main = new();
    /// <summary>Pinned at the start of the row: the profile space (and the island's grip).</summary>
    StackPanel _start = new();
    /// <summary>Pinned at the very end of the bar: More (and the island's Hide / Minimize).</summary>
    StackPanel _end = new();
    readonly List<string> _placed = new();
    /// <summary>3.0: tools that are Smart in the space they were placed in (shown there only while in use).</summary>
    readonly HashSet<string> _smartPlaced = new();
    // smart bar: recently used / live tools in front, kept tools after, the rest in the background (All tools)
    StackPanel _activeHost = new();
    Border _divider = new();
    readonly List<string> _shownActive = new();
    readonly Dictionary<Sill, Border> _timerLines = new();
    static bool Smart => AppHost.Settings.SmartBar;
    /// <summary>Tools currently in the front ("in use") section of the smart bar.</summary>
    public IReadOnlyList<string> ActiveTools => _shownActive;
    public PixelRect DockedRect { get; private set; }
    /// <summary>The open tool panel (its own window since 2.9.0_UI1; the name is kept for extensions).</summary>
    public ToolPanel? OpenFlyout { get; private set; }
    public Control? OpenPanel { get; private set; }
    bool Vertical => Island ? AppHost.Settings.IslandOrientation == IslandOrientation.Vertical : AppHost.Settings.Edge is DockEdge.Left or DockEdge.Right;
    static bool Island => AppHost.Settings.Floating;
    static double IconSize => Math.Clamp(AppHost.Settings.Thickness * 0.5, 14, 30);
    static Thickness ItemPadding => AppHost.Settings.Thickness < 36 ? new Thickness(6, 2) : new Thickness(7, 5);

    public BarWindow()
    {
        Title = "Ledge";
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        Topmost = true;
        CanResize = false;
        Icon = new WindowIcon(AssetLoader("ledge.ico"));
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None };
        Background = Brushes.Transparent;
        Content = _root;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, OnDrop);
        AddHandler(DragDrop.DragOverEvent, (_, e) => e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None);
        InitBarDrag();

        Build();
        AppHost.SettingsChanged += () => { Build(); Dock(); };
        Win11.AccentChanged += () => Avalonia.Threading.Dispatcher.UIThread.Post(Build);
        AppHost.Launcher.Changed += Build;
        AppHost.Tick += RefreshItems;
        AppHost.Activity.Used += _ => Avalonia.Threading.Dispatcher.UIThread.Post(() => ArrangeActive());
        Opened += (_, _) => { AppHost.Platform.HideFromTaskSwitcher(this); Dock(); ApplyCaptureProtection(); };
        AppHost.SettingsChanged += ApplyCaptureProtection;
        Screens.Changed += (_, _) => Dock();
        if (AppHost.Platform is WindowsPlatform wp) wp.BarNeedsLayout += Dock;
        ContextMenu = BuildContextMenu();
        InitIsland();
    }

    static Stream AssetLoader(string name) => Avalonia.Platform.AssetLoader.Open(new Uri($"avares://Ledge/Assets/{name}"));

    public void Dock()
    {
        var all = Screens.All;
        if (all.Count == 0) return;
        if (Island) { DockIsland(); return; }
        StopIslandMotion(); // an island grow/move still running would set the island's size on the docked bar
        SizeToContent = SizeToContent.Manual;
        MaxWidth = double.PositiveInfinity; MaxHeight = double.PositiveInfinity;
        var screen = AppHost.Settings.MonitorIndex < all.Count ? all[AppHost.Settings.MonitorIndex] : Screens.Primary ?? all[0];
        var rect = AppHost.Platform.DockBar(this, AppHost.Settings, screen);
        DockedRect = rect;
        Width = rect.Width / screen.Scaling;
        Height = rect.Height / screen.Scaling;
        Position = rect.Position;
    }

    void ApplyCaptureProtection()
    {
        try { AppHost.Platform.ExcludeFromCapture(this, AppHost.Settings.ProtectFromCapture); } catch (Exception ex) { Log.Error("capture protection", ex); }
    }

    /// <summary>Visible tool buttons in bar order, for Win+Ctrl+number.</summary>
    public void ActivateItem(int index)
    {
        var visible = BarOrder().ToList();
        if (index < 0 || index >= visible.Count) return;
        if (!IsVisible) Toggle();
        Activate();
        ShowPanel(visible[index], _items[visible[index]].Button);
    }

    /// <summary>Ids of the tools on the bar now, in order (Win+Ctrl+1…9 targets).</summary>
    public IReadOnlyList<string> BarOrderIds => BarOrder().Select(s => s.Id).ToList();

    /// <summary>Tools currently on the bar, left to right (top to bottom).</summary>
    IEnumerable<Sill> BarOrder()
    {
        var st = AppHost.Settings;
        var ids = Smart ? _shownActive.Concat(_placed) : _placed;
        foreach (var id in ids)
            if (Sills.FirstOrDefault(s => s.Id == id) is { } sill && _items.TryGetValue(sill, out var it) && it.Container.IsVisible && it.Container.Parent != null)
                yield return sill;
    }

    public Control ShowAllTools(Control? anchor)
    {
        anchor ??= _main;
        OpenFlyout?.Hide();
        var st = AppHost.Settings;
        Control Tile(Sill sill, string? note)
        {
            var label = U.Col(2, U.ToolIcon(sill, 20), new TextBlock { Text = sill.Title, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 80, MaxLines = 2 });
            if (note != null) label.Children.Add(new TextBlock { Text = note, FontSize = 10, Opacity = 0.65, HorizontalAlignment = HorizontalAlignment.Center });
            foreach (var c in label.Children.OfType<Control>()) c.HorizontalAlignment = HorizontalAlignment.Center;
            var tile = new Button
            {
                Width = 86, Height = note == null ? 66 : 76, Background = Brushes.Transparent, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(6),
                Content = label, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            };
            if (!st.EnabledSills.Contains(sill.Id)) tile.Opacity = 0.55;
            ToolTip.SetTip(tile, string.IsNullOrEmpty(sill.Description) ? sill.Title : sill.Description);
            tile.Click += (_, _) => { OpenFlyout?.Hide(); ShowPanel(sill.Id); };
            tile.ContextMenu = ToolMenu(sill);
            tile.Tag = ToolSearchText(sill);
            return tile;
        }
        WrapPanel Grid(IEnumerable<Control> tiles) { var g = new WrapPanel { ItemSpacing = 2, LineSpacing = 2 }; g.Children.AddRange(tiles); return g; }
        Control Section(string title, IEnumerable<Control> tiles)
        {
            var list = tiles.ToList();
            return list.Count == 0 ? new Panel() : U.Col(4, new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeight.SemiBold, Opacity = 0.75 }, Grid(list));
        }

        var body = new StackPanel { Spacing = 10 };
        if (Smart)
        {
            var inUse = _shownActive.Select(id => Sills.FirstOrDefault(x => x.Id == id)).OfType<Sill>().ToList();
            var keptTools = st.EnabledSills.Where(st.IsKept).Select(id => Sills.FirstOrDefault(x => x.Id == id)).OfType<Sill>().ToList();
            var off = Sills.Where(x => !st.EnabledSills.Contains(x.Id)).ToList();
            var rest = Sills.Except(inUse).Except(keptTools).Except(off).ToList();
            string? Left(Sill x) => AppHost.Activity.IsActive(x.Id) ? $"{Math.Ceiling(AppHost.Activity.Remaining(x.Id).TotalMinutes)} min left" : "in use";
            body.Children.Add(Section("In use now", inUse.Select(x => Tile(x, Left(x)))));
            body.Children.Add(Section("In the profile " + st.CurrentProfile.Name, keptTools.Select(x => Tile(x, null))));
            body.Children.Add(Section("More tools", rest.Select(x => Tile(x, null))));
            body.Children.Add(Section("Turned off · right-click to turn on", off.Select(x => Tile(x, null))));
            body.Children.Add(U.Caption($"Tools you open show on the bar as recently used for {st.ActiveToolMinutes} min after you last use them. Right-click a tool to pin it."));
        }
        else body.Children.Add(Grid(Sills.Select(x => Tile(x, null))));

        var (w, h) = PanelSize();
        var head = new DockPanel();
        var actions = U.Row(0,
            U.IconButton(MaterialIconKind.TuneVariant, "Choose and order tools", () => { OpenFlyout?.Hide(); SettingsWindow.ShowTools(); }, 15),
            U.IconButton(MaterialIconKind.Close, "Close", () => OpenFlyout?.Hide(), 15));
        DockPanel.SetDock(actions, Avalonia.Controls.Dock.Right);
        head.Children.Add(actions);
        head.Children.Add(U.Row(8, U.Icon(MaterialIconKind.ViewGridOutline, 18), new TextBlock { Text = "All tools", FontSize = 15, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }));
        // 3.0: search by name, description or category; Enter opens the first match, Esc clears
        var search = new TextBox { Watermark = "Search tools", InnerLeftContent = U.Icon(MaterialIconKind.Magnify, 15).Also(i => { i.Margin = new Thickness(8, 0, 0, 0); i.Opacity = 0.7; }) };
        Avalonia.Automation.AutomationProperties.SetName(search, "Search tools");
        var none = U.Caption("No tool matches. Try another word, or install more tools in Settings › Extensions.");
        none.IsVisible = false;
        body.Children.Add(none);
        List<Button> Tiles() => body.GetLogicalDescendants<Button>().Where(b => b.Tag is string).ToList();
        void Filter()
        {
            var q = (search.Text ?? "").Trim();
            foreach (var t in Tiles()) t.IsVisible = q.Length == 0 || ((string)t.Tag!).Contains(q, StringComparison.OrdinalIgnoreCase);
            foreach (var sec in body.Children.OfType<StackPanel>())
                if (sec.Children.OfType<WrapPanel>().FirstOrDefault() is { } wp) sec.IsVisible = wp.Children.Any(c => c.IsVisible);
            foreach (var cap in body.Children.OfType<TextBlock>()) if (cap != none) cap.IsVisible = q.Length == 0;
            none.IsVisible = q.Length > 0 && !Tiles().Any(t => t.IsVisible);
        }
        search.TextChanged += (_, _) => Filter();
        search.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter && Tiles().FirstOrDefault(t => t.IsVisible) is { } first) { first.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); e.Handled = true; }
            else if (e.Key == Avalonia.Input.Key.Escape && (search.Text ?? "").Length > 0) { search.Text = ""; e.Handled = true; }
        };
        var host = new Border { Width = Math.Min(w, 400), Child = U.Col(8, head, search, U.Scroll(body, h - 44)) };
        OpenToolPanel(host, anchor, "", false);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => search.Focus(), Avalonia.Threading.DispatcherPriority.Loaded);
        return host;
    }

    public void Toggle()
    {
        if (IsVisible) { AppHost.Platform.UndockBar(this); Hide(); }
        else { Show(); Dock(); }
    }

    void ApplyTheme()
    {
        var dark = AppHost.Settings.Theme switch
        {
            ThemeMode.Dark => true,
            ThemeMode.Light => false,
            _ => Application.Current?.ActualThemeVariant == ThemeVariant.Dark,
        };
        if (Application.Current != null)
            Application.Current.RequestedThemeVariant = AppHost.Settings.Theme switch { ThemeMode.Dark => ThemeVariant.Dark, ThemeMode.Light => ThemeVariant.Light, _ => ThemeVariant.Default };
        // UI1: the bar uses the theme preset's surface; glass (Mica / acrylic) lets the desktop show through a little
        var p = Look.Current;
        var surface = Color.Parse(dark ? p.DarkSurface : p.LightSurface);
        var bg = Color.Parse(dark ? p.DarkBg : p.LightBg);
        Color A(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
        var floating = AppHost.Settings.Style == BarStyle.Floating || Island;
        var backdrop = AppHost.Settings.Backdrop;
        _root.Background = new SolidColorBrush(backdrop switch
        {
            Backdrop.Solid => surface,
            Backdrop.Acrylic => A(floating ? surface : bg, floating ? (byte)0xE0 : (byte)0xB0),
            _ => A(surface, floating ? (byte)0xF5 : (byte)0xE6),
        });
        _root.BorderBrush = new SolidColorBrush(Color.FromArgb(dark ? (byte)0x2A : (byte)0x18, dark ? (byte)255 : (byte)0, dark ? (byte)255 : (byte)0, dark ? (byte)255 : (byte)0));
        _root.BorderThickness = floating ? new Thickness(1) : AppHost.Settings.Edge switch
        {
            DockEdge.Bottom => new Thickness(0, 1, 0, 0), DockEdge.Top => new Thickness(0, 0, 0, 1),
            DockEdge.Left => new Thickness(0, 0, 1, 0), _ => new Thickness(1, 0, 0, 0),
        };
        _root.CornerRadius = floating ? new CornerRadius(Look.Radius + 4) : new CornerRadius(0);
        _root.BoxShadow = floating ? BoxShadows.Parse(dark ? "0 2 6 0 #50000000" : "0 2 6 0 #22000000") : default;
        _root.Margin = floating ? new Thickness(4) : new Thickness(0);
        _root.HorizontalAlignment = floating && !Vertical && !Island ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        _root.VerticalAlignment = floating && Vertical && !Island ? VerticalAlignment.Center : VerticalAlignment.Stretch;
        TransparencyLevelHint = floating
            ? new[] { WindowTransparencyLevel.Transparent, WindowTransparencyLevel.None }
            : AppHost.Settings.Backdrop switch
            {
                Backdrop.Solid => new[] { WindowTransparencyLevel.None },
                Backdrop.Acrylic => new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.None },
                _ => new[] { WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None },
            };
    }

    bool _buildPending;

    /// <summary>Rebuilds the bar. While a tool's popup is open the rebuild waits until it closes: rebuilding replaces the
    /// button the popup hangs from, which closed the popup under the user (Launcher "add app", settings saved from a panel).</summary>
    public void Build()
    {
        if (OpenFlyout != null) { _buildPending = true; return; }
        BuildNow();
    }

    void OnFlyoutClosed()
    {
        OpenFlyout = null; OpenPanel = null; OpenCategoryTab = null;
        SetOpenIndicator(null);
        if (_buildPending) { _buildPending = false; BuildNow(); Dock(); }
        else ArrangeActive();
    }

    /// <summary>Runs <paramref name="f"/> (a file picker or dialog opened from a popup) without the popup closing when the
    /// dialog takes the focus, then gives the focus back to the bar so clicking elsewhere closes the popup as usual.</summary>
    public static async Task<T> HoldPopup<T>(Func<Task<T>> f)
    {
        // panels are windows now and don't close when a dialog takes the focus; this only counts open dialogs (so
        // "close when clicking outside" leaves the panel alone) and gives the focus back to the panel afterwards
        var panel = App.Bar?.OpenFlyout;
        HeldPopups++;
        try { return await f(); }
        finally
        {
            HeldPopups--;
            if (panel is { IsOpen: true }) { try { panel.Activate(); } catch { } }
        }
    }

    /// <summary>How many dialogs opened from a popup are open now (for tests).</summary>
    public static int HeldPopups { get; private set; }

    /// <summary>3.0 (B6): how long the last bar build took, and each tool's part when it was slow (for diagnostics).</summary>
    public static string LastBuildTiming { get; private set; } = "";

    void BuildNow()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        _toolMs.Clear();
        try { BuildCore(); }
        finally
        {
            if (!_builtOnce) { _builtOnce = true; Extensions.SafeStart.Loading(""); }
            var ms = sw.ElapsedMilliseconds;
            var slow = _toolMs.Where(x => x.Value >= 20).OrderByDescending(x => x.Value).Take(5).Select(x => $"{x.Key} {x.Value} ms");
            LastBuildTiming = $"bar built in {ms} ms" + (slow.Any() ? " (slow: " + string.Join(", ", slow) + ")" : "");
            if (ms >= 150) Log.Info(LastBuildTiming);
        }
    }
    readonly Dictionary<string, long> _toolMs = new();
    bool _builtOnce;

    void BuildCore()
{
        ApplyTheme();
        _items.Clear();
        _indicators.Clear();
        _placed.Clear();
        var st = AppHost.Settings;
        var profile = st.CurrentProfile;
        var orientation = Vertical ? Orientation.Vertical : Orientation.Horizontal;
        StackPanel Strip() => new() { Orientation = orientation, Spacing = 2, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        _start = Strip();
        _end = Strip();

        _activeHost = Strip();
        _divider = new Border
        {
            Width = Vertical ? 14 : 1, Height = Vertical ? 1 : 14, Margin = Vertical ? new Thickness(0, 4) : new Thickness(4, 0),
            IsVisible = false, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
        };
        _divider.Res(Border.BackgroundProperty, "LedgeStroke");
        _shownActive.Clear();
        _timerLines.Clear();
        _smartPlaced.Clear();

        // every turned-on tool gets its button (tools outside the spaces come to the front while in use)
        var kept = profile.VisibleItems.ToHashSet();
        var buttons = new Dictionary<string, Control>();
        foreach (var id in st.EnabledSills)
        {
            var sill = Sills.FirstOrDefault(s => s.Id == id);
            if (sill == null) continue;
            var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (!_builtOnce) Extensions.SafeStart.Loading("bar:" + id);
            try { buttons[id] = CreateItem(sill, timerLine: !kept.Contains(id)); }
            catch (Exception ex) { if (!Extensions.ToolGuard.Handle(ex)) Log.Error("bar item " + id, ex); }   // one broken tool never empties the bar
            _toolMs[id] = (long)System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        }

        // the profile's spaces
        var spaceStrips = new List<(BarSpaceDef Def, StackPanel Strip)>();
        StackPanel? hostStrip = null;
        foreach (var def in profile.Spaces.Where(x => !x.Hidden))
        {
            var strip = Strip();
            foreach (var item in def.Items)
            {
                if (item == BarProfile.AllToolsItem)
                {
                    if (!st.ShowToolsButton) continue;
                    var all = new Button { Classes = { "bar" }, Content = U.Icon(MaterialIconKind.ViewGridOutline, IconSize), Padding = ItemPadding };
                    ToolTip.SetTip(all, "All tools");
                    Avalonia.Automation.AutomationProperties.SetName(all, "All tools");
                    all.Click += (_, _) => ShowAllTools(all);
                    strip.Children.Add(all);
                    if (Smart && hostStrip == null) { strip.Children.Add(_activeHost); strip.Children.Add(_divider); hostStrip = strip; }
                    continue;
                }
                if (!buttons.TryGetValue(item, out var button)) continue;
                if (button.Parent != null) continue; // one button per tool even when a tool is in two spaces
                strip.Children.Add(button);
                _placed.Add(item);
                if (def.IsSmart(item)) _smartPlaced.Add(item);
                if (Sills.FirstOrDefault(x => x.Id == item) is { } owner)
                    foreach (var extra in owner.ExtraBarButtons(this)) strip.Children.Add(extra);
            }
            spaceStrips.Add((def, strip));
        }
        // tools in use go to the space with All tools; without one, to the profile space (or the first space)
        if (Smart && hostStrip == null)
        {
            hostStrip = profile.ShowProfileSpace || spaceStrips.Count == 0 ? _start : spaceStrips[0].Strip;
            if (hostStrip != _start) { hostStrip.Children.Insert(0, _divider); hostStrip.Children.Insert(0, _activeHost); }
        }
        _main = hostStrip ?? spaceStrips.FirstOrDefault().Strip ?? _start;

        // profile space (pinned first) and More (pinned last)
        if (profile.ShowProfileSpace) _start.Children.Add(ProfileSpace(profile));
        if (Smart && hostStrip == _start) { _start.Children.Add(_activeHost); _start.Children.Add(_divider); }
        var more = new Button { Classes = { "bar" }, Content = U.Icon(MaterialIconKind.DotsHorizontal, IconSize), Padding = ItemPadding };
        ToolTip.SetTip(more, "More");
        Avalonia.Automation.AutomationProperties.SetName(more, "More");
        more.Click += (_, _) => { var m = BuildContextMenu(); m.PlacementTarget = more; m.Open(more); };
        if (st.ShowMoreButton) _end.Children.Add(more);

        if (Island) AddIslandControls(orientation);
        var floating = Island || st.Style == BarStyle.Floating;
        var pad = Vertical ? new Thickness(0, 4) : new Thickness(4, 0);
        _start.Margin = _end.Margin = pad;
        var row = new BarRowPanel(Vertical, spaceStrips.Select(x => !floating && x.Def.Width == SectionWidth.Fill), floating ? SectionPosition.Center : st.PanelPosition, stretch: !floating);
        row.Children.Add(_start);
        foreach (var (def, strip) in spaceStrips)
        {
            strip.Margin = pad;
            row.Children.Add(new SpaceScroller(strip, Vertical, floating ? SectionPosition.Left : def.Align, def.Name) { Space = def });
        }
        row.Children.Add(_end);
        Row = row;
        Control layout = row;
        if (Island) row.Margin = Vertical ? new Thickness(0, 2) : new Thickness(2, 0);
        ContextMenu = BuildContextMenu();
        _islandLayout = layout;
        if (!(Island && AppHost.Settings.IslandMinimized)) _squareGrid = _squareMax = null;
        _root.Child = Island && AppHost.Settings.IslandMinimized ? IslandSquare() : layout;
        ArrangeActive();
        RefreshItems();
    }

    /// <summary>
    /// Smart bar: puts recently used and live tools in the front section (most recent first) and sends idle ones back,
    /// with a short slide/fade. While a popup is open nothing already shown moves, so the popup never jumps.
    /// </summary>
    public void ArrangeActive()
    {
        UpdateSmartInSpaces();
        if (!Smart) return;
        var s = AppHost.Settings;
        var enabled = _items.Keys.Select(k => k.Id).Where(s.EnabledSills.Contains).OrderBy(s.EnabledSills.IndexOf).ToList();
        var live = Sills.Where(x => enabled.Contains(x.Id) && SafeLive(x)).Select(x => x.Id).ToHashSet();
        var plan = SmartLayout.Arrange(enabled, s.EnabledSills.Where(s.IsKept).ToList(), AppHost.Activity.Active(), live, s.MaxActiveTools);
        var want = plan.Active.ToList();
        var popupOpen = OpenFlyout != null;
        if (popupOpen)
        {
            // keep what is shown in place; only add newcomers at the end
            want = _shownActive.Concat(want.Where(id => !_shownActive.Contains(id))).ToList();
        }
        if (!want.SequenceEqual(_shownActive))
        {
            foreach (var gone in _shownActive.Except(want).ToList())
            {
                var c = Container(gone);
                if (c == null) continue;
                var i = _activeHost.Children.IndexOf(c);
                if (i >= 0) _activeHost.Children.Move(i, _activeHost.Children.Count - 1);
                Motion.Out(c, () => { if (!_shownActive.Contains(gone)) _activeHost.Children.Remove(c); UpdateDivider(); }, Vertical ? 0 : 12, Vertical ? 12 : 0);
            }
            for (var idx = 0; idx < want.Count; idx++)
            {
                var c = Container(want[idx]);
                if (c == null) continue;
                var cur = _activeHost.Children.IndexOf(c);
                if (cur < 0)
                {
                    (c.Parent as Panel)?.Children.Remove(c);
                    _activeHost.Children.Insert(Math.Min(idx, _activeHost.Children.Count), Motion.In(c, Vertical ? 0 : -12, Vertical ? -12 : 0));
                }
                else if (cur != idx) { _activeHost.Children.Move(cur, idx); Motion.In(c, Vertical ? 0 : -6, Vertical ? -6 : 0); }
            }
            _shownActive.Clear();
            _shownActive.AddRange(want);
        }
        UpdateDivider();
        foreach (var id in _shownActive)
            if (Sills.FirstOrDefault(x => x.Id == id) is { } sill && _timerLines.TryGetValue(sill, out var line) && _items.TryGetValue(sill, out var it))
            {
                var isLive = live.Contains(id) && !AppHost.Activity.IsActive(id);
                var f = isLive ? 1 : AppHost.Activity.Fraction(id);
                var full = Vertical ? it.Container.Bounds.Height : it.Container.Bounds.Width;
                if (Vertical) line.Height = Math.Max(0, full * f - 8); else line.Width = Math.Max(0, full * f - 8);
                line.Opacity = isLive ? 0.9 : 0.6;
                ToolTip.SetTip(line, isLive ? "In use now" : $"Goes back to All tools in {Math.Ceiling(AppHost.Activity.Remaining(id).TotalMinutes)} min");
            }
    }

    static bool SafeLive(Sill s) { try { return s.IsLive; } catch { return false; } }
    static string? SafeBarText(Sill s) { try { return s.BarText; } catch { return null; } }

    /// <summary>3.0: a Smart tool in a space is hidden unless it was used recently, is running, shows a number or text on the bar (e.g. tasks due today), or its panel is open.</summary>
    bool SmartAsleep(Sill sill) => _smartPlaced.Contains(sill.Id) && !AppHost.Activity.IsActive(sill.Id) && !SafeLive(sill) && string.IsNullOrWhiteSpace(SafeBarText(sill))
        && !(OpenFlyout is ToolPanel tp && (tp.ToolId == sill.Id || OpenCategoryTab == sill.Id));

    void UpdateSmartInSpaces()
    {
        foreach (var id in _smartPlaced)
        {
            if (Sills.FirstOrDefault(x => x.Id == id) is not { } sill || !_items.TryGetValue(sill, out var it)) continue;
            var show = (!AppHost.Settings.ContextAware || SafeRelevant(sill)) && !SmartAsleep(sill);
            if (it.Container.IsVisible == show) continue;
            it.Container.IsVisible = show;
            if (show) Motion.In(it.Container, Vertical ? 0 : -8, Vertical ? -8 : 0);
        }
    }

    static bool SafeRelevant(Sill s) { try { return s.IsRelevant; } catch { return true; } }

    /// <summary>For tests: the tool is in a space as Smart and is shown right now.</summary>
    public bool SmartShown(string id) => _smartPlaced.Contains(id) && Container(id) is { IsVisible: true };

    /// <summary>The bar's row of profile space, spaces and More (for tests).</summary>
    public BarRowPanel? Row { get; private set; }

    Control? Container(string id) => Sills.FirstOrDefault(x => x.Id == id) is { } sill && _items.TryGetValue(sill, out var it) ? it.Container : null;

    void UpdateDivider() => _divider.IsVisible = Smart && _activeHost.Children.Count > 0;

    Control CreateItem(Sill sill, bool timerLine = false)
    {
        var text = Vertical ? null : new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Margin = new Thickness(4, 0, 0, 0) };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(U.ToolIcon(sill, IconSize));
        if (text != null) row.Children.Add(text);
        // UI1: a short accent line under the tool whose panel is open; a small dot while the tool is running
        var indicator = new Border
        {
            Height = Vertical ? 14 : 3, Width = Vertical ? 3 : 14, CornerRadius = new CornerRadius(2), Opacity = 0,
            HorizontalAlignment = Vertical ? HorizontalAlignment.Left : HorizontalAlignment.Center,
            VerticalAlignment = Vertical ? VerticalAlignment.Center : VerticalAlignment.Bottom,
            Margin = Vertical ? new Thickness(-6, 0, 0, 0) : new Thickness(0, 0, 0, -4), IsHitTestVisible = false,
        };
        if (AppHost.Settings.Animations)
            indicator.Transitions = new Avalonia.Animation.Transitions
            {
                new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(160) },
                new Avalonia.Animation.DoubleTransition { Property = WidthProperty, Duration = TimeSpan.FromMilliseconds(200), Easing = new Avalonia.Animation.Easings.CubicEaseOut() },
                new Avalonia.Animation.DoubleTransition { Property = HeightProperty, Duration = TimeSpan.FromMilliseconds(200), Easing = new Avalonia.Animation.Easings.CubicEaseOut() },
            };
        _indicators[sill.Id] = indicator;
        var content = new Grid { Children = { row, indicator } };
        var button = new Button { Classes = { "bar" }, Content = content, Tag = sill.Id, Padding = ItemPadding };
        ToolTip.SetTip(button, sill.Title);
        Avalonia.Automation.AutomationProperties.SetName(button, sill.Title);
        button.Click += (_, _) =>
        {
            if (OpenFlyout is { IsOpen: true } open && open.ToolId == sill.Id) { open.Hide(); return; }   // second click closes
            ShowPanel(sill, button);
        };

        button.ContextMenu = ToolMenu(sill);

        Control container = button;
        var inline = sill.CreateInline(Vertical);
        if (inline != null)
        {
            var sp = new StackPanel { Orientation = Vertical ? Orientation.Vertical : Orientation.Horizontal, Spacing = 0 };
            sp.Children.Add(button);
            sp.Children.Add(inline);
            container = sp;
        }
        if (timerLine)
        {
            // thin accent line under an "in use" tool that shrinks as its time in front runs out
            var line = new Border
            {
                CornerRadius = new CornerRadius(1), Background = Accent,
                Width = Vertical ? 2 : 0, Height = Vertical ? 0 : 2,
                HorizontalAlignment = Vertical ? HorizontalAlignment.Left : HorizontalAlignment.Center,
                VerticalAlignment = Vertical ? VerticalAlignment.Center : VerticalAlignment.Bottom,
            };
            if (AppHost.Settings.Animations)
                line.Transitions = new Avalonia.Animation.Transitions
                {
                    new Avalonia.Animation.DoubleTransition { Property = WidthProperty, Duration = TimeSpan.FromMilliseconds(600) },
                    new Avalonia.Animation.DoubleTransition { Property = HeightProperty, Duration = TimeSpan.FromMilliseconds(600) },
                };
            var g = new Grid();
            g.Children.Add(container);
            g.Children.Add(line);
            _timerLines[sill] = line;
            container = g;
        }
        _items[sill] = (container, text, button);
        return container;
    }

    static IBrush Accent => new SolidColorBrush(Win11.Accent);

    readonly Dictionary<string, Border> _indicators = new();
    string? _openTool;

    /// <summary>Marks the tool whose panel is open (accent tint + line) and running tools (small dot).</summary>
    void SetOpenIndicator(string? id)
    {
        _openTool = string.IsNullOrEmpty(id) ? null : id;
        UpdateIndicators();
    }

    void UpdateIndicators()
    {
        foreach (var (sill, item) in _items)
        {
            var open = sill.Id == _openTool;
            item.Button.Classes.Set("open", open);
            if (!_indicators.TryGetValue(sill.Id, out var ind)) continue;
            var running = !open && SafeLive(sill);
            var len = open ? 14 : 5;
            if (Vertical) { ind.Height = len; ind.Width = 3; } else { ind.Width = len; ind.Height = 3; }
            ind.Opacity = open ? 1 : running ? 0.55 : 0;
            ind.Res(Border.BackgroundProperty, open ? "LedgeAccent" : "LedgeText2");
        }
    }

    ContextMenu ToolMenu(Sill sill)
    {
        MenuItem Item(string header, Action a) { var m = new MenuItem { Header = header }; m.Click += (_, _) => U.Safe(a); return m; }
        var st = AppHost.Settings;
        var kept = st.IsKept(sill.Id);
        var profile = st.CurrentProfile;
        var menu = new ContextMenu();
        menu.Items.Add(Item("Open " + sill.Title, () => ShowPanel(sill.Id)));
        var on = AppHost.Settings.EnabledSills.Contains(sill.Id);
        if (!on) menu.Items.Add(Item("Turn on this tool", () => SetToolEnabled(sill.Id, true)));
        else if (profile.Spaces.Count > 0)
        {
            // which space of this profile the tool is in; one tool per profile moves it, otherwise it's added
            var spaces = new MenuItem { Header = kept ? "Space" : "Add to a space" };
            foreach (var sp in profile.Spaces)
            {
                var target = sp;
                var inIt = sp.Items.Contains(sill.Id);
                spaces.Items.Add(Item((inIt ? "✓ " : "") + sp.Name, () => PutInSpace(sill.Id, target, !inIt)));
            }
            menu.Items.Add(spaces);
            if (st.IsPinned(sill.Id)) menu.Items.Add(Item("Unpin (Smart: shows only while you use it)", () => TogglePinned(sill.Id)));
            else menu.Items.Add(Item(kept ? "Pin (always on the bar)" : "Pin to the bar", () => TogglePinned(sill.Id)));
        }
        if (on) menu.Items.Add(Item("Turn off this tool", () => SetToolEnabled(sill.Id, false)));
        menu.Items.Add(Item("Settings…", () => SettingsWindow.ShowPage(SettingsPageFor(sill.Id))));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("All tools…", () => ShowAllTools(_main)));
        return menu;
    }

    /// <summary>
    /// Turns a tool on or off (3.0, P3): the tool's extension switch is the only on/off, so this is the same as the
    /// switch in Settings › Extensions. Turning on puts the tool back in the profile's main space when it is in none.
    /// </summary>
    public static void SetToolEnabled(string id, bool on)
    {
        var owner = Extensions.ExtensionManager.OwnerOf(id);
        if (owner == null) { Toast.Show("This tool isn't installed. Install it in Settings › Extensions.", error: true, seconds: 4); return; }
        if (owner.Enabled != on) Extensions.ExtensionManager.SetEnabled(owner, on);
        AppHost.SaveSettings();
        Toast.Show(on ? $"{owner.Manifest.Name} is on" : $"{owner.Manifest.Name} is off. Turn it on again in Settings › Extensions", seconds: 3);
    }

    /// <summary>Keeps a tool on the bar (in the profile's main space) or takes it off every space of the profile.</summary>
    public static void TogglePinned(string id)
    {
        // 3.0: Pinned = always shown in its space; unpinning keeps it in the space as Smart (shown only while in use)
        var p = AppHost.Settings.CurrentProfile;
        var spaces = p.Spaces.Where(x => !x.Hidden && x.Items.Contains(id)).ToList();
        if (spaces.Count > 0)
        {
            var makePinned = !spaces.Any(x => x.IsPinned(id));
            foreach (var sp in spaces) sp.Set(id, makePinned);
            AppHost.SaveSettings();
            Toast.Show(makePinned ? $"Pinned in {spaces[0].Name}: always on the bar." : $"Smart in {spaces[0].Name}: it shows there only while you use it.", seconds: 3);
        }
        else if (p.MainSpace is { } main) PutInSpace(id, main, true);
    }

    /// <summary>Puts a tool in a space of the active profile (or takes it out). With "one tool per profile" it leaves its other space.</summary>
    public static void PutInSpace(string id, BarSpaceDef space, bool add)
    {
        var st = AppHost.Settings;
        if (add)
        {
            var wasSmart = st.CurrentProfile.Spaces.Any(sp => sp.IsSmart(id));
            if (st.OneToolPerProfile) foreach (var sp in st.CurrentProfile.Spaces) if (sp != space) sp.Remove(id);
            space.Set(id, pinned: !wasSmart);
            if (!st.EnabledSills.Contains(id)) st.EnabledSills.Add(id);
        }
        else space.Remove(id);
        AppHost.SaveSettings();
        Toast.Show(add ? $"In the space {space.Name}" : $"Taken out of {space.Name}", seconds: 2);
    }

    public static string SettingsPageFor(string id) => id switch
    {
        "clipboard" => "clipboard", "deck" => "deck", "selection" => "selection", "text" => "ai", "units" => "currency",
        "media" => "media", "reminder" => "reminders", "pomodoro" => "focus", "calendar" => "clock", "perf" => "perf",
        "awake" => "awake", "ruler" => "ruler", "screenshot" => "screenshot", "ocr" => "ocr", "record" => "record", "currency" => "currency",
        _ when id.StartsWith("ext:") && Extensions.ExtensionManager.OwnerOf(id) is { Origin: ExtensionOrigin.ThirdParty } o => "x:" + o.Id,
        _ when id.StartsWith("ext:") => "extensions",
        _ => "personalization",
    };

    void RefreshItems()
    {
        foreach (var (sill, (container, text, button)) in _items)
        {
            try
            {
                container.IsVisible = (!AppHost.Settings.ContextAware || sill.IsRelevant) && !SmartAsleep(sill);
                var t = sill.BarText;
                if (text != null)
                {
                    text.Text = t ?? "";
                    text.IsVisible = !string.IsNullOrEmpty(t) || AppHost.Settings.ShowLabels;
                    if (string.IsNullOrEmpty(t) && AppHost.Settings.ShowLabels) text.Text = sill.Title;
                }
                ToolTip.SetTip(button, string.IsNullOrEmpty(t) ? sill.Title : $"{sill.Title}: {t}");
            }
            catch (Exception ex) { if (!Extensions.ToolGuard.Handle(ex)) Log.Error("refresh " + sill.Id, ex); }
        }
        try { ArrangeActive(); } catch (Exception ex) { Log.Error("arrange", ex); }
        try { UpdateIndicators(); } catch (Exception ex) { Log.Error("indicators", ex); }
    }

    PlacementMode Placement => Island ? IslandPlacement() : AppHost.Settings.Edge switch
    {
        DockEdge.Top => PlacementMode.Bottom,
        DockEdge.Left => PlacementMode.Right,
        DockEdge.Right => PlacementMode.Left,
        _ => PlacementMode.Top,
    };

    public Control? ShowPanel(string id)
    {
        var sill = Sills.FirstOrDefault(s => s.Id == id);
        if (sill == null) return null;
        // a background tool comes to the front first, so the popup opens above its own button
        OpenFlyout?.Hide();
        AppHost.Activity.Touch(sill.Id);
        ArrangeActive();
        UpdateLayout();
        var anchor = _items.TryGetValue(sill, out var item) && item.Container.IsVisible && item.Button.IsAttachedToVisualTree() ? (Control)item.Button : _main;
        return ShowPanel(sill, anchor);
    }

    /// <summary>3.0 (M1–M9): the tools of <paramref name="sill"/>'s category that are installed and on (2 or more = tabs).</summary>
    public List<Sill> CategoryMembers(Sill sill)
    {
        var cat = ToolCategories.Of(sill.Id);
        if (cat == null) return new List<Sill> { sill };
        var list = cat.Tools.Select(id => id == sill.Id ? sill : Sills.FirstOrDefault(s => s.Id == id)).OfType<Sill>().ToList();
        return list.Count == 0 ? new List<Sill> { sill } : list;
    }

    /// <summary>The tab currently shown in an open category panel (null when the open panel has no tabs).</summary>
    public string? OpenCategoryTab { get; private set; }

    public Control ShowPanel(Sill sill, Control anchor)
    {
        OpenFlyout?.Hide();
        if (!anchor.IsAttachedToVisualTree())   // a rebuild that waited for the old popup has replaced the buttons
            anchor = _items.TryGetValue(sill, out var it) && it.Button.IsAttachedToVisualTree() ? it.Button : _main;
        OpenCategoryTab = null;
        var members = CategoryMembers(sill);
        if (members.Count >= 2) return ShowCategoryPanel(sill, members, anchor);
        AppHost.Activity.Touch(sill.Id);
        AppHost.Settings.CountUse(sill.Id, DateTime.Now);
        AppHost.Settings.Save();
        var (w, h) = PanelSize();
        var slot = new ContentControl();
        void Fill() => slot.Content = U.Scroll(CreatePanelSafe(sill), h);
        Fill();
        var host = new Border
        {
            Width = w,
            Child = U.Col(8, PanelHeader(sill, refresh: Fill), slot),
        };
        OpenToolPanel(host, anchor, sill.Id, sill.SensitivePanel && AppHost.Settings.ExcludeFromScreenCapture);
        return host;
    }

    /// <summary>
    /// 3.0 (M1–M9): one panel for a category, with a tab per widget (tool). It opens on the widget that was clicked; the
    /// header's settings and side-panel buttons follow the tab that is shown.
    /// </summary>
    Control ShowCategoryPanel(Sill first, List<Sill> members, Control anchor)
    {
        var cat = ToolCategories.Of(first.Id)!;
        var (w, h) = PanelSize();
        var content = new ContentControl();
        var headerSlot = new ContentControl();
        var current = first;
        void Show(Sill s)
        {
            current = s;
            OpenCategoryTab = s.Id;
            var panel = CreatePanelSafe(s);
            AppHost.Activity.Touch(s.Id);
            AppHost.Settings.CountUse(s.Id, DateTime.Now);
            AppHost.Settings.Save();
            headerSlot.Content = PanelHeader(s, cat.Title, refresh: () => content.Content = U.Scroll(CreatePanelSafe(s), h - 44));
            content.Content = U.Scroll(panel, h - 44);
        }
        var tabs = Kit.Segments(members.Select(m => ToolCategories.TabTitle(m.Id, m.Title)).ToList(), members.IndexOf(first),
            i => { if (i >= 0 && i < members.Count && members[i] != current) Show(members[i]); },
            members.Select(m => m.Icon).ToList());
        Avalonia.Automation.AutomationProperties.SetName(tabs, cat.Title + " tabs");
        Show(first);
        var host = new Border { Width = w, Child = U.Col(8, headerSlot, tabs, content) };
        OpenToolPanel(host, anchor, first.Id, members.Any(m => m.SensitivePanel) && AppHost.Settings.ExcludeFromScreenCapture);
        return host;
    }

    /// <summary>Opens <paramref name="host"/> as the tool panel next to <paramref name="anchor"/>.</summary>
    void OpenToolPanel(Control host, Control anchor, string toolId, bool sensitive)
    {
        var panel = new ToolPanel(host, anchor, Placement, toolId);
        panel.Opened += (_, _) =>
        {
            if (AppHost.Settings.ProtectFromCapture || sensitive) { try { AppHost.Platform.ExcludeFromCapture(panel, true); } catch (Exception ex) { Log.Error("panel capture", ex); } }
        };
        panel.Dismissed += () => { if (OpenFlyout == panel) OnFlyoutClosed(); };
        OpenFlyout = panel;
        OpenPanel = host;
        SetOpenIndicator(toolId);
        panel.Show();
    }

    /// <summary>The popup's rectangle on screen in physical pixels (null when it isn't shown).</summary>
    public static PixelRect? ScreenRectOf(Control host)
    {
        if (!host.IsAttachedToVisualTree() || TopLevel.GetTopLevel(host) is not { } tl) return null;
        var p = host.PointToScreen(new Point(0, 0));
        var sc = tl.RenderScaling;
        return new PixelRect(p.X, p.Y, (int)Math.Round(host.Bounds.Width * sc), (int)Math.Round(host.Bounds.Height * sc));
    }

    /// <summary>Popup size from the screen: wider on big screens, never taller than ~70% of the work area.</summary>
    (double W, double H) PanelSize()
    {
        var sc = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (sc == null) return (400, 560);
        var wa = sc.WorkingArea.Size.ToSize(sc.Scaling);
        return (Math.Clamp(wa.Width * 0.24, 360, 460), Math.Clamp(wa.Height * 0.68 - 60, 300, 720));
    }

    /// <summary>Compact Fluent header: icon and title on the left, keep-on-bar, settings and close on the right.</summary>
    /// <summary>What "Search tools" looks in: the tool's name, description, category and its extension's name.</summary>
    internal static string ToolSearchText(Sill s)
    {
        var parts = new List<string> { s.Title, s.Id };
        try { parts.Add(s.Description); } catch { }
        if (ToolCategories.Of(s.Id) is { } c) parts.Add(c.Title);
        if (s is Extensions.ExtensionSill es) parts.Add(es.Extension.Manifest.Name);
        return string.Join(" | ", parts);
    }

    /// <summary>A tool's panel; a broken tool shows a short message instead.</summary>
    internal static Control CreatePanelSafe(Sill sill)
    {
        try { return sill.CreatePanel(); }
        catch (Exception ex) { if (!Extensions.ToolGuard.Handle(ex)) Log.Error("panel " + sill.Id, ex); return U.Text("This panel failed to open: " + ex.Message); }
    }

    Control PanelHeader(Sill sill, string? titleText = null, Action? refresh = null)
    {
        var title = new TextBlock { Text = titleText ?? sill.Title, FontSize = 15, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var left = U.Row(8, U.ToolIcon(sill, 18), title);
        left.VerticalAlignment = VerticalAlignment.Center;
        var kept = AppHost.Settings.IsPinned(sill.Id);
        var actions = U.Row(0);
        // 3.0: Refresh builds the panel again from the tool's current data (for data that arrives late)
        if (refresh != null) actions.Children.Add(U.IconButton(MaterialIconKind.Refresh, "Refresh " + sill.Title, () => U.Safe(refresh), 15));
        actions.Children.Add(U.IconButton(kept ? MaterialIconKind.Pin : MaterialIconKind.PinOutline,
            kept ? "Pinned: always on the bar. Click to make it Smart (shown only while you use it)" : "Pin: always on the bar", () => { OpenFlyout?.Hide(); TogglePinned(sill.Id); }, 15));
        // Maximum view: the same tool in the bigger side panel (with Clipboard history and Copy Deck tabs)
        var max = U.IconButton(MaterialIconKind.ArrowExpand, "Side panel (bigger panel at the side of the screen, with tabs)", () => { OpenFlyout?.Hide(); SidePanelWindow.Open(sill.Id); }, 15);
        Avalonia.Automation.AutomationProperties.SetName(max, "Maximum");
        actions.Children.Add(max);
        actions.Children.Add(U.IconButton(MaterialIconKind.CogOutline, sill.Title + " settings", () => { OpenFlyout?.Hide(); SettingsWindow.ShowPage(SettingsPageFor(sill.Id)); }, 15));
        actions.Children.Add(U.IconButton(MaterialIconKind.Close, "Close", () => OpenFlyout?.Hide(), 15));
        var dp = new DockPanel();
        DockPanel.SetDock(actions, Avalonia.Controls.Dock.Right);
        dp.Children.Add(actions);
        dp.Children.Add(left);
        return dp;
    }

    void OnDrop(object? sender, DragEventArgs e)
    {
        var files = e.Data.GetFiles()?.Select(f => f.TryGetLocalPath()).Where(p => p != null).Cast<string>().ToList();
        if (files is not { Count: > 0 }) return;
        foreach (var s in Sills)
            if (AppHost.Settings.EnabledSills.Contains(s.Id) && s.AcceptDrop(files)) { ShowPanel(s.Id); return; }
        Toast.Show("Drop images here to resize or convert them, or add files to a launcher group from its panel.");
    }

    ContextMenu BuildContextMenu()
    {
        MenuItem Item(string header, Action a) { var m = new MenuItem { Header = header }; m.Click += (_, _) => U.Safe(a); return m; }
        var dock = new MenuItem { Header = "Dock to" };
        foreach (var edge in Enum.GetValues<DockEdge>())
            dock.Items.Add(Item(edge.ToString(), () => { AppHost.Settings.Edge = edge; AppHost.Settings.Floating = false; AppHost.SaveSettings(); }));
        dock.Items.Add(Item("Floating", () => { AppHost.Settings.Floating = true; AppHost.SaveSettings(); }));
        return new ContextMenu
        {
            Items =
            {
                Item("What's new", () => SettingsWindow.ShowPage("about")),
                Item("All tools…", () => ShowAllTools(_main)),
                ProfilesMenuItem(),
                Item("Settings…", SettingsWindow.ShowSingle),
                dock,
                IslandMenu(),
                Item("Hide bar (" + AppHost.Settings.ToggleHotkey + " to show)", Toggle),
                new Separator(),
                Item("Exit Ledge", () => App.Exit()),
            },
        };
    }

    protected override void OnClosed(EventArgs e)
    {
        AppHost.Platform.UndockBar(this);
        base.OnClosed(e);
    }
}

