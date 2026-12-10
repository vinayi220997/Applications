using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using FluentIcons.Common;
using FluentIcons.Avalonia;

public static class Program
{
    public static string Out = "/tmp/gallery";
    public static int Main(string[] args)
    {
        if (args.Length > 0) Out = args[0];
        return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args);
    }
}

public sealed class App : Application
{
    public override void Initialize() { Styles.Add(new FluentTheme()); }
    public override void OnFrameworkInitializationCompleted()
    {
        var d = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
        d.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Directory.CreateDirectory(Program.Out);
        var jobs = new (string name, bool dark, Color accent, Func<Control> build)[]
        {
            ("1-components-light", false, Color.Parse("#0067C0"), () => G.Components()),
            ("2-components-dark", true, Color.Parse("#4CC2FF"), () => G.Components()),
            ("3-panels-light", false, Color.Parse("#0067C0"), () => G.Panels()),
            ("4-panels-dark", true, Color.Parse("#4CC2FF"), () => G.Panels()),
            ("5-themes-light", false, Color.Parse("#0067C0"), () => G.Themes()),
            ("6-before-after", false, Color.Parse("#0067C0"), () => G.BeforeAfter()),
            ("7-bottom-bar-light", false, Color.Parse("#0067C0"), () => G.Bar(false, Environment.GetEnvironmentVariable("NOW_BAR"))),
            ("8-bottom-bar-dark", true, Color.Parse("#4CC2FF"), () => G.Bar(true, null)),
        };
        int i = 0;
        void Next()
        {
            if (i >= jobs.Length) { d.Shutdown(); return; }
            var j = jobs[i++];
            G.Dark = j.dark; G.Accent = j.accent;
            RequestedThemeVariant = j.dark ? ThemeVariant.Dark : ThemeVariant.Light;
            Resources["SystemAccentColor"] = j.accent;
            Resources["SystemAccentColorDark1"] = G.Mix(j.accent, Colors.Black, .15);
            Resources["SystemAccentColorLight1"] = G.Mix(j.accent, Colors.White, .15);
            var root = new Border { Background = G.B(j.dark ? "#202024" : "#F3F3F6"), Padding = new Thickness(28), Child = j.build() };
            var w = new Window { SizeToContent = SizeToContent.WidthAndHeight, Content = root, SystemDecorations = SystemDecorations.None };
            w.Opened += async (_, _) =>
            {
                await Task.Delay(900);
                var s = root.Bounds.Size;
                using var rtb = new RenderTargetBitmap(new PixelSize((int)s.Width, (int)s.Height));
                rtb.Render(root);
                rtb.Save(Path.Combine(Program.Out, j.name + ".png"));
                w.Close();
                Next();
            };
            w.Show();
        }
        Next();
        base.OnFrameworkInitializationCompleted();
    }
}

public static class G
{
    public static bool Dark;
    public static Color Accent;
    public static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));
    public static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    static IBrush Text => B(Dark ? "#F5F5F7" : "#1B1B1F");
    static IBrush Text2 => B(Dark ? "#A1A1AA" : "#6B6B75");
    static IBrush Surface => B(Dark ? "#2B2B30" : "#FFFFFF");          // cards / panels
    static IBrush Fill => B(Dark ? "#36363C" : "#EEEEF2");             // inputs, tonal tracks
    static IBrush FillHover => B(Dark ? "#404047" : "#E4E4EA");
    static IBrush AccentB => new SolidColorBrush(Accent);
    static IBrush AccentSoft => new SolidColorBrush(Color.FromArgb(Dark ? (byte)0x33 : (byte)0x1A, Accent.R, Accent.G, Accent.B));
    static IBrush OnAccent => B(Dark ? "#0B0B0D" : "#FFFFFF");
    static BoxShadows Shadow => BoxShadows.Parse(Dark ? "0 1 2 0 #40000000, 0 4 16 0 #30000000" : "0 1 2 0 #0F000000, 0 4 16 0 #0D000000");

    public static SymbolIcon I(Symbol s, double size = 18, bool filled = false, IBrush? fg = null)
    {
        var ic = new SymbolIcon { Symbol = s, FontSize = size, Width = size, Height = size, IconVariant = filled ? IconVariant.Filled : IconVariant.Regular, VerticalAlignment = VerticalAlignment.Center };
        ic.Foreground = fg ?? Text;
        return ic;
    }
    public static TextBlock T(string s, double size = 14, FontWeight? w = null, IBrush? fg = null, bool wrap = false) =>
        new() { Text = s, FontSize = size, FontWeight = w ?? FontWeight.Normal, Foreground = fg ?? Text, VerticalAlignment = VerticalAlignment.Center, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap };
    public static StackPanel H(double sp, params Control[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = sp }; p.Children.AddRange(c); return p; }
    public static StackPanel V(double sp, params Control[] c) { var p = new StackPanel { Spacing = sp }; p.Children.AddRange(c); return p; }
    public static Border Box(Control c, IBrush bg, double r = 10, Thickness? pad = null, double h = double.NaN, double w = double.NaN) =>
        new() { Child = c, Background = bg, CornerRadius = new CornerRadius(r), Padding = pad ?? new Thickness(12, 8), Height = h, Width = w };

    // ---- components
    public static Control Btn(string text, string kind = "primary", Symbol? icon = null)
    {
        IBrush bg = kind switch { "primary" => AccentB, "tonal" => AccentSoft, "neutral" => Fill, _ => Brushes.Transparent };
        IBrush fg = kind switch { "primary" => OnAccent, "tonal" => AccentB, _ => Text };
        var row = H(6);
        if (icon is { } ic) row.Children.Add(I(ic, 16, kind == "primary", fg));
        row.Children.Add(T(text, 14, FontWeight.SemiBold, fg));
        return Box(row, bg, 10, new Thickness(14, 0), 36);
    }
    public static Control IconBtn(Symbol s, bool filledBg = false) =>
        Box(I(s, 16), filledBg ? Fill : Brushes.Transparent, 16, new Thickness(0), 32, 32).Also(b => { ((Control)b.Child!).HorizontalAlignment = HorizontalAlignment.Center; });
    public static Control Segmented(string[] items, int sel, Symbol[]? icons = null)
    {
        var row = new UniformGrid { Rows = 1 };
        for (var k = 0; k < items.Length; k++)
        {
            var on = k == sel;
            var inner = H(6);
            if (icons != null) inner.Children.Add(I(icons[k], 16, on, on ? AccentB : Text2));
            inner.Children.Add(T(items[k], 13, on ? FontWeight.SemiBold : FontWeight.Normal, on ? Text : Text2));
            inner.HorizontalAlignment = HorizontalAlignment.Center;
            var cell = Box(inner, on ? Surface : Brushes.Transparent, 8, new Thickness(10, 0), 30);
            if (on) cell.BoxShadow = Shadow;
            row.Children.Add(cell);
        }
        return Box(row, Fill, 10, new Thickness(3));
    }
    public static Control Stepper(string value, string unit)
    {
        Control Round(Symbol s) => Box(I(s, 16), Surface, 14, new Thickness(0), 28, 28).Also(b => { ((Control)b.Child!).HorizontalAlignment = HorizontalAlignment.Center; b.BoxShadow = Shadow; });
        return Box(H(10, Round(Symbol.Subtract), T(value, 16, FontWeight.SemiBold), T(unit, 13, null, Text2), Round(Symbol.Add)), Fill, 18, new Thickness(4), 36);
    }
    public static Control Field(string text, Symbol? icon = null, bool placeholder = true, double w = 260, bool focused = false)
    {
        var row = new DockPanel();
        if (icon is { } ic) { var x = I(ic, 16, false, Text2); x.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(x, Dock.Left); row.Children.Add(x); }
        row.Children.Add(T(text, 14, null, placeholder ? Text2 : Text));
        var b = Box(row, Fill, 10, new Thickness(12, 0), 38, w);
        if (focused) { b.BorderBrush = AccentB; b.BorderThickness = new Thickness(2); b.Padding = new Thickness(10, 0); }
        return b;
    }
    public static Control Select(string text, double w = 220, Symbol? icon = null)
    {
        var row = new DockPanel();
        var chev = I(Symbol.ChevronDown, 14, false, Text2); DockPanel.SetDock(chev, Dock.Right); row.Children.Add(chev);
        if (icon is { } ic) { var x = I(ic, 16); x.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(x, Dock.Left); row.Children.Add(x); }
        row.Children.Add(T(text, 14));
        return Box(row, Fill, 10, new Thickness(12, 0), 38, w);
    }
    public static Control Menu()
    {
        Control Item(string t, bool on, string sub) => Box(new DockPanel { Children = { I(Symbol.Checkmark, 16, false, on ? AccentB : Brushes.Transparent).Also(x => { x.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(x, Dock.Left); }), T(sub, 12, null, Text2).Also(x => DockPanel.SetDock(x, Dock.Right)), T(t, 14, on ? FontWeight.SemiBold : null) } }, on ? AccentSoft : Brushes.Transparent, 8, new Thickness(10, 0), 34);
        var b = Box(V(2, Item("USD  US dollar", true, "$"), Item("EUR  Euro", false, "€"), Item("INR  Indian rupee", false, "₹"), Item("JPY  Japanese yen", false, "¥")), Surface, 12, new Thickness(6), double.NaN, 240);
        b.BoxShadow = BoxShadows.Parse(Dark ? "0 8 32 0 #80000000" : "0 8 32 0 #26000000");
        return b;
    }
    public static Control Switch(bool on)
    {
        var knob = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = on ? OnAccent : Text2, HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(4, 0) };
        return new Border { Width = 40, Height = 22, CornerRadius = new CornerRadius(11), Background = on ? AccentB : Fill, Child = knob, BorderBrush = on ? Brushes.Transparent : Text2, BorderThickness = new Thickness(on ? 0 : 1) };
    }
    public static Control Chip(string t, bool on) => Box(T(t, 13, on ? FontWeight.SemiBold : null, on ? OnAccent : Text), on ? AccentB : Fill, 16, new Thickness(12, 0), 30);
    public static Control Row(Symbol icon, string title, string sub, Control right)
    {
        var dp = new DockPanel { LastChildFill = true };
        var ic = Box(I(icon, 18, false, AccentB), AccentSoft, 10, new Thickness(0), 36, 36).Also(b => { ((Control)b.Child!).HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new Thickness(0, 0, 12, 0); });
        DockPanel.SetDock(ic, Dock.Left); dp.Children.Add(ic);
        right.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(right, Dock.Right); dp.Children.Add(right);
        dp.Children.Add(V(1, T(title, 14, FontWeight.Medium), T(sub, 12, null, Text2)));
        return dp;
    }
    public static Control Card(Control c, double w = double.NaN, double pad = 16) { var b = Box(c, Surface, 14, new Thickness(pad), double.NaN, w); b.BoxShadow = Shadow; return b; }
    public static Control Toast(Symbol s, IBrush color, string t, string sub)
    {
        var b = Box(H(10, I(s, 20, true, color), V(0, T(t, 14, FontWeight.SemiBold), T(sub, 12, null, Text2))), Surface, 12, new Thickness(14, 10), double.NaN, 300);
        b.BoxShadow = BoxShadows.Parse(Dark ? "0 6 24 0 #70000000" : "0 6 24 0 #22000000");
        return b;
    }
    public static Control Section(string title, params Control[] items) => V(10, T(title.ToUpperInvariant(), 11, FontWeight.SemiBold, Text2), V(10, items));
    public static Control PanelHeader(Symbol s, string title)
    {
        var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var acts = H(0, IconBtn(Symbol.Pin), IconBtn(Symbol.ResizeLarge), IconBtn(Symbol.Settings), IconBtn(Symbol.Dismiss));
        DockPanel.SetDock(acts, Dock.Right); dp.Children.Add(acts);
        dp.Children.Add(H(10, I(s, 20, true, AccentB), T(title, 17, FontWeight.SemiBold)));
        return dp;
    }

    // ---- pages
    public static Control Title(string t, string sub) => V(4, T(t, 26, FontWeight.Bold), T(sub, 14, null, Text2));

    public static Control Components()
    {
        var c1 = V(22,
            Section("Buttons", H(10, Btn("Save", "primary", Symbol.Checkmark), Btn("Copy", "tonal", Symbol.Copy), Btn("Cancel", "neutral"), Btn("More", "subtle")),
                H(6, IconBtn(Symbol.Pin), IconBtn(Symbol.Copy), IconBtn(Symbol.Edit), IconBtn(Symbol.Delete), IconBtn(Symbol.Settings, true))),
            Section("Segmented control (replaces grids of grey buttons)", Segmented(new[] { "Area", "Window", "Screen", "Free draw" }, 0, new[] { Symbol.SelectObject, Symbol.Window, Symbol.Desktop, Symbol.Lasso })),
            Section("Number stepper (replaces the box with ▲▼ arrows)", H(14, Stepper("30", "min"), Stepper("75", "%"))),
            Section("Text fields (filled, no hard outline; accent ring only when typing)", H(10, Field("Search history", Symbol.Search), Field("2.5k", null, false, 160, true))),
            Section("Dropdown and its menu", H(14, Select("USD  US dollar", 220, Symbol.Money), Menu())),
            Section("Chips (filters)", H(8, Chip("All", true), Chip("Text", false), Chip("Links", false), Chip("Images", false), Chip("Pinned", false))));
        var c2 = V(22,
            Section("Setting rows (icon tile, title, hint, control)",
                Card(V(14, Row(Symbol.Rocket, "Start Ledge with Windows", "Open automatically after you sign in", Switch(true)),
                    Row(Symbol.DarkTheme, "App theme", "Light, dark or follow Windows", Segmented(new[] { "Light", "Dark", "Auto" }, 2)),
                    Row(Symbol.Timer, "Remind me after", "Default time for new reminders", Stepper("30", "min"))), 520)),
            Section("Feedback (toasts)", H(10, Toast(Symbol.CheckmarkCircle, B("#2E9E44"), "Copied", "5 km is on the clipboard"), Toast(Symbol.ErrorCircle, B("#D13438"), "Couldn't save", "The folder is read-only. Pick another."))),
            Section("Loading and empty states",
                H(12, Card(V(10, T("Converting…", 14, FontWeight.Medium), new ProgressBar { IsIndeterminate = false, Value = 62, Width = 220, Height = 4 }, T("Downloading today's rates", 12, null, Text2)), 260),
                    Card(V(8, Box(I(Symbol.History, 26, false, AccentB), AccentSoft, 24, new Thickness(0), 48, 48).Also(b => { ((Control)b.Child!).HorizontalAlignment = HorizontalAlignment.Center; b.HorizontalAlignment = HorizontalAlignment.Center; }),
                        T("Nothing copied yet", 14, FontWeight.SemiBold).Also(t => t.HorizontalAlignment = HorizontalAlignment.Center),
                        T("Copy text or a picture in any app.", 12, null, Text2).Also(t => t.HorizontalAlignment = HorizontalAlignment.Center)), 250))));
        return V(22, Title("Ledge components (proposal for 2.9.0_UI1)", (Dark ? "Dark" : "Light") + " theme · Fluent UI System Icons · 4/8/12/16/24 spacing · 10–14 px corners · no boxes around everything"), H(40, c1, c2));
    }

    public static Control Panels()
    {
        // Currency
        var currency = Card(V(14, PanelHeader(Symbol.CurrencyDollarEuro, "Currency converter"),
            Field("2,500", null, false, 330, true).Also(f => ((Border)f).Height = 48),
            new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto,*"),
                Children =
                {
                    Box(V(2, T("FROM", 11, FontWeight.SemiBold, Text2), H(8, Box(T("$", 14, FontWeight.Bold, AccentB), AccentSoft, 12, new Thickness(0), 24, 24).Also(b => ((Control)b.Child!).HorizontalAlignment = HorizontalAlignment.Center), T("USD", 16, FontWeight.SemiBold)), T("US dollar", 12, null, Text2)), Fill, 12, new Thickness(12, 8)),
                    Box(I(Symbol.ArrowSwap, 18, false, OnAccent), AccentB, 18, new Thickness(0), 36, 36).Also(b => { Grid.SetColumn(b, 1); b.Margin = new Thickness(-6, 0); b.ZIndex = 2; ((Control)b.Child!).HorizontalAlignment = HorizontalAlignment.Center; }),
                    Box(V(2, T("TO", 11, FontWeight.SemiBold, Text2), H(8, Box(T("₹", 14, FontWeight.Bold, AccentB), AccentSoft, 12, new Thickness(0), 24, 24).Also(b => ((Control)b.Child!).HorizontalAlignment = HorizontalAlignment.Center), T("INR", 16, FontWeight.SemiBold)), T("Indian rupee", 12, null, Text2)), Fill, 12, new Thickness(12, 8)).Also(b => Grid.SetColumn(b, 2)),
                },
            },
            V(2, T("₹2,32,597.17", 32, FontWeight.Bold, AccentB), T("1 USD = 93.0389 INR · rates from today, 09:12", 12, null, Text2)),
            H(8, Btn("Copy result", "tonal", Symbol.Copy), Btn("Refresh", "subtle", Symbol.ArrowClockwise)),
            T("QUICK", 11, FontWeight.SemiBold, Text2), H(8, Chip("EUR", false), Chip("GBP", false), Chip("JPY", false), Chip("+", false))), 370);

        // Screen text
        Control Tile(Symbol s, string t, string sub, bool on)
        {
            var b = Box(V(6, I(s, 22, on, on ? AccentB : Text), T(t, 13, FontWeight.SemiBold), T(sub, 11, null, Text2, true)), on ? AccentSoft : Fill, 12, new Thickness(12, 10), 92, 104);
            if (on) { b.BorderBrush = AccentB; b.BorderThickness = new Thickness(2); b.Padding = new Thickness(10, 8); }
            return b;
        }
        var tiles = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Width = 330 };
        tiles.Children.AddRange(new[] { Tile(Symbol.SelectObject, "Area", "Drag a box", true), Tile(Symbol.Window, "Window", "Click a window", false), Tile(Symbol.Desktop, "Full screen", "This monitor", false),
            Tile(Symbol.Lasso, "Free draw", "Draw any shape", false), Tile(Symbol.ClipboardImage, "Clipboard", "Copied picture", false), Tile(Symbol.Image, "Image file", "Open or drop", false) });
        var ocr = Card(V(14, PanelHeader(Symbol.ScanText, "Screen text"), T("CAPTURE FROM", 11, FontWeight.SemiBold, Text2), tiles,
            Row(Symbol.Globe, "Language", "Detected automatically", Select("Auto", 110)),
            Btn("Capture area", "primary", Symbol.ScanDash).Also(b => ((Border)b).HorizontalAlignment = HorizontalAlignment.Stretch),
            T("RECENT", 11, FontWeight.SemiBold, Text2),
            Box(V(2, T("Bonjour à tous, voilà le café", 14), T("Today 19:49 · Clipboard · French", 12, null, Text2)), Fill, 10, new Thickness(12, 8))), 370);

        // Reminders
        var rem = Card(V(14, PanelHeader(Symbol.AlertOn, "Reminders"),
            Field("Remind me to…", Symbol.Edit, true, 330),
            H(12, T("In", 14), Stepper("30", "min")),
            H(8, Chip("5m", false), Chip("15m", false), Chip("30m", true), Chip("1h", false), Chip("Tomorrow", false)),
            Btn("Add reminder", "primary", Symbol.Add).Also(b => ((Border)b).HorizontalAlignment = HorizontalAlignment.Stretch),
            T("RUNNING", 11, FontWeight.SemiBold, Text2),
            Box(V(6, new DockPanel { Children = { IconBtn(Symbol.Dismiss).Also(x => DockPanel.SetDock(x, Dock.Right)), V(0, T("Stand-up call", 14, FontWeight.Medium), T("20:22 · 5 min left", 12, null, Text2)) } },
                new ProgressBar { Value = 80, Height = 4 }), Fill, 12, new Thickness(12, 8)),
            new DockPanel { Children = { Btn("New alarm", "tonal", Symbol.ClockAlarm).Also(x => DockPanel.SetDock(x, Dock.Right)), T("ALARMS", 11, FontWeight.SemiBold, Text2) } },
            Box(new DockPanel { Children = { Switch(true).Also(x => { DockPanel.SetDock(x, Dock.Right); x.VerticalAlignment = VerticalAlignment.Center; }), V(0, T("08:30", 22, FontWeight.SemiBold), T("Take medicine · Weekdays · next Tue 08:30", 12, null, Text2)) } }, Fill, 12, new Thickness(12, 8))), 370);
        return V(22, Title("Panels, redesigned (reference)", "Currency: one amount, From ⇄ To, big result. Screen text: what to capture as clear tiles, one main button. Reminders: steppers and chips, alarms as clean rows."), H(24, currency, ocr, rem));
    }

    public static Control Themes()
    {
        Control Swatch(string hex, bool on) => new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = B(hex), BorderBrush = on ? Text : Brushes.Transparent, BorderThickness = new Thickness(on ? 3 : 0), Child = on ? I(Symbol.Checkmark, 14, false, B("#FFFFFF")).Also(x => x.HorizontalAlignment = HorizontalAlignment.Center) : null };
        Control Preset(string name, string bg, string card, string acc, string fg, bool on)
        {
            var prev = new Border
            {
                Height = 70, CornerRadius = new CornerRadius(10), Background = B(bg), Padding = new Thickness(10),
                Child = V(6, new Border { Height = 12, Width = 70, CornerRadius = new CornerRadius(6), Background = B(card), HorizontalAlignment = HorizontalAlignment.Left },
                    H(6, new Border { Height = 18, Width = 44, CornerRadius = new CornerRadius(9), Background = B(acc) }, new Border { Height = 18, Width = 30, CornerRadius = new CornerRadius(9), Background = B(card) }),
                    new Border { Height = 6, Width = 90, CornerRadius = new CornerRadius(3), Background = B(fg), Opacity = 0.5, HorizontalAlignment = HorizontalAlignment.Left }),
            };
            var b = Box(V(8, prev, T(name, 13, FontWeight.SemiBold)), Surface, 14, new Thickness(8), double.NaN, 150);
            b.BorderBrush = on ? AccentB : Brushes.Transparent; b.BorderThickness = new Thickness(2); b.BoxShadow = Shadow;
            return b;
        }
        var presets = new WrapPanel { ItemSpacing = 12, LineSpacing = 12, Width = 820 };
        presets.Children.AddRange(new[]
        {
            Preset("Windows (default)", "#F3F3F6", "#FFFFFF", "#0067C0", "#1B1B1F", true),
            Preset("Midnight", "#16161A", "#26262C", "#4CC2FF", "#F5F5F7", false),
            Preset("Graphite", "#1E1F22", "#2D2E33", "#9AA0A6", "#E8EAED", false),
            Preset("Ocean", "#EAF4F8", "#FFFFFF", "#007C89", "#0E2A33", false),
            Preset("Sunset", "#FBF1EC", "#FFFFFF", "#D9480F", "#3A1D12", false),
            Preset("Rose", "#FBEFF4", "#FFFFFF", "#C2185B", "#3A1022", false),
            Preset("Forest", "#EEF5EE", "#FFFFFF", "#2E7D32", "#16301A", false),
            Preset("High contrast", "#000000", "#000000", "#FFFF00", "#FFFFFF", false),
        });
        var settings = Card(V(16,
            Row(Symbol.DarkTheme, "Mode", "Light, dark or follow Windows", Segmented(new[] { "Light", "Dark", "Auto" }, 2)),
            Row(Symbol.Color, "Accent colour", "Windows accent, a preset, or any colour", H(8, Swatch("#0067C0", true), Swatch("#7A4FD1", false), Swatch("#C2185B", false), Swatch("#D9480F", false), Swatch("#2E7D32", false), Swatch("#007C89", false), IconBtn(Symbol.Add, true))),
            Row(Symbol.PanelLeft, "Density", "Space between items", Segmented(new[] { "Compact", "Comfortable" }, 1)),
            Row(Symbol.Shapes, "Corners", "Roundness of cards and buttons", Segmented(new[] { "Square", "Rounded", "Round" }, 1)),
            Row(Symbol.TextBulletList, "Text size", "Ledge only, Windows stays the same", Stepper("100", "%")),
            Row(Symbol.SlideLayout, "Bar and panel glass", "Mica, acrylic or solid", Segmented(new[] { "Mica", "Acrylic", "Solid" }, 0))), 820);
        return V(22, Title("Colour and theme selection (Settings › Personalization)", "Theme presets change backgrounds, cards and accent together; any accent can be picked on top"), presets, settings);
    }

    // ---- bottom bar
    static Control Tool(Symbol s, string state = "")
    {
        // state: "" normal, "hover", "open" (panel open), "run" (running)
        var on = state == "open";
        var bg = state switch { "hover" => FillHover, "open" => AccentSoft, _ => (IBrush)Brushes.Transparent };
        var icon = I(s, 18, on, on ? AccentB : Text);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var g = new Grid { Width = 36, Height = 34 };
        g.Children.Add(new Border { Background = bg, CornerRadius = new CornerRadius(8), Child = icon });
        if (on || state == "run")
            g.Children.Add(new Border { Width = on ? 14 : 6, Height = 3, CornerRadius = new CornerRadius(2), Background = on ? AccentB : Text2, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 1) });
        return g;
    }
    static Control BarChip(Symbol? s, string text, IBrush? swatch = null)
    {
        var row = H(6);
        if (swatch != null) row.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = swatch, VerticalAlignment = VerticalAlignment.Center });
        else if (s is { } x) row.Children.Add(I(x, 14, false, Text2));
        row.Children.Add(T(text, 12.5));
        return Box(row, Fill, 13, new Thickness(10, 0), 26).Also(b => b.VerticalAlignment = VerticalAlignment.Center);
    }
    static Control Gap() => new Border { Width = 1, Height = 18, Background = B(Dark ? "#3E3E45" : "#DCDCE2"), Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center };
    static Control Profile(bool compact = false)
    {
        var av = Box(T("D", 12, FontWeight.Bold, OnAccent).Also(t => t.HorizontalAlignment = HorizontalAlignment.Center), AccentB, 12, new Thickness(0), 24, 24);
        return compact ? H(4, av, I(Symbol.ChevronDown, 12, false, Text2))
                       : Box(H(8, av, T("Default", 13, FontWeight.SemiBold), I(Symbol.ChevronDown, 12, false, Text2)), Brushes.Transparent, 8, new Thickness(6, 0), 34);
    }
    static Control Clock() => H(8, I(Symbol.Calendar, 16, false, Text2), T("9:01 PM", 13, FontWeight.SemiBold), T("Tue 8 Dec", 13, null, Text2));
    static Control ToolsSpace(bool scroll)
    {
        var tools = H(2, Tool(Symbol.Apps), Tool(Symbol.ScanText, "open"), Tool(Symbol.Screenshot), Tool(Symbol.CurrencyDollarEuro), Tool(Symbol.AlertOn, "run"), Tool(Symbol.Timer, "hover"), Tool(Symbol.Clipboard));
        var chips = H(6, BarChip(Symbol.Ruler, "5 km"), BarChip(null, "#3B82F6", B("#3B82F6")), BarChip(Symbol.Link, "github.com/Avalon…"), BarChip(Symbol.Timer, "24:13"));
        var content = H(8, tools, chips);
        if (!scroll) return content;
        // thin scroll indicator: arrows at ends + 2px line under the space
        var track = new Grid { Height = 2, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(18, 0, 18, 0) };
        track.Children.Add(new Border { Background = Fill, CornerRadius = new CornerRadius(1) });
        track.Children.Add(new Border { Background = Text2, CornerRadius = new CornerRadius(1), Width = 120, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(60, 0, 0, 0), Opacity = .7 });
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        g.Children.Add(I(Symbol.ChevronLeft, 12, false, Text2));
        g.Children.Add(new Border { ClipToBounds = true, Child = content, Margin = new Thickness(4, 0) }.Also(c => Grid.SetColumn(c, 1)));
        g.Children.Add(I(Symbol.ChevronRight, 12, false, Text2).Also(c => Grid.SetColumn(c, 2)));
        var outer = new Grid { Height = 40 };
        outer.Children.Add(g); outer.Children.Add(track);
        return outer;
    }
    static Control Docked(double w)
    {
        var dp = new DockPanel { Height = 44, Width = w, LastChildFill = false };
        var left = H(4, Profile(), Gap(), ToolsSpace(false)).Also(x => x.VerticalAlignment = VerticalAlignment.Center);
        var right = H(4, Clock(), Gap(), Tool(Symbol.MoreHorizontal)).Also(x => { x.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(x, Dock.Right); });
        dp.Children.Add(right);
        DockPanel.SetDock(left, Dock.Left); dp.Children.Add(left);
        var b = new Border { Child = dp, Background = Surface, Padding = new Thickness(8, 0), BorderBrush = B(Dark ? "#3A3A40" : "#E2E2E8"), BorderThickness = new Thickness(0, 1, 0, 0) };
        return b;
    }
    static Control Island()
    {
        var b = Box(H(4, I(Symbol.ReOrderDotsVertical, 14, false, Text2), Profile(), Gap(), ToolsSpace(true).Also(x => x.Width = 520), Gap(), Clock(), Gap(), Tool(Symbol.MoreHorizontal), Tool(Symbol.EyeOff)).Also(x => x.VerticalAlignment = VerticalAlignment.Center), Surface, 14, new Thickness(8, 2), 48);
        b.BoxShadow = BoxShadows.Parse(Dark ? "0 8 28 0 #80000000" : "0 8 28 0 #22000000");
        b.HorizontalAlignment = HorizontalAlignment.Left;
        return b;
    }
    static Control Vertical()
    {
        var b = Box(V(4, Profile(true).Also(x => x.HorizontalAlignment = HorizontalAlignment.Center), new Border { Height = 1, Width = 24, Background = Fill, Margin = new Thickness(0, 4) },
            Tool(Symbol.Apps), Tool(Symbol.ScanText, "open"), Tool(Symbol.Screenshot), Tool(Symbol.CurrencyDollarEuro), Tool(Symbol.AlertOn, "run"), Tool(Symbol.Clipboard),
            new Border { Height = 1, Width = 24, Background = Fill, Margin = new Thickness(0, 4) }, T("21:01", 12, FontWeight.SemiBold).Also(t => t.HorizontalAlignment = HorizontalAlignment.Center), Tool(Symbol.MoreHorizontal)), Surface, 14, new Thickness(6, 10));
        b.BoxShadow = Shadow; b.VerticalAlignment = VerticalAlignment.Top; b.HorizontalAlignment = HorizontalAlignment.Left;
        return b;
    }
    static Control StateDemo(string label, Control c, string sub) => V(6, Box(c, Surface, 12, new Thickness(14, 8)).Also(b => { b.BoxShadow = Shadow; b.HorizontalAlignment = HorizontalAlignment.Left; }), T(label, 13, FontWeight.SemiBold), T(sub, 12, null, Text2, true).Also(t => t.Width = 150));
    static Control WithPanel()
    {
        Control Item(string t, string sub) => Box(V(1, T(t, 13), T(sub, 11.5, null, Text2)), Fill, 10, new Thickness(12, 7));
        var panel = Card(V(10, PanelHeader(Symbol.ScanText, "Screen text"), T("CAPTURE FROM", 11, FontWeight.SemiBold, Text2),
            Segmented(new[] { "Area", "Window", "Screen" }, 0, new[] { Symbol.SelectObject, Symbol.Window, Symbol.Desktop }),
            Btn("Capture area", "primary", Symbol.ScanDash).Also(b => ((Border)b).HorizontalAlignment = HorizontalAlignment.Stretch),
            T("RECENT", 11, FontWeight.SemiBold, Text2), Item("Bonjour à tous, voilà le café", "Today 19:49 · French")), 340);
        ((Control)panel).Margin = new Thickness(24, 0, 0, 8);
        ((Control)panel).HorizontalAlignment = HorizontalAlignment.Left;
        return V(0, panel, Docked(1280));
    }
    public static Control Bar(bool dark, string? nowPath)
    {
        var page = V(26, Title("Bottom bar, redesigned (reference)", "Thin and quiet: icons with no boxes, soft highlight on hover, an accent tint and a small line under the tool whose panel is open."));
        if (nowPath != null && File.Exists(nowPath))
            page.Children.Add(Section("Now (2.9.0, island)", new Image { Source = new Avalonia.Media.Imaging.Bitmap(nowPath), Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left }));
        page.Children.Add(Section("Proposed · docked at the bottom, above the taskbar", Docked(1280),
            T("Left to right: profile space (avatar, name, ▾) · tools and live chips (measure, colour, link, timer) · date and time · More. Thin dividers instead of boxes between spaces.", 12.5, null, Text2, true).Also(t => { t.Width = 1100; t.HorizontalAlignment = HorizontalAlignment.Left; })));
        page.Children.Add(Section("Proposed · floating island", Island(),
            T("Rounded card with a soft shadow. A space that overflows scrolls inside itself, shown by a thin line under it and ◀ ▶ at its ends (no big scrollbar over the date).", 12.5, null, Text2, true).Also(t => { t.Width = 1100; t.HorizontalAlignment = HorizontalAlignment.Left; })));
        page.Children.Add(H(40,
            Section("Tool states",
                H(28, StateDemo("Normal", Tool(Symbol.Screenshot), "Icon only, no box"),
                      StateDemo("Hover", Tool(Symbol.Screenshot, "hover"), "Soft grey fill + tooltip with shortcut"),
                      StateDemo("Panel open", Tool(Symbol.Screenshot, "open"), "Accent tint, filled icon, accent line"),
                      StateDemo("Running", Tool(Symbol.AlertOn, "run"), "Small grey dot (timer, recording, reminder)"))),
            Section("Vertical bar (left or right edge)", Vertical())));
        page.Children.Add(Section("A panel opens right above its tool", WithPanel()));
        return page;
    }

    public static Control BeforeAfter()
    {
        var before = new Image { Source = new Bitmap("/mnt/project-files/ledge/builds/v2.8.1/test-results/linux-selftest/panel-currency.png"), Width = 420 };
        var dark = Dark; var acc = Accent;
        var after = Panels() is StackPanel sp && sp.Children[1] is StackPanel row ? row.Children[0] : new Panel();
        ((Panel)after.Parent!).Children.Remove(after);
        return V(18, Title("Before and after: Currency converter", "Left: 2.8.1 today. Right: proposed 2.9.0_UI1."), H(40, V(8, T("NOW (2.8.1)", 12, FontWeight.SemiBold, Text2), Card(before, double.NaN, 8)), V(8, T("PROPOSED", 12, FontWeight.SemiBold, Text2), after)));
    }
}

public static class Ext { public static T Also<T>(this T o, Action<T> a) { a(o); return o; } }
