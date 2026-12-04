using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Ledge.App.Platform;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>The bar docked on a screen edge.</summary>
public sealed class BarWindow : Window
{
    public IReadOnlyList<Sill> Sills { get; } = Sill.CreateAll();
    readonly Dictionary<Sill, (Control Container, TextBlock? Text, Button Button)> _items = new();
    readonly Border _root = new();
    StackPanel _main = new();
    StackPanel _end = new();
    public PixelRect DockedRect { get; private set; }
    public Flyout? OpenFlyout { get; private set; }
    public Control? OpenPanel { get; private set; }
    bool Vertical => AppHost.Settings.Edge is DockEdge.Left or DockEdge.Right;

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
        AppHost.Launcher.Changed += Build;
        AppHost.Tick += RefreshItems;
        Opened += (_, _) => { AppHost.Platform.HideFromTaskSwitcher(this); Dock(); };
        Screens.Changed += (_, _) => Dock();
        if (AppHost.Platform is WindowsPlatform wp) wp.BarNeedsLayout += Dock;
        ContextMenu = BuildContextMenu();
    }

    static Stream AssetLoader(string name) => Avalonia.Platform.AssetLoader.Open(new Uri($"avares://Ledge/Assets/{name}"));

    public void Dock()
    {
        var all = Screens.All;
        if (all.Count == 0) return;
        var screen = AppHost.Settings.MonitorIndex < all.Count ? all[AppHost.Settings.MonitorIndex] : Screens.Primary ?? all[0];
        var rect = AppHost.Platform.DockBar(this, AppHost.Settings, screen);
        DockedRect = rect;
        Width = rect.Width / screen.Scaling;
        Height = rect.Height / screen.Scaling;
        Position = rect.Position;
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
        var floating = AppHost.Settings.Style == BarStyle.Floating;
        _root.BorderThickness = floating ? new Thickness(1) : AppHost.Settings.Edge switch
        {
            DockEdge.Bottom => new Thickness(0, 1, 0, 0), DockEdge.Top => new Thickness(0, 0, 0, 1),
            DockEdge.Left => new Thickness(0, 0, 1, 0), _ => new Thickness(1, 0, 0, 0),
        };
        _root.CornerRadius = floating ? new CornerRadius(12) : new CornerRadius(0);
        _root.Margin = floating ? new Thickness(4) : new Thickness(0);
        _root.HorizontalAlignment = floating && !Vertical ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        _root.VerticalAlignment = floating && Vertical ? VerticalAlignment.Center : VerticalAlignment.Stretch;
        if (floating) _root.Background = new SolidColorBrush(dark ? Color.Parse("#F01E1E22") : Color.Parse("#F5F7F7F9"));
        TransparencyLevelHint = floating
            ? new[] { WindowTransparencyLevel.Transparent, WindowTransparencyLevel.None }
            : new[] { WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None };
    }

    public void Build()
    {
        ApplyTheme();
        _items.Clear();
        var orientation = Vertical ? Orientation.Vertical : Orientation.Horizontal;
        _main = new StackPanel { Orientation = orientation, Spacing = 2, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        _end = new StackPanel { Orientation = orientation, Spacing = 2, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };

        var logo = new Button { Classes = { "bar" }, Content = new Image { Source = new Avalonia.Media.Imaging.Bitmap(AssetLoader("ledge-64.png")), Width = 22, Height = 22 } };
        ToolTip.SetTip(logo, "Ledge: settings");
        logo.Click += (_, _) => SettingsWindow.ShowSingle();
        _main.Children.Add(logo);

        foreach (var id in AppHost.Settings.EnabledSills)
        {
            var sill = Sills.FirstOrDefault(s => s.Id == id);
            if (sill == null) continue;
            var target = sill is CalendarSill ? _end : _main;
            target.Children.Add(CreateItem(sill));
            if (sill is LauncherSill)
                foreach (var g in AppHost.Launcher.Groups) _main.Children.Add(LauncherSill.GroupButton(g, this));
        }

        Control layout;
        if (AppHost.Settings.Style == BarStyle.Floating)
        {
            var sp = new StackPanel { Orientation = orientation, Spacing = 6 };
            _main.Margin = Vertical ? new Thickness(0, 6, 0, 0) : new Thickness(6, 0, 0, 0);
            _end.Margin = Vertical ? new Thickness(0, 0, 0, 6) : new Thickness(0, 0, 6, 0);
            sp.Children.Add(_main);
            sp.Children.Add(_end);
            layout = sp;
        }
        else if (Vertical)
        {
            var dp = new DockPanel { LastChildFill = false };
            DockPanel.SetDock(_main, Avalonia.Controls.Dock.Top);
            DockPanel.SetDock(_end, Avalonia.Controls.Dock.Bottom);
            dp.Children.Add(_main);
            dp.Children.Add(_end);
            layout = new ScrollViewer { Content = dp, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
            _main.Margin = new Thickness(0, 6); _end.Margin = new Thickness(0, 6);
        }
        else
        {
            var dp = new DockPanel { LastChildFill = false };
            DockPanel.SetDock(_main, Avalonia.Controls.Dock.Left);
            DockPanel.SetDock(_end, Avalonia.Controls.Dock.Right);
            dp.Children.Add(_main);
            dp.Children.Add(_end);
            layout = new ScrollViewer { Content = dp, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
            _main.Margin = new Thickness(6, 0); _end.Margin = new Thickness(6, 0);
        }
        _root.Child = layout;
        RefreshItems();
    }

    Control CreateItem(Sill sill)
    {
        var iconSize = Math.Clamp(AppHost.Settings.Thickness * 0.42, 16, 30);
        var text = Vertical ? null : new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5, Margin = new Thickness(4, 0, 0, 0) };
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(U.Icon(sill.Icon, iconSize));
        if (text != null) content.Children.Add(text);
        var button = new Button { Classes = { "bar" }, Content = content, Tag = sill.Id };
        ToolTip.SetTip(button, sill.Title);
        Avalonia.Automation.AutomationProperties.SetName(button, sill.Title);
        button.Click += (_, _) => ShowPanel(sill, button);

        Control container = button;
        var inline = sill.CreateInline(Vertical);
        if (inline != null)
        {
            var sp = new StackPanel { Orientation = Vertical ? Orientation.Vertical : Orientation.Horizontal, Spacing = 0 };
            sp.Children.Add(button);
            sp.Children.Add(inline);
            container = sp;
        }
        _items[sill] = (container, text, button);
        return container;
    }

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
    }

    PlacementMode Placement => AppHost.Settings.Edge switch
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
        var anchor = _items.TryGetValue(sill, out var item) && item.Container.IsVisible ? (Control)item.Button : _main;
        return ShowPanel(sill, anchor);
    }

    public Control ShowPanel(Sill sill, Control anchor)
    {
        OpenFlyout?.Hide();
        Control panel;
        try { panel = sill.CreatePanel(); }
        catch (Exception ex) { Log.Error("panel " + sill.Id, ex); panel = U.Text("This panel failed to open: " + ex.Message); }
        var host = new Border
        {
            Width = 400,
            Padding = new Thickness(4),
            Child = U.Col(10, U.Row(8, U.Icon(sill.Icon, 20), U.Title(sill.Title)), U.Scroll(panel, 560)),
        };
        var flyout = new Flyout { Content = host, Placement = Placement, ShowMode = FlyoutShowMode.Standard };
        flyout.Opened += (_, _) =>
        {
            if (sill.SensitivePanel && AppHost.Settings.ExcludeFromScreenCapture && TopLevel.GetTopLevel(host) is { } tl)
                AppHost.Platform.ExcludeFromCapture(tl, true);
        };
        flyout.Closed += (_, _) => { if (OpenFlyout == flyout) { OpenFlyout = null; OpenPanel = null; } };
        OpenFlyout = flyout;
        OpenPanel = host;
        flyout.ShowAt(anchor);
        return host;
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
            dock.Items.Add(Item(edge.ToString(), () => { AppHost.Settings.Edge = edge; AppHost.SaveSettings(); }));
        return new ContextMenu
        {
            Items =
            {
                Item("Settings…", SettingsWindow.ShowSingle),
                dock,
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
