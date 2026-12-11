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
    // smart bar: recently used / live tools in front, kept tools after, the rest in the background (All tools)
    StackPanel _activeHost = new();
    Border _divider = new();
    readonly List<string> _shownActive = new();
    readonly Dictionary<Sill, Border> _timerLines = new();
    static bool Smart => AppHost.Settings.SmartBar;
    /// <summary>Tools currently in the front ("in use") section of the smart bar.</summary>
    public IReadOnlyList<string> ActiveTools => _shownActive;
    public PixelRect DockedRect { get; private set; }
    public Flyout? OpenFlyout { get; private set; }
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
            var label = U.Col(2, U.Icon(sill.Icon, 20), new TextBlock { Text = sill.Title, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 80, MaxLines = 2 });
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
            body.Children.Add(U.Caption($"Tools you open come to the front of the bar for {st.ActiveToolMinutes} min after you last use them. Right-click a tool to keep it on the bar."));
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
        var host = new Border { Width = Math.Min(w, 400), Padding = new Thickness(2), Child = U.Col(8, head, U.Scroll(body, h)) };
        Motion.In(host, 0, Placement == PlacementMode.Bottom ? -8 : 8);
        var flyout = new LedgeFlyout { Content = host, Placement = Placement, ShowMode = FlyoutShowMode.Standard };
        flyout.Opened += (_, _) =>
        {
            if (AppHost.Settings.ProtectFromCapture && TopLevel.GetTopLevel(host) is { } tl) AppHost.Platform.ExcludeFromCapture(tl, true);
            Dispatcher.UIThread.Post(() => AvoidSidePanel(flyout, host), DispatcherPriority.Background);
        };
        flyout.Closed += (_, _) => { if (OpenFlyout == flyout) OnFlyoutClosed(); };
        OpenFlyout = flyout; OpenPanel = host;
        flyout.ShowAt(anchor);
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
        _root.Background = new SolidColorBrush(dark ? Color.Parse("#D91C1C20") : Color.Parse("#E6F4F4F6"));
        _root.BorderBrush = new SolidColorBrush(dark ? Color.Parse("#33FFFFFF") : Color.Parse("#22000000"));
        var floating = AppHost.Settings.Style == BarStyle.Floating || Island;
        _root.BorderThickness = floating ? new Thickness(1) : AppHost.Settings.Edge switch
        {
            DockEdge.Bottom => new Thickness(0, 1, 0, 0), DockEdge.Top => new Thickness(0, 0, 0, 1),
            DockEdge.Left => new Thickness(0, 0, 1, 0), _ => new Thickness(1, 0, 0, 0),
        };
        _root.CornerRadius = Island ? new CornerRadius(AppHost.Settings.Style == BarStyle.Floating ? 12 : 6) : floating ? new CornerRadius(12) : new CornerRadius(0);
        _root.Margin = floating ? new Thickness(4) : new Thickness(0);
        _root.HorizontalAlignment = floating && !Vertical && !Island ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        _root.VerticalAlignment = floating && Vertical && !Island ? VerticalAlignment.Center : VerticalAlignment.Stretch;
        if (floating) _root.Background = new SolidColorBrush(dark ? Color.Parse("#F01E1E22") : Color.Parse("#F5F7F7F9"));
        if (Island) _root.Background = new SolidColorBrush(AppHost.Settings.Backdrop switch
        {
            Backdrop.Solid => dark ? Color.Parse("#FF202024") : Color.Parse("#FFF3F3F5"),
            Backdrop.Acrylic => dark ? Color.Parse("#D0202024") : Color.Parse("#D8F3F3F5"),
            _ => dark ? Color.Parse("#F01E1E22") : Color.Parse("#F5F7F7F9"),
        });
        if (!floating && AppHost.Settings.Backdrop == Backdrop.Solid) _root.Background = new SolidColorBrush(dark ? Color.Parse("#FF202024") : Color.Parse("#FFF3F3F5"));
        if (!floating && AppHost.Settings.Backdrop == Backdrop.Acrylic) _root.Background = new SolidColorBrush(dark ? Color.Parse("#99202024") : Color.Parse("#A6F3F3F5"));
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
        OpenFlyout = null; OpenPanel = null;
        if (_buildPending) { _buildPending = false; BuildNow(); Dock(); }
        else ArrangeActive();
    }

    /// <summary>Runs <paramref name="f"/> (a file picker or dialog opened from a popup) without the popup closing when the
    /// dialog takes the focus, then gives the focus back to the bar so clicking elsewhere closes the popup as usual.</summary>
    public static async Task<T> HoldPopup<T>(Func<Task<T>> f)
    {
        var bar = App.Bar;
        var fl = bar?.OpenFlyout as LedgeFlyout;
        var was = fl?.Inner.IsLightDismissEnabled ?? true;
        if (fl != null) fl.Inner.IsLightDismissEnabled = false;
        HeldPopups++;
        try { return await f(); }
        finally
        {
            HeldPopups--;
            if (fl != null)
            {
                fl.Inner.IsLightDismissEnabled = was;
                if (fl.IsOpen) { try { bar!.Activate(); } catch { } }
            }
        }
    }

    /// <summary>How many dialogs opened from a popup are open now (for tests).</summary>
    public static int HeldPopups { get; private set; }

    void BuildNow()
    {
        ApplyTheme();
        _items.Clear();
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
            Background = new SolidColorBrush(Color.FromArgb(0x50, 0x80, 0x80, 0x80)), IsVisible = false, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
        };
        _shownActive.Clear();
        _timerLines.Clear();

        // every turned-on tool gets its button (tools outside the spaces come to the front while in use)
        var kept = profile.AllItems.ToHashSet();
        var buttons = new Dictionary<string, Control>();
        foreach (var id in st.EnabledSills)
        {
            var sill = Sills.FirstOrDefault(s => s.Id == id);
            if (sill == null) continue;
            if (sill is CopyDeckSill && !st.DeckEnabled) continue;
            buttons[id] = CreateItem(sill, timerLine: !kept.Contains(id));
        }

        // the profile's spaces
        var spaceStrips = new List<(BarSpaceDef Def, StackPanel Strip)>();
        StackPanel? hostStrip = null;
        foreach (var def in profile.Spaces)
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
                if (Sills.FirstOrDefault(x => x.Id == item) is LauncherSill)
                    foreach (var g in AppHost.Launcher.Groups) strip.Children.Add(LauncherSill.GroupButton(g, this));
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
            row.Children.Add(new SpaceScroller(strip, Vertical, floating ? SectionPosition.Left : def.Align, def.Name));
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

    /// <summary>The bar's row of profile space, spaces and More (for tests).</summary>
    public BarRowPanel? Row { get; private set; }

    Control? Container(string id) => Sills.FirstOrDefault(x => x.Id == id) is { } sill && _items.TryGetValue(sill, out var it) ? it.Container : null;

    void UpdateDivider() => _divider.IsVisible = Smart && _activeHost.Children.Count > 0;

    Control CreateItem(Sill sill, bool timerLine = false)
    {
        var text = Vertical ? null : new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Margin = new Thickness(4, 0, 0, 0) };
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(U.Icon(sill.Icon, IconSize));
        if (text != null) content.Children.Add(text);
        var button = new Button { Classes = { "bar" }, Content = content, Tag = sill.Id, Padding = ItemPadding };
        ToolTip.SetTip(button, sill.Title);
        Avalonia.Automation.AutomationProperties.SetName(button, sill.Title);
        button.Click += (_, _) => ShowPanel(sill, button);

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
            if (kept) menu.Items.Add(Item(Smart ? "Take off the bar (back to All tools)" : "Take off the bar", () => TogglePinned(sill.Id)));
        }
        if (on) menu.Items.Add(Item("Turn off this tool", () => SetToolEnabled(sill.Id, false)));
        menu.Items.Add(Item("Settings…", () => SettingsWindow.ShowPage(SettingsPageFor(sill.Id))));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("All tools…", () => ShowAllTools(_main)));
        return menu;
    }

    /// <summary>Turns a tool on (back at its usual place, kept on the bar) or off.</summary>
    public static void SetToolEnabled(string id, bool on)
    {
        var s = AppHost.Settings;
        if (on && !s.EnabledSills.Contains(id))
        {
            var pos = Array.IndexOf(LedgeSettings.AllSills, id);
            var before = LedgeSettings.AllSills.Take(pos).LastOrDefault(s.EnabledSills.Contains);
            s.EnabledSills.Insert(before == null ? 0 : s.EnabledSills.IndexOf(before) + 1, id);
            if (!s.PinnedSills.Contains(id)) s.PinnedSills.Add(id);
            if (!s.IsKept(id) && s.CurrentProfile.MainSpace is { } main) main.Items.Add(id);
        }
        else if (!on) s.EnabledSills.Remove(id);
        AppHost.SaveSettings();
        Toast.Show(on ? "Tool turned on and kept on the bar" : "Tool turned off. Turn it back on from All tools or Settings › Personalization", seconds: 3);
    }

    /// <summary>Keeps a tool on the bar (in the profile's main space) or takes it off every space of the profile.</summary>
    public static void TogglePinned(string id)
    {
        var p = AppHost.Settings.CurrentProfile;
        if (p.SpaceOf(id) != null)
        {
            foreach (var sp in p.Spaces) sp.Items.Remove(id);
            AppHost.SaveSettings();
            Toast.Show(Smart ? "Moved to All tools. It comes to the front while you use it." : "Taken off the bar. Open it from All tools.", seconds: 2);
        }
        else if (p.MainSpace is { } main) PutInSpace(id, main, true);
    }

    /// <summary>Puts a tool in a space of the active profile (or takes it out). With "one tool per profile" it leaves its other space.</summary>
    public static void PutInSpace(string id, BarSpaceDef space, bool add)
    {
        var st = AppHost.Settings;
        if (add)
        {
            if (st.OneToolPerProfile) foreach (var sp in st.CurrentProfile.Spaces) sp.Items.Remove(id);
            if (!space.Items.Contains(id)) space.Items.Add(id);
            if (!st.EnabledSills.Contains(id)) st.EnabledSills.Add(id);
        }
        else space.Items.Remove(id);
        AppHost.SaveSettings();
        Toast.Show(add ? $"In the space {space.Name}" : $"Taken out of {space.Name}", seconds: 2);
    }

    public static string SettingsPageFor(string id) => id switch
    {
        "clipboard" => "clipboard", "deck" => "deck", "selection" => "selection", "text" => "ai", "units" => "currency",
        "media" => "media", "reminder" => "reminders", "pomodoro" => "focus", "calendar" => "clock", "perf" => "perf",
        "awake" => "awake", "ruler" => "ruler", "screenshot" => "screenshot", "ocr" => "ocr", "record" => "record", "currency" => "currency",
        _ when id.StartsWith("ext:") => "extensions",
        _ => "personalization",
    };

    void RefreshItems()
    {
        foreach (var (sill, (container, text, button)) in _items)
        {
            try
            {
                container.IsVisible = !AppHost.Settings.ContextAware || sill.IsRelevant;
                var t = sill.BarText;
                if (text != null)
                {
                    text.Text = t ?? "";
                    text.IsVisible = !string.IsNullOrEmpty(t) || AppHost.Settings.ShowLabels;
                    if (string.IsNullOrEmpty(t) && AppHost.Settings.ShowLabels) text.Text = sill.Title;
                }
                ToolTip.SetTip(button, string.IsNullOrEmpty(t) ? sill.Title : $"{sill.Title}: {t}");
            }
            catch (Exception ex) { Log.Error("refresh " + sill.Id, ex); }
        }
        try { ArrangeActive(); } catch (Exception ex) { Log.Error("arrange", ex); }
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

    public Control ShowPanel(Sill sill, Control anchor)
    {
        OpenFlyout?.Hide();
        if (!anchor.IsAttachedToVisualTree())   // a rebuild that waited for the old popup has replaced the buttons
            anchor = _items.TryGetValue(sill, out var it) && it.Button.IsAttachedToVisualTree() ? it.Button : _main;
        Control panel;
        try { panel = sill.CreatePanel(); }
        catch (Exception ex) { Log.Error("panel " + sill.Id, ex); panel = U.Text("This panel failed to open: " + ex.Message); }
        AppHost.Activity.Touch(sill.Id);
        AppHost.Settings.CountUse(sill.Id, DateTime.Now);
        AppHost.Settings.Save();
        var (w, h) = PanelSize();
        var host = new Border
        {
            Width = w,
            Padding = new Thickness(2),
            Child = U.Col(8, PanelHeader(sill), U.Scroll(panel, h)),
        };
        Motion.In(host, 0, Placement == PlacementMode.Bottom ? -8 : 8);
        var flyout = new LedgeFlyout { Content = host, Placement = Placement, ShowMode = FlyoutShowMode.Standard };
        flyout.Opened += (_, _) =>
        {
            if ((AppHost.Settings.ProtectFromCapture || (sill.SensitivePanel && AppHost.Settings.ExcludeFromScreenCapture)) && TopLevel.GetTopLevel(host) is { } tl)
                AppHost.Platform.ExcludeFromCapture(tl, true);
            Dispatcher.UIThread.Post(() => AvoidSidePanel(flyout, host), DispatcherPriority.Background);
        };
        flyout.Closed += (_, _) => { if (OpenFlyout == flyout) OnFlyoutClosed(); };
        OpenFlyout = flyout;
        OpenPanel = host;
        flyout.ShowAt(anchor);
        return host;
    }

    /// <summary>The popup's rectangle on screen in physical pixels (null when it isn't shown).</summary>
    public static PixelRect? ScreenRectOf(Control host)
    {
        if (!host.IsAttachedToVisualTree() || TopLevel.GetTopLevel(host) is not { } tl) return null;
        var p = host.PointToScreen(new Point(0, 0));
        var sc = tl.RenderScaling;
        return new PixelRect(p.X, p.Y, (int)Math.Round(host.Bounds.Width * sc), (int)Math.Round(host.Bounds.Height * sc));
    }

    /// <summary>"Reserve Screen Window": a pop-up that would open over the Maximum view's strip moves beside it instead.</summary>
    public static void AvoidSidePanel(Flyout flyout, Control host, int attempt = 0)
    {
        if (!AppHost.Settings.ExpandedReserve || SidePanelWindow.ReservedRect is not { } r || ScreenRectOf(host) is not { } p) return;
        if (p.Right <= r.X || p.X >= r.Right) return;
        var sc = TopLevel.GetTopLevel(host)!.RenderScaling;
        var gap = (int)Math.Round(6 * sc);
        double dx = AppHost.Settings.ExpandedSide != "Left" ? -(p.Right - r.X + gap) : r.Right - p.X + gap;
        flyout.HorizontalOffset += dx / sc;
        if (flyout is LedgeFlyout lf) lf.Inner.HorizontalOffset = flyout.HorizontalOffset; // moves the open popup
        // the popup may be nudged by screen-edge constraints: check again once it has moved
        if (attempt < 3) Dispatcher.UIThread.Post(() => AvoidSidePanel(flyout, host, attempt + 1), DispatcherPriority.Background);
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
    Control PanelHeader(Sill sill)
    {
        var title = new TextBlock { Text = sill.Title, FontSize = 15, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var left = U.Row(8, U.Icon(sill.Icon, 18), title);
        left.VerticalAlignment = VerticalAlignment.Center;
        var kept = AppHost.Settings.PinnedSills.Contains(sill.Id);
        var actions = U.Row(0);
        if (Smart)
            actions.Children.Add(U.IconButton(kept ? MaterialIconKind.Pin : MaterialIconKind.PinOutline,
                kept ? "Kept on the bar. Click to show it only while in use" : "Keep on the bar", () => { OpenFlyout?.Hide(); TogglePinned(sill.Id); }, 15));
        // Maximum view: the same tool in the bigger side panel (with Clipboard history and Copy Deck tabs)
        var max = U.IconButton(MaterialIconKind.ArrowExpand, "Maximum view (bigger panel at the side of the screen, with tabs)", () => { OpenFlyout?.Hide(); SidePanelWindow.Open(sill.Id); }, 15);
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

/// <summary>A Flyout whose popup can be moved while it's open (used to keep pop-ups beside a reserved Maximum view).</summary>
public sealed class LedgeFlyout : Flyout
{
    public Popup Inner => Popup;
}
