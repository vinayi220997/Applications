using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

public sealed class SettingsWindow : Window
{
    static SettingsWindow? _open;

    public static void ShowSingle()
    {
        App.Bar?.OpenFlyout?.Hide();
        if (_open != null) { _open.Activate(); return; }
        _open = new SettingsWindow();
        _open.Closed += (_, _) => _open = null;
        _open.Show();
        _open.Activate();
    }

    public static SettingsWindow? Current => _open;

    public SettingsWindow()
    {
        Title = "Ledge settings";
        Width = 720; Height = 640;
        MinWidth = 520; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = App.Bar?.Icon;
        var s = AppHost.Settings;

        // ---------------- General
        var edge = U.Combo(Enum.GetNames<DockEdge>(), s.Edge.ToString());
        var screens = App.Bar?.Screens.All ?? Array.Empty<Avalonia.Platform.Screen>();
        var monitor = U.Combo(screens.Select((sc, i) => $"{i + 1}: {sc.Bounds.Width}×{sc.Bounds.Height}{(sc.IsPrimary ? " (main)" : "")}").DefaultIfEmpty("1"), null);
        monitor.SelectedIndex = Math.Min(s.MonitorIndex, Math.Max(0, screens.Count - 1));
        var size = U.Combo(new[] { "Small (36)", "Medium (44)", "Large (56)", "Extra large (68)" });
        size.SelectedIndex = s.Thickness switch { <= 38 => 0, <= 48 => 1, <= 60 => 2, _ => 3 };
        var reserve = new CheckBox { Content = "Reserve screen space (windows don't go under the bar)", IsChecked = s.ReserveSpace };
        var labels = new CheckBox { Content = "Show labels next to icons", IsChecked = s.ShowLabels };
        var context = new CheckBox { Content = "Hide tools with nothing to show (media, Teams, browser zoom)", IsChecked = s.ContextAware };
        var autostart = new CheckBox { Content = "Start Ledge when I sign in to Windows", IsChecked = s.StartWithWindows };
        var hotkey = U.Input("Ctrl+Alt+Space", s.ToggleHotkey);
        var clipHotkey = U.Input("Ctrl+Alt+V", s.ClipboardHotkey);
        var style = U.Combo(new[] { "Full width", "Floating" }, s.Style == BarStyle.Floating ? "Floating" : "Full width");
        var clipOnBar = U.Number(s.ClipboardItemsOnBar, 0, 8);
        var selActions = new CheckBox { Content = "Show actions for text I select in any app", IsChecked = s.SelectionActions };
        var theme = U.Combo(Enum.GetNames<ThemeMode>(), s.Theme.ToString());
        var capture = new CheckBox { Content = "Hide the clipboard panel from screenshots and screen sharing", IsChecked = s.ExcludeFromScreenCapture };

        // ---------------- Sills
        var sillChecks = new List<(string Id, CheckBox Box)>();
        var sillList = U.Col(2);
        var ordered = s.EnabledSills.Concat(LedgeSettings.AllSills.Except(s.EnabledSills)).ToList();
        var sillsById = (App.Bar?.Sills ?? Sill.CreateAll()).ToDictionary(x => x.Id);
        void RenderSills()
        {
            sillList.Children.Clear();
            foreach (var id in ordered.ToList())
            {
                var existing = sillChecks.FirstOrDefault(c => c.Id == id).Box;
                var box = existing ?? new CheckBox { IsChecked = s.EnabledSills.Contains(id) };
                if (existing == null) sillChecks.Add((id, box));
                box.Content = U.Row(8, U.Icon(sillsById[id].Icon, 16), new TextBlock { Text = sillsById[id].Title });
                var row = new DockPanel();
                var arrows = U.Row(0,
                    U.IconButton(MaterialIconKind.ArrowUp, "Move up", () => { var i = ordered.IndexOf(id); if (i > 0) { ordered.RemoveAt(i); ordered.Insert(i - 1, id); RenderSills(); } }, 14),
                    U.IconButton(MaterialIconKind.ArrowDown, "Move down", () => { var i = ordered.IndexOf(id); if (i < ordered.Count - 1) { ordered.RemoveAt(i); ordered.Insert(i + 1, id); RenderSills(); } }, 14));
                DockPanel.SetDock(arrows, Avalonia.Controls.Dock.Right);
                row.Children.Add(arrows);
                row.Children.Add(box);
                sillList.Children.Add(row);
            }
        }
        RenderSills();

        // ---------------- Features
        var clipLimit = U.Number(s.ClipboardLimit, 10, 1000, 10);
        var hidePw = new CheckBox { Content = "Hide items that look like passwords", IsChecked = s.HideSensitiveClips };
        var remStyle = U.Combo(new[] { "Full screen", "Popup" }, s.ReminderStyle == ReminderStyle.FullScreen ? "Full screen" : "Popup");
        var focus = U.Number(s.PomodoroWorkMinutes, 1, 180);
        var shortB = U.Number(s.PomodoroShortBreakMinutes, 1, 60);
        var longB = U.Number(s.PomodoroLongBreakMinutes, 1, 120);
        var rounds = U.Number(s.PomodoroRoundsBeforeLongBreak, 1, 12);
        var favs = U.Input("usd, eur, inr", string.Join(", ", s.FavoriteCurrencies));
        var h24 = new CheckBox { Content = "24-hour clock", IsChecked = s.Use24HourClock };
        var secs = new CheckBox { Content = "Show seconds", IsChecked = s.ShowSeconds };
        var showDate = new CheckBox { Content = "Show date on the bar", IsChecked = s.ShowDate };
        var monday = new CheckBox { Content = "Week starts on Monday", IsChecked = s.WeekStartsMonday };
        var cpu = new CheckBox { Content = "CPU", IsChecked = s.ShowCpu };
        var ram = new CheckBox { Content = "Memory", IsChecked = s.ShowRam };
        var gpu = new CheckBox { Content = "GPU", IsChecked = s.ShowGpu };
        var mediaTitle = new CheckBox { Content = "Show song title on the bar", IsChecked = s.ShowMediaTitle };

        // ---------------- AI
        var endpoint = U.Input("https://api.openai.com/v1/chat/completions", s.AiEndpoint);
        var model = U.Input("gpt-4o-mini", s.AiModel);
        var key = U.Input(string.IsNullOrEmpty(s.AiApiKeyProtected) ? "Paste your API key" : "Saved. Paste a new key to replace it.");
        key.PasswordChar = '•';

        void Save()
        {
            s.Edge = Enum.Parse<DockEdge>((string)edge.SelectedItem!);
            s.MonitorIndex = Math.Max(0, monitor.SelectedIndex);
            s.Thickness = size.SelectedIndex switch { 0 => 36, 1 => 44, 2 => 56, _ => 68 };
            s.ReserveSpace = reserve.IsChecked == true;
            s.ShowLabels = labels.IsChecked == true;
            s.ContextAware = context.IsChecked == true;
            s.StartWithWindows = autostart.IsChecked == true;
            if (!HotkeyParser.TryParse(hotkey.Text ?? "", out _, out _)) throw new FormatException("The shortcut must have a modifier and a key, like Ctrl+Alt+Space or Win+Shift+L.");
            s.ToggleHotkey = hotkey.Text!.Trim();
            if (string.IsNullOrWhiteSpace(clipHotkey.Text)) s.ClipboardHotkey = "";
            else if (!HotkeyParser.TryParse(clipHotkey.Text, out _, out _)) throw new FormatException("The clipboard shortcut must have a modifier and a key, like Ctrl+Alt+V.");
            else s.ClipboardHotkey = clipHotkey.Text.Trim();
            s.Style = style.SelectedIndex == 1 ? BarStyle.Floating : BarStyle.Full;
            s.ClipboardItemsOnBar = (int)(clipOnBar.Value ?? 3);
            s.SelectionActions = selActions.IsChecked == true;
            s.Theme = Enum.Parse<ThemeMode>((string)theme.SelectedItem!);
            s.ExcludeFromScreenCapture = capture.IsChecked == true;
            s.EnabledSills = ordered.Where(id => sillChecks.First(c => c.Id == id).Box.IsChecked == true).ToList();
            s.ClipboardLimit = (int)(clipLimit.Value ?? 100);
            s.HideSensitiveClips = hidePw.IsChecked == true;
            s.ReminderStyle = remStyle.SelectedIndex == 0 ? ReminderStyle.FullScreen : ReminderStyle.Popup;
            s.PomodoroWorkMinutes = (int)(focus.Value ?? 25);
            s.PomodoroShortBreakMinutes = (int)(shortB.Value ?? 5);
            s.PomodoroLongBreakMinutes = (int)(longB.Value ?? 15);
            s.PomodoroRoundsBeforeLongBreak = (int)(rounds.Value ?? 4);
            s.FavoriteCurrencies = (favs.Text ?? "").Split(',', ' ', ';').Where(x => x.Length > 0).ToList();
            s.Use24HourClock = h24.IsChecked == true; s.ShowSeconds = secs.IsChecked == true; s.ShowDate = showDate.IsChecked == true; s.WeekStartsMonday = monday.IsChecked == true;
            s.ShowCpu = cpu.IsChecked == true; s.ShowRam = ram.IsChecked == true; s.ShowGpu = gpu.IsChecked == true;
            s.ShowMediaTitle = mediaTitle.IsChecked == true;
            s.AiEndpoint = string.IsNullOrWhiteSpace(endpoint.Text) ? s.AiEndpoint : endpoint.Text.Trim();
            s.AiModel = string.IsNullOrWhiteSpace(model.Text) ? s.AiModel : model.Text.Trim();
            if (!string.IsNullOrWhiteSpace(key.Text)) AppHost.AiKey = key.Text;
            AppHost.SaveSettings();
            App.RegisterHotkey();
            Toast.Show("Settings saved");
        }

        Control Section(string title, params Control[] rows) => U.Col(8, new TextBlock { Text = title, FontSize = 15, FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) }, U.Col(6, rows));
        Control Labeled(string label, Control c) => U.Row(10, new TextBlock { Text = label, MinWidth = 150, VerticalAlignment = VerticalAlignment.Center }, c);

        var tabs = new TabControl
        {
            Padding = new Thickness(16),
            ItemsSource = new[]
            {
                new TabItem { Header = "General", Content = new ScrollViewer { Content = U.Col(12,
                    Section("Bar", Labeled("Dock to", edge), Labeled("Screen", monitor), Labeled("Style", style), Labeled("Size", size), reserve, labels, context),
                    Section("Behaviour", Labeled("Show / hide shortcut", hotkey), Labeled("Clipboard shortcut", clipHotkey), autostart, Labeled("Theme", theme), capture)) } },
                new TabItem { Header = "Tools", Content = new ScrollViewer { Content = U.Col(8, U.Caption("Choose what appears on the bar and in which order."), sillList) } },
                new TabItem { Header = "Features", Content = new ScrollViewer { Content = U.Col(12,
                    Section("Clipboard", Labeled("Keep last", clipLimit), Labeled("Recent items on the bar", clipOnBar), hidePw),
                    Section("Selected text", selActions),
                    Section("Reminders", Labeled("Alert style", remStyle)),
                    Section("Focus timer (minutes)", Labeled("Focus", focus), Labeled("Short break", shortB), Labeled("Long break", longB), Labeled("Rounds per long break", rounds)),
                    Section("Clock", h24, secs, showDate, monday),
                    Section("Performance on the bar", U.Row(16, cpu, ram, gpu)),
                    Section("Media", mediaTitle),
                    Section("Currency", Labeled("Favourites", favs))) } },
                new TabItem { Header = "AI", Content = new ScrollViewer { Content = U.Col(10,
                    U.Caption("Text tools can call any OpenAI-compatible chat API with your own key. Nothing is sent unless you press Run AI. The key is encrypted for your Windows account."),
                    Labeled("Endpoint", endpoint), Labeled("Model", model), Labeled("API key", key),
                    U.Btn("Remove key", () => { s.AiApiKeyProtected = ""; AppHost.SaveSettings(); Toast.Show("Key removed"); }, MaterialIconKind.KeyRemove)) } },
                new TabItem { Header = "About", Content = U.Col(10,
                    U.Title("Ledge " + AppHost.Version),
                    U.Text("A dockable command bar for Windows: clipboard history, app launcher, media and Teams controls, reminders, focus timer, converters, image and text tools."),
                    U.Caption("Ledge is an independent, original app. It is not affiliated with, endorsed by, or derived from the code of WindowSill or Veler, LLC."),
                    U.Caption("Data folder: " + AppPaths.DataDir),
                    U.Caption("Platform: " + AppHost.Platform.Name),
                    U.Row(8, U.Btn("Open data folder", () => AppHost.Platform.Open(AppPaths.DataDir), MaterialIconKind.FolderOutline),
                        U.Btn("Open log", () => AppHost.Platform.Open(Log.PathName), MaterialIconKind.TextBoxOutline)),
                    U.Caption("Open-source components: Avalonia (MIT), Material Design Icons (Apache 2.0), QRCoder (MIT), SkiaSharp (MIT). Currency rates: fawazahmed0/exchange-api (CC0). Short links: is.gd.")) },
            },
        };
        var buttons = U.Row(8, U.Btn("Save", Save, MaterialIconKind.ContentSave, accent: true), U.Btn("Close", Close));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        buttons.Margin = new Thickness(16);
        var root = new DockPanel();
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(tabs);
        Content = root;
    }
}
