using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>Settings: a sidebar of pages on the left, cards with switches on the right. Changes apply immediately.</summary>
public sealed partial class SettingsWindow : Window
{
    static SettingsWindow? _open;

    public static void ShowSingle() => ShowPage(null);
    public static void ShowTools() => ShowPage("personalization");

    public static void ShowPage(string? page)
    {
        App.Bar?.OpenFlyout?.Hide();
        if (_open == null)
        {
            _open = new SettingsWindow();
            _open.Closed += (_, _) => _open = null;
            _open.Show();
        }
        if (page != null) _open.Navigate(page);
        _open.Activate();
    }

    public static SettingsWindow? Current => _open;
    public IReadOnlyList<string> PageIds => _pages.Keys.ToList();

    readonly ContentControl _content = new();
    readonly StackPanel _nav = new() { Spacing = 2 };
    readonly Dictionary<string, (Button Button, string Title, Func<Control> Build, Border Pill)> _pages = new();
    string _current = "";
    static LedgeSettings S => AppHost.Settings;

    static IBrush CardBackground(byte alpha) => new SolidColorBrush(Color.FromArgb(alpha, 0x80, 0x80, 0x80));

    public SettingsWindow() : this(indexOnly: false) { }

    /// <summary><paramref name="indexOnly"/>: a hidden instance used only to build pages for "Find a setting".</summary>
    SettingsWindow(bool indexOnly)
    {
        Title = "Settings - Ledge";
        Width = 1000; Height = 680;
        MinWidth = 640; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = App.Bar?.Icon;

        AddPage("home", "Home", MaterialIconKind.HomeOutline, HomePage);
        AddPage("general", "General", MaterialIconKind.CogOutline, GeneralPage);
        AddPage("personalization", "Personalization", MaterialIconKind.Brush, PersonalizationPage);
        AddPage("ai", "AI Models", MaterialIconKind.CreationOutline, AiModelsPage);
        AddPage("profiles", "Profiles & spaces", MaterialIconKind.Layers, ProfilesPage);
        AddPage("extensions", "Extensions", MaterialIconKind.PuzzleOutline, ExtensionsPage);
        AddPage("backup", "Backup & sync", MaterialIconKind.BackupRestore, BackupPage);
        AddPage("storage", "Storage & permissions", MaterialIconKind.Harddisk, StoragePage);
        AddPage("about", "About & support", MaterialIconKind.InformationOutline, AboutPage);
        _nav.Children.Add(new TextBlock { Text = "Tools", FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(16, 14, 0, 6) }.Also(t => t.Classes.Add("secondary")));
        AddPage("clipboard", "Clipboard history", MaterialIconKind.ClipboardTextClockOutline, ClipboardPage);
        AddPage("deck", "Copy Deck", MaterialIconKind.CardsOutline, DeckPage);
        AddPage("selection", "Selected text", MaterialIconKind.FormatTextVariant, SelectionPage);
        AddPage("currency", "Currency converter", MaterialIconKind.CurrencyUsd, CurrencyPage);
        AddPage("media", "Media control", MaterialIconKind.PlayCircleOutline, MediaPage);
        AddPage("reminders", "Short-term reminders", MaterialIconKind.BellOutline, RemindersPage);
        AddPage("focus", "Focus timer", MaterialIconKind.TimerOutline, FocusPage);
        AddPage("clock", "Clock & calendar", MaterialIconKind.CalendarMonthOutline, ClockPage);
        AddPage("perf", "Performance", MaterialIconKind.Speedometer, PerfPage);
        AddPage("awake", "Keep Awake", MaterialIconKind.CoffeeOutline, KeepAwakePage);
        AddPage("ruler", "Screen ruler", MaterialIconKind.Ruler, RulerPage);
        AddPage("screenshot", "Screenshot", MaterialIconKind.MonitorScreenshot, ScreenshotPage);
        AddPage("ocr", "Screen text", MaterialIconKind.TextRecognition, OcrPage);
        AddPage("record", "Screen recording", MaterialIconKind.RecordRec, RecordingPage);
        if (indexOnly) return;

        // Windows 11 window: Mica backdrop and content drawn into the title bar (system caption buttons stay).
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None };
        Background = Brushes.Transparent;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.PreferSystemChrome;
        ExtendClientAreaTitleBarHeightHint = TitleBarHeight;

        _search = new TextBox
        {
            Watermark = "Find a setting",
            Height = 34, VerticalContentAlignment = VerticalAlignment.Center,
            InnerRightContent = U.Icon(MaterialIconKind.Magnify, 16).Also(i => { i.Margin = new Thickness(0, 0, 10, 0); i.Opacity = 0.7; }),
            Margin = new Thickness(4, 4, 4, 8),
        };
        Avalonia.Automation.AutomationProperties.SetName(_search, "Find a setting");
        _search.Res(TextBox.BackgroundProperty, "LedgeSearchBackground");
        _searchResults = new StackPanel { Spacing = 2 };
        _searchPopup = new Popup
        {
            PlacementTarget = _search, Placement = PlacementMode.BottomEdgeAlignedLeft, IsLightDismissEnabled = true,
            Child = new Border
            {
                CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(4), MinWidth = 320, MaxWidth = 460,
                BoxShadow = BoxShadows.Parse("0 8 16 0 #40000000"),
                Child = new ScrollViewer { Content = _searchResults, MaxHeight = 420, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
            }.Res(Border.BackgroundProperty, "LedgeSolidBackground").Res(Border.BorderBrushProperty, "LedgeCardStroke"),
        };
        _search.TextChanged += (_, _) => U.Safe(ShowSearchResults);
        _search.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter && LastSearch.Count > 0) { GoTo(LastSearch[0]); e.Handled = true; }
            else if (e.Key == Avalonia.Input.Key.Escape) { _search.Text = ""; _searchPopup.IsOpen = false; e.Handled = true; }
            else if (e.Key == Avalonia.Input.Key.Down && _searchResults.Children.FirstOrDefault() is Button first) { first.Focus(); e.Handled = true; }
        };

        var navHost = new DockPanel { Width = NavWidth, Margin = new Thickness(4, 0, 4, 0) };
        var searchHost = new Panel { Children = { _search, _searchPopup } };
        DockPanel.SetDock(searchHost, Avalonia.Controls.Dock.Top);
        navHost.Children.Add(searchHost);
        navHost.Children.Add(new ScrollViewer { Content = _nav, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 0, 8) });

        // content layer: lighter surface over Mica with a hairline edge and a rounded top-left corner, like WinUI's NavigationView
        _layer = new Border
        {
            CornerRadius = new CornerRadius(8, 0, 0, 0), BorderThickness = new Thickness(1, 1, 0, 0), Child = _content,
        }.Res(Border.BackgroundProperty, "LedgeLayerBackground").Res(Border.BorderBrushProperty, "LedgeLayerStroke");

        var body = new DockPanel();
        DockPanel.SetDock(navHost, Avalonia.Controls.Dock.Left);
        body.Children.Add(navHost);
        body.Children.Add(_layer);

        var root = new DockPanel();
        var titleBar = BuildTitleBar();
        DockPanel.SetDock(titleBar, Avalonia.Controls.Dock.Top);
        root.Children.Add(titleBar);
        root.Children.Add(body);
        _rootPanel = new Border { Child = root };
        Content = _rootPanel;
        UpdateBackdrop();
        KeyDown += (_, e) =>
        {
            var ctrl = e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Control);
            if ((ctrl && e.Key == Avalonia.Input.Key.F) || e.Key == Avalonia.Input.Key.F3) { _search.Focus(); _search.SelectAll(); e.Handled = true; }
            else if (e.Key == Avalonia.Input.Key.BrowserBack || (e.KeyModifiers == Avalonia.Input.KeyModifiers.Alt && e.Key == Avalonia.Input.Key.Left)) { GoBack(); e.Handled = true; }
        };
        Navigate(S.SettingsOpenLastPage && _pages.ContainsKey(S.LastSettingsPage) ? S.LastSettingsPage : "home");
    }

    public const double TitleBarHeight = 48;
    const double NavWidth = 280;
    readonly TextBox? _search;
    readonly Popup? _searchPopup;
    readonly StackPanel? _searchResults;
    readonly Border? _layer;
    readonly Border? _rootPanel;
    Button? _back;
    TextBlock? _titleText;
    readonly Stack<string> _history = new();
    bool _goingBack;
    static List<SettingsSearchEntry>? _index;
    [ThreadStatic] static List<SettingsSearchEntry>? _collect;
    [ThreadStatic] static (string Id, string Title, string Section) _collectPage;

    /// <summary>Results of the last "Find a setting" query (for the self-test and Enter).</summary>
    public List<SettingsSearchEntry> LastSearch { get; private set; } = new();
    public TextBox? SearchBox => _search;
    public bool BackEnabled => _back?.IsEnabled == true;
    public string CurrentPage => _current;
    /// <summary>The selected navigation item's accent pill (for the self-test).</summary>
    public Border? SelectionPill => _pages.TryGetValue(_current, out var p) ? p.Pill : null;

    Control BuildTitleBar()
    {
        _back = new Button { Classes = { "titlebar" }, Content = U.Icon(MaterialIconKind.ArrowLeft, 16), IsEnabled = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 4, 0) };
        ToolTip.SetTip(_back, "Back");
        Avalonia.Automation.AutomationProperties.SetName(_back, "Back");
        _back.Click += (_, _) => GoBack();
        var icon = new Image { Width = 16, Height = 16, Margin = new Thickness(6, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        try { icon.Source = new Avalonia.Media.Imaging.Bitmap(Avalonia.Platform.AssetLoader.Open(new Uri("avares://Ledge/Assets/ledge.png"))); }
        catch { icon.IsVisible = false; }
        _titleText = new TextBlock { Text = "Settings", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        var version = new TextBlock { Text = AppHost.Version, FontSize = 12, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }.Also(t => t.Classes.Add("secondary"));
        var bar = new Border
        {
            Height = TitleBarHeight, Background = Brushes.Transparent,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _back, icon, _titleText, version } },
        };
        // dragging the empty title bar moves the window; double-click maximizes (where the system doesn't already do it)
        bar.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(bar).Properties.IsLeftButtonPressed || e.Source is not (Border or StackPanel or TextBlock or Image)) return;
            if (e.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            else BeginMoveDrag(e);
        };
        return bar;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ActualTransparencyLevelProperty || change.Property == ActualThemeVariantProperty) UpdateBackdrop();
    }

    /// <summary>Mica shows through on Windows 11; elsewhere the WinUI solid background (#F3F3F3 / #202020) is used.</summary>
    void UpdateBackdrop()
    {
        if (_rootPanel == null) return;
        if (Win11.HasMica(this)) _rootPanel.Background = Brushes.Transparent;
        else _rootPanel.Res(Border.BackgroundProperty, "LedgeSolidBackground");
    }

    public bool HasMica => Win11.HasMica(this);

    /// <summary>What Alt+Left / the Back button does (for the self-test).</summary>
    public void KeyDownBack() => GoBack();

    void GoBack()
    {
        if (_history.Count == 0) return;
        _goingBack = true;
        try { Navigate(_history.Pop()); } finally { _goingBack = false; }
    }

    void AddPage(string id, string title, MaterialIconKind icon, Func<Control> build)
    {
        // WinUI NavigationViewItem: a 3×16 accent pill on the left of the selected item, 16 px icon, 14 px text
        var pill = new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Center, Opacity = 0 }
            .Res(Border.BackgroundProperty, "LedgeAccentIndicator");
        var iconCtl = U.Icon(icon, 16);
        iconCtl.Margin = new Thickness(13, 0, 14, 0);
        var text = new TextBlock { Text = title, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var row = new DockPanel { Children = { pill, iconCtl, text } };
        DockPanel.SetDock(pill, Avalonia.Controls.Dock.Left);
        DockPanel.SetDock(iconCtl, Avalonia.Controls.Dock.Left);
        var b = new Button { Content = row, Classes = { "nav" } };
        Avalonia.Automation.AutomationProperties.SetName(b, title);
        b.Click += (_, _) => Navigate(id);
        _pages[id] = (b, title, build, pill);
        _nav.Children.Add(b);
    }

    public void Navigate(string id)
    {
        if (!_pages.TryGetValue(id, out var page)) return;
        if (!_goingBack && _current.Length > 0 && _current != id) _history.Push(_current);
        if (_back != null) _back.IsEnabled = _history.Count > 0;
        _current = id;
        if (S.LastSettingsPage != id) { S.LastSettingsPage = id; S.Save(); }
        foreach (var (key, p) in _pages)
        {
            var on = key == id;
            p.Button.Classes.Set("selected", on);
            p.Button.FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal;
            p.Pill.Opacity = on ? 1 : 0;
        }
        Control body;
        try { body = page.Build(); }
        catch (Exception ex) { Log.Error("settings page " + id, ex); body = U.Text("This page failed to open: " + ex.Message); }
        var header = new TextBlock { Text = page.Title, FontSize = 28, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 16) };
        var content = new StackPanel { Margin = new Thickness(36, 28, 36, 36), Spacing = 4, MaxWidth = 1000, Children = { header, body } };
        _content.Content = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = Motion.In(content, 0, 16) };
    }

    // ------------------------------------------------------------------ Find a setting

    /// <summary>Every page and card title, built once from a hidden Settings instance (nothing is saved or shown).</summary>
    public static List<SettingsSearchEntry> SearchIndex()
    {
        if (_index != null) return _index;
        var list = new List<SettingsSearchEntry>();
        var w = new SettingsWindow(indexOnly: true);
        var lastPage = S.LastSettingsPage;
        foreach (var (id, p) in w._pages)
        {
            list.Add(new SettingsSearchEntry(id, p.Title, p.Title));
            _collect = list; _collectPage = (id, p.Title, "");
            try { p.Build(); } catch (Exception ex) { Log.Error("settings index " + id, ex); }
            finally { _collect = null; }
        }
        S.LastSettingsPage = lastPage;
        try { w.Close(); } catch { }
        return _index = list;
    }

    void ShowSearchResults()
    {
        if (_search == null || _searchResults == null || _searchPopup == null) return;
        var q = _search.Text ?? "";
        LastSearch = SettingsSearch.Find(SearchIndex(), q, 10);
        _searchResults.Children.Clear();
        if (q.Trim().Length == 0) { _searchPopup.IsOpen = false; return; }
        if (LastSearch.Count == 0) _searchResults.Children.Add(new TextBlock { Text = "No results. Try other words.", Margin = new Thickness(12, 10), FontSize = 13 }.Also(t => t.Classes.Add("secondary")));
        foreach (var r in LastSearch)
        {
            var lines = U.Col(0, new TextBlock { Text = r.Title, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis });
            var where = r.Title == r.PageTitle ? "Settings page" : string.IsNullOrEmpty(r.Section) ? r.PageTitle : $"{r.PageTitle} › {r.Section}";
            lines.Children.Add(new TextBlock { Text = where, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis }.Also(t => t.Classes.Add("secondary")));
            var b = new Button { Classes = { "nav" }, Content = lines, Padding = new Thickness(12, 6), HorizontalAlignment = HorizontalAlignment.Stretch };
            var target = r;
            b.Click += (_, _) => GoTo(target);
            _searchResults.Children.Add(b);
        }
        _searchPopup.IsOpen = true;
    }

    /// <summary>Opens the result's page and scrolls its card into view with a short accent highlight.</summary>
    public void GoTo(SettingsSearchEntry r)
    {
        if (_searchPopup != null) _searchPopup.IsOpen = false;
        Navigate(r.PageId);
        if (r.Title == r.PageTitle) return;
        Dispatcher.UIThread.Post(() =>
        {
            var card = _content.GetLogicalDescendants<Border>().FirstOrDefault(b => b.Classes.Contains("settingscard") && b.Tag as string == r.Title);
            if (card == null) return;
            card.BringIntoView();
            card.Res(Border.BorderBrushProperty, "LedgeAccentBrush");
            DispatcherTimer.RunOnce(() => card.Res(Border.BorderBrushProperty, "LedgeCardStroke"), TimeSpan.FromSeconds(1.6));
        }, DispatcherPriority.Background);
    }

    // ------------------------------------------------------------------ building blocks

    static void Apply(bool hotkeys = false)
    {
        AppHost.SaveSettings();
        if (hotkeys) App.RegisterHotkey();
    }

    static Control Header(string text)
    {
        if (_collect != null) _collectPage = (_collectPage.Id, _collectPage.Title, text);
        return new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeight.SemiBold, Margin = new Thickness(1, 22, 0, 6) };
    }

    /// <summary>One settings row (WinUI SettingsCard): icon, title, description, and the control on the right.</summary>
    static Control Card(MaterialIconKind icon, string title, string description, Control? control)
    {
        _collect?.Add(new SettingsSearchEntry(_collectPage.Id, _collectPage.Title, title, description ?? "", _collectPage.Section));
        var text = U.Col(1, new TextBlock { Text = title, FontSize = 14, TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrEmpty(description)) text.Children.Add(new TextBlock { Text = description, FontSize = 12, TextWrapping = TextWrapping.Wrap }.Also(t => t.Classes.Add("secondary")));
        text.VerticalAlignment = VerticalAlignment.Center;
        var iconCtl = U.Icon(icon, 20);
        iconCtl.Margin = new Thickness(2, 0, 18, 0);
        iconCtl.VerticalAlignment = VerticalAlignment.Center;
        var row = new DockPanel { MinHeight = 40 };
        DockPanel.SetDock(iconCtl, Avalonia.Controls.Dock.Left);
        row.Children.Add(iconCtl);
        if (control != null)
        {
            control.VerticalAlignment = VerticalAlignment.Center;
            control.Margin = new Thickness(16, 0, 0, 0);
            DockPanel.SetDock(control, Avalonia.Controls.Dock.Right);
            row.Children.Add(control);
        }
        row.Children.Add(text);
        return new Border { Classes = { "settingscard" }, Child = row, Tag = title };
    }

    static ToggleSwitch Switch(bool value, Action<bool> set, bool hotkeys = false)
    {
        var t = new ToggleSwitch { IsChecked = value, OnContent = "On", OffContent = "Off", MinWidth = 0 };
        t.IsCheckedChanged += (_, _) => U.Safe(() => { set(t.IsChecked == true); Apply(hotkeys); });
        return t;
    }

    static ComboBox Choice(string[] items, int selected, Action<int> set)
    {
        var c = new ComboBox { ItemsSource = items, SelectedIndex = Math.Clamp(selected, 0, items.Length - 1), MinWidth = 180 };
        c.SelectionChanged += (_, _) => U.Safe(() => { if (c.SelectedIndex >= 0) { set(c.SelectedIndex); Apply(); } });
        return c;
    }

    /// <summary>The Maximum view height box: turned off while Reserve Screen Window is on.</summary>
    NumericUpDown? _heightPercent;
    public NumericUpDown? HeightPercentBox => _heightPercent;

    static NumericUpDown Number(int value, int min, int max, Action<int> set, int step = 1)
    {
        var n = U.Number(value, min, max, step);
        n.ValueChanged += (_, _) => U.Safe(() => { if (n.Value is { } v) { set((int)v); Apply(); } });
        return n;
    }

    /// <summary>Text applied when the box loses focus or Enter is pressed; <paramref name="set"/> may throw to reject it.</summary>
    static TextBox Field(string watermark, string value, Action<string> set, bool hotkeys = false, double width = 220)
    {
        var t = U.Input(watermark, value);
        t.Width = width;
        var last = value;
        void Commit()
        {
            var v = (t.Text ?? "").Trim();
            if (v == last) return;
            try { set(v); last = v; Apply(hotkeys); }
            catch (Exception ex) { Toast.Show(ex.Message, error: true); t.Text = last; }
        }
        t.LostFocus += (_, _) => Commit();
        t.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) Commit(); };
        return t;
    }

    static string CheckHotkey(string v, bool allowEmpty)
    {
        if (allowEmpty && v.Length == 0) return v;
        if (!HotkeyParser.TryParse(v, out _, out _)) throw new FormatException("A shortcut needs a modifier and a key, like Ctrl+Alt+Space or Win+Shift+L.");
        return v;
    }

    // ------------------------------------------------------------------ pages

    Control GeneralPage() => U.Col(6,
        Card(MaterialIconKind.Power, "Start Ledge with Windows", "Start Ledge automatically after you sign in to your computer",
            Switch(S.StartWithWindows, v => S.StartWithWindows = v)),
        Card(MaterialIconKind.ThemeLightDark, "App theme", "Light, dark, or follow Windows",
            Choice(new[] { "Use Windows setting", "Dark", "Light" }, (int)S.Theme, i => S.Theme = (ThemeMode)i)),
        Card(MaterialIconKind.Translate, "Language", "Ledge is in English. Other languages aren't available yet", null),
        Card(MaterialIconKind.DockWindow, "Settings opens on", "Home, or the page you used last",
            Choice(new[] { "Home", "Last page used" }, S.SettingsOpenLastPage ? 1 : 0, i => S.SettingsOpenLastPage = i == 1).Also(c => Avalonia.Automation.AutomationProperties.SetName(c, "Settings opens on"))),
        Card(MaterialIconKind.BellOutline, "Notifications", "Ledge's short messages (\"Copied\", \"Saved\"…). Errors, reminders and alerts always show",
            Switch(S.ShowNotifications, v => S.ShowNotifications = v).Also(t => Avalonia.Automation.AutomationProperties.SetName(t, "Notifications"))),
        Header("Interaction"),
        Card(MaterialIconKind.KeyboardOutline, "Keyboard navigation", "Use Win+Ctrl+[Num] to open the tool at that position on the bar",
            Switch(S.KeyboardNavigation, v => S.KeyboardNavigation = v, hotkeys: true)),
        Card(MaterialIconKind.EyeOutline, "Show or hide the bar", "Shortcut that toggles the bar from anywhere",
            Field("Ctrl+Alt+Space", S.ToggleHotkey, v => S.ToggleHotkey = CheckHotkey(v, false), hotkeys: true, width: 180)),
        Card(MaterialIconKind.ClipboardTextClockOutline, "Open clipboard history", "Shortcut that opens the clipboard from anywhere. Leave empty to turn it off",
            Field("Ctrl+Alt+V", S.ClipboardHotkey, v => S.ClipboardHotkey = CheckHotkey(v, true), hotkeys: true, width: 180)),
        Card(MaterialIconKind.FormatTextVariant, "Actions for selected text", "When you select text in any app, show matching actions on the bar",
            Switch(S.SelectionActions, v => S.SelectionActions = v)),
        Header("Privacy"),
        Card(MaterialIconKind.MonitorEye, "Screenshot & recording protection",
            "Prevent screen recorders and screenshots from capturing Ledge. Useful if the bar may show personal information, such as from the clipboard",
            Switch(S.ProtectFromCapture, v => S.ProtectFromCapture = v)),
        Card(MaterialIconKind.ShieldLockOutline, "Protect the clipboard panel", "Hide the clipboard panel from screenshots even when the bar itself can be captured",
            Switch(S.ExcludeFromScreenCapture, v => S.ExcludeFromScreenCapture = v)),
        Header("Reset"),
        Card(MaterialIconKind.Restore, "Reset all settings", "Every setting goes back to its default. Your clipboard history, lists, screenshots and files stay", ResetAllButton()));

    /// <summary>Swatch + list of accent colours (first entry follows Windows) + a hex box for any other colour.</summary>
    static Control AccentPicker()
    {
        var swatch = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center }
            .Res(Border.BackgroundProperty, "LedgeAccentBrush").Res(Border.BorderBrushProperty, "LedgeCardStroke");
        var names = Win11.AccentChoices.Select(c => c.Name).Append("Custom").ToArray();
        var index = S.AccentColor.Length == 0 ? 0 : Array.FindIndex(Win11.AccentChoices, c => c.Hex.Equals(S.AccentColor, StringComparison.OrdinalIgnoreCase));
        if (index < 0) index = names.Length - 1;
        var hex = U.Input("#RRGGBB", S.AccentColor.Length > 0 ? S.AccentColor : Win11.Hex(Win11.Accent));
        hex.Width = 96;
        hex.IsVisible = index == names.Length - 1;
        Avalonia.Automation.AutomationProperties.SetName(hex, "Custom accent colour");
        var combo = new ComboBox { ItemsSource = names, SelectedIndex = index, MinWidth = 200 };
        Avalonia.Automation.AutomationProperties.SetName(combo, "Accent colour");
        combo.SelectionChanged += (_, _) => U.Safe(() =>
        {
            var i = combo.SelectedIndex;
            if (i < 0) return;
            hex.IsVisible = i == names.Length - 1;
            if (i < Win11.AccentChoices.Length) { S.AccentColor = Win11.AccentChoices[i].Hex; Apply(); }
            else hex.Focus();
        });
        void Commit()
        {
            var v = LedgeSettings.NormalizeAccent(hex.Text);
            if (v.Length == 0) { Toast.Show("Type a colour like #0078D4", error: true); return; }
            if (v == S.AccentColor) return;
            S.AccentColor = v; hex.Text = v; Apply();
        }
        hex.LostFocus += (_, _) => { if (hex.IsVisible) Commit(); };
        hex.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) Commit(); };
        return U.Row(8, swatch, combo, hex);
    }

    static Button ResetAllButton()
    {
        var b = U.Btn("Reset…", () => { }, MaterialIconKind.Restore);
        Avalonia.Automation.AutomationProperties.SetName(b, "Reset all settings");
        var confirm = U.Btn("Reset every setting", () =>
        {
            AppHost.ResetSettings();
            b.Flyout?.Hide();
            Toast.Show("All settings are back to their defaults");
            Current?.Navigate("general");
        }, MaterialIconKind.Restore, accent: true);
        Avalonia.Automation.AutomationProperties.SetName(confirm, "Confirm reset all settings");
        b.Flyout = new Flyout { Content = U.Col(8, U.Text("Reset every Ledge setting to its default?"), confirm) };
        return b;
    }

    Control PersonalizationPage()
    {
        var screens = App.Bar?.Screens.All ?? Array.Empty<Avalonia.Platform.Screen>();
        var screenNames = screens.Select((sc, i) => $"{i + 1}: {sc.Bounds.Width}×{sc.Bounds.Height}{(sc.IsPrimary ? " (main)" : "")}").DefaultIfEmpty("1: main").ToArray();
        int[] sizes = { 26, 30, 40 };
        var sizeIndex = Array.FindIndex(sizes, x => x >= S.Thickness);
        return U.Col(6,
            Card(MaterialIconKind.ThemeLightDark, "App theme", "Select which app theme to display",
                Choice(new[] { "Use system settings", "Dark", "Light" }, (int)S.Theme, i => S.Theme = (ThemeMode)i)),
            Card(MaterialIconKind.Palette, "Accent colour", "Used for switches, buttons, the selected page and the bar's highlights. Follows Windows unless you pick one",
                AccentPicker()),
            Card(MaterialIconKind.Blur, "Backdrop style", "Select the background style for the bar",
                Choice(new[] { "Same as taskbar", "Acrylic", "Solid" }, (int)S.Backdrop, i => S.Backdrop = (Backdrop)i)),
            Card(MaterialIconKind.RoundedCorner, "Corner style", S.Floating ? "Corner roundness of the floating island" : "Select the corner style for the bar",
                Choice(new[] { "Flat", "Rounded" }, (int)S.Style, i => S.Style = (BarStyle)i)),
            Card(MaterialIconKind.DockBottom, "Bar position", "Dock the bar to a screen edge, or make it a floating island you can move anywhere",
                Choice(new[] { "Bottom", "Top", "Left", "Right", "Floating" }, S.Floating ? 4 : (int)S.Edge, i =>
                {
                    // the docked edge is kept while floating, so switching back restores it
                    if (i == 4) S.Floating = true; else { S.Floating = false; S.Edge = (DockEdge)i; }
                    Dispatcher.UIThread.Post(() => Navigate("personalization"));
                })),
            Card(MaterialIconKind.ArrowExpandVertical, S.Floating ? "Island size" : "Bar size", S.Floating ? "Height of a horizontal island (width of a vertical one)" : "Select the size the bar should be",
                Choice(new[] { "Small", "Medium", "Large" }, sizeIndex < 0 ? 2 : sizeIndex, i => S.Thickness = sizes[i])),
            Card(MaterialIconKind.Monitor, "Display", S.Floating ? "The screen the island starts on. Dragging the island to another screen changes this" : "The screen that shows the bar",
                Choice(screenNames, S.MonitorIndex, i => S.MonitorIndex = i)),
            Card(MaterialIconKind.DockWindow, "Reserve screen space",
                S.Floating ? "Not used while floating: the island never takes screen space. Your choice is kept and comes back when you dock the bar" : "Windows don't go under the bar, like with the taskbar",
                Switch(S.ReserveSpace, v => S.ReserveSpace = v).Also(t => t.IsEnabled = !S.Floating)),
            FloatingSection(),
            Header("Maximum view (side panel)"),
            Card(MaterialIconKind.DockRight, "Side", "Where the Maximum view panel sits. It rests on the bottom of the screen, like the bar's pop-ups (or fills a reserved strip, below)",
                Choice(new[] { "Right", "Left" }, S.ExpandedSide == "Left" ? 1 : 0, i => S.ExpandedSide = i == 1 ? "Left" : "Right")),
            Card(MaterialIconKind.ArrowExpandHorizontal, "Width", "320 to 1000. You can also drag the panel's inner edge",
                Number(S.ExpandedWidth, 320, 1000, v => S.ExpandedWidth = v, 20)),
            Card(MaterialIconKind.ArrowExpandVertical, "Height (% of the screen)", "Measured up from the bottom of the screen. Not used while Reserve Screen Window is on (the panel then fills the screen's height)",
                Number(S.ExpandedHeightPercent, 40, 100, v => S.ExpandedHeightPercent = v, 5).Also(n => { _heightPercent = n; n.IsEnabled = !S.ExpandedReserve; Avalonia.Automation.AutomationProperties.SetName(n, "Height percent"); })),
            Card(MaterialIconKind.DockWindow, "Reserve Screen Window", "Keep a full-height strip of the screen for Maximum view, like the taskbar: maximized windows shrink to fit beside it and Ledge pop-ups open beside it instead of on top. Off: it floats above other windows",
                Switch(S.ExpandedReserve, v => { S.ExpandedReserve = v; if (_heightPercent != null) _heightPercent.IsEnabled = !v; SidePanelWindow.Current?.Place(); }).Also(t => Avalonia.Automation.AutomationProperties.SetName(t, "Reserve Screen Window"))),
            Card(MaterialIconKind.ArrowExpand, "Open Maximum view", "The Clipboard tab group (Clipboard History and Copy Deck), plus any tool or tab group you add with +",
                U.Btn("Open", () => SidePanelWindow.Open())),
            Header("Smart bar"),
            Card(MaterialIconKind.AutoFix, "Smart bar", "Show only the tools you keep on the bar. Tools you use come to the front for a while, then go back to All tools",
                Switch(S.SmartBar, v => S.SmartBar = v, hotkeys: true)),
            Card(MaterialIconKind.TimerSandEmpty, "Keep used tools in front for (minutes)", "Each use restarts the timer. A thin line under the tool shows the time left",
                Number(S.ActiveToolMinutes, 1, 240, v => S.ActiveToolMinutes = v)),
            Card(MaterialIconKind.ViewColumnOutline, "Most tools in front at once", "Older ones go back first",
                Number(S.MaxActiveTools, 1, 12, v => S.MaxActiveTools = v)),
            Card(MaterialIconKind.ClipboardClockOutline, "Show copied items on the bar for (minutes)", "Older copies leave the bar but stay in clipboard history. 0 keeps the newest items always. Pinned items always stay",
                Number(S.ClipboardVisibleMinutes, 0, 1440, v => S.ClipboardVisibleMinutes = v, 5)),
            Card(MaterialIconKind.Pound, "Copied items on the bar", "Most items in the strip. Scroll it sideways with the mouse wheel",
                Number(S.ClipboardItemsOnBar, 0, 20, v => S.ClipboardItemsOnBar = v)),
            Card(MaterialIconKind.Animation, "Animations", "Subtle motion when tools and copied items come and go",
                Switch(S.Animations, v => S.Animations = v)),
            Header("Bar content"),
            ProfilesCard(),
            Card(MaterialIconKind.ViewGridOutline, "Show the all-tools button", "The grid button at the start of the bar. Win+Ctrl+[Num] still works without it",
                Switch(S.ShowToolsButton, v => S.ShowToolsButton = v)),
            Card(MaterialIconKind.DotsHorizontal, "Show More button", "Display the More (…) button to access settings. When hidden, right-click an empty spot on the bar",
                Switch(S.ShowMoreButton, v => S.ShowMoreButton = v)),
            Card(MaterialIconKind.Label, "Show tool names", "Show a label next to each icon on the bar",
                Switch(S.ShowLabels, v => S.ShowLabels = v)),
            Card(MaterialIconKind.EyeOffOutline, "Hide idle tools", "Hide tools that have nothing to show right now, like media controls when nothing plays",
                Switch(S.ContextAware, v => S.ContextAware = v)),
            Header("Manage tools"),
            ToolsPage());
    }

    /// <summary>Floating island options, shown only when Bar position is Floating.</summary>
    Control FloatingSection()
    {
        if (!S.Floating) return new Panel();
        void Bar(Action<Ui.BarWindow> a) { if (App.Bar is { } b) a(b); }
        var hide = Switch(S.IslandHidden, v => S.IslandHidden = v);
        var mini = Switch(S.IslandMinimized, v => S.IslandMinimized = v);
        return U.Col(6,
            Header("Floating island"),
            U.Caption("Drag the island by its grip (or any empty spot) to move it. Right-click it for these options too."),
            Card(MaterialIconKind.ArrowSplitVertical, "Orientation", "Lay the island out in a row or a column. It stays where it is",
                Choice(new[] { "Horizontal", "Vertical" }, (int)S.IslandOrientation, i => S.IslandOrientation = (IslandOrientation)i)),
            Card(MaterialIconKind.Magnet, "Position", "Free: stays exactly where you drop it. Snap to edge or corner: glides to the nearest one when you let go",
                Choice(new[] { "Free position", "Snap to edge", "Snap to corner" }, (int)S.IslandSnap, i => { S.IslandSnap = (IslandSnap)i; Dispatcher.UIThread.Post(() => Bar(b => b.SettleIsland(true))); })),
            Card(MaterialIconKind.CrosshairsGps, "Reset position", "Put the island back at the bottom centre of the screen",
                U.Btn("Reset", () => { S.IslandX = 0.5; S.IslandY = 0.9; S.IslandIconX = S.IslandIconY = -1; Apply(); })),
            Header("Hide / Unhide (transparency only)"),
            Card(MaterialIconKind.EyeOffOutline, "Hide", "On: the island (or the minimized square) is nearly invisible but still clickable. It keeps its size, shape and place. Off: Unhide",
                hide),
            Card(MaterialIconKind.Autorenew, "Automatic transparency", "Rest the pointer on a hidden island to see it for a while; it fades again after the pointer leaves. Off: it stays faint until you Unhide",
                Switch(S.IslandAutoTransparency, v => S.IslandAutoTransparency = v)),
            Card(MaterialIconKind.Opacity, "Transparency level (% visible)", "How visible the hidden island is (at least 5%, so you can always find it)",
                Number(S.IslandHiddenOpacity, 5, 60, v => S.IslandHiddenOpacity = v, 2)),
            Card(MaterialIconKind.TimerOutline, "Show after hovering (seconds)", "2 to 10 seconds. Rest the pointer on the hidden island (or square) this long to see it; on a hidden square the Maximize button then appears. Clicking shows it at once too",
                Number(S.IslandRevealSeconds, 2, 10, v => S.IslandRevealSeconds = v)),
            Card(MaterialIconKind.TimerSandEmpty, "Fade again after leaving (seconds)", "2 to 10 seconds after the pointer leaves",
                Number(S.IslandFadeSeconds, 2, 10, v => S.IslandFadeSeconds = v)),
            Header("Minimize / Maximize (size only)"),
            Card(MaterialIconKind.WindowMinimize, "Minimize", "Collapse the island into a small square with a grid icon. Point at the square and click Maximize to bring the island back; drag it to move it. Doesn't change Hide",
                mini),
            Card(MaterialIconKind.TimerCogOutline, "Minimize automatically", "Collapse to the square when you haven't touched the island for a while",
                Switch(S.IslandAutoMinimize, v => S.IslandAutoMinimize = v)),
            Card(MaterialIconKind.Timer, "Minimize after (minutes)", "",
                Number(S.IslandAutoMinimizeMinutes, 1, 120, v => S.IslandAutoMinimizeMinutes = v)));
    }

    Control ToolsPage()
    {
        var list = U.Col(6);
        var sills = (App.Bar?.Sills ?? Sill.CreateAll()).ToDictionary(x => x.Id);
        void Render()
        {
            list.Children.Clear();
            // pinned (kept) tools first, then the other turned-on tools, each in bar order; turned-off tools stay listed
            // under their own heading, so they're easy to find and turn back on
            var ordered = ManageToolsOrder(S);
            var pinnedGroup = ordered.Where(id => S.EnabledSills.Contains(id) && S.PinnedSills.Contains(id)).ToList();
            var otherGroup = ordered.Where(id => S.EnabledSills.Contains(id) && !S.PinnedSills.Contains(id)).ToList();
            string? lastHeader = null;
            foreach (var id in ordered)
            {
                if (!sills.TryGetValue(id, out var sill)) continue;
                var enabled = S.EnabledSills.Contains(id);
                var header = !enabled ? "Turned off (switch on to bring back)" : S.PinnedSills.Contains(id) ? "Pinned (kept on the bar)" : "Other tools";
                if (header != lastHeader) { lastHeader = header; list.Children.Add(Header(header)); }
                var sw = new ToggleSwitch { IsChecked = enabled, OnContent = "Enabled", OffContent = "Disabled", MinWidth = 0 };
                sw.IsCheckedChanged += (_, _) => U.Safe(() =>
                {
                    if (sw.IsChecked == true && !S.EnabledSills.Contains(id))
                    {
                        // put it back where it was in the default order, and keep it on the bar so it visibly comes back
                        var pos = Array.IndexOf(LedgeSettings.AllSills, id);
                        var before = LedgeSettings.AllSills.Take(pos).LastOrDefault(S.EnabledSills.Contains);
                        S.EnabledSills.Insert(before == null ? 0 : S.EnabledSills.IndexOf(before) + 1, id);
                        if (!S.PinnedSills.Contains(id)) S.PinnedSills.Add(id);
                    }
                    if (sw.IsChecked != true) S.EnabledSills.Remove(id);
                    Apply(); Render();
                });
                void Move(int delta)
                {
                    // moves within its own group (pinned or other): swaps places with the neighbour shown above or below
                    var group = S.PinnedSills.Contains(id) ? pinnedGroup : otherGroup;
                    var k = group.IndexOf(id) + delta;
                    if (k < 0 || k >= group.Count) return;
                    var other = group[k];
                    int i = S.EnabledSills.IndexOf(id), j = S.EnabledSills.IndexOf(other);
                    if (i < 0 || j < 0) return;
                    (S.EnabledSills[i], S.EnabledSills[j]) = (S.EnabledSills[j], S.EnabledSills[i]);
                    Apply(); Render();
                }
                var kept = S.PinnedSills.Contains(id);
                var controls = U.Row(2,
                    U.IconButton(kept ? MaterialIconKind.Pin : MaterialIconKind.PinOutline, kept ? "Kept on the bar (click to show only while in use)" : "Keep on the bar", () =>
                    {
                        if (!S.PinnedSills.Remove(id)) S.PinnedSills.Add(id);
                        Apply(); Render();
                    }, 16),
                    U.IconButton(MaterialIconKind.ChevronUp, "Move left / up", () => Move(-1), 16),
                    U.IconButton(MaterialIconKind.ChevronDown, "Move right / down", () => Move(1), 16),
                    sw);
                // only the pin and move buttons wait for the tool to be on; the switch itself must always work
                // (ToggleSwitch is a Button too, so it is excluded explicitly; that was the "can't turn it back on" bug)
                foreach (var b in controls.Children.OfType<Button>().Where(b => b is not ToggleSwitch)) b.IsEnabled = enabled;
                list.Children.Add(Card(sill.Icon, sill.Title, sill.Description, controls));
            }
        }
        Render();
        var reset = U.Btn("Reset order", () =>
        {
            S.EnabledSills = LedgeSettings.AllSills.Where(S.EnabledSills.Contains).ToList();
            Apply(); Render();
        });
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        return U.Col(6, reset, list);
    }

    /// <summary>Manage tools order: pinned tools on top, then the other turned-on tools (both in bar order), then turned-off tools.</summary>
    public static List<string> ManageToolsOrder(LedgeSettings s) =>
        s.EnabledSills.Where(s.PinnedSills.Contains)
            .Concat(s.EnabledSills.Where(id => !s.PinnedSills.Contains(id)))
            .Concat(LedgeSettings.AllSills.Except(s.EnabledSills)).ToList();

    Control ClipboardPage() => U.Col(6,
        Header("General"),
        Card(MaterialIconKind.FormatListBulleted, "Compact mode", "Display all clipboard items in a single popup instead of individual items on the bar",
            Switch(S.ClipboardCompact, v => S.ClipboardCompact = v)),
        Card(MaterialIconKind.Pound, "Maximum number of items", "How many items should be kept in the clipboard history",
            Number(S.ClipboardLimit, 10, 1000, v => S.ClipboardLimit = v, 10)),
        Card(MaterialIconKind.DockBottom, "Items on the bar", "Most recent items shown right on the bar. Click one to paste it",
            Number(S.ClipboardItemsOnBar, 0, 20, v => S.ClipboardItemsOnBar = v)),
        Card(MaterialIconKind.EyeOffOutline, "Hide passwords", "Mask items that look like passwords and skip items password managers mark as private",
            Switch(S.HideSensitiveClips, v => S.HideSensitiveClips = v)),
        Card(MaterialIconKind.CogOutline, "Open Windows clipboard settings", "",
            U.IconButton(MaterialIconKind.OpenInNew, "Open", () => AppHost.Platform.Open("ms-settings:clipboard"), 16)));

    /// <summary>Rejects a shortcut used twice inside Ledge; warns (but allows) one that other apps commonly use.</summary>
    static string CheckDeckHotkey(string name, string v, Func<LedgeSettings, string> self)
    {
        v = CheckHotkey(v, true);
        if (v.Length == 0) return v;
        var others = new (string Name, string Hotkey)[]
        {
            ("Show or hide the bar", S.ToggleHotkey), ("Open clipboard history", S.ClipboardHotkey),
            ("Start/stop collecting", S.DeckToggleHotkey), ("Open Copy Deck", S.DeckOpenHotkey), ("Paste entire deck", S.DeckPasteAllHotkey),
            ("Paste next item", S.DeckPasteNextHotkey), ("New deck", S.DeckNewHotkey), ("Switch deck", S.DeckSwitchHotkey),
        }.Where(o => o.Name != name);
        var n = HotkeyConflicts.Normalize(v);
        foreach (var o in others)
            if (!string.IsNullOrWhiteSpace(o.Hotkey) && HotkeyConflicts.Normalize(o.Hotkey).Equals(n, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"{n} is already used for “{o.Name}”.");
        if (HotkeyConflicts.CommonUse(v) is { } use)
            Toast.Show($"Heads up: {n} is commonly used for {use}. Ledge will take it over in every app while it runs.", error: true, seconds: 7);
        return v;
    }

    Control DeckPage()
    {
        var store = CopyDeckService.Store;
        string Mb(long b) => b < 1024 * 1024 ? $"{b / 1024.0:0} KB" : $"{b / 1024.0 / 1024:0.0} MB";
        var usage = U.Caption("");
        void ShowUsage()
        {
            var used = store.StorageBytes();
            var items = store.Decks.Sum(d => d.Items.Count);
            usage.Text = $"{store.Decks.Count} deck{(store.Decks.Count == 1 ? "" : "s")}, {items} item{(items == 1 ? "" : "s")}, {Mb(used)} of {S.DeckMaxStorageMb} MB used." +
                         (store.StorageNearlyFull ? " Storage is nearly full: clear decks you no longer need." : "");
            if (store.StorageNearlyFull) usage.Foreground = new SolidColorBrush(Color.Parse("#D13438")); else usage.ClearValue(TextBlock.ForegroundProperty);
        }
        ShowUsage();

        var deckNames = new[] { "None (use the last deck)" }.Concat(store.Decks.Select(d => d.Name)).ToArray();
        var defaultIndex = store.DefaultId == null ? 0 : store.Decks.ToList().FindIndex(d => d.Id == store.DefaultId) + 1;

        Button deleteAll = null!;
        var armed = false;
        deleteAll = U.Btn("Delete all decks", () =>
        {
            if (S.DeckConfirmDelete && !armed) { armed = true; ((deleteAll.Content as StackPanel)?.Children.OfType<TextBlock>().First())!.Text = "Click again to delete everything"; return; }
            store.DeleteAll(); Toast.Show("All decks deleted"); Navigate("deck");
        }, MaterialIconKind.DeleteForeverOutline);

        Control Hotkey(string name, string desc, string value, Action<string> set, string placeholder) =>
            Card(MaterialIconKind.KeyboardOutline, name, desc, Field(placeholder, value, v => set(CheckDeckHotkey(name, v, _ => value)), hotkeys: true, width: 190));

        return U.Col(6,
            U.Caption("Copy Deck collects several copies into a deck while collection is on, then pastes them in order. It never changes what Ctrl+C or Ctrl+V do, and nothing leaves your computer."),
            Header("General"),
            Card(MaterialIconKind.CardsOutline, "Copy Deck", "Show Copy Deck on the bar and turn on its shortcuts",
                Switch(S.DeckEnabled, v => S.DeckEnabled = v, hotkeys: true)),
            Card(MaterialIconKind.PlayCircleOutline, "Collection when Ledge starts", "Whether new copies are collected right after Ledge starts",
                Choice(new[] { "Off", "On", "Remember last state" }, (int)S.DeckStartup, i => S.DeckStartup = (DeckStartup)i)),
            Card(MaterialIconKind.StarOutline, "Default deck", "Selected when Ledge starts, and after the current deck is deleted",
                Choice(deckNames, Math.Max(0, defaultIndex), i => store.SetDefault(i == 0 ? null : store.Decks[i - 1].Id))),
            Card(MaterialIconKind.ContentSaveOutline, "Auto-save", "Save decks after every change. When off, decks are saved when Ledge exits",
                Switch(S.DeckAutoSave, v => S.DeckAutoSave = v)),
            Card(MaterialIconKind.Pound, "Maximum items per deck", "Copies beyond this are not added, and you get a notice",
                Number(S.DeckMaxItems, 5, 1000, v => S.DeckMaxItems = v, 5)),
            Header("What to collect"),
            Card(MaterialIconKind.FormatText, "Text", "Plain and formatted text (formatting is kept when the target app supports it)",
                Switch(S.DeckCollectText, v => S.DeckCollectText = v)),
            Card(MaterialIconKind.ImageOutline, "Images", "Screenshots and copied pictures, up to 25 MB each",
                Switch(S.DeckCollectImages, v => S.DeckCollectImages = v)),
            Card(MaterialIconKind.Link, "Links", "Web addresses",
                Switch(S.DeckCollectLinks, v => S.DeckCollectLinks = v)),
            Card(MaterialIconKind.FileMultipleOutline, "Files", "Files and folders copied in File Explorer (the deck stores their paths, not copies)",
                Switch(S.DeckCollectFiles, v => S.DeckCollectFiles = v)),
            Header("Pasting"),
            Card(MaterialIconKind.KeyboardReturn, "New line between items", "Press Enter between pasted items so each lands on its own line",
                Switch(S.DeckEnterBetween, v => S.DeckEnterBetween = v)),
            Card(MaterialIconKind.TimerSandEmpty, "Delay between items (ms)", "Raise this if a slow app misses items during Paste Entire Deck",
                Number(S.DeckPasteDelayMs, 100, 3000, v => S.DeckPasteDelayMs = v, 50)),
            Card(MaterialIconKind.DeleteSweepOutline, "Clear deck after a successful paste", "Only when every item was pasted",
                Switch(S.DeckClearAfterPaste, v => S.DeckClearAfterPaste = v)),
            Card(MaterialIconKind.AlertOutline, "Confirm before delete or clear", "Ask before removing a deck or all its items",
                Switch(S.DeckConfirmDelete, v => S.DeckConfirmDelete = v)),
            Header("Shortcuts"),
            U.Caption("Defaults use Ctrl+Alt+Shift because Ctrl+Shift+C, D and V are already used by browsers, Office and terminals. Leave a box empty to turn that shortcut off."),
            Hotkey("Start/stop collecting", "Turn collection on or off", S.DeckToggleHotkey, v => S.DeckToggleHotkey = v, "Ctrl+Alt+Shift+C"),
            Hotkey("Open Copy Deck", "Open the deck popup", S.DeckOpenHotkey, v => S.DeckOpenHotkey = v, "Ctrl+Alt+Shift+D"),
            Hotkey("Paste entire deck", "Paste every item into the app in front. Press again to stop", S.DeckPasteAllHotkey, v => S.DeckPasteAllHotkey = v, "Ctrl+Alt+Shift+V"),
            Hotkey("Paste next item", "Paste one item and move to the next (for apps that miss items)", S.DeckPasteNextHotkey, v => S.DeckPasteNextHotkey = v, "Ctrl+Alt+Shift+P"),
            Hotkey("New deck", "Create a deck and make it current", S.DeckNewHotkey, v => S.DeckNewHotkey = v, "Ctrl+Alt+Shift+N"),
            Hotkey("Switch deck", "Make the next deck current", S.DeckSwitchHotkey, v => S.DeckSwitchHotkey = v, "Ctrl+Alt+Shift+Right"),
            Header("Storage"),
            Card(MaterialIconKind.Harddisk, "Storage limit (MB)", "Images stop being added above this. You get a warning at 80%",
                Number(S.DeckMaxStorageMb, 50, 10000, v => S.DeckMaxStorageMb = v, 50)),
            usage,
            U.Wrap(
                U.Btn("Clean up", () => { var n = store.CleanOrphans(); ShowUsage(); Toast.Show(n == 0 ? "Nothing to clean up" : $"Removed {n} unused image file{(n == 1 ? "" : "s")}"); }, MaterialIconKind.Broom),
                U.Btn("Open folder", () => AppHost.Platform.Open(store.ImageDir), MaterialIconKind.FolderOpenOutline),
                deleteAll),
            U.Caption("Decks are saved in decks.json, and images as separate PNG files in the decks folder next to it, in Ledge's data folder."));
    }

    Control SelectionPage() => U.Col(6,
        Card(MaterialIconKind.FormatTextVariant, "Actions for selected text", "Conversions, link, color, JSON and text actions for whatever you select in any app. Password fields are ignored",
            Switch(S.SelectionActions, v => S.SelectionActions = v)));

    Control CurrencyPage()
    {
        var list = U.Col(6);
        var input = U.Input("Currency code, e.g. INR");
        input.Width = 200;
        void Render()
        {
            list.Children.Clear();
            foreach (var code in S.FavoriteCurrencies.ToList())
            {
                var c = code;
                list.Children.Add(Card(MaterialIconKind.CashMultiple, CurrencyName(c), c.ToUpperInvariant(),
                    U.IconButton(MaterialIconKind.DeleteOutline, "Remove", () => { S.FavoriteCurrencies.Remove(c); Apply(); Render(); }, 16)));
            }
        }
        void Add()
        {
            var v = (input.Text ?? "").Trim().ToLowerInvariant();
            if (v.Length != 3 || !v.All(char.IsLetter)) throw new FormatException("Type a 3-letter currency code, like INR or GBP.");
            if (!S.FavoriteCurrencies.Contains(v)) S.FavoriteCurrencies.Add(v);
            input.Text = "";
            Apply(); Render();
        }
        input.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) U.Safe(Add); };
        Render();
        return U.Col(6, Header("Favorite currencies"), U.Row(8, input, U.Btn("Add", Add, MaterialIconKind.Plus)), list);
    }

    static string CurrencyName(string code) => code.ToLowerInvariant() switch
    {
        "usd" => "US Dollar", "eur" => "Euro", "gbp" => "British Pound", "inr" => "Indian Rupee", "jpy" => "Japanese Yen", "cny" => "Chinese Yuan",
        "aud" => "Australian Dollar", "cad" => "Canadian Dollar", "chf" => "Swiss Franc", "aed" => "UAE Dirham", "sgd" => "Singapore Dollar",
        "sar" => "Saudi Riyal", "krw" => "South Korean Won", "brl" => "Brazilian Real", "rub" => "Russian Ruble", "zar" => "South African Rand",
        "btc" => "Bitcoin", _ => code.ToUpperInvariant(),
    };

    Control MediaPage() => U.Col(6,
        Header("General"),
        Card(MaterialIconKind.ImageOutline, "Show the media name and thumbnail", "",
            Switch(S.ShowMediaTitle, v => S.ShowMediaTitle = v)));

    Control RemindersPage() => U.Col(6,
        Header("General"),
        Card(MaterialIconKind.MessageAlertOutline, "Notification mode",
            "Choose how reminders appear.\n• A popup is small and blends into your workflow.\n• Full-screen notifications take over the display, so they are impossible to overlook, even in Focus mode.",
            new ToggleSwitch
            {
                IsChecked = S.ReminderStyle == ReminderStyle.FullScreen, OnContent = "Full-screen notification", OffContent = "Popup notification", MinWidth = 0,
            }.Also(t => t.IsCheckedChanged += (_, _) => U.Safe(() => { S.ReminderStyle = t.IsChecked == true ? ReminderStyle.FullScreen : ReminderStyle.Popup; Apply(); }))));

    Control FocusPage() => U.Col(6,
        Card(MaterialIconKind.TimerOutline, "Focus (minutes)", "", Number(S.PomodoroWorkMinutes, 1, 180, v => S.PomodoroWorkMinutes = v)),
        Card(MaterialIconKind.Coffee, "Short break (minutes)", "", Number(S.PomodoroShortBreakMinutes, 1, 60, v => S.PomodoroShortBreakMinutes = v)),
        Card(MaterialIconKind.Sofa, "Long break (minutes)", "", Number(S.PomodoroLongBreakMinutes, 1, 120, v => S.PomodoroLongBreakMinutes = v)),
        Card(MaterialIconKind.Repeat, "Rounds before a long break", "", Number(S.PomodoroRoundsBeforeLongBreak, 1, 12, v => S.PomodoroRoundsBeforeLongBreak = v)));

    Control ClockPage() => U.Col(6,
        Card(MaterialIconKind.ClockOutline, "24-hour clock", "", Switch(S.Use24HourClock, v => S.Use24HourClock = v)),
        Card(MaterialIconKind.TimerSand, "Show seconds", "", Switch(S.ShowSeconds, v => S.ShowSeconds = v)),
        Card(MaterialIconKind.CalendarToday, "Show the date on the bar", "", Switch(S.ShowDate, v => S.ShowDate = v)),
        Card(MaterialIconKind.CalendarWeek, "Week starts on Monday", "", Switch(S.WeekStartsMonday, v => S.WeekStartsMonday = v)));

    Control PerfPage() => U.Col(6,
        Card(MaterialIconKind.Cpu64Bit, "CPU on the bar", "", Switch(S.ShowCpu, v => S.ShowCpu = v)),
        Card(MaterialIconKind.Memory, "Memory on the bar", "", Switch(S.ShowRam, v => S.ShowRam = v)),
        Card(MaterialIconKind.ChartLine, "GPU on the bar", "", Switch(S.ShowGpu, v => S.ShowGpu = v)));

    Control AboutPage() => U.Col(6,
        Card(MaterialIconKind.InformationOutline, "Ledge " + AppHost.Version, "A dockable command bar for Windows", null),
        Header("What's new"),
        U.Text("2.9 • Every tool is an extension with its own version: 8 come with Ledge, the rest install from a .ledgeext or .zip file (or use the full installer). Password Wallet security questions (3 questions, 1 to 3 right answers, a 3 to 48 hour waiting period, then answer again and see your master password). Backup & sync: one encrypted backup file that restores on any PC, with your password or security questions, and Google Drive upload, restore and share-link restore. Ledge Companion for Chrome and Edge suggests your wallet logins under sign-in boxes and offers to save new ones."),
        U.Text("2.8 • Profiles and spaces: a profile is your own bar layout. Each profile has its own spaces (containers for tools and the date), each Hug or Fill with its tools Left, Center or Right, and the whole panel Left, Center or Right. The profile space sits first and switches profiles; More (…) is always last. A space with too many tools scrolls inside itself with a thin line and small arrows. Each tool once per profile (setting, on by default). Floating island up to 75% of the screen width."),
        U.Text("2.7 • Extensions: install, turn off and uninstall add-ons from Settings › Extensions. Comes with Downloads (live Chrome and Edge downloads), Password Wallet (encrypted, master password, auto-lock, Chrome/Edge import) and Secure Notes. Spaces: switch between sets of tools on the bar. Bar sections: place the tools and the date Left, Center or Right, Hug or Fill; a section with more buttons than room scrolls. Alarms: full-screen alarm with snooze, several times a day and animations. A smaller installer."),
        U.Text("1.5 • Smart bar: tools you use come to the front, with a line showing the time left, then go back to All tools. Copied items stay on the bar for a set time in a strip you scroll sideways. Cleaner popups with actions on hover, a compact header and Fluent styling. Every timer is in Personalization › Smart bar.\n1.4 • Copy Deck: collect several copies and paste them all in order."),
        U.Text("• Settings rebuilt with a sidebar and cards that apply instantly.\n• Thin bar that sits on the taskbar, with clipboard items as chips, an all-tools button and a More (…) menu.\n• Backdrop and corner styles, centered tools, compact clipboard mode, favourite currencies list.\n• Win+Ctrl+[Num] keyboard navigation and screenshot & recording protection."),
        Header("About"),
        U.Caption("Ledge is an independent, original app. It is not affiliated with, endorsed by, or derived from the code of WindowSill or Veler, LLC."),
        Card(MaterialIconKind.FolderOutline, "Data folder", AppPaths.DataDir, U.Btn("Open", () => AppHost.Platform.Open(AppPaths.DataDir))),
        Card(MaterialIconKind.TextBoxOutline, "Log file", Log.PathName, U.Btn("Open", () => AppHost.Platform.Open(Log.PathName))),
        Card(MaterialIconKind.Laptop, "Platform", AppHost.Platform.Name, null),
        U.Caption("Open-source components: Avalonia (MIT), Material Design Icons (Apache 2.0), QRCoder (MIT), SkiaSharp (MIT), PDFsharp (MIT), ONNX Runtime (MIT). Currency rates: fawazahmed0/exchange-api (CC0). Short links: is.gd."),
        Header("Help"),
        U.Text("• Click a tool on the bar to open it; right-click it for its settings, to keep it on the bar or to turn it off.\n" +
               "• " + S.ToggleHotkey + " shows or hides the bar; " + (S.ClipboardHotkey.Length > 0 ? S.ClipboardHotkey : "(no shortcut)") + " opens clipboard history; Win+Ctrl+1…9 opens the tool at that place.\n" +
               "• Screenshot and Screen text: drag a box over the frozen screen; Enter takes the whole screen, Esc cancels.\n" +
               "• Screen ruler: drag to move, ↔ to stretch, ⟳ to turn; click for a marker; R turns 90°, U changes units, Esc closes.\n" +
               "• Keep Awake: pick a mode and press Start; the bar shows the time left.\n" +
               "• Drop files on the bar to give them to a tool (pictures, PDFs, zips, text files)."),
        Card(MaterialIconKind.TextBoxSearchOutline, "Something not working?", "The log file has the details of any error. You can open it here and send it along when you ask for help",
            U.Btn("Open log", () => AppHost.Platform.Open(Log.PathName))),
        Header("Privacy"),
        U.Text("Ledge works on your PC. Your clipboard history, screenshots, screen text, Keep Awake history and settings stay in the folders listed under Storage & permissions, and are never uploaded. " +
               "Ledge only goes online for what you ask it to: currency rates, shortening a link (is.gd), your calendar feeds, AI requests to the services you add under AI Models (with your own key, kept encrypted with Windows), and Ollama or LM Studio on your own PC. " +
               "Screen text uses Windows' built-in OCR on your PC. There are no accounts, ads or tracking."),
        Header("Terms"),
        U.Text("Ledge is provided as it is, without any warranty. You may use it on your own PCs. You're responsible for what you capture, copy and share with it, and for following the terms of any AI service you connect."),
        Header("Updates"),
        U.Caption("Ledge doesn't check online for updates (there is no update server). To update, run a newer Ledge-Setup over this one: your settings and history are kept."));
}
