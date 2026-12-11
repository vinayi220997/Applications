using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>
/// Maximum view: a larger panel docked to the right (or left) side of the screen, resting on the bottom of the work
/// area like the bar's popups. Tabs are single tools or Tab Groups (one parent tab with a dropdown to switch between up
/// to five tools; the built-in "Clipboard" group holds Clipboard History and Copy Deck). Every tab can be closed, moved
/// and sent back to a pop-up; closing a group's tab keeps the group. With "Reserve Screen Window" on, the panel keeps a
/// full-height strip of the screen (like the taskbar) so maximized windows and Ledge pop-ups don't overlap it.
/// </summary>
public sealed class SidePanelWindow : Window
{
    public static SidePanelWindow? Current { get; private set; }
    public const string GroupPrefix = "group:";
    static LedgeSettings S => AppHost.Settings;
    static LauncherStore L => AppHost.Launcher;

    /// <summary>Opens the side panel (or brings it forward) on <paramref name="tab"/>.</summary>
    /// <summary>Opens the side panel (or brings it forward) on <paramref name="tab"/>: a tool id (shown inside its Tab Group
    /// when it belongs to one) or "group:&lt;id&gt;".</summary>
    public static SidePanelWindow Open(string? tab = null)
    {
        App.Bar?.OpenFlyout?.Hide();
        if (Current == null)
        {
            Current = new SidePanelWindow();
            Current.Closed += (_, _) => Current = null;
            Current.Show();
        }
        if (tab != null) Current.Select(tab);
        Current.Activate();
        return Current;
    }

    public static void CloseIfOpen() => Current?.Close();

    readonly Border _root = new() { BorderThickness = new Thickness(1), ClipToBounds = true };
    readonly WrapPanel _tabStrip = new() { Orientation = Orientation.Horizontal, ItemSpacing = 2, LineSpacing = 2 };
    readonly ContentControl _content = new() { Margin = new Thickness(0, 0, 10, 0) };
    internal ContentControl ContentHost => _content;
    readonly Dictionary<string, Control> _pages = new();
    readonly Border _grip;
    /// <summary>The selected tab: a tool id or "group:&lt;id&gt;".</summary>
    public string Active { get; private set; } = "";
    /// <summary>Open tabs (only ones that still exist).</summary>
    public IReadOnlyList<string> Tabs => S.ExpandedTabs.Where(Exists).ToList();
    public bool OnRight => S.ExpandedSide != "Left";
    /// <summary>The strip reserved on screen (physical pixels) while "Reserve Screen Window" is on, else null.</summary>
    public static PixelRect? ReservedRect { get; private set; }

    SidePanelWindow()
    {
        Title = "Ledge";
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        Topmost = true;
        CanResize = false;
        Background = Brushes.Transparent;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent, WindowTransparencyLevel.None };
        Icon = App.Bar?.Icon;

        var add = new Button { Content = U.Icon(MaterialIconKind.Plus, 16), Padding = new Thickness(6), Background = Brushes.Transparent };
        ToolTip.SetTip(add, "Open another tool in a tab");
        Avalonia.Automation.AutomationProperties.SetName(add, "Add tab");
        add.Click += (_, _) => U.Safe(() => AddMenu().Open(add));

        var header = new DockPanel { Margin = new Thickness(10, 8, 6, 4) };
        var actions = U.Row(0,
            U.IconButton(MaterialIconKind.Refresh, "Refresh this tab", () => U.Safe(() => ShowActive(rebuild: true)), 15),
            U.IconButton(MaterialIconKind.DockLeft, "Dock on the left", () => SetSide("Left"), 15),
            U.IconButton(MaterialIconKind.DockRight, "Dock on the right", () => SetSide("Right"), 15),
            U.IconButton(MaterialIconKind.ArrowCollapse, "Back to the pop-up", BackToPopup, 15),
            U.IconButton(MaterialIconKind.CogOutline, "Side panel settings", () => SettingsWindow.ShowPage("personalization"), 15),
            U.IconButton(MaterialIconKind.Close, "Close (Esc)", Close, 15));
        DockPanel.SetDock(actions, Avalonia.Controls.Dock.Right);
        header.Children.Add(actions);
        header.Children.Add(U.Row(8, U.Icon(MaterialIconKind.DockWindow, 18), new TextBlock { Text = "Ledge", FontSize = Ty.X(15), FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }));

        var strip = new DockPanel { Margin = new Thickness(8, 0, 8, 6) };
        DockPanel.SetDock(add, Avalonia.Controls.Dock.Right);
        strip.Children.Add(add);
        strip.Children.Add(_tabStrip); // tabs wrap onto a second row instead of scrolling out of sight

        var body = new DockPanel();
        DockPanel.SetDock(header, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(strip, Avalonia.Controls.Dock.Top);
        body.Children.Add(header);
        body.Children.Add(strip);
        body.Children.Add(new Border { Padding = new Thickness(12, 4, 6, 8), Child = new ScrollViewer { Content = _content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled } });

        // width grip on the inner edge
        _grip = new Border { Width = 6, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.SizeWestEast) };
        ToolTip.SetTip(_grip, "Drag to change the width");
        WireGrip();
        var dock = new DockPanel();
        dock.Children.Add(_grip);
        dock.Children.Add(body);
        _root.Child = dock;
        Content = _root;

        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Opened += (_, _) => { ApplyTheme(); Place(); };
        AppHost.SettingsChanged += OnSettings;
        L.Changed += OnGroupsChanged;
        if (AppHost.Platform is Platform.WindowsPlatform wp) wp.SideNeedsLayout += Place;
        Closed += (_, _) =>
        {
            AppHost.SettingsChanged -= OnSettings;
            L.Changed -= OnGroupsChanged;
            if (AppHost.Platform is Platform.WindowsPlatform wp2) wp2.SideNeedsLayout -= Place;
            AppHost.Platform.ReleaseSide(this);
            ReservedRect = null;
            App.Bar?.Dock();
        };
        Activated += (_, _) => { if (App.Bar?.OpenFlyout != null && !S.ExpandedReserve) App.Bar.OpenFlyout.Hide(); };
        Active = Tabs.Contains(S.ExpandedActive) ? S.ExpandedActive : Tabs.FirstOrDefault() ?? "";
        RenderTabs();
        ShowActive();
    }

    void OnSettings() { ApplyTheme(); Place(); RenderTabs(); }

    void OnGroupsChanged()
    {
        if (!Tabs.Contains(Active)) Active = Tabs.FirstOrDefault() ?? "";
        RenderTabs(); ShowActive();
    }

    void ApplyTheme()
    {
        var dark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        // the colour theme's own background (2.9.0_UI1), slightly see-through like before
        var bg = Win11.Brush("LedgeBg") is ISolidColorBrush b ? b.Color : (dark ? Color.Parse("#1E1E22") : Color.Parse("#F7F7F9"));
        _root.Background = new SolidColorBrush(Color.FromArgb(dark ? (byte)0xF2 : (byte)0xF7, bg.R, bg.G, bg.B));
        _root.BorderBrush = Win11.Brush("LedgeStroke", new SolidColorBrush(dark ? Color.Parse("#33FFFFFF") : Color.Parse("#22000000")));
        _root.CornerRadius = new CornerRadius(S.ExpandedReserve ? 0 : 10);
        if (AppHost.Settings.ProtectFromCapture) AppHost.Platform.ExcludeFromCapture(this, true);
    }

    Screen? PanelScreen()
    {
        var all = Screens.All;
        if (App.Bar is { } bar && Screens.ScreenFromWindow(bar) is { } s) return s;
        return all.Count == 0 ? null : all[Math.Min(S.MonitorIndex, all.Count - 1)];
    }

    /// <summary>Right or left, resting on the bottom of the work area (above the taskbar and a docked bar). With "Reserve
    /// Screen Window" on, it fills a reserved full-height strip instead.</summary>
    public void Place()
    {
        var screen = PanelScreen();
        if (screen == null) return;
        var sc = screen.Scaling;
        var wa = AppHost.Platform.WorkArea(this, screen);
        DockPanel.SetDock(_grip, OnRight ? Avalonia.Controls.Dock.Left : Avalonia.Controls.Dock.Right);
        if (S.ExpandedReserve)
        {
            if (AppHost.Platform.IsSideReserved && ReservedRect is { } old && (old.X <= screen.Bounds.X) != !OnRight) { AppHost.Platform.ReleaseSide(this); ReservedRect = null; }
            var strip = AppHost.Platform.ReserveSide(this, screen, OnRight, (int)Math.Round(Math.Min(S.ExpandedWidth, screen.Bounds.Width / sc / 2) * sc));
            ReservedRect = strip;
            AppHost.Platform.PlaceWindow(this, strip);
            _root.CornerRadius = new CornerRadius(0);
            return;
        }
        if (AppHost.Platform.IsSideReserved)
        {
            // Released: compute from the work area as it is *now* (the old code used the reduced one, so the panel
            // landed in the middle of the screen), and place again once Windows has finished moving things back.
            AppHost.Platform.ReleaseSide(this); ReservedRect = null;
            App.Bar?.Dock();
            wa = AppHost.Platform.WorkArea(this, screen);
            foreach (var ms in new[] { 250, 900 }) DispatcherTimer.RunOnce(() => { if (IsVisible && !S.ExpandedReserve) Place(); }, TimeSpan.FromMilliseconds(ms));
        }
        _root.CornerRadius = new CornerRadius(10);
        var waDip = wa.Size.ToSize(sc);
        var w = Math.Min(S.ExpandedWidth, waDip.Width - 16);
        var h = Math.Max(240, waDip.Height * S.ExpandedHeightPercent / 100.0 - 8);
        Width = w; Height = h;
        var pw = (int)Math.Round(w * sc); var ph = (int)Math.Round(h * sc);
        var m = (int)Math.Round(8 * sc);
        var x = OnRight ? wa.Right - pw - m : wa.X + m;
        AppHost.Platform.PlaceWindow(this, new PixelRect(x, wa.Bottom - ph - (int)Math.Round(4 * sc), pw, ph));
    }

    /// <summary>Turns "Reserve Screen Window" on or off and re-places the panel.</summary>
    public void SetReserve(bool on)
    {
        S.ExpandedReserve = on;
        if (SettingsWindow.Current?.HeightPercentBox is { } hb) hb.IsEnabled = !on;
        S.Save();
        Place();
    }

    public void SetSide(string side)
    {
        S.ExpandedSide = side == "Left" ? "Left" : "Right";
        S.Save();
        Place();
    }

    public void SetWidth(int w)
    {
        S.ExpandedWidth = Math.Clamp(w, 320, 1000);
        S.Save();
        Place();
    }

    void WireGrip()
    {
        double startX = 0; double startW = 0; bool down = false;
        _grip.PointerPressed += (_, e) => { down = true; startX = this.PointToScreen(e.GetPosition(this)).X; startW = Width; e.Pointer.Capture(_grip); e.Handled = true; };
        _grip.PointerMoved += (_, e) =>
        {
            if (!down) return;
            var sc = PanelScreen()?.Scaling ?? 1;
            var dx = (this.PointToScreen(e.GetPosition(this)).X - startX) / sc;
            var w = Math.Clamp(startW + (OnRight ? -dx : dx), 320, 1000);
            S.ExpandedWidth = (int)w;
            Place();
        };
        _grip.PointerReleased += (_, e) => { if (!down) return; down = false; e.Pointer.Capture(null); S.Save(); };
    }

    // ------------------------------------------------------------------ tabs

    static Sill? SillFor(string id) => App.Bar?.Sills.FirstOrDefault(s => s.Id == id);
    public static bool IsGroupKey(string key) => key.StartsWith(GroupPrefix);
    public static string GroupKey(string groupId) => GroupPrefix + groupId;
    static TabGroup? GroupOf(string key) => IsGroupKey(key) ? L.TabGroup(key[GroupPrefix.Length..]) : null;
    static bool Exists(string key) => IsGroupKey(key) ? GroupOf(key) != null : SillFor(key) != null;

    /// <summary>The tool shown for a tab: the tool itself, or the group's current tool.</summary>
    public static string ToolOf(string key) => GroupOf(key)?.CurrentTool ?? (IsGroupKey(key) ? "" : key);
    /// <summary>The tool currently on screen.</summary>
    public string ActiveTool => ToolOf(Active);

    public static MaterialIconKind GroupIcon(TabGroup g) =>
        Enum.TryParse<MaterialIconKind>(g.Icon, out var k) ? k : MaterialIconKind.FolderTableOutline;

    static IBrush Accent => new SolidColorBrush(Win11.Accent);

    void RenderTabs()
    {
        _tabStrip.Children.Clear();
        foreach (var key in Tabs)
        {
            var on = key == Active;
            var group = GroupOf(key);
            var tool = ToolOf(key);
            var sill = SillFor(tool);
            string text; MaterialIconKind icon;
            if (group != null)
            {
                text = group.Name + (sill != null ? " · " + (tool == "clipboard" ? "History" : sill.Title) : "");
                icon = GroupIcon(group);
            }
            else
            {
                if (sill == null) continue;
                text = key == "clipboard" ? "Clipboard History" : sill.Title;
                icon = sill.Icon;
            }
            var label = new TextBlock { Text = text, FontSize = Ty.X(13), VerticalAlignment = VerticalAlignment.Center, FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis };
            // The tab is three sibling buttons inside one chrome border (never a button inside a button, which
            // swallowed the close click): select, the group dropdown, and close.
            var select = new Button { Content = U.Row(6, U.Icon(icon, 15), label), Padding = new Thickness(8, 5, 4, 5), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Tag = key };
            Avalonia.Automation.AutomationProperties.SetName(select, "Tab " + text);
            ToolTip.SetTip(select, group != null ? $"Tab group \"{group.Name}\": {string.Join(", ", group.Tools.Select(t => SillFor(t)?.Title ?? t))}" : text);
            select.Click += (_, _) => U.Safe(() => Select(key));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0 };
            row.Children.Add(select);
            if (group != null)
            {
                var drop = new Button { Content = U.Icon(MaterialIconKind.ChevronDown, 14), Padding = new Thickness(3, 5), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Tag = key };
                ToolTip.SetTip(drop, "Switch tool in this group");
                Avalonia.Automation.AutomationProperties.SetName(drop, "Switch tool " + group.Name);
                drop.Click += (_, _) => U.Safe(() => { LastGroupMenu = GroupMenu(key); LastGroupMenu.Open(drop); });
                row.Children.Add(drop);
            }
            var x = new Button { Content = U.Icon(MaterialIconKind.Close, 12), Padding = new Thickness(4), Margin = new Thickness(0, 0, 4, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Center, Tag = key };
            ToolTip.SetTip(x, group != null ? "Close tab (the group is kept)" : "Close tab");
            Avalonia.Automation.AutomationProperties.SetName(x, "Close tab " + text);
            x.Click += (_, e) => { e.Handled = true; U.Safe(() => CloseTab(key)); };
            row.Children.Add(x);
            var chrome = new Border
            {
                Child = row, Tag = key,
                Background = on ? new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)) : Brushes.Transparent,
                BorderBrush = on ? Accent : Brushes.Transparent,
                BorderThickness = new Thickness(0, 0, 0, 2), CornerRadius = new CornerRadius(6, 6, 0, 0),
            };
            if (group != null)
            {
                // grouped-tab indicator: a thin accent bar on the left and a count badge
                var badge = new Border { Background = Accent, CornerRadius = new CornerRadius(7), MinWidth = 14, Height = 14, Margin = new Thickness(2, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = group.Tools.Count.ToString(), FontSize = 9.5, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                ToolTip.SetTip(badge, $"{group.Tools.Count} tools in this group");
                row.Children.Insert(1, badge);
                chrome.BorderThickness = new Thickness(2, 0, 0, 2);
                chrome.BorderBrush = on ? Accent : new SolidColorBrush(Color.FromArgb(0x90, Win11.Accent.R, Win11.Accent.G, Win11.Accent.B));
                chrome.Name = "GroupTab";
            }
            chrome.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Middle) { e.Handled = true; CloseTab(key); } };
            chrome.ContextMenu = TabMenu(key);
            _tabStrip.Children.Add(chrome);
        }
    }

    /// <summary>The close (X) button of a tab, for tests.</summary>
    public Button? CloseButton(string key) => _tabStrip.Children.OfType<Border>().FirstOrDefault(b => Equals(b.Tag, key))?.Child is Panel p
        ? p.Children.OfType<Button>().LastOrDefault() : null;

    /// <summary>The select button of a tab, for tests.</summary>
    public Button? TabButton(string key) => _tabStrip.Children.OfType<Border>().FirstOrDefault(b => Equals(b.Tag, key))?.Child is Panel p
        ? p.Children.OfType<Button>().FirstOrDefault() : null;

    /// <summary>The dropdown button of a group tab, and the last dropdown opened (for tests).</summary>
    public Button? GroupDropButton(string key) => _tabStrip.Children.OfType<Border>().FirstOrDefault(b => Equals(b.Tag, key))?.Child is Panel p
        ? p.Children.OfType<Button>().Skip(1).FirstOrDefault(b => b.Content is Material.Icons.Avalonia.MaterialIcon) : null;
    public ContextMenu? LastGroupMenu { get; private set; }

    ContextMenu GroupMenu(string key)
    {
        var g = GroupOf(key)!;
        var m = new ContextMenu();
        foreach (var t in g.Tools)
        {
            var s = SillFor(t);
            if (s == null) continue;
            var cur = t == g.CurrentTool;
            var mi = new MenuItem { Header = U.Row(8, U.Icon(cur ? MaterialIconKind.Check : s.Icon, 16), new TextBlock { Text = t == "clipboard" ? "Clipboard History" : s.Title, FontWeight = cur ? FontWeight.SemiBold : FontWeight.Normal }) };
            var tool = t;
            mi.Click += (_, _) => U.Safe(() => SelectTool(key, tool));
            m.Items.Add(mi);
        }
        if (g.Tools.Count == 0) m.Items.Add(new MenuItem { Header = "This group is empty", IsEnabled = false });
        m.Items.Add(new Separator());
        var edit = new MenuItem { Header = "Edit group…" };
        edit.Click += (_, _) => U.Safe(() => { AddTab("launcher"); ToolHooks.RequestEditTabGroup(g.Id); });
        m.Items.Add(edit);
        return m;
    }

    ContextMenu TabMenu(string key)
    {
        MenuItem Item(string h, Action a, bool enabled = true) { var m = new MenuItem { Header = h, IsEnabled = enabled }; m.Click += (_, _) => U.Safe(a); return m; }
        var i = S.ExpandedTabs.IndexOf(key);
        var group = GroupOf(key);
        var menu = new ContextMenu
        {
            Items =
            {
                Item(group != null ? "Close tab (keeps the group)" : "Close tab", () => CloseTab(key)),
                Item("Close other tabs", () => { S.ExpandedTabs = S.ExpandedTabs.Where(t => t == key).ToList(); S.Save(); Active = key; RenderTabs(); ShowActive(); }, S.ExpandedTabs.Count > 1),
                Item("Move left", () => MoveTab(key, -1), i > 0),
                Item("Move right", () => MoveTab(key, 1), i >= 0 && i < S.ExpandedTabs.Count - 1),
                new Separator(),
                Item("Open as a pop-up", () => { var t = ToolOf(key); Close(); if (t != "") App.Bar?.ShowPanel(t); }, ToolOf(key) != ""),
            },
        };
        if (group != null) menu.Items.Add(Item("Edit group…", () => { AddTab("launcher"); ToolHooks.RequestEditTabGroup(group.Id); }));
        return menu;
    }

    ContextMenu AddMenu()
    {
        var m = new ContextMenu();
        if (L.TabGroups.Count > 0)
        {
            m.Items.Add(new MenuItem { Header = "Tab groups", IsEnabled = false });
            foreach (var g in L.TabGroups)
            {
                var open = Tabs.Contains(GroupKey(g.Id));
                var mi = new MenuItem { Header = U.Row(8, U.Icon(GroupIcon(g), 16), new TextBlock { Text = $"{g.Name} ({g.Tools.Count})" + (open ? "  (open)" : "") }) };
                var id = g.Id;
                mi.Click += (_, _) => U.Safe(() => OpenGroup(id));
                m.Items.Add(mi);
            }
            m.Items.Add(new Separator());
        }
        var sills = App.Bar?.Sills ?? Array.Empty<Sill>();
        var enabled = sills.Where(s => S.EnabledSills.Contains(s.Id)).ToList();
        var off = sills.Where(s => !S.EnabledSills.Contains(s.Id)).ToList();
        void Add(Sill s)
        {
            var open = Tabs.Contains(s.Id) || Tabs.Any(k => GroupOf(k)?.Tools.Contains(s.Id) == true);
            var mi = new MenuItem { Header = U.Row(8, U.Icon(s.Icon, 16), new TextBlock { Text = s.Title + (open ? "  (open)" : "") + (s.OpensWindows ? "  (own window)" : "") }) };
            if (s.OpensWindows) ToolTip.SetTip(mi, "Parts of this tool open in their own window");
            mi.Click += (_, _) => U.Safe(() => AddTab(s.Id));
            m.Items.Add(mi);
        }
        foreach (var s in enabled) Add(s);
        if (off.Count > 0)
        {
            m.Items.Add(new Separator());
            m.Items.Add(new MenuItem { Header = "Turned off in Manage tools", IsEnabled = false });
            foreach (var s in off) Add(s);
        }
        m.Items.Add(new Separator());
        var manage = new MenuItem { Header = U.Row(8, U.Icon(MaterialIconKind.FolderPlusOutline, 16), new TextBlock { Text = "Create or manage groups…" }) };
        manage.Click += (_, _) => U.Safe(() => AddTab("launcher"));
        m.Items.Add(manage);
        return m;
    }

    /// <summary>Opens a tool. If a Tab Group holding it is open, that group switches to it; if not but a group holds it
    /// (like Clipboard History in the Clipboard group), the group's tab opens on it; otherwise the tool gets its own tab.</summary>
    public void AddTab(string id)
    {
        if (IsGroupKey(id)) { OpenGroup(id[GroupPrefix.Length..]); return; }
        if (SillFor(id) == null) return;
        var openGroup = Tabs.FirstOrDefault(k => GroupOf(k)?.Tools.Contains(id) == true);
        if (openGroup != null) { SelectTool(openGroup, id); return; }
        if (Tabs.Contains(id)) { Select(id); return; }
        if (L.GroupsWith(id).FirstOrDefault() is { } g) { OpenGroup(g.Id, id); return; }
        S.ExpandedTabs.Add(id);
        S.Save();
        Select(id);
    }

    /// <summary>Opens a Tab Group's parent tab (optionally on one of its tools).</summary>
    public void OpenGroup(string groupId, string? tool = null)
    {
        var g = L.TabGroup(groupId);
        if (g == null) return;
        var key = GroupKey(groupId);
        if (!S.ExpandedTabs.Contains(key)) { S.ExpandedTabs.Add(key); S.Save(); }
        if (tool != null) L.SetLastTool(g, tool);
        Select(key);
    }

    public void CloseTab(string key)
    {
        var list = Tabs.ToList();
        var i = list.IndexOf(key);
        if (i < 0) return;
        S.ExpandedTabs.Remove(key);
        var stillShown = Tabs.Select(ToolOf).ToHashSet();
        var tools = GroupOf(key)?.Tools.ToList() ?? new List<string> { key };
        foreach (var t in tools) if (!stillShown.Contains(t) && !(GroupOf(key) == null && Tabs.Any(k => GroupOf(k)?.Tools.Contains(t) == true))) _pages.Remove(t);
        if (Active == key) Active = Tabs.ElementAtOrDefault(Math.Max(0, i - 1)) ?? "";
        S.ExpandedActive = Active;
        S.Save();
        RenderTabs(); ShowActive();
    }

    public void MoveTab(string key, int d)
    {
        var i = S.ExpandedTabs.IndexOf(key); var j = i + d;
        if (i < 0 || j < 0 || j >= S.ExpandedTabs.Count) return;
        S.ExpandedTabs.RemoveAt(i); S.ExpandedTabs.Insert(j, key);
        S.Save();
        RenderTabs();
    }

    /// <summary>Selects a tab. A plain tool id goes through <see cref="AddTab"/> (so it lands in its group).</summary>
    public void Select(string key)
    {
        if (!Tabs.Contains(key)) { AddTab(key); return; }
        Active = key;
        S.ExpandedActive = key;
        var tool = ToolOf(key);
        if (tool != "") { S.CountUse(tool, DateTime.Now); AppHost.Activity.Touch(tool); }
        S.Save();
        RenderTabs();
        ShowActive();
    }

    /// <summary>Switches a group's tab to one of its tools (remembered per group). The other tools keep their state.</summary>
    public void SelectTool(string groupKey, string tool)
    {
        var g = GroupOf(groupKey);
        if (g == null || !g.Tools.Contains(tool)) return;
        L.SetLastTool(g, tool);
        Select(groupKey);
    }

    void ShowActive(bool rebuild = false)
    {
        var tool = ToolOf(Active);
        if (tool == "" || SillFor(tool) == null) { _content.Content = EmptyState(); return; }
        // 3.0: a tab is built again each time it comes to the front (and on Refresh), so it always shows current data:
        // a page kept from before missed what changed while another tab was shown (Copy Deck after "Add to Copy Deck")
        if (!rebuild && _pages.TryGetValue(tool, out var shown) && ReferenceEquals(_content.Content, shown)) return;
        Control page;
        try { page = SillFor(tool)!.CreatePanel(); }
        catch (Exception ex) { Log.Error("side panel " + tool, ex); page = U.Text("This tool failed to open: " + ex.Message); }
        // the side panel is wider or narrower than a pop-up: a panel's fixed pop-up width must not cut it off or leave a gap
        page.MinWidth = 0; page.MaxWidth = double.PositiveInfinity; page.HorizontalAlignment = HorizontalAlignment.Stretch;
        _pages[tool] = page;
        _content.Content = page;
        if (Motion.Enabled) Motion.In(page, 0, 6);
    }

    Control EmptyState()
    {
        var col = U.Col(10,
            U.Title(Tabs.Count == 0 ? "No tabs open" : "This group is empty"),
            U.Caption(Tabs.Count == 0 ? "Open a tool or a tab group with + above. Your groups are kept when you close their tabs." : "Add tools to this group in Launcher."),
            U.Wrap(
                U.Btn("Open Clipboard", () => OpenGroup(LauncherStore.DefaultGroupId), MaterialIconKind.ClipboardTextMultipleOutline, accent: true),
                U.Btn("Groups…", () => AddTab("launcher"), MaterialIconKind.FolderPlusOutline)));
        col.Name = "EmptyState";
        return col;
    }

    void BackToPopup()
    {
        var id = ActiveTool;
        Close();
        if (id != "") Dispatcher.UIThread.Post(() => App.Bar?.ShowPanel(id));
    }

    public Control? ActivePage => _content.Content as Control;
}
