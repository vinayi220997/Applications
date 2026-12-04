using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>Settings: a sidebar of pages on the left, cards with switches on the right. Changes apply immediately.</summary>
public sealed class SettingsWindow : Window
{
    static SettingsWindow? _open;

    public static void ShowSingle() => ShowPage(null);
    public static void ShowTools() => ShowPage("tools");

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
    readonly Dictionary<string, (Button Button, string Title, Func<Control> Build)> _pages = new();
    string _current = "";
    static LedgeSettings S => AppHost.Settings;

    public SettingsWindow()
    {
        Title = "Settings - Ledge";
        Width = 900; Height = 620;
        MinWidth = 640; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = App.Bar?.Icon;

        AddPage("general", "General", MaterialIconKind.CogOutline, GeneralPage);
        AddPage("personalization", "Personalization", MaterialIconKind.Brush, PersonalizationPage);
        AddPage("tools", "Manage tools", MaterialIconKind.PuzzleOutline, ToolsPage);
        AddPage("about", "About", MaterialIconKind.InformationOutline, AboutPage);
        _nav.Children.Add(new TextBlock { Text = "Tools", FontSize = 13, Opacity = 0.75, Margin = new Thickness(12, 14, 0, 4) });
        AddPage("clipboard", "Clipboard history", MaterialIconKind.ClipboardTextClockOutline, ClipboardPage);
        AddPage("selection", "Selected text", MaterialIconKind.FormatTextVariant, SelectionPage);
        AddPage("ai", "AI writing", MaterialIconKind.CreationOutline, AiPage);
        AddPage("currency", "Currency converter", MaterialIconKind.CurrencyUsd, CurrencyPage);
        AddPage("media", "Media control", MaterialIconKind.PlayCircleOutline, MediaPage);
        AddPage("reminders", "Short-term reminders", MaterialIconKind.BellOutline, RemindersPage);
        AddPage("focus", "Focus timer", MaterialIconKind.TimerOutline, FocusPage);
        AddPage("clock", "Clock & calendar", MaterialIconKind.CalendarMonthOutline, ClockPage);
        AddPage("perf", "Performance", MaterialIconKind.Speedometer, PerfPage);

        var navHost = new Border
        {
            Width = 260,
            Padding = new Thickness(8, 12, 8, 8),
            Child = new ScrollViewer { Content = _nav, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
        };
        var root = new DockPanel();
        DockPanel.SetDock(navHost, Avalonia.Controls.Dock.Left);
        root.Children.Add(navHost);
        root.Children.Add(new Border { Background = CardBackground(0x0C), CornerRadius = new CornerRadius(8, 0, 0, 0), Child = _content });
        Content = root;
        Navigate("general");
    }

    void AddPage(string id, string title, MaterialIconKind icon, Func<Control> build)
    {
        var b = new Button
        {
            Content = U.Row(12, U.Icon(icon, 16), new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center }),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Padding = new Thickness(12, 8), CornerRadius = new CornerRadius(4),
        };
        b.Click += (_, _) => Navigate(id);
        _pages[id] = (b, title, build);
        _nav.Children.Add(b);
    }

    public void Navigate(string id)
    {
        if (!_pages.TryGetValue(id, out var page)) return;
        _current = id;
        foreach (var (key, p) in _pages)
        {
            p.Button.Background = key == id ? CardBackground(0x22) : Brushes.Transparent;
            p.Button.FontWeight = key == id ? FontWeight.SemiBold : FontWeight.Normal;
        }
        Control body;
        try { body = page.Build(); }
        catch (Exception ex) { Log.Error("settings page " + id, ex); body = U.Text("This page failed to open: " + ex.Message); }
        _content.Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new StackPanel
            {
                Margin = new Thickness(28, 20, 28, 28), Spacing = 6, MaxWidth = 900,
                Children = { new TextBlock { Text = page.Title, FontSize = 26, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 12) }, body },
            },
        };
    }

    // ------------------------------------------------------------------ building blocks

    static IBrush CardBackground(byte alpha) => new SolidColorBrush(Color.FromArgb(alpha, 0x80, 0x80, 0x80));

    static void Apply(bool hotkeys = false)
    {
        AppHost.SaveSettings();
        if (hotkeys) App.RegisterHotkey();
    }

    static Control Header(string text) => new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 14, 0, 4) };

    /// <summary>One settings row: icon, title, description, and the control on the right.</summary>
    static Control Card(MaterialIconKind icon, string title, string description, Control? control)
    {
        var text = U.Col(1, new TextBlock { Text = title, FontSize = 14 });
        if (!string.IsNullOrEmpty(description)) text.Children.Add(new TextBlock { Text = description, FontSize = 12, Opacity = 0.72, TextWrapping = TextWrapping.Wrap });
        text.VerticalAlignment = VerticalAlignment.Center;
        var iconCtl = U.Icon(icon, 20);
        iconCtl.Margin = new Thickness(0, 0, 16, 0);
        iconCtl.VerticalAlignment = VerticalAlignment.Center;
        var row = new DockPanel { MinHeight = 44 };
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
        return new Border { Background = CardBackground(0x14), CornerRadius = new CornerRadius(6), Padding = new Thickness(16, 10), Child = row };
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
            Switch(S.ExcludeFromScreenCapture, v => S.ExcludeFromScreenCapture = v)));

    Control PersonalizationPage()
    {
        var screens = App.Bar?.Screens.All ?? Array.Empty<Avalonia.Platform.Screen>();
        var screenNames = screens.Select((sc, i) => $"{i + 1}: {sc.Bounds.Width}×{sc.Bounds.Height}{(sc.IsPrimary ? " (main)" : "")}").DefaultIfEmpty("1: main").ToArray();
        int[] sizes = { 30, 36, 44, 56 };
        var sizeIndex = Array.FindIndex(sizes, x => x >= S.Thickness);
        return U.Col(6,
            Header("Bar"),
            Card(MaterialIconKind.DockBottom, "Position", "Which edge of the screen the bar sits on",
                Choice(new[] { "Bottom", "Top", "Left", "Right" }, (int)S.Edge, i => S.Edge = (DockEdge)i)),
            Card(MaterialIconKind.Monitor, "Display", "The screen that shows the bar",
                Choice(screenNames, S.MonitorIndex, i => S.MonitorIndex = i)),
            Card(MaterialIconKind.ViewDayOutline, "Style", "Full width like the taskbar, or a floating rounded bar",
                Choice(new[] { "Full width", "Floating" }, (int)S.Style, i => S.Style = (BarStyle)i)),
            Card(MaterialIconKind.ArrowExpandVertical, "Size", "Height of the bar",
                Choice(new[] { "Compact", "Small", "Medium", "Large" }, sizeIndex < 0 ? 3 : sizeIndex, i => S.Thickness = sizes[i])),
            Card(MaterialIconKind.DockWindow, "Reserve screen space", "Windows don't go under the bar, like with the taskbar",
                Switch(S.ReserveSpace, v => S.ReserveSpace = v)),
            Header("Content"),
            Card(MaterialIconKind.Label, "Show tool names", "Show a label next to each icon on the bar",
                Switch(S.ShowLabels, v => S.ShowLabels = v)),
            Card(MaterialIconKind.EyeOffOutline, "Hide idle tools", "Hide tools that have nothing to show right now, like media controls when nothing plays",
                Switch(S.ContextAware, v => S.ContextAware = v)));
    }

    Control ToolsPage()
    {
        var list = U.Col(6);
        var sills = (App.Bar?.Sills ?? Sill.CreateAll()).ToDictionary(x => x.Id);
        void Render()
        {
            list.Children.Clear();
            var ordered = S.EnabledSills.Concat(LedgeSettings.AllSills.Except(S.EnabledSills)).ToList();
            foreach (var id in ordered)
            {
                if (!sills.TryGetValue(id, out var sill)) continue;
                var enabled = S.EnabledSills.Contains(id);
                var sw = new ToggleSwitch { IsChecked = enabled, OnContent = "On", OffContent = "Off", MinWidth = 0 };
                sw.IsCheckedChanged += (_, _) => U.Safe(() =>
                {
                    if (sw.IsChecked == true && !S.EnabledSills.Contains(id)) S.EnabledSills.Add(id);
                    if (sw.IsChecked != true) S.EnabledSills.Remove(id);
                    Apply(); Render();
                });
                void Move(int delta)
                {
                    var i = S.EnabledSills.IndexOf(id);
                    var j = i + delta;
                    if (i < 0 || j < 0 || j >= S.EnabledSills.Count) return;
                    S.EnabledSills.RemoveAt(i); S.EnabledSills.Insert(j, id);
                    Apply(); Render();
                }
                var controls = U.Row(2,
                    U.IconButton(MaterialIconKind.ChevronUp, "Move left / up", () => Move(-1), 16),
                    U.IconButton(MaterialIconKind.ChevronDown, "Move right / down", () => Move(1), 16),
                    sw);
                foreach (var b in controls.Children.OfType<Button>()) b.IsEnabled = enabled;
                list.Children.Add(Card(sill.Icon, sill.Title, sill.Description, controls));
            }
        }
        Render();
        return U.Col(6, U.Caption("Turn tools on or off and choose their order on the bar. Every tool is also in the grid at the start of the bar."), list);
    }

    Control ClipboardPage() => U.Col(6,
        Card(MaterialIconKind.History, "Items to keep", "How many clipboard items Ledge remembers",
            Number(S.ClipboardLimit, 10, 1000, v => S.ClipboardLimit = v, 10)),
        Card(MaterialIconKind.DockBottom, "Items on the bar", "Most recent items shown right on the bar. Click one to paste it",
            Number(S.ClipboardItemsOnBar, 0, 8, v => S.ClipboardItemsOnBar = v)),
        Card(MaterialIconKind.EyeOffOutline, "Hide passwords", "Mask items that look like passwords and skip items password managers mark as private",
            Switch(S.HideSensitiveClips, v => S.HideSensitiveClips = v)));

    Control SelectionPage() => U.Col(6,
        Card(MaterialIconKind.FormatTextVariant, "Actions for selected text", "Conversions, link, color, JSON and text actions for whatever you select in any app. Password fields are ignored",
            Switch(S.SelectionActions, v => S.SelectionActions = v)));

    Control AiPage()
    {
        var key = U.Input(string.IsNullOrEmpty(S.AiApiKeyProtected) ? "Paste your API key" : "Saved. Paste a new key to replace it.");
        key.PasswordChar = '•';
        key.Width = 260;
        key.LostFocus += (_, _) => U.Safe(() => { if (!string.IsNullOrWhiteSpace(key.Text)) { AppHost.AiKey = key.Text; key.Text = ""; Apply(); Toast.Show("Key saved"); } });
        return U.Col(6,
            U.Caption("Text tools can call any OpenAI-compatible chat API with your own key. Nothing is sent unless you run an AI action. The key is encrypted for your Windows account."),
            Card(MaterialIconKind.Web, "Endpoint", "Chat completions address", Field("https://api.openai.com/v1/chat/completions", S.AiEndpoint, v => { if (v.Length > 0) S.AiEndpoint = v; }, width: 320)),
            Card(MaterialIconKind.Brain, "Model", "Model name your provider expects", Field("gpt-4o-mini", S.AiModel, v => { if (v.Length > 0) S.AiModel = v; })),
            Card(MaterialIconKind.KeyOutline, "API key", string.IsNullOrEmpty(S.AiApiKeyProtected) ? "No key saved" : "A key is saved", key),
            Card(MaterialIconKind.KeyRemove, "Remove key", "Forget the saved key",
                U.Btn("Remove", () => { S.AiApiKeyProtected = ""; Apply(); Toast.Show("Key removed"); Navigate("ai"); })));
    }

    Control CurrencyPage() => U.Col(6,
        Card(MaterialIconKind.Star, "Favourite currencies", "Shown first in conversions, separated by commas",
            Field("usd, eur, inr", string.Join(", ", S.FavoriteCurrencies), v => S.FavoriteCurrencies = v.Split(',', ' ', ';').Where(x => x.Length > 0).ToList())));

    Control MediaPage() => U.Col(6,
        Card(MaterialIconKind.Music, "Show what's playing", "Show the cover and song title on the bar",
            Switch(S.ShowMediaTitle, v => S.ShowMediaTitle = v)));

    Control RemindersPage() => U.Col(6,
        Card(MaterialIconKind.BellRingOutline, "Alert style", "Full screen is hard to miss; a popup is quieter",
            Choice(new[] { "Full screen", "Popup" }, S.ReminderStyle == ReminderStyle.FullScreen ? 0 : 1, i => S.ReminderStyle = i == 0 ? ReminderStyle.FullScreen : ReminderStyle.Popup)));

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
        U.Caption("Ledge is an independent, original app. It is not affiliated with, endorsed by, or derived from the code of WindowSill or Veler, LLC."),
        Card(MaterialIconKind.FolderOutline, "Data folder", AppPaths.DataDir, U.Btn("Open", () => AppHost.Platform.Open(AppPaths.DataDir))),
        Card(MaterialIconKind.TextBoxOutline, "Log file", Log.PathName, U.Btn("Open", () => AppHost.Platform.Open(Log.PathName))),
        Card(MaterialIconKind.Laptop, "Platform", AppHost.Platform.Name, null),
        U.Caption("Open-source components: Avalonia (MIT), Material Design Icons (Apache 2.0), QRCoder (MIT), SkiaSharp (MIT), PDFsharp (MIT). Currency rates: fawazahmed0/exchange-api (CC0). Short links: is.gd."));
}
