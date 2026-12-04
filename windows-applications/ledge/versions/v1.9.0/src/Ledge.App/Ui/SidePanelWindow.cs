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
/// area like the bar's popups. Two fixed tabs (Clipboard history, Copy Deck) plus any tool added with "+". Tabs can be
/// switched, closed, reordered and sent back to a pop-up. Width is dragged at the inner edge; side, width, height and
/// open tabs are saved.
/// </summary>
public sealed class SidePanelWindow : Window
{
    public static SidePanelWindow? Current { get; private set; }
    public static readonly string[] FixedTabs = { "clipboard", "deck" };
    static LedgeSettings S => AppHost.Settings;

    /// <summary>Opens the side panel (or brings it forward) on <paramref name="tab"/>.</summary>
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
    readonly StackPanel _tabStrip = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    readonly ContentControl _content = new();
    readonly Dictionary<string, Control> _pages = new();
    readonly Border _grip;
    public string Active { get; private set; } = "clipboard";
    public IReadOnlyList<string> Tabs => FixedTabs.Concat(S.ExpandedTabs).ToList();
    public bool OnRight => S.ExpandedSide != "Left";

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
            U.IconButton(MaterialIconKind.DockLeft, "Dock on the left", () => SetSide("Left"), 15),
            U.IconButton(MaterialIconKind.DockRight, "Dock on the right", () => SetSide("Right"), 15),
            U.IconButton(MaterialIconKind.ArrowCollapse, "Back to the pop-up", BackToPopup, 15),
            U.IconButton(MaterialIconKind.CogOutline, "Maximum view settings", () => SettingsWindow.ShowPage("personalization"), 15),
            U.IconButton(MaterialIconKind.Close, "Close (Esc)", Close, 15));
        DockPanel.SetDock(actions, Avalonia.Controls.Dock.Right);
        header.Children.Add(actions);
        header.Children.Add(U.Row(8, U.Icon(MaterialIconKind.DockWindow, 18), new TextBlock { Text = "Ledge", FontSize = 15, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }));

        var strip = new DockPanel { Margin = new Thickness(8, 0, 8, 6) };
        DockPanel.SetDock(add, Avalonia.Controls.Dock.Right);
        strip.Children.Add(add);
        strip.Children.Add(new ScrollViewer { Content = _tabStrip, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });

        var body = new DockPanel();
        DockPanel.SetDock(header, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(strip, Avalonia.Controls.Dock.Top);
        body.Children.Add(header);
        body.Children.Add(strip);
        body.Children.Add(new Border { Padding = new Thickness(12, 4, 6, 8), Child = new ScrollViewer { Content = _content, Padding = new Thickness(0, 0, 10, 0), HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled } });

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
        Closed += (_, _) => AppHost.SettingsChanged -= OnSettings;
        Active = S.ExpandedActive;
        RenderTabs();
        ShowActive();
    }

    void OnSettings() { ApplyTheme(); Place(); }

    void ApplyTheme()
    {
        var dark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        _root.Background = new SolidColorBrush(dark ? Color.Parse("#F21E1E22") : Color.Parse("#F7F7F7F9"));
        _root.BorderBrush = new SolidColorBrush(dark ? Color.Parse("#33FFFFFF") : Color.Parse("#22000000"));
        _root.CornerRadius = new CornerRadius(10);
        if (AppHost.Settings.ProtectFromCapture) AppHost.Platform.ExcludeFromCapture(this, true);
    }

    Screen? PanelScreen()
    {
        var all = Screens.All;
        if (App.Bar is { } bar && Screens.ScreenFromWindow(bar) is { } s) return s;
        return all.Count == 0 ? null : all[Math.Min(S.MonitorIndex, all.Count - 1)];
    }

    /// <summary>Right or left, resting on the bottom of the work area (above the taskbar and a docked bar).</summary>
    public void Place()
    {
        var screen = PanelScreen();
        if (screen == null) return;
        var wa = screen.WorkingArea; var sc = screen.Scaling;
        var waDip = wa.Size.ToSize(sc);
        var w = Math.Min(S.ExpandedWidth, waDip.Width - 16);
        var h = Math.Max(240, waDip.Height * S.ExpandedHeightPercent / 100.0 - 8);
        Width = w; Height = h;
        var pw = (int)Math.Round(w * sc); var ph = (int)Math.Round(h * sc);
        var m = (int)Math.Round(8 * sc);
        var x = OnRight ? wa.Right - pw - m : wa.X + m;
        Position = new PixelPoint(x, wa.Bottom - ph - (int)Math.Round(4 * sc));
        DockPanel.SetDock(_grip, OnRight ? Avalonia.Controls.Dock.Left : Avalonia.Controls.Dock.Right);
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

    void RenderTabs()
    {
        _tabStrip.Children.Clear();
        foreach (var id in Tabs)
        {
            var sill = SillFor(id);
            if (sill == null) continue;
            var on = id == Active;
            var label = new TextBlock { Text = id == "clipboard" ? "Clipboard History" : sill.Title, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal };
            var content = U.Row(6, U.Icon(sill.Icon, 15), label);
            if (!FixedTabs.Contains(id))
            {
                var x = U.IconButton(MaterialIconKind.Close, "Close tab", () => CloseTab(id), 12);
                x.Padding = new Thickness(2);
                content.Children.Add(x);
            }
            var tab = new Button
            {
                Content = content, Padding = new Thickness(10, 6),
                Background = on ? new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)) : Brushes.Transparent,
                BorderBrush = on ? new SolidColorBrush(Color.Parse("#FF0078D4")) : Brushes.Transparent,
                BorderThickness = new Thickness(0, 0, 0, 2), CornerRadius = new CornerRadius(6, 6, 0, 0),
                Tag = id,
            };
            Avalonia.Automation.AutomationProperties.SetName(tab, "Tab " + label.Text);
            tab.Click += (_, _) => U.Safe(() => Select(id));
            tab.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Middle && !FixedTabs.Contains(id)) CloseTab(id); };
            tab.ContextMenu = TabMenu(id);
            _tabStrip.Children.Add(tab);
        }
    }

    ContextMenu TabMenu(string id)
    {
        MenuItem Item(string h, Action a, bool enabled = true) { var m = new MenuItem { Header = h, IsEnabled = enabled }; m.Click += (_, _) => U.Safe(a); return m; }
        var extra = !FixedTabs.Contains(id);
        var i = S.ExpandedTabs.IndexOf(id);
        return new ContextMenu
        {
            Items =
            {
                Item("Close tab", () => CloseTab(id), extra),
                Item("Close other tabs", () => { S.ExpandedTabs = S.ExpandedTabs.Where(t => t == id).ToList(); S.Save(); if (!Tabs.Contains(Active)) Active = id; RenderTabs(); ShowActive(); }, S.ExpandedTabs.Count > (extra ? 1 : 0)),
                Item("Move left", () => MoveTab(id, -1), extra && i > 0),
                Item("Move right", () => MoveTab(id, 1), extra && i < S.ExpandedTabs.Count - 1),
                new Separator(),
                Item("Open as a pop-up", () => { Close(); App.Bar?.ShowPanel(id); }),
            },
        };
    }

    ContextMenu AddMenu()
    {
        var m = new ContextMenu();
        var sills = App.Bar?.Sills ?? Array.Empty<Sill>();
        var enabled = sills.Where(s => S.EnabledSills.Contains(s.Id)).ToList();
        var off = sills.Where(s => !S.EnabledSills.Contains(s.Id)).ToList();
        void Add(Sill s)
        {
            var open = Tabs.Contains(s.Id);
            var mi = new MenuItem { Header = U.Row(8, U.Icon(s.Icon, 16), new TextBlock { Text = s.Title + (open ? "  (open)" : "") }) };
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
        return m;
    }

    /// <summary>Opens a tool in a tab (or switches to it if it's already open).</summary>
    public void AddTab(string id)
    {
        if (SillFor(id) == null) return;
        if (!Tabs.Contains(id)) { S.ExpandedTabs.Add(id); S.Save(); }
        Select(id);
    }

    public void CloseTab(string id)
    {
        if (FixedTabs.Contains(id)) return;
        var i = Tabs.ToList().IndexOf(id);
        S.ExpandedTabs.Remove(id);
        _pages.Remove(id);
        if (Active == id) Active = Tabs.ElementAtOrDefault(Math.Max(0, i - 1)) ?? "clipboard";
        S.ExpandedActive = Active;
        S.Save();
        RenderTabs(); ShowActive();
    }

    public void MoveTab(string id, int d)
    {
        var i = S.ExpandedTabs.IndexOf(id); var j = i + d;
        if (i < 0 || j < 0 || j >= S.ExpandedTabs.Count) return;
        S.ExpandedTabs.RemoveAt(i); S.ExpandedTabs.Insert(j, id);
        S.Save();
        RenderTabs();
    }

    public void Select(string id)
    {
        if (!Tabs.Contains(id)) { if (SillFor(id) == null) return; S.ExpandedTabs.Add(id); }
        Active = id;
        S.ExpandedActive = id;
        S.CountUse(id, DateTime.Now);
        AppHost.Activity.Touch(id);
        S.Save();
        RenderTabs();
        ShowActive();
    }

    void ShowActive()
    {
        if (!_pages.TryGetValue(Active, out var page))
        {
            var sill = SillFor(Active);
            if (sill == null) { Active = "clipboard"; sill = SillFor(Active); }
            try { page = sill!.CreatePanel(); }
            catch (Exception ex) { Log.Error("side panel " + Active, ex); page = U.Text("This tool failed to open: " + ex.Message); }
            _pages[Active] = page;
        }
        _content.Content = page;
        if (Motion.Enabled) Motion.In(page, 0, 6);
    }

    void BackToPopup()
    {
        var id = Active;
        Close();
        Dispatcher.UIThread.Post(() => App.Bar?.ShowPanel(id));
    }

    public Control? ActivePage => _content.Content as Control;
}
