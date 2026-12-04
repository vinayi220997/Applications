using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>Shared input/output layout for text tools: input (pre-filled from the clipboard), actions, output with Copy / Paste back.</summary>
internal static class TextWorkbench
{
    public static (TextBox Input, TextBox Output, Control Footer) Create(string watermark)
    {
        var input = U.Input(watermark, multiline: true, height: 120);
        var output = U.Input("Result", multiline: true, height: 140);
        output.IsReadOnly = true;
        input.AttachedToVisualTree += async (_, _) =>
        {
            if (!string.IsNullOrEmpty(input.Text)) return;
            var clip = await AppHost.SuggestedTextAsync();
            if (!string.IsNullOrEmpty(clip) && clip.Length < 200_000) input.Text = clip;
        };
        var footer = U.Row(8,
            U.BtnAsync("Copy result", () => U.Copy(output.Text ?? "", "Result"), MaterialIconKind.ContentCopy),
            U.BtnAsync("Paste into app", async () =>
            {
                App.Bar?.OpenFlyout?.Hide();
                await AppHost.Platform.PasteAsync(new ClipItem { Kind = ClipKind.Text, Text = output.Text ?? "" }, "");
            }, MaterialIconKind.ContentPaste),
            U.Btn("Use as input", () => input.Text = output.Text, MaterialIconKind.ArrowUp));
        return (input, output, footer);
    }

    public static Button Action(string label, TextBox input, TextBox output, Func<string, string> f) =>
        U.Btn(label, () =>
        {
            try { output.Text = f(input.Text ?? ""); }
            catch (FormatException ex) { output.Text = "⚠ " + ex.Message; }
        });
}

// =========================================================================== Developer tools
public sealed class DevToolsSill : Sill
{
    public override string Id => "devtools";
    public override string Title => "Developer tools";
    public override MaterialIconKind Icon => MaterialIconKind.CodeBraces;

    public override Control CreatePanel()
    {
        var (input, output, footer) = TextWorkbench.Create("Paste JSON, XML, Base64, escaped text…");
        var indent = U.Combo(new[] { "2 spaces", "4 spaces", "Tab", "Minified" }, "2 spaces");
        Indent Ind() => (string?)indent.SelectedItem switch { "4 spaces" => Indent.FourSpaces, "Tab" => Indent.Tab, "Minified" => Indent.Minified, _ => Indent.TwoSpaces };
        var hash = U.Combo(new[] { "SHA256", "SHA1", "MD5", "SHA512" }, "SHA256");
        var detected = U.Caption("");
        void Detect()
        {
            var t = input.Text ?? "";
            var kinds = new List<string>();
            if (DevTools.IsJson(t)) kinds.Add("JSON");
            if (DevTools.IsXml(t)) kinds.Add("XML");
            if (DevTools.IsBase64(t)) kinds.Add("Base64");
            if (DevTools.HasEscapes(t)) kinds.Add("escaped text");
            detected.Text = kinds.Count > 0 ? "Looks like: " + string.Join(", ", kinds) : "";
        }
        input.TextChanged += (_, _) => Detect();
        TextBox i = input, o = output;
        return U.Col(8,
            input, detected,
            U.Row(8, U.Text("Indent"), indent),
            U.Caption("JSON"),
            U.Wrap(TextWorkbench.Action("Format", i, o, t => DevTools.FormatJson(t, Ind())), TextWorkbench.Action("Sort keys", i, o, t => DevTools.SortJson(t, Ind())), TextWorkbench.Action("To YAML", i, o, DevTools.JsonToYaml)),
            U.Caption("XML"),
            U.Wrap(TextWorkbench.Action("Format XML", i, o, t => DevTools.FormatXml(t, Ind()))),
            U.Caption("Encode / decode"),
            U.Wrap(
                TextWorkbench.Action("Base64 encode", i, o, DevTools.Base64Encode), TextWorkbench.Action("Base64 decode", i, o, DevTools.Base64Decode),
                TextWorkbench.Action("Unescape", i, o, DevTools.Unescape), TextWorkbench.Action("Escape", i, o, DevTools.Escape),
                TextWorkbench.Action("URL encode", i, o, DevTools.UrlEncode), TextWorkbench.Action("URL decode", i, o, DevTools.UrlDecode),
                TextWorkbench.Action("HTML encode", i, o, DevTools.HtmlEncode), TextWorkbench.Action("HTML decode", i, o, DevTools.HtmlDecode)),
            U.Caption("Generate"),
            U.Wrap(U.Row(4, hash, TextWorkbench.Action("Hash", i, o, t => DevTools.Hash(t, (string)hash.SelectedItem!))),
                U.Btn("New GUID", () => o.Text = DevTools.NewGuid()), TextWorkbench.Action("Unix time ⇄ date", i, o, DevTools.Timestamp)),
            output, footer);
    }
}

// =========================================================================== Text tools + AI
public sealed class TextSill : Sill
{
    public override string Id => "text";
    public override string Title => "Text tools";
    public override MaterialIconKind Icon => MaterialIconKind.FormatLetterCase;

    public override Control CreatePanel()
    {
        var (input, output, footer) = TextWorkbench.Create("Text to change (copied text is filled in)");
        var stats = U.Caption("");
        void Count() { var s = TextTools.Count(input.Text ?? ""); stats.Text = $"{s.Words} words · {s.Characters} characters ({s.CharactersNoSpaces} without spaces) · {s.Lines} lines · ~{Math.Ceiling(s.ReadingTime.TotalMinutes)} min read"; }
        input.TextChanged += (_, _) => Count();
        Count();
        var actions = U.Wrap(TextTools.Actions.Select(a => (Control)TextWorkbench.Action(a, input, output, t => TextTools.Apply(a, t))).ToArray());

        var aiCombo = U.Combo(AiClient.Prompts.Keys);
        var custom = U.Input("Or your own instruction, e.g. \"Make it shorter\"");
        var hasKey = !string.IsNullOrEmpty(AppHost.Settings.AiApiKeyProtected);
        var ai = U.BtnAsync("Run AI", async () =>
        {
            var instruction = string.IsNullOrWhiteSpace(custom.Text) ? AiClient.Prompts[(string)aiCombo.SelectedItem!] : custom.Text! + " Reply with the resulting text only.";
            output.Text = "Working…";
            try { output.Text = await AppHost.Ai.RunAsync(AppHost.Settings.AiEndpoint, AppHost.AiKey, AppHost.Settings.AiModel, instruction, input.Text ?? ""); }
            catch { output.Text = ""; throw; }
        }, MaterialIconKind.CreationOutline, accent: true);
        var aiSection = U.Col(6, U.Caption("AI (uses your own API key, set in Settings → AI)"), U.Row(8, aiCombo, ai), custom);
        if (!hasKey) aiSection.Children.Add(U.Caption("No API key yet. Text is only sent to the AI service you configure, when you press Run AI."));
        return U.Col(8, input, stats, actions, U.Separator(), aiSection, output, footer);
    }
}

// =========================================================================== Color picker
public sealed class ColorSill : Sill
{
    public override bool OpensWindows => true;
    public override string Id => "color";
    public override string Title => "Color picker";
    public override MaterialIconKind Icon => MaterialIconKind.Eyedropper;

    public override Control CreatePanel()
    {
        var swatch = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray };
        var hex = U.Input("#RRGGBB");
        var formats = U.Col(4);
        var recent = U.Wrap();

        void Show(Rgba c)
        {
            swatch.Background = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B));
            formats.Children.Clear();
            foreach (var f in new[] { c.Hex, c.Rgb, c.Hsl })
            {
                var b = new Button { Classes = { "row" }, Content = U.Row(8, U.Icon(MaterialIconKind.ContentCopy, 14), U.Text(f)), HorizontalAlignment = HorizontalAlignment.Stretch };
                b.Click += async (_, _) => await U.Copy(f, f);
                formats.Children.Add(b);
            }
        }

        void RenderRecent()
        {
            recent.Children.Clear();
            foreach (var h in AppHost.RecentColors)
            {
                if (!Rgba.TryParse(h, out var c)) continue;
                var b = new Button { Width = 28, Height = 28, Padding = new Thickness(0), Background = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B)), CornerRadius = new CornerRadius(6) };
                ToolTip.SetTip(b, h);
                b.Click += (_, _) => hex.Text = h;
                recent.Children.Add(b);
            }
        }

        hex.TextChanged += (_, _) => { if (Rgba.TryParse(hex.Text ?? "", out var c)) Show(c); };
        hex.Text = AppHost.RecentColors.FirstOrDefault() ?? "#3B82F6";
        RenderRecent();

        var pick = U.Btn("Pick from screen", () =>
        {
            App.Bar?.OpenFlyout?.Hide();
            ColorPickOverlay.Pick(c =>
            {
                if (c is not { } color) return;
                AppHost.AddRecentColor(color.Hex);
                _ = AppHost.Platform.SetClipboardTextAsync(color.Hex, addToHistory: true);
                Toast.Show($"{color.Hex} copied");
            });
        }, MaterialIconKind.Eyedropper, accent: true);
        return U.Col(10, U.Row(12, swatch, U.Col(6, pick, hex)), formats, U.Caption("Recent"), recent,
            U.Caption("Pick from screen: move the mouse anywhere, click to take the color (it is copied as HEX), Esc to cancel."));
    }
}

/// <summary>Full-screen, almost invisible window that reads the pixel under the mouse. It is excluded from capture so it never tints the reading.</summary>
public static class ColorPickOverlay
{
    public static void Pick(Action<Rgba?> done)
    {
        var screens = App.Bar?.Screens.All;
        if (screens == null || screens.Count == 0) { done(null); return; }
        var minX = screens.Min(s => s.Bounds.X); var minY = screens.Min(s => s.Bounds.Y);
        var maxX = screens.Max(s => s.Bounds.Right); var maxY = screens.Max(s => s.Bounds.Bottom);
        var preview = new Border { Width = 120, Height = 44, CornerRadius = new CornerRadius(6), BorderBrush = Brushes.White, BorderThickness = new Thickness(2) };
        var label = new TextBlock { Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeight.SemiBold, Margin = new Thickness(8, 0), VerticalAlignment = VerticalAlignment.Center };
        var tip = new Border { Background = new SolidColorBrush(Color.Parse("#E0202020")), CornerRadius = new CornerRadius(8), Padding = new Thickness(6), Child = U.Row(6, preview, label), IsHitTestVisible = false };
        var canvas = new Canvas { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Children = { tip }, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Cross) };
        var w = new Window
        {
            SystemDecorations = SystemDecorations.None, Topmost = true, ShowInTaskbar = false, CanResize = false,
            TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent }, Background = Brushes.Transparent,
            Content = canvas, Position = new PixelPoint(minX, minY),
        };
        Rgba? current = null;
        var timer = new Avalonia.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(40), Avalonia.Threading.DispatcherPriority.Input, (_, _) =>
        {
            current = AppHost.Platform.PixelAtCursor();
            if (current is { } c)
            {
                preview.Background = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
                label.Text = c.Hex;
            }
            var p = AppHost.Platform.CursorPosition();
            var local = w.PointToClient(p);
            Canvas.SetLeft(tip, local.X + 18); Canvas.SetTop(tip, local.Y + 18);
        });
        var finished = false;
        void Finish(Rgba? result) { if (finished) return; finished = true; timer.Stop(); w.Close(); done(result); }
        w.Opened += (_, _) =>
        {
            var scale = w.RenderScaling;
            w.Width = (maxX - minX) / scale; w.Height = (maxY - minY) / scale;
            AppHost.Platform.ExcludeFromCapture(w, true);
            timer.Start();
            w.Activate();
        };
        canvas.PointerPressed += (_, e) => Finish(e.GetCurrentPoint(canvas).Properties.IsLeftButtonPressed ? current : null);
        w.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) Finish(null); };
        w.Deactivated += (_, _) => { };
        w.Show();
    }
}

// =========================================================================== Browser zoom
public sealed class BrowserSill : Sill
{
    public override string Id => "browser";
    public override string Title => "Browser zoom";
    public override MaterialIconKind Icon => MaterialIconKind.Magnify;
    public override bool IsRelevant => Browsers.FromProcess(AppHost.Platform.LastForegroundProcess) != null;
    public override bool IsLive => IsRelevant;
    public override string? BarText => null;

    static void Zoom(string chord) { if (KeyChord.Parse(chord) is { } k) AppHost.Platform.SendKeysToLastApp(k); }

    public override Control CreateInline(bool vertical)
    {
        var p = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal };
        p.Children.Add(U.IconButton(MaterialIconKind.MagnifyMinusOutline, "Zoom out (Ctrl −)", () => Zoom("Ctrl+Subtract")));
        p.Children.Add(U.IconButton(MaterialIconKind.MagnifyClose, "Reset zoom (Ctrl 0)", () => Zoom("Ctrl+0")));
        p.Children.Add(U.IconButton(MaterialIconKind.MagnifyPlusOutline, "Zoom in (Ctrl +)", () => Zoom("Ctrl+Add")));
        foreach (var b in p.Children.OfType<Button>()) b.Classes.Add("bar");
        return p;
    }

    public override Control CreatePanel()
    {
        var name = Browsers.FromProcess(AppHost.Platform.LastForegroundProcess)?.Name;
        return U.Col(8,
            U.Text(name != null ? $"Zoom controls act on {name}." : "Zoom controls appear on the bar while Edge, Chrome, Firefox, Brave, Opera, Vivaldi or Zen is the app you're using."),
            U.Row(8, U.Btn("Zoom out", () => Zoom("Ctrl+Subtract"), MaterialIconKind.MagnifyMinusOutline), U.Btn("Reset", () => Zoom("Ctrl+0")), U.Btn("Zoom in", () => Zoom("Ctrl+Add"), MaterialIconKind.MagnifyPlusOutline)));
    }
}

// =========================================================================== Custom commands
public sealed class CommandsSill : Sill
{
    public override string Id => "commands";
    public override string Title => "My commands";
    public override MaterialIconKind Icon => MaterialIconKind.LightningBoltOutline;

    public static void Run(CustomCommand c)
    {
        switch (c.Kind)
        {
            case CommandKind.KeyboardShortcut:
                if (KeyChord.Parse(c.Value) is { } k) AppHost.Platform.SendKeysToLastApp(k);
                break;
            case CommandKind.PowerShell:
                var shell = OperatingSystem.IsWindows() ? (File.Exists(Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\PowerShell\7\pwsh.exe")) ? "pwsh.exe" : "powershell.exe") : "pwsh";
                var psi = new System.Diagnostics.ProcessStartInfo(shell) { UseShellExecute = false, CreateNoWindow = true };
                foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-Command", c.Value }) psi.ArgumentList.Add(a);
                System.Diagnostics.Process.Start(psi);
                Toast.Show($"Ran \"{c.Name}\"");
                break;
            case CommandKind.OpenTarget:
                AppHost.Platform.Open(c.Value);
                break;
        }
    }

    public override Control CreatePanel()
    {
        var list = U.Col(4);
        var name = U.Input("Name, e.g. New tab");
        var kind = U.Combo(new[] { "Keyboard shortcut", "PowerShell", "Open file or link" });
        var value = U.Input("Ctrl+T  ·  Get-Date | Set-Clipboard  ·  C:\\path or https://…");
        var only = U.Input("Only for app (optional), e.g. chrome.exe");

        void Render()
        {
            list.Children.Clear();
            var visible = AppHost.Commands.VisibleFor(AppHost.Platform.LastForegroundProcess).ToList();
            foreach (var c in AppHost.Commands.Commands)
            {
                var row = new DockPanel();
                var x = U.IconButton(MaterialIconKind.Close, "Delete", () => { AppHost.Commands.Remove(c); Render(); }, 16);
                DockPanel.SetDock(x, Avalonia.Controls.Dock.Right);
                row.Children.Add(x);
                var run = U.Btn(c.Name, () => { App.Bar?.OpenFlyout?.Hide(); Run(c); }, c.Kind switch { CommandKind.PowerShell => MaterialIconKind.Powershell, CommandKind.OpenTarget => MaterialIconKind.OpenInNew, _ => MaterialIconKind.KeyboardOutline });
                run.IsEnabled = visible.Contains(c);
                ToolTip.SetTip(run, c.Value + (string.IsNullOrEmpty(c.OnlyForProcess) ? "" : $" (only in {c.OnlyForProcess})"));
                row.Children.Add(run);
                list.Children.Add(row);
            }
            if (AppHost.Commands.Commands.Count == 0) list.Children.Add(U.Caption("Add buttons that press a shortcut in the app you were using, run a PowerShell command, or open something."));
        }
        Render();
        var add = U.Btn("Add command", () =>
        {
            AppHost.Commands.Add(new CustomCommand
            {
                Name = name.Text?.Trim() ?? "",
                Value = value.Text?.Trim() ?? "",
                Kind = kind.SelectedIndex switch { 1 => CommandKind.PowerShell, 2 => CommandKind.OpenTarget, _ => CommandKind.KeyboardShortcut },
                OnlyForProcess = string.IsNullOrWhiteSpace(only.Text) ? null : only.Text.Trim(),
            });
            name.Text = value.Text = only.Text = "";
            Render();
        }, MaterialIconKind.Plus, accent: true);
        return U.Col(8, list, U.Separator(), U.Caption("New command"), name, kind, value, only, add);
    }
}

// =========================================================================== Clock & calendar
public sealed class CalendarSill : Sill
{
    public override string Id => "calendar";
    public override string Title => "Clock & calendar";
    public override MaterialIconKind Icon => MaterialIconKind.CalendarMonthOutline;

    public override string? BarText
    {
        get
        {
            var s = AppHost.Settings;
            var now = DateTime.Now;
            var time = now.ToString(s.Use24HourClock ? (s.ShowSeconds ? "HH:mm:ss" : "HH:mm") : (s.ShowSeconds ? "h:mm:ss tt" : "h:mm tt"));
            return s.ShowDate ? $"{time}  {now:ddd d MMM}" : time;
        }
    }

    public override Control? CreateInline(bool vertical)
    {
        if (!vertical) return null;
        var t = new TextBlock { FontSize = 11, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        void Tick() => t.Text = (AppHost.Settings.Use24HourClock ? DateTime.Now.ToString("HH:mm") : DateTime.Now.ToString("h:mm") + "\n" + DateTime.Now.ToString("tt")) + (AppHost.Settings.ShowDate ? "\n" + DateTime.Now.ToString("d MMM") : "");
        Tick();
        return U.Live(t, Tick);
    }

    public override Control CreatePanel()
    {
        var month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var title = U.Title("");
        var grid = new UniformGrid { Columns = 7 };
        var clocks = U.Col(4);

        void RenderMonth()
        {
            title.Text = month.ToString("MMMM yyyy");
            grid.Children.Clear();
            var first = AppHost.Settings.WeekStartsMonday ? DayOfWeek.Monday : DayOfWeek.Sunday;
            for (var i = 0; i < 7; i++)
                grid.Children.Add(new TextBlock { Text = ((DayOfWeek)(((int)first + i) % 7)).ToString()[..2], Opacity = 0.6, HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12 });
            foreach (var d in CalendarTools.MonthGrid(month.Year, month.Month, first))
            {
                var today = d.Date == DateTime.Today;
                var label = new TextBlock
                {
                    Text = d.Day.ToString(), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Opacity = d.Month == month.Month ? 1 : 0.35, FontWeight = today ? FontWeight.Bold : FontWeight.Normal,
                };
                if (today) label.Foreground = Brushes.White; // otherwise inherit the theme's text color
                grid.Children.Add(new Border
                {
                    Width = 36, Height = 30, CornerRadius = new CornerRadius(15),
                    Background = today ? new SolidColorBrush(Color.Parse("#3B82F6")) : Brushes.Transparent,
                    Child = label,
                });
            }
        }

        void RenderClocks()
        {
            clocks.Children.Clear();
            foreach (var id in AppHost.WorldClocks.Zones.ToList())
            {
                var tz = CalendarTools.FindZone(id);
                if (tz == null) continue;
                var t = TimeZoneInfo.ConvertTime(DateTime.Now, tz);
                var diff = (t - DateTime.Now).TotalHours;
                var row = new DockPanel();
                var x = U.IconButton(MaterialIconKind.Close, "Remove", () => { AppHost.WorldClocks.Remove(id); RenderClocks(); }, 14);
                DockPanel.SetDock(x, Avalonia.Controls.Dock.Right);
                row.Children.Add(x);
                row.Children.Add(U.Row(10, new TextBlock { Text = t.ToString(AppHost.Settings.Use24HourClock ? "HH:mm" : "h:mm tt"), FontSize = 16, MinWidth = 80 },
                    U.Col(0, U.Text(CalendarTools.ZoneLabel(id)), U.Caption($"{t:ddd} · " + (Math.Abs(diff) < 0.05 ? "same time" : $"{(diff > 0 ? "+" : "−")}{Math.Abs(Math.Round(diff, 1))} h")))));
                clocks.Children.Add(row);
            }
        }

        RenderMonth();
        RenderClocks();
        var zone = U.Combo(CalendarTools.SuggestedZones.Concat(TimeZoneInfo.GetSystemTimeZones().Select(z => z.Id)).Distinct());
        var nav = new DockPanel();
        var arrows = U.Row(0,
            U.IconButton(MaterialIconKind.ChevronLeft, "Previous month", () => { month = month.AddMonths(-1); RenderMonth(); }),
            U.IconButton(MaterialIconKind.CalendarToday, "Today", () => { month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); RenderMonth(); }),
            U.IconButton(MaterialIconKind.ChevronRight, "Next month", () => { month = month.AddMonths(1); RenderMonth(); }));
        DockPanel.SetDock(arrows, Avalonia.Controls.Dock.Right);
        nav.Children.Add(arrows);
        nav.Children.Add(title);
        var big = new TextBlock { FontSize = 30, FontWeight = FontWeight.Light };
        var date = U.Caption("");
        void Tick() { big.Text = DateTime.Now.ToString(AppHost.Settings.Use24HourClock ? "HH:mm:ss" : "h:mm:ss tt"); date.Text = DateTime.Now.ToString("D") + $" · week {CalendarTools.IsoWeek(DateTime.Today)}"; }
        Tick();
        return U.Live(U.Col(8, big, date, nav, grid, U.Separator(), U.Caption("World clocks"), clocks,
            U.Row(6, zone, U.Btn("Add", () => { AppHost.WorldClocks.Add((string)zone.SelectedItem!); RenderClocks(); }, MaterialIconKind.Plus))), Tick);
    }
}
